using System;
using System.Collections.Generic;
using KSP.Localization;
using KSP.UI.Screens;
using Subterra.Core.Model;
using UnityEngine;
using static System.FormattableString;

namespace Subterra
{
    /// <summary>
    /// The layers under the ground on the map, at their true scale (Lucas: a Subterra toolbar button in the map that shows the
    /// planet's layers graphically, at real scale; then: more 3D). With the button on, the focused body is drawn as a cutaway:
    /// its surface with a quarter taken out towards the camera, each rock layer a band of its colour on the two faces of the
    /// cut from its top to its bottom depth, the ocean under the ice or rock in blue, the faces lit by the sun; names on the bands thick enough on screen, and a key
    /// with every layer's depths and temperature. Map view and Tracking Station. [Claude, revisar]
    /// </summary>
    public abstract class LayerMap : MonoBehaviour
    {
        private const int Segments = 96;

        private static bool userShown;
        private static Texture2D buttonIcon;
        private ApplicationLauncherButton button;
        private CelestialBody shown;
        private readonly List<Band> bands = new List<Band>();
        private const float KeyWidth = 620;
        private Rect keyRect = new Rect(Screen.width - KeyWidth - 40, 120, KeyWidth, 10);
        private static readonly Dictionary<Color, Texture2D> Swatches = new Dictionary<Color, Texture2D>();

        // The world's geologic time, opened from the key (worlds Subterra runs on; not the gas giants' layers).
        private GeologyWindow geology;
        private bool hasGeology;

        private sealed class Band
        {
            public string Name;
            public double Top, Bottom;
            public double? Temperature;

            /// <summary>When it formed (worlds Subterra runs on).</summary>
            public Core.Environment.LayerAge? Age;

            /// <summary>The ocean under the ice or rock (drawn from the ocean's own shells).</summary>
            public bool IsOcean;
            public Color Colour;
        }

        private void Start()
        {
            if (ApplicationLauncher.Ready)
            {
                AddButton();
            }

            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(OnLauncherDestroyed);
        }

        private void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(OnLauncherDestroyed);
            if (button != null && ApplicationLauncher.Instance != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(button);
            }

            if (ReferenceEquals(lastButton, button))
            {
                lastButton = null;
            }

            Teardown();

            if (emptyMesh != null)
            {
                Destroy(emptyMesh);
            }
        }

        // The launcher outlives the scenes: a button only forgotten here stayed in it, and the next scene added another (Lucas:
        // two layer map buttons). Taken out of the launcher, not only forgotten.
        private void OnLauncherDestroyed()
        {
            if (button != null && ApplicationLauncher.Instance != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(button);
            }

            if (ReferenceEquals(lastButton, button))
            {
                lastButton = null;
            }

            button = null;
        }

        // The one button of the layer map, whichever scene's addon made it.
        private static ApplicationLauncherButton lastButton;

        private void AddButton()
        {
            if (button != null || ApplicationLauncher.Instance == null)
            {
                return;
            }

            if (lastButton != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(lastButton);
                lastButton = null;
            }

            buttonIcon = buttonIcon ?? MakeIcon();
            button = lastButton = ApplicationLauncher.Instance.AddModApplication(() => userShown = true, () => userShown = false, null, null, null, null,
                ApplicationLauncher.AppScenes.MAPVIEW | ApplicationLauncher.AppScenes.TRACKSTATION, buttonIcon);
            if (userShown)
            {
                button.SetTrue(false);
            }
        }

        // Lucas: "something more 3D". A cutaway, as the Earth is drawn in textbooks: the planet's own surface with a quarter
        // taken out towards the camera, and on the two faces of the cut each layer a band of its colour, the faces lit by the
        // sun as solid rock would be. The scaled planet draws the cut mesh while it shows.
        private GameObject root;
        private GameObject[] faces;
        private Material shellSource;
        private MeshRenderer hidden;
        private MeshFilter planetFilter;
        private Mesh planetMesh, cutMesh;
        private float localRadius = 1000;
        private Core.Water.OceanShell ocean;
        private double heightScale = 1000.0 / 600000;

        // Scaled units per metre: the planet's mesh against the terrain's real radius under its vertices (a median of a few
        // hundred), so the faces' rims meet the scaled surface; the mean radius over the body's if the terrain cannot be read.
        private static double HeightScale(CelestialBody body, Mesh mesh, float meshRadius)
        {
            double fallback = meshRadius / body.Radius;
            if (body.pqsController == null)
            {
                return fallback;
            }

            Vector3[] v = mesh.vertices;
            int step = Math.Max(1, v.Length / 300);
            var ratios = new List<double>();
            for (int i = 0; i < v.Length; i += step)
            {
                Vector3 d = v[i].normalized;
                double lat = Math.Asin(Mathf.Clamp(d.y, -1f, 1f)) * 180 / Math.PI, lon = Math.Atan2(d.z, d.x) * 180 / Math.PI;
                double ground = KspSampler.SurfaceRadius(body, lat, lon);
                if (ground > 0)
                {
                    ratios.Add(v[i].magnitude / ground);
                }
            }

            if (ratios.Count == 0)
            {
                return fallback;
            }

            ratios.Sort();
            return ratios[ratios.Count / 2];
        }

        /// <summary>Whether a cutaway is shown (the radar layer steps aside: its sphere showed through the cut as striped rings).</summary>
        public static bool Active { get; private set; }

        // The mean distance of a mesh's vertices from its centre.
        private static float MeshRadius(Mesh mesh)
        {
            Vector3[] v = mesh.vertices;
            if (v.Length == 0)
            {
                return 1000;
            }

            double sum = 0;
            foreach (Vector3 p in v)
            {
                sum += p.magnitude;
            }

            return (float)(sum / v.Length);
        }
        private float wedgeStart;

        /// <summary>
        /// Whether the cut turns with the camera (Lucas: the inside should turn smoothly, and be switched off). Off, it stays
        /// where it is while the camera goes round. From Settings.cfg (layerMapFollow) the first time; then the key's switch.
        /// </summary>
        private static bool? follow;

        private static bool Follow
        {
            get => follow ?? (bool)(follow = Settings.Current.LayerMapFollow);
            set => follow = value;
        }

        /// <summary>Share of the way to the camera the cut turns per second (eased: it glides after the camera, never jumps).</summary>
        private const float Ease = 6f;

        /// <summary>Least turn (degrees) worth recutting for; the last fraction of a degree is done in one go.</summary>
        private const float MinTurn = 0.25f;

        private void LateUpdate()
        {
            CelestialBody body = userShown ? FocusedBody() : null;
            if (body != shown)
            {
                Teardown();
                if (body != null)
                {
                    Build(body);
                }
            }

            if (root == null || PlanetariumCamera.Camera == null)
            {
                return;
            }

            HideOthers();

            // The planet's surface as the cut wants it, every frame (Lucas: peeled down to the core, the cut surface still
            // showed round it, Kerbin and Bop). Something else (Kopernicus loading the body's scaled mesh on demand) can
            // put the planet's own mesh back between two recuts; then the whole planet, or its old cut, shows again.
            Mesh wanted = peel >= 0 || SurfaceSphereShown(shown) ? emptyMesh : cutMesh;
            if (planetFilter != null && wanted != null && planetFilter.sharedMesh != wanted)
            {
                if (loggedHidden.Add("surface/" + shown.bodyName))
                {
                    Log.Info($"Layer map: {shown.bodyName}'s surface mesh was swapped back to '{(planetFilter.sharedMesh != null ? planetFilter.sharedMesh.name : "none")}'; set again");
                }

                planetFilter.sharedMesh = wanted;
            }

            // The cut turns smoothly to face the camera as it goes round the planet (it used to stay put and jump a quarter
            // turn once the camera was 50 degrees off); switched off, it stays put.
            if (Follow)
            {
                float delta = Mathf.DeltaAngle(wedgeStart, CameraLongitude() - 45f);
                if (Mathf.Abs(delta) > MinTurn * 0.5f)
                {
                    float turn = delta * Mathf.Clamp01(Time.unscaledDeltaTime * Ease);
                    if (Mathf.Abs(turn) < MinTurn)
                    {
                        turn = Mathf.Sign(delta) * Mathf.Min(Mathf.Abs(delta), MinTurn);
                    }

                    Cut(shown, Mathf.Repeat(wedgeStart + turn + 180f, 360f) - 180f);
                }
            }

            if (Time.time >= nextShade)
            {
                nextShade = Time.time + 2f;
                Shade();
            }

            // Each face lit as rock in sunlight would be (darker turned away from the sun). A star shines by itself: lit from
            // its own centre the sun's direction was nothing, and the faces flickered (Lucas: the Sun flickered and broke).
            Vector3 toSun = ToSun();
            for (int k = 0; k < faces.Length; k++)
            {
                Vector3 normal = faces[k].transform.TransformDirection(FaceNormal(k)).normalized;
                float light = toSun == Vector3.zero ? 1f : 0.45f + 0.55f * Mathf.Max(0, Vector3.Dot(normal, toSun));
                faces[k].GetComponent<MeshRenderer>().sharedMaterial.color = new Color(light, light, light, 1);
            }
        }

        // The way to the sun from the shown body (world frame), or zero for a star.
        private Vector3 ToSun()
        {
            if (IsStar(shown))
            {
                return Vector3.zero;
            }

            Vector3 d = ScaledSpace.LocalToScaledSpace(FlightGlobals.Bodies[0].position) - root.transform.position;
            return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.zero;
        }

        private static bool IsStar(CelestialBody body) => body != null && (body.isStar || body == FlightGlobals.Bodies[0]);

        // A star's lens flares (KSP's sun flare): shown through the open star, its glare flickered over the core as KSP
        // tested whether the star hid it. Off while a star is cut open, back after.
        private readonly List<Behaviour> flaresOff = new List<Behaviour>();

        private void FlaresOff()
        {
            foreach (LensFlare flare in FindObjectsOfType<LensFlare>())
            {
                if (flare != null && flare.enabled)
                {
                    flare.enabled = false;
                    flaresOff.Add(flare);
                }
            }
        }

        private void FlaresOn()
        {
            foreach (Behaviour flare in flaresOff)
            {
                if (flare != null)
                {
                    flare.enabled = true;
                }
            }

            flaresOff.Clear();
        }

        // Whatever else is drawn round the planet (KSP's resource overlay, the atmosphere's halo, other mods' spheres) is hidden
        // while the cutaway shows (Lucas: striped heat-map bands showed through the cut: the far inside of the resource
        // overlay's sphere). Every frame, as KSP may turn them back on; put back after.
        private readonly List<Renderer> othersHidden = new List<Renderer>();

        private void HideOthers()
        {
            if (shown == null || shown.scaledBody == null)
            {
                return;
            }

            HideOverlay();
            // Lists kept from one frame to the next (this runs every frame while the cutaway shows).
            renderers.Clear();
            shown.scaledBody.GetComponentsInChildren(false, renderers);
            // The atmosphere's sphere is not under the scaled body (Lucas: the striped bands were its shader seen from inside).
            if (shown.afg != null)
            {
                shown.afg.GetComponentsInChildren(false, haloRenderers);
                renderers.AddRange(haloRenderers);
            }

            // And anything else in scaled space round the planet (Lucas: striped bands still showed through the cut, on Jool too):
            // looked for once a second, each one named in the log the first time it is hidden.
            if (Time.time >= nextNearby)
            {
                nextNearby = Time.time + 1f;
                nearby.Clear();
                Bounds planet = shown.scaledBody.GetComponent<Renderer>() is Renderer pr ? pr.bounds : new Bounds(shown.scaledBody.transform.position, Vector3.one);
                planet.Expand(planet.size.magnitude * 0.5f);
                foreach (Renderer r in FindObjectsOfType<Renderer>())
                {
                    if (r != null && r.gameObject.layer == shown.scaledBody.layer && r.bounds.Intersects(planet)
                        && r.bounds.size.magnitude < planet.size.magnitude * 4)
                    {
                        nearby.Add(r);
                    }
                }
            }

            renderers.AddRange(nearby);
            foreach (Renderer r in renderers)
            {
                if (r == null || !r.enabled || r.gameObject == shown.scaledBody || (root != null && r.transform.IsChildOf(root.transform)))
                {
                    continue;
                }

                r.enabled = false;
                if (!othersHidden.Contains(r))
                {
                    othersHidden.Add(r);
                    if (loggedHidden.Add(r.gameObject.name + "/" + r.GetType().Name))
                    {
                        Log.Info($"Layer map: hid {r.GetType().Name} '{r.gameObject.name}' (parent '{(r.transform.parent != null ? r.transform.parent.name : "-")}') round {shown.bodyName}");
                    }
                }
            }
        }

        private readonly List<Renderer> renderers = new List<Renderer>();
        private readonly List<Renderer> haloRenderers = new List<Renderer>();
        private readonly List<Renderer> nearby = new List<Renderer>();
        private readonly HashSet<string> loggedHidden = new HashSet<string>();
        private float nextNearby;

        // The planet's own map overlay (Lucas, again: "el bug arcoiris" still showed after the spheres round the planet were
        // hidden). KSP's resource overlay and SCANsat's planet overlay are not spheres of their own: both hand a texture to
        // CelestialBody.SetResourceMap, and the planet's scaled material draws it (_ResourceMap; Kopernicus copies it over
        // each time it changes). Its scanned swaths along the satellites' ground tracks, in the overlay's heat colours, showed
        // on the part of the planet's surface left round the cut. Blanked every frame while the cutaway shows (SCANsat may
        // hand over a new texture at any time), and the body's current one put back after. [Claude, revisar]
        private static readonly int ResourceMapId = Shader.PropertyToID("_ResourceMap");
        private Material overlayMaterial;
        private CelestialBody overlayBody;

        private void HideOverlay()
        {
            Renderer planet = shown.scaledBody.GetComponent<Renderer>();
            Material m = planet != null ? planet.sharedMaterial : null;
            if (m == null || !m.HasProperty(ResourceMapId))
            {
                return;
            }

            Texture t = m.GetTexture(ResourceMapId);
            if (t == null || t == Texture2D.blackTexture)
            {
                return;
            }

            if (overlayMaterial != null && overlayMaterial != m)
            {
                ShowOverlay();
            }

            overlayMaterial = m;
            overlayBody = shown;
            m.SetTexture(ResourceMapId, Texture2D.blackTexture);
            if (loggedHidden.Add("overlay/" + shown.bodyName))
            {
                Log.Info($"Layer map: hid the map overlay painted on {shown.bodyName} ({t.name} {t.width}x{t.height}, KSP's resource overlay or SCANsat's)");
            }
        }

        private void ShowOverlay()
        {
            if (overlayMaterial != null && overlayMaterial.GetTexture(ResourceMapId) == Texture2D.blackTexture)
            {
                overlayMaterial.SetTexture(ResourceMapId, overlayBody != null ? overlayBody.ResourceMap : null);
            }

            overlayMaterial = null;
            overlayBody = null;
        }

        private void ShowOthers()
        {
            foreach (Renderer r in othersHidden)
            {
                if (r != null)
                {
                    r.enabled = true;
                }
            }

            othersHidden.Clear();
            ShowOverlay();
        }

        // The camera's longitude round the planet's axis, in the scaled body's frame (degrees).
        private float CameraLongitude()
        {
            Vector3 cam = shown.scaledBody.transform.InverseTransformPoint(PlanetariumCamera.Camera.transform.position);
            return Mathf.Atan2(cam.z, cam.x) * Mathf.Rad2Deg;
        }

        private static CelestialBody FocusedBody()
        {
            bool inMap = HighLogic.LoadedScene == GameScenes.TRACKSTATION || (HighLogic.LoadedScene == GameScenes.FLIGHT && MapView.MapIsEnabled);
            if (!inMap || PlanetariumCamera.fetch == null || PlanetariumCamera.fetch.target == null)
            {
                return null;
            }

            MapObject target = PlanetariumCamera.fetch.target;
            CelestialBody body = target.celestialBody ?? target.vessel?.mainBody;
            return body != null && body.scaledBody != null && (BodyRegistry.Instance.TryGet(body, out _) || GasGiantLayers.TryGet(body, out _, out _)) ? body : null;
        }

        private void Build(CelestialBody body)
        {
            // A body with terrain, or a gas or ice giant with only its layers.
            Core.Environment.Strata layerStrata;
            Core.Environment.Geotherm layerGeotherm;
            Core.Water.OceanShell layerOcean = null;
            if (BodyRegistry.Instance.TryGet(body, out BodyRuntime runtime))
            {
                layerStrata = runtime.Strata;
                layerGeotherm = runtime.Geotherm;
                layerOcean = runtime.Ocean;
            }
            else if (!GasGiantLayers.TryGet(body, out layerStrata, out layerGeotherm))
            {
                return;
            }

            hidden = body.scaledBody.GetComponent<MeshRenderer>();
            MeshFilter source = body.scaledBody.GetComponent<MeshFilter>();
            if (hidden == null || source == null || source.sharedMesh == null)
            {
                return;
            }

            shown = body;
            bands.Clear();
            ocean = null;
            peel = -1;
            glass.Clear();
            hiddenBands.Clear();
            spheresDirty = true;
            hasGeology = runtime != null;
            var geologyRows = new List<GeologyWindow.Row>();
            foreach (LayerSpec layer in layerStrata.Column(null))
            {
                float[] t = layer.Tint ?? new[] { 0.5f, 0.5f, 0.5f };
                double bottom = System.Math.Min(layer.Bottom, body.Radius);
                bands.Add(new Band
                {
                    Name = string.IsNullOrEmpty(layer.DisplayName) ? layer.Name : Localizer.Format(layer.DisplayName),
                    Top = layer.Top,
                    Bottom = bottom,
                    Age = hasGeology ? Core.Environment.GeologicTime.AgeOf(layer, body.bodyName) : (Core.Environment.LayerAge?)null,
                    Temperature = layerGeotherm.Temperature((layer.Top + bottom) * 0.5, null),
                    Colour = new Color(Mathf.Clamp01(t[0] * 1.5f), Mathf.Clamp01(t[1] * 1.5f), Mathf.Clamp01(t[2] * 1.5f), 1f),
                });
            }

            // Blocks of other rock off the centre (Gilly's iron and olivine): drawn where the cut goes through them, and in the key.
            blocks.Clear();
            foreach (Core.Model.InclusionSpec inclusion in layerStrata.OwnInclusions)
            {
                float[] t = inclusion.Layer.Tint ?? new[] { 0.5f, 0.5f, 0.5f };
                blocks.Add(new Block
                {
                    Spec = inclusion,
                    Name = string.IsNullOrEmpty(inclusion.Layer.DisplayName) ? inclusion.Name : Localizer.Format(inclusion.Layer.DisplayName),
                    Colour = new Color(Mathf.Clamp01(t[0] * 1.5f), Mathf.Clamp01(t[1] * 1.5f), Mathf.Clamp01(t[2] * 1.5f), 1f),
                });
            }

            // The ocean, at the equator (its depths change with latitude), over whatever layer it replaces there.
            if (layerOcean != null)
            {
                double top = body.Radius - layerOcean.CeilingRadius(0), bottom = body.Radius - layerOcean.FloorRadius(0);
                ocean = layerOcean;
                bands.Add(new Band { Name = Localizer.Format("#Subterra_Layer_Ocean"), IsOcean = true, Top = top, Bottom = bottom, Temperature = layerOcean.Spec.Temperature, Colour = new Color(0.15f, 0.45f, 0.95f, 1f) });
            }

            // The geologic time window's bars: the layers shallow to deep, then the blocks.
            if (hasGeology)
            {
                var sorted = new List<Band>(bands);
                sorted.Sort((a, b) => a.Top.CompareTo(b.Top));
                foreach (Band b in sorted)
                {
                    if (b.Age.HasValue)
                    {
                        geologyRows.Add(new GeologyWindow.Row { Name = b.Name, Colour = b.Colour, Age = b.Age.Value });
                    }
                }

                foreach (Block k in blocks)
                {
                    geologyRows.Add(new GeologyWindow.Row { Name = k.Name, Colour = k.Colour, Age = Core.Environment.GeologicTime.AgeOf(k.Spec.Layer, body.bodyName) });
                }
            }

            geology = geology ?? new GeologyWindow(GetInstanceID() + 1);
            geology.Set(hasGeology ? body.bodyName : null, body.displayName.LocalizeRemoveGender(), geologyRows);

            // Shallowest first, in the key and the labels (Lucas: the ocean came last, after the core).
            bands.Sort((a, b) => a.Top != b.Top ? a.Top.CompareTo(b.Top) : a.IsOcean.CompareTo(b.IsOcean));

            // The one layer under the ocean whose top rises to meet the ocean's floor (it is shallower away from the equator).
            // Only that one: every layer under the ocean used to be drawn from its floor down, all on top of each other (Lucas:
            // rays of every colour on Minmus, Vall and Tylo; a huge fan when Eeloo's core was peeled).
            underOcean = null;
            if (layerOcean != null)
            {
                double floorDepth = body.Radius - layerOcean.FloorRadius(0);
                foreach (Band b in bands)
                {
                    if (!b.IsOcean && b.Top >= floorDepth - 1 && (underOcean == null || b.Top < underOcean.Top))
                    {
                        underOcean = b;
                    }
                }
            }

            // A child of the scaled body (1000 local units at body.Radius): drawn by the map camera, at the body's true scale.
            Transform parent = body.scaledBody.transform;
            root = new GameObject("SubterraLayerMap") { layer = parent.gameObject.layer };
            root.transform.SetParent(parent, false);
            shellSource = hidden.sharedMaterial;
            // The planet's own mesh is swapped for the cut one (and put back after). Turning its renderer off did nothing:
            // KSP turns it back on every frame for its fading (Lucas saw the planet whole, the cut hidden inside it).
            planetFilter = source;
            planetMesh = source.sharedMesh;
            // The scaled mesh's own radius (not always 1000 units: on Jool's moons the cut was ten times the planet).
            localRadius = MeshRadius(planetMesh);
            heightScale = HeightScale(body, planetMesh, localRadius);
            BuildRadiusMap(planetMesh);
            if (IsStar(body))
            {
                FlaresOff();
            }

            Cut(body, CameraLongitude() - 45f);
            Active = true;
            Log.Info(Invariant($"Layer map: {bands.Count} bands of {body.bodyName}, cut open{(irregular ? " (irregular: layers follow its shape)" : "")}"));
        }

        // ---------------------------------------------------------------------------------------------------------------
        // The ground under the cut is read from the planet's scaled mesh itself, the one drawn (Lucas: the cut did not take
        // the asteroid's shape; on Hale the faces stuck far out of the body): a radius per degree of latitude and longitude,
        // found once by laying each triangle of the mesh over the grid. A body whose ground strays far from round (an asteroid,
        // a small moon) is irregular: its layers keep its shape all the way in, a smaller copy of it at each depth, on the faces
        // and on the spheres (Lucas: irregular layers in 3D). [Claude, revisar]
        // ---------------------------------------------------------------------------------------------------------------
        private const int MapLat = 180, MapLon = 360;
        private float[] radiusMap;
        private bool irregular;
        private Band underOcean;

        private void BuildRadiusMap(Mesh mesh)
        {
            radiusMap = new float[(MapLat + 1) * MapLon];
            Vector3[] v = mesh.vertices;
            int[] tris = mesh.triangles;
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = v[tris[t]], b = v[tris[t + 1]], c = v[tris[t + 2]];
                float la = LatOf(a), lb = LatOf(b), lc = LatOf(c);
                float oa = LonOf(a), ob = LonOf(b), oc = LonOf(c);
                // Across the antimeridian: its longitudes taken on one side.
                if (Mathf.Max(oa, Mathf.Max(ob, oc)) - Mathf.Min(oa, Mathf.Min(ob, oc)) > 180f)
                {
                    if (oa < 0) oa += 360f;
                    if (ob < 0) ob += 360f;
                    if (oc < 0) oc += 360f;
                }

                int i0 = Mathf.FloorToInt(Mathf.Min(la, Mathf.Min(lb, lc))) + 90, i1 = Mathf.CeilToInt(Mathf.Max(la, Mathf.Max(lb, lc))) + 90;
                int j0 = Mathf.FloorToInt(Mathf.Min(oa, Mathf.Min(ob, oc))), j1 = Mathf.CeilToInt(Mathf.Max(oa, Mathf.Max(ob, oc)));
                // A triangle round a pole spans every longitude.
                bool pole = j1 - j0 > 180;
                if (pole)
                {
                    j0 = -180;
                    j1 = 179;
                    if (la + lb + lc > 0) i1 = MapLat; else i0 = 0;
                }

                for (int i = Math.Max(0, i0); i <= Math.Min(MapLat, i1); i++)
                {
                    for (int j = j0; j <= j1; j++)
                    {
                        Vector3 d = Direction(i - 90, j);
                        float r = Hit(d, a, b, c);
                        if (r > 0)
                        {
                            int k = i * MapLon + (((j + 180) % MapLon) + MapLon) % MapLon;
                            radiusMap[k] = Mathf.Max(radiusMap[k], r);
                        }
                    }
                }
            }

            // Holes (a ray between triangles): the mean radius.
            float mean = localRadius, least = float.MaxValue, most = 0;
            for (int k = 0; k < radiusMap.Length; k++)
            {
                if (radiusMap[k] <= 0)
                {
                    radiusMap[k] = mean;
                }

                least = Mathf.Min(least, radiusMap[k]);
                most = Mathf.Max(most, radiusMap[k]);
            }

            irregular = most - least > 0.12f * mean;
        }

        private static float LatOf(Vector3 p) => Mathf.Asin(Mathf.Clamp(p.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;

        private static float LonOf(Vector3 p) => Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg;

        private static Vector3 Direction(double lat, double lon)
        {
            double la = lat * Math.PI / 180, lo = lon * Math.PI / 180;
            return new Vector3((float)(Math.Cos(la) * Math.Cos(lo)), (float)Math.Sin(la), (float)(Math.Cos(la) * Math.Sin(lo)));
        }

        // Distance along a ray from the centre to where it meets a triangle, or 0 (Moller-Trumbore).
        private static float Hit(Vector3 d, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-9f)
            {
                return 0;
            }

            float inv = 1f / det;
            Vector3 s = -a;
            float u = Vector3.Dot(s, p) * inv;
            if (u < -1e-4f || u > 1.0001f)
            {
                return 0;
            }

            Vector3 q = Vector3.Cross(s, e1);
            float w = Vector3.Dot(d, q) * inv;
            if (w < -1e-4f || u + w > 1.0001f)
            {
                return 0;
            }

            float t = Vector3.Dot(e2, q) * inv;
            return t > 0 ? t : 0;
        }

        /// <summary>The ground's radius (m) in a direction, from the scaled mesh: bilinear in the one-degree map.</summary>
        private double Ground(double lat, double lon)
        {
            if (radiusMap == null)
            {
                return shown.Radius;
            }

            double x = Math.Max(0, Math.Min(MapLat, lat + 90)), y = lon + 180;
            int i0 = Math.Min(MapLat - 1, (int)Math.Floor(x));
            int j0 = (int)Math.Floor(y);
            double fx = x - i0, fy = y - j0;
            j0 = ((j0 % MapLon) + MapLon) % MapLon;
            int j1 = (j0 + 1) % MapLon;
            double r00 = radiusMap[i0 * MapLon + j0], r01 = radiusMap[i0 * MapLon + j1];
            double r10 = radiusMap[(i0 + 1) * MapLon + j0], r11 = radiusMap[(i0 + 1) * MapLon + j1];
            double r = (r00 * (1 - fy) + r01 * fy) * (1 - fx) + (r10 * (1 - fy) + r11 * fy) * fx;
            return r / heightScale;
        }

        // A depth's radius under ground of radius `ground`: the relief carried down and fading out a few km in (the core stays
        // round, Lucas: the inner layers looked ragged); on an irregular body kept all the way, a smaller copy of its shape.
        private double At(double depth, double ground)
        {
            double r = shown.Radius;
            if (depth >= r - 1)
            {
                return 0;
            }

            double fadeDepth = irregular ? r : Math.Min(0.25 * r, 3000 + 0.01 * r);
            double fade = Math.Max(0, 1 - depth / fadeDepth);
            return Math.Max(0, r - depth + (ground - r) * fade);
        }

        // Over an ocean, the layers above it lie between the ground and the ocean's ceiling (Lucas, on Minmus: a contact that
        // followed the relief ran down into the smooth ceiling): a depth is its share of the ice over the ocean there; a contact
        // deeper than the ceiling lies in the ocean (hidden) or under it, never over it. [Claude, revisar]
        private double Over(double depth, double lat, double ground)
        {
            if (ocean == null || depth <= 0)
            {
                return At(depth, ground);
            }

            double ceilingRadius = ocean.CeilingRadius(lat);
            double ceiling = Math.Min(ceilingRadius, ground);
            double ceilingDepth = shown.Radius - ceilingRadius;
            return depth < ceilingDepth
                ? ground - (ground - ceiling) * depth / ceilingDepth
                : Math.Min(At(depth, ground), ceiling);
        }

        // A band's top and bottom radius (m) at a latitude under ground of radius `ground`.
        private double BandTop(Band b, double lat, double ground)
        {
            if (b.IsOcean && ocean != null)
            {
                return Math.Min(ocean.CeilingRadius(lat), ground);
            }

            return ReferenceEquals(b, underOcean) ? Math.Max(At(b.Top, ground), ocean.FloorRadius(lat)) : Over(b.Top, lat, ground);
        }

        private double BandBottom(Band b, double lat, double ground)
        {
            if (b.IsOcean && ocean != null)
            {
                return ocean.FloorRadius(lat);
            }

            return ReferenceEquals(b, underOcean) ? At(b.Bottom, ground) : Over(b.Bottom, lat, ground);
        }

        // (Re)builds the cut: the planet's surface without the quarter from `start` to `start` + 90 degrees, and its two faces.
        // Called every frame while the cut turns with the camera: the faces and spheres are kept, only their meshes made anew
        // (the ground under the faces read from the scaled mesh's radius map, Ground).
        private void Cut(CelestialBody body, float start)
        {
            wedgeStart = start;

            // The surface: the planet's own mesh, less the quarter, drawn by its own renderer.
            Mesh oldCut = cutMesh;
            cutMesh = Shell(planetMesh, start);
            // Peeled down to a layer: the planet's surface is not drawn at all (KSP keeps its renderer on, so an empty mesh).
            if (emptyMesh == null)
            {
                emptyMesh = new Mesh { name = "SubterraLayerMapEmpty" };
            }

            planetFilter.sharedMesh = peel >= 0 || SurfaceSphereShown(body) ? emptyMesh : cutMesh;
            if (oldCut != null)
            {
                Destroy(oldCut);
            }

            // The two faces of the cut, in the meridian planes at its two sides.
            if (faces == null)
            {
                faces = new GameObject[2];
                for (int k = 0; k < 2; k++)
                {
                    faces[k] = new GameObject("face" + k) { layer = root.layer };
                    faces[k].transform.SetParent(root.transform, false);
                    faces[k].AddComponent<MeshFilter>();
                    var fr = faces[k].AddComponent<MeshRenderer>();
                    var m = new Material(Shader.Find("Hidden/Internal-Colored"));
                    m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                    m.SetInt("_ZWrite", 1);
                    m.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
                    m.renderQueue = 2000;
                    fr.sharedMaterial = m;
                    fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            for (int k = 0; k < 2; k++)
            {
                faces[k].transform.localRotation = Quaternion.Euler(0, -(start + 90f * k), 0);
                MeshFilter filter = faces[k].GetComponent<MeshFilter>();
                Mesh old = filter.sharedMesh;
                filter.sharedMesh = Face(body, k == 0, start + 90f * k);
                if (old != null)
                {
                    Destroy(old);
                }
            }

            Spheres(body, start);
        }

        // ---------------------------------------------------------------------------------------------------------------
        // Layers as spheres (Lucas: show some layers as spheres; both ways). Clicking a layer in the key peels the body
        // down to it: everything over it goes, and it shows as a solid sphere of its colour, lit by the sun, cut like the
        // rest. Ticking "sphere" on deeper layers shows them as glass spheres inside, seen through the cut.
        // ---------------------------------------------------------------------------------------------------------------
        private int peel = -1;
        private readonly HashSet<int> glass = new HashSet<int>();
        private readonly HashSet<int> hiddenBands = new HashSet<int>();
        private Mesh emptyMesh;
        private GameObject peeled;
        private readonly List<GameObject> glassObjects = new List<GameObject>();
        private bool spheresDirty = true;
        private float nextShade;

        /// <summary>The spheres ticked in the key drawn solid, not glass (Lucas: an extra option to make them opaque).</summary>
        private static bool opaqueSpheres;

        /// <summary>The peeled layer as a whole sphere, the cut's quarter closed (Lucas: peeled layers as complete spheres).</summary>
        private static bool wholePeel;

        private const int SphereLat = 45, SphereLon = 90;

        /// <summary>A layer whose top lies this share of the radius or less under the ground counts as the surface.</summary>
        private const double SurfaceShare = 0.005;

        // A sphere ticked on the outermost layer (or one just under the ground) lies on the planet's own surface: the two
        // fought over every pixel, the texture showing through in patches (Lucas: the outer layer overlapped the texture).
        // The sphere takes the surface's place: the planet's mesh is not drawn while it shows.
        private bool SurfaceSphereShown(CelestialBody body)
        {
            foreach (int i in glass)
            {
                if (i < bands.Count && !hiddenBands.Contains(i) && !bands[i].IsOcean && bands[i].Top <= body.Radius * SurfaceShare)
                {
                    return true;
                }
            }

            return false;
        }

        // The peeled sphere follows the cut (made anew as it turns); the ticked ones go all round and are made again only when
        // the choice changes.
        private void Spheres(CelestialBody body, float start)
        {
            if (spheresDirty)
            {
                spheresDirty = false;
                DestroySphere(peeled);
                peeled = null;
                foreach (GameObject g in glassObjects)
                {
                    DestroySphere(g);
                }

                glassObjects.Clear();
                foreach (int i in glass)
                {
                    if (i < bands.Count && !hiddenBands.Contains(i) && (peel < 0 || bands[i].Top > bands[peel].Top))
                    {
                        Color c = bands[i].Colour;
                        glassObjects.Add(opaqueSpheres
                            ? SphereObject("solid" + i, Sphere(bands[i], 0f, 360f, c), opaque: true)
                            : SphereObject("glass" + i, Sphere(bands[i], 0f, 360f, new Color(c.r, c.g, c.b, 0.3f)), opaque: false, queue: 3000 + i));
                    }
                }

                lastShade = -1;
            }

            if (peel >= 0 && peel < bands.Count && (peeled == null || !wholePeel))
            {
                Mesh mesh = wholePeel ? Sphere(bands[peel], 0f, 360f, bands[peel].Colour) : Sphere(bands[peel], start + 90f, 270f, bands[peel].Colour);
                if (peeled == null)
                {
                    peeled = SphereObject("peeled", mesh, opaque: true);
                }
                else
                {
                    MeshFilter filter = peeled.GetComponent<MeshFilter>();
                    Mesh old = filter.sharedMesh;
                    filter.sharedMesh = mesh;
                    Destroy(old);
                }

                Shade(peeled, bands[peel].Colour);
            }

            if (lastShade < 0)
            {
                ShadeSolids();
            }

            Blocks3D(start);
        }

        private float lastShade = -1;

        private static void DestroySphere(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            MeshFilter f = go.GetComponent<MeshFilter>();
            if (f != null)
            {
                Destroy(f.sharedMesh);
            }

            MeshRenderer r = go.GetComponent<MeshRenderer>();
            if (r != null)
            {
                Destroy(r.sharedMaterial);
            }

            Destroy(go);
        }

        private GameObject SphereObject(string name, Mesh mesh, bool opaque, int queue = 2000)
        {
            var go = new GameObject(name) { layer = root.layer };
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var m = new Material(Shader.Find("Hidden/Internal-Colored"));
            m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            m.SetInt("_ZWrite", opaque ? 1 : 0);
            m.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
            if (!opaque)
            {
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }

            m.renderQueue = queue;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        // A latitude-longitude sphere at a band's top, over `span` degrees of longitude from `from` (the peeled one leaves the
        // cut's quarter out), its vertices coloured. It keeps the relief the band's top has there: on an irregular body a
        // smaller copy of its shape (Lucas: irregular layers in 3D).
        private Mesh Sphere(Band b, float from, float span, Color colour)
        {
            var vertices = new List<Vector3>();
            var colours = new List<Color>();
            var triangles = new List<int>();
            int lons = Mathf.Max(8, Mathf.RoundToInt(SphereLon * span / 360f));
            float scale = (float)heightScale;
            for (int i = 0; i <= SphereLat; i++)
            {
                double lat = -90 + 180.0 * i / SphereLat;
                double cl = Math.Cos(lat * Math.PI / 180), sl = Math.Sin(lat * Math.PI / 180);
                for (int j = 0; j <= lons; j++)
                {
                    double lonDeg = from + span * j / lons;
                    double radius = BandTop(b, lat, Ground(lat, lonDeg)) * scale;
                    double lon = lonDeg * Math.PI / 180;
                    vertices.Add(new Vector3((float)(cl * Math.Cos(lon) * radius), (float)(sl * radius), (float)(cl * Math.Sin(lon) * radius)));
                    colours.Add(colour);
                }
            }

            int row = lons + 1;
            for (int i = 0; i < SphereLat; i++)
            {
                for (int j = 0; j < lons; j++)
                {
                    int a = i * row + j, c = a + row;
                    triangles.AddRange(new[] { a, c, a + 1, a + 1, c, c + 1 });
                }
            }

            var mesh = new Mesh { name = "SubterraLayerSphere", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // The solid spheres lit by the sun (every two seconds, and when made): each vertex its colour times how much it faces
        // the sun; a star's own, unlit.
        private void Shade()
        {
            nextShade = Time.time + 2f;
            if (peeled != null && peel >= 0 && peel < bands.Count)
            {
                Shade(peeled, bands[peel].Colour);
            }

            ShadeSolids();
            foreach (GameObject g in blockObjects)
            {
                if (g != null && int.TryParse(g.name.Substring("block".Length), out int i) && i < blocks.Count)
                {
                    ShadeBlock(g, blocks[i]);
                }
            }
        }

        private void ShadeSolids()
        {
            lastShade = Time.time;
            if (!opaqueSpheres)
            {
                return;
            }

            foreach (GameObject g in glassObjects)
            {
                if (g != null && int.TryParse(g.name.Substring("solid".Length), out int i) && i < bands.Count)
                {
                    Shade(g, bands[i].Colour);
                }
            }
        }

        private void Shade(GameObject go, Color c)
        {
            Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
            Vector3 world = ToSun();
            Vector3 toSun = world == Vector3.zero ? Vector3.zero : root.transform.InverseTransformDirection(world).normalized;
            Vector3[] v = mesh.vertices;
            var colours = new Color[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                float light = toSun == Vector3.zero ? 1f : 0.35f + 0.65f * Mathf.Max(0, Vector3.Dot(v[i].normalized, toSun));
                colours[i] = new Color(c.r * light, c.g * light, c.b * light, 1);
            }

            mesh.colors = colours;
        }

        private void SetPeel(int i)
        {
            peel = peel == i ? -1 : i;
            Recut();
        }

        private void SetGlass(int i, bool on)
        {
            if (on ? glass.Add(i) : glass.Remove(i))
            {
                Recut();
            }
        }

        // A layer hidden from the faces, the labels and the spheres, or shown again (Lucas: something to hide layers).
        private void SetHidden(int i, bool hide)
        {
            if (hide ? hiddenBands.Add(i) : hiddenBands.Remove(i))
            {
                if (hide && peel == i)
                {
                    peel = -1;
                }

                Recut();
            }
        }

        private void Recut()
        {
            spheresDirty = true;
            if (shown != null && root != null)
            {
                Cut(shown, wedgeStart);
            }
        }

        // Face k's normal in its own frame, pointing out of the rock into the cut.
        // (Face 0 bounds the cut at its lower longitude: the rock lies below it and the face looks up the longitudes, +Z.)
        private static Vector3 FaceNormal(int k) => k == 0 ? Vector3.forward : Vector3.back;

        // The planet's mesh without the quarter (start, start + 90) round its Y axis. Triangles wholly outside are kept as they
        // are; those across one side of the cut are clipped exactly at its plane (Lucas: teeth of the surface stuck out over
        // the faces' edges), with every vertex attribute interpolated; the rare ones across both (at the poles) are kept.
        private static Mesh Shell(Mesh source, float start)
        {
            Vector3[] v = source.vertices;
            Vector3[] n = source.normals;
            Vector2[] uv = source.uv;
            Vector2[] uv2 = source.uv2;
            Vector4[] tg = source.tangents;
            Color[] col = source.colors;
            bool hasN = n != null && n.Length == v.Length, hasUv = uv != null && uv.Length == v.Length;
            bool hasUv2 = uv2 != null && uv2.Length == v.Length, hasTg = tg != null && tg.Length == v.Length;
            bool hasCol = col != null && col.Length == v.Length;

            // The cut's planes through the axis: a1 at `start`, a2 at `start` + 90; the inside of the cut is d1 > 0 and d2 < 0.
            float s0 = start * Mathf.Deg2Rad, s1 = (start + 90f) * Mathf.Deg2Rad;
            var n1 = new Vector3(-Mathf.Sin(s0), 0, Mathf.Cos(s0));
            var n2 = new Vector3(-Mathf.Sin(s1), 0, Mathf.Cos(s1));

            var verts = new List<Vector3>(v);
            var norms = hasN ? new List<Vector3>(n) : null;
            var uvs = hasUv ? new List<Vector2>(uv) : null;
            var uvs2 = hasUv2 ? new List<Vector2>(uv2) : null;
            var tans = hasTg ? new List<Vector4>(tg) : null;
            var cols = hasCol ? new List<Color>(col) : null;

            int Lerp(int a, int b, float t)
            {
                verts.Add(Vector3.Lerp(verts[a], verts[b], t));
                norms?.Add(Vector3.Lerp(norms[a], norms[b], t).normalized);
                uvs?.Add(Vector2.Lerp(uvs[a], uvs[b], t));
                uvs2?.Add(Vector2.Lerp(uvs2[a], uvs2[b], t));
                tans?.Add(Vector4.Lerp(tans[a], tans[b], t));
                cols?.Add(Color.Lerp(cols[a], cols[b], t));
                return verts.Count - 1;
            }

            bool Inside(int i)
            {
                Vector3 p = verts[i];
                return Vector3.Dot(p, n1) > 0 && Vector3.Dot(p, n2) < 0;
            }

            var mesh = new Mesh { name = "SubterraLayerMapSurface", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var subs = new List<List<int>>();
            for (int s = 0; s < source.subMeshCount; s++)
            {
                int[] tris = source.GetTriangles(s);
                var kept = new List<int>(tris.Length);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    bool ia = Inside(a), ib = Inside(b), ic = Inside(c);
                    if (!ia && !ib && !ic)
                    {
                        kept.Add(a);
                        kept.Add(b);
                        kept.Add(c);
                        continue;
                    }

                    if (ia && ib && ic)
                    {
                        continue;
                    }

                    // Which side it crosses: the plane the inside vertices are nearer to.
                    Vector3 mid = (verts[a] + verts[b] + verts[c]) / 3f;
                    float m1 = Vector3.Dot(mid, n1), m2 = Vector3.Dot(mid, n2);
                    Vector3 plane = Mathf.Abs(m1) < Mathf.Abs(m2) ? n1 : -n2;
                    // Keep the part with Dot(p, plane) <= 0 (outside the cut on that side).
                    var poly = new List<int> { a, b, c };
                    var clipped = new List<int>(4);
                    for (int k = 0; k < 3; k++)
                    {
                        int p = poly[k], q = poly[(k + 1) % 3];
                        float dp = Vector3.Dot(verts[p], plane), dq = Vector3.Dot(verts[q], plane);
                        if (dp <= 0)
                        {
                            clipped.Add(p);
                        }

                        if ((dp <= 0) != (dq <= 0))
                        {
                            clipped.Add(Lerp(p, q, dp / (dp - dq)));
                        }
                    }

                    for (int k = 1; k + 1 < clipped.Count; k++)
                    {
                        kept.Add(clipped[0]);
                        kept.Add(clipped[k]);
                        kept.Add(clipped[k + 1]);
                    }
                }

                subs.Add(kept);
            }

            mesh.SetVertices(verts);
            if (norms != null)
            {
                mesh.SetNormals(norms);
            }

            if (uvs != null)
            {
                mesh.SetUVs(0, uvs);
            }

            if (uvs2 != null)
            {
                mesh.SetUVs(1, uvs2);
            }

            if (tans != null)
            {
                mesh.SetTangents(tans);
            }

            if (cols != null)
            {
                mesh.SetColors(cols);
            }

            mesh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++)
            {
                mesh.SetTriangles(subs[s], s);
            }

            mesh.RecalculateBounds();
            return mesh;
        }

        // One face: a half disc in its plane (x out from the axis, y along it), a band per layer (the ocean last, over its
        // layer), a thin dark line at each contact and a white rim, each a hair nearer the viewer than the one under it.
        private Mesh Face(CelestialBody body, bool first, float longitude)
        {
            var vertices = new List<Vector3>();
            var colours = new List<Color>();
            var triangles = new List<int>();
            float scale = (float)heightScale;
            float toward = first ? 1f : -1f;
            double r = body.Radius;

            // The ground along the cut, from pole to pole at the face's longitude (Lucas: the outer layers should meet the
            // terrain), read from the scaled mesh drawn round it (the scaled body's frame is the geographic one: x longitude
            // 0, y north, z longitude 90).
            var ground = new double[Segments + 1];
            for (int s = 0; s <= Segments; s++)
            {
                ground[s] = Ground(Latitude(s), longitude);
            }

            // Inside the ocean (between its ceiling and floor): a contact there is under the water, not drawn over it.
            bool InOcean(double radius, int s) =>
                ocean != null && radius < ocean.CeilingRadius(Latitude(s)) - 1 && radius > ocean.FloorRadius(Latitude(s)) + 1;

            // The ocean as the game has it (Lucas: the ocean bands looked ragged): its ceiling and floor are smooth shells that
            // change only with latitude, not depths under the ground.
            double Latitude(int s) => -90 + 180.0 * s / Segments;

            void Ring(Func<int, double> outerAt, Func<int, double> innerAt, Color colour, float lift)
            {
                int start = vertices.Count;
                for (int s = 0; s <= Segments; s++)
                {
                    float a = Mathf.PI * (-0.5f + (float)s / Segments);
                    float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    double outer = outerAt(s), inner = innerAt(s);
                    // A little darker deep down: the bands read as rock going in, not paint.
                    float shadeOuter = 0.82f + 0.18f * (float)(outer / r), shadeInner = 0.82f + 0.18f * (float)(inner / r);
                    vertices.Add(new Vector3(c * (float)outer * scale, sn * (float)outer * scale, toward * lift));
                    vertices.Add(new Vector3(c * (float)inner * scale, sn * (float)inner * scale, toward * lift));
                    colours.Add(new Color(colour.r * shadeOuter, colour.g * shadeOuter, colour.b * shadeOuter, 1));
                    colours.Add(new Color(colour.r * shadeInner, colour.g * shadeInner, colour.b * shadeInner, 1));
                }

                for (int s = 0; s < Segments; s++)
                {
                    int i = start + s * 2;
                    triangles.AddRange(new[] { i, i + 2, i + 1, i + 1, i + 2, i + 3 });
                }
            }

            double oceanFloorDepth = ocean != null ? r - ocean.FloorRadius(0) : double.NaN;
            bool Gone(int k) => hiddenBands.Contains(k)
                || (peel >= 0 && peel < bands.Count && k != peel && bands[k].Top < bands[peel].Top);

            for (int k = 0; k < bands.Count; k++)
            {
                // Peeled: the layers over the one shown as a sphere are gone; and so are the ones hidden in the key.
                if (Gone(k))
                {
                    continue;
                }

                Band b = bands[k];
                float lift = b.IsOcean ? 0.02f : ReferenceEquals(b, underOcean) ? 0.01f : 0f;
                Ring(s => BandTop(b, Latitude(s), ground[s]), s => BandBottom(b, Latitude(s), ground[s]), b.Colour, lift);
            }

            var line = new Color(0.06f, 0.06f, 0.06f, 1);
            double px = r * 0.0015;
            for (int k = 0; k < bands.Count; k++)
            {
                if (Gone(k))
                {
                    continue;
                }

                Band b = bands[k];
                if (b.IsOcean && ocean != null)
                {
                    // The ocean's ceiling and floor lines follow its shells too.
                    Ring(s => ocean.CeilingRadius(Latitude(s)) + px, s => ocean.CeilingRadius(Latitude(s)) - px, line, 0.045f);
                    Ring(s => ocean.FloorRadius(Latitude(s)) + px, s => ocean.FloorRadius(Latitude(s)) - px, line, 0.045f);
                }
                else if (b.Bottom < r - 1 && !(ocean != null && Math.Abs(b.Bottom - oceanFloorDepth) < 1))
                {
                    // (A layer ending at the ocean's floor: that line is the ocean's own.) None inside the ocean.
                    Ring(s => { double c = BandBottom(b, Latitude(s), ground[s]); return InOcean(c, s) ? c : c + px; },
                        s => { double c = BandBottom(b, Latitude(s), ground[s]); return InOcean(c, s) ? c : c - px; }, line, 0.04f);
                }
            }

            if (peel < 0)
            {
                Ring(s => Over(-px * 0.5, Latitude(s), ground[s]), s => Over(px * 1.5, Latitude(s), ground[s]), new Color(0.95f, 0.95f, 0.95f, 1), 0.05f);
            }

            // The blocks the face goes through: a lumpy disc where its plane cuts each (the face's x along its longitude, y north).
            var axisX = new Vector3(Mathf.Cos(longitude * Mathf.Deg2Rad), 0, Mathf.Sin(longitude * Mathf.Deg2Rad));
            var normal = new Vector3(-axisX.z, 0, axisX.x);
            foreach (Block block in blocks)
            {
                if (PeeledAway(block))
                {
                    continue;
                }

                Core.Model.InclusionSpec inc = block.Spec;
                double la = inc.Lat * Math.PI / 180, lo = inc.Lon * Math.PI / 180, cr = r - inc.Depth;
                var c = new Vector3d(Math.Cos(la) * Math.Cos(lo), Math.Sin(la), Math.Cos(la) * Math.Sin(lo)) * cr;
                double d = Vector3d.Dot(c, (Vector3d)normal);
                double most = inc.Radius * (1 + inc.Lumpiness);
                if (Math.Abs(d) >= most)
                {
                    continue;
                }

                Vector3d p = c - (Vector3d)normal * d;
                double fx = Vector3d.Dot(p, (Vector3d)axisX), fy = p.y;
                if (fx < -most)
                {
                    continue;
                }

                const int sides = 40;
                int centreIndex = vertices.Count;
                vertices.Add(new Vector3((float)(fx * scale), (float)(fy * scale), toward * 0.03f));
                colours.Add(block.Colour);
                for (int k = 0; k <= sides; k++)
                {
                    double a = 2 * Math.PI * k / sides;
                    // The block's own lumpy radius in that direction, cut by the face's plane.
                    Vector3d inPlane = (Vector3d)axisX * Math.Cos(a) + new Vector3d(0, Math.Sin(a), 0);
                    double rs = inc.SurfaceRadius(new Core.Numerics.Vec3d(inPlane.x, inPlane.y, inPlane.z));
                    double rho = rs * rs > d * d ? Math.Sqrt(rs * rs - d * d) : 0;
                    double x = fx + Math.Cos(a) * rho, y = fy + Math.Sin(a) * rho;
                    vertices.Add(new Vector3((float)(Math.Max(0, x) * scale), (float)(y * scale), toward * 0.03f));
                    colours.Add(new Color(block.Colour.r * 0.85f, block.Colour.g * 0.85f, block.Colour.b * 0.85f, 1));
                    if (k > 0)
                    {
                        triangles.AddRange(new[] { centreIndex, centreIndex + k, centreIndex + k + 1 });
                    }
                }
            }
            var mesh = new Mesh { name = "SubterraLayerMapFace", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnGUI()
        {
            if (root == null || shown == null || PlanetariumCamera.Camera == null)
            {
                return;
            }

            // Names on the bands thick enough on screen, at the middle of the face nearer the camera.
            Camera cam = PlanetariumCamera.Camera;
            float scale = (float)heightScale;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold };
            style.normal.textColor = Color.white;
            var shadow = new GUIStyle(style);
            shadow.normal.textColor = new Color(0, 0, 0, 0.8f);
            Transform face = NearerFace(cam);
            // No two names on top of each other (Lucas: thin bands' names overlapped): a name whose box would touch one
            // already drawn is left to the key.
            var drawn = new List<Rect>();
            for (int k = 0; k < bands.Count; k++)
            {
                Band b = bands[k];
                if (hiddenBands.Contains(k) || (peel >= 0 && peel < bands.Count && !ReferenceEquals(b, bands[peel]) && b.Top < bands[peel].Top))
                {
                    continue;
                }

                float mid = (float)(shown.Radius - (b.Top + b.Bottom) * 0.5) * scale;
                Vector3 at = cam.WorldToScreenPoint(face.TransformPoint(new Vector3(mid, 0, 0)));
                Vector3 top = cam.WorldToScreenPoint(face.TransformPoint(new Vector3((float)(shown.Radius - b.Top) * scale, 0, 0)));
                Vector3 bottom = cam.WorldToScreenPoint(face.TransformPoint(new Vector3((float)(shown.Radius - b.Bottom) * scale, 0, 0)));
                if (at.z < 0 || Vector2.Distance(top, bottom) < 16)
                {
                    continue;
                }

                // As wide as the name (Lucas: "Asthenosphere (partly" was cut short).
                float w = style.CalcSize(new GUIContent(b.Name)).x + 6;
                var rect = new Rect(at.x - w * 0.5f, Screen.height - at.y - 9, w, 20);
                if (drawn.Exists(r => r.Overlaps(rect)))
                {
                    continue;
                }

                drawn.Add(rect);
                GUI.Label(new Rect(rect.x + 1, rect.y + 1, rect.width, rect.height), b.Name, shadow);
                GUI.Label(rect, b.Name, style);
            }

            keyRect.width = KeyWidth;
            keyRect.height = KeyTop + (bands.Count + blocks.Count) * KeyRow + 4 + OptionRows * KeyRow + 58;
            keyRect = GUI.Window(GetInstanceID(), keyRect, Key, Localizer.Format("#Subterra_LayerMap_Title", shown.displayName.LocalizeRemoveGender()));
            geology?.OnGUI();
        }

        private Transform NearerFace(Camera cam)
        {
            float best = float.MaxValue;
            Transform nearest = faces[0].transform;
            foreach (GameObject f in faces)
            {
                float d = (f.transform.TransformPoint(new Vector3(localRadius * 0.5f, 0, 0)) - cam.transform.position).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    nearest = f.transform;
                }
            }

            return nearest;
        }

        // Laid out by hand, a row per band, the window as tall as its rows (Lucas: the key came out an empty bar; and before,
        // its colours as tiny pixels: a 1x1 texture drawn at its own size). Under the rows, the options.
        private const float KeyRow = 21, KeyTop = 26, OptionRows = 2;

        private void Key(int id)
        {
            for (int i = 0; i < bands.Count; i++)
            {
                Band b = bands[i];
                float y = KeyTop + i * KeyRow;
                // The peeled layer stands out; a click on a row peels down to it (or back); "show" hides it or shows it; the
                // box shows it as a sphere.
                if (i == peel)
                {
                    GUI.Box(new Rect(4, y, keyRect.width - 8, KeyRow), GUIContent.none);
                }

                bool hiddenRow = hiddenBands.Contains(i);
                Color before = GUI.color;
                if (hiddenRow)
                {
                    GUI.color = new Color(1, 1, 1, 0.45f);
                }

                GUI.DrawTexture(new Rect(10, y + 3, 18, 14), Swatch(b.Colour), ScaleMode.StretchToFill);
                if (GUI.Button(new Rect(34, y, keyRect.width - 200, KeyRow),
                    Invariant($"{b.Name}: {Km(b.Top)}–{Km(b.Bottom)}{(b.Temperature.HasValue ? ", " + Kelvin(b.Temperature.Value) : "")}{(b.Age.HasValue ? ", " + GeologyText.Short(b.Age.Value) : "")}"), GUI.skin.label) && !hiddenRow)
                {
                    SetPeel(i);
                }

                GUI.color = before;
                bool show = GUI.Toggle(new Rect(keyRect.width - 162, y, 78, KeyRow), !hiddenRow, Localizer.Format("#Subterra_LayerMap_Show"));
                if (show == hiddenRow)
                {
                    SetHidden(i, !show);
                }

                bool on = glass.Contains(i);
                bool wanted = GUI.Toggle(new Rect(keyRect.width - 82, y, 78, KeyRow), on, Localizer.Format("#Subterra_LayerMap_Sphere"));
                if (wanted != on)
                {
                    SetGlass(i, wanted);
                }
            }

            // The blocks: where their centre is and how big they are.
            for (int i = 0; i < blocks.Count; i++)
            {
                Block k = blocks[i];
                float y = KeyTop + (bands.Count + i) * KeyRow;
                GUI.DrawTexture(new Rect(10, y + 3, 18, 14), Swatch(k.Colour), ScaleMode.StretchToFill);
                GUI.Label(new Rect(34, y, keyRect.width - 124, KeyRow), Localizer.Format("#Subterra_LayerMap_Block", k.Name,
                    Km(k.Spec.Depth), Km(2 * k.Spec.Radius), k.Spec.Lat.ToString("F0"), k.Spec.Lon.ToString("F0"))
                    + (hasGeology ? ", " + GeologyText.Short(Core.Environment.GeologicTime.AgeOf(k.Spec.Layer, shown.bodyName)) : ""));
                bool solid3D = GUI.Toggle(new Rect(keyRect.width - 82, y, 78, KeyRow), k.Solid, Localizer.Format("#Subterra_LayerMap_Block3D"));
                if (solid3D != k.Solid)
                {
                    k.Solid = solid3D;
                    Recut();
                }
            }

            // The options: the cut turning with the camera, solid spheres, the peeled layer whole.
            float oy = KeyTop + (bands.Count + blocks.Count) * KeyRow + 4;
            bool turn = GUI.Toggle(new Rect(10, oy, 220, KeyRow), Follow, Localizer.Format("#Subterra_LayerMap_Follow"));
            if (turn != Follow)
            {
                Follow = turn;
            }

            bool solid = GUI.Toggle(new Rect(236, oy, keyRect.width - 246, KeyRow), opaqueSpheres, Localizer.Format("#Subterra_LayerMap_Opaque"));
            if (solid != opaqueSpheres)
            {
                opaqueSpheres = solid;
                Recut();
            }

            if (hasGeology && geology != null
                && GUI.Button(new Rect(keyRect.width - 150, oy + KeyRow, 140, KeyRow), Localizer.Format("#Subterra_Geo_Open")))
            {
                geology.Open = !geology.Open;
            }

            bool whole = GUI.Toggle(new Rect(10, oy + KeyRow, keyRect.width - (hasGeology ? 170 : 20), KeyRow), wholePeel, Localizer.Format("#Subterra_LayerMap_WholePeel"));
            if (whole != wholePeel)
            {
                wholePeel = whole;
                Recut();
            }

            GUI.Label(new Rect(10, oy + OptionRows * KeyRow + 2, keyRect.width - 20, 50), Localizer.Format("#Subterra_LayerMap_Hint"), hintStyle ?? (hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true }));
            GUI.DragWindow();
        }

        private GUIStyle hintStyle;

        private sealed class Block
        {
            public Core.Model.InclusionSpec Spec;
            public string Name;
            public Color Colour;

            /// <summary>Drawn as a lumpy body in 3D (its box in the key).</summary>
            public bool Solid = true;

            /// <summary>Its centre in the root's frame (scaled units), for its light.</summary>
            public Vector3 Centre;
        }

        private readonly List<Block> blocks = new List<Block>();

        // ---------------------------------------------------------------------------------------------------------------
        // The blocks in 3D (Lucas: irregular layers visible in 3D; on Gilly, with its rubble hidden, its iron block showed only
        // as a flat patch on the faces). Each block is a lumpy body of its own shape and colour at its place, lit by the sun;
        // the part the slice takes away is cut off flush with the faces, where the faces show its section. Hidden inside the
        // rock round it, it shows once that rock is hidden ("show" unticked), seen through, or peeled away; blocks above a
        // peeled layer go with the rock over it. Its "3D" box in the key turns it off. [Claude, revisar]
        // ---------------------------------------------------------------------------------------------------------------
        private const int BlockLat = 24, BlockLon = 48;
        private readonly List<GameObject> blockObjects = new List<GameObject>();

        // A block lies above the peeled layer's top: it went with the rock over it.
        private bool PeeledAway(Block k) => peel >= 0 && peel < bands.Count && k.Spec.Depth < bands[peel].Top;

        private void Blocks3D(float start)
        {
            foreach (GameObject g in blockObjects)
            {
                DestroySphere(g);
            }

            blockObjects.Clear();
            bool closed = wholePeel && peel >= 0;
            for (int i = 0; i < blocks.Count; i++)
            {
                Block k = blocks[i];
                if (!k.Solid || PeeledAway(k))
                {
                    continue;
                }

                Mesh mesh = BlockMesh(k);
                if (!closed)
                {
                    Mesh whole = mesh;
                    mesh = Shell(whole, start);
                    Destroy(whole);
                }

                GameObject go = SphereObject("block" + i, mesh, opaque: true);
                ShadeBlock(go, k);
                blockObjects.Add(go);
            }
        }

        // The block's own lumpy surface round its centre, as the faces cut it (the same directions and radii as there).
        private Mesh BlockMesh(Block k)
        {
            Core.Model.InclusionSpec inc = k.Spec;
            float scale = (float)heightScale;
            double la = inc.Lat * Math.PI / 180, lo = inc.Lon * Math.PI / 180, cr = shown.Radius - inc.Depth;
            var c = new Vector3d(Math.Cos(la) * Math.Cos(lo), Math.Sin(la), Math.Cos(la) * Math.Sin(lo)) * cr;
            k.Centre = new Vector3((float)(c.x * scale), (float)(c.y * scale), (float)(c.z * scale));
            var vertices = new List<Vector3>((BlockLat + 1) * (BlockLon + 1));
            var colours = new List<Color>(vertices.Capacity);
            var triangles = new List<int>(BlockLat * BlockLon * 6);
            for (int i = 0; i <= BlockLat; i++)
            {
                double lat = -Math.PI / 2 + Math.PI * i / BlockLat;
                for (int j = 0; j <= BlockLon; j++)
                {
                    double lon = 2 * Math.PI * j / BlockLon;
                    var dir = new Vector3d(Math.Cos(lat) * Math.Cos(lon), Math.Sin(lat), Math.Cos(lat) * Math.Sin(lon));
                    double rs = inc.SurfaceRadius(new Core.Numerics.Vec3d(dir.x, dir.y, dir.z));
                    Vector3d p = c + dir * rs;
                    vertices.Add(new Vector3((float)(p.x * scale), (float)(p.y * scale), (float)(p.z * scale)));
                    colours.Add(k.Colour);
                }
            }

            int row = BlockLon + 1;
            for (int i = 0; i < BlockLat; i++)
            {
                for (int j = 0; j < BlockLon; j++)
                {
                    int a = i * row + j, b = a + row;
                    triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            }

            var mesh = new Mesh { name = "SubterraLayerBlock", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // Lit by the sun as a lump of rock: each point by its way out from the block's centre.
        private void ShadeBlock(GameObject go, Block k)
        {
            Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
            Vector3 world = ToSun();
            Vector3 toSun = world == Vector3.zero ? Vector3.zero : root.transform.InverseTransformDirection(world).normalized;
            Vector3[] v = mesh.vertices;
            var colours = new Color[v.Length];
            Color c = k.Colour;
            for (int i = 0; i < v.Length; i++)
            {
                float light = toSun == Vector3.zero ? 1f : 0.35f + 0.65f * Mathf.Max(0, Vector3.Dot((v[i] - k.Centre).normalized, toSun));
                colours[i] = new Color(c.r * light, c.g * light, c.b * light, 1);
            }

            mesh.colors = colours;
        }

        private static string Km(double m) => m >= 10000 ? Invariant($"{m / 1000:F0} km") : m >= 1000 ? Invariant($"{m / 1000:F1} km") : Invariant($"{m:F0} m");

        // A temperature for the key: millions of kelvin as such (the Sun's core: 15.7 million K, not 15700000 K).
        private static string Kelvin(double k) => k >= 1e6 ? Invariant($"{k / 1e6:0.#} MK") : Invariant($"{k:F0} K");

        internal static Texture2D Swatch(Color c)
        {
            if (!Swatches.TryGetValue(c, out Texture2D t) || t == null)
            {
                t = new Texture2D(2, 2) { filterMode = FilterMode.Point };
                var px = new Color(c.r, c.g, c.b, 1);
                t.SetPixels(new[] { px, px, px, px });
                t.Apply();
                Swatches[c] = t;
            }

            return t;
        }

        private void Teardown()
        {
            if (root != null)
            {
                foreach (Transform child in root.transform)
                {
                    MeshFilter f = child.GetComponent<MeshFilter>();
                    if (f != null)
                    {
                        Destroy(f.sharedMesh);
                    }

                    MeshRenderer r = child.GetComponent<MeshRenderer>();
                    if (r != null && r.sharedMaterial != shellSource)
                    {
                        Destroy(r.sharedMaterial);
                    }
                }

                Destroy(root);
            }

            ShowOthers();
            FlaresOn();
            glassObjects.Clear();
            blockObjects.Clear();
            radiusMap = null;

            // The planet's own mesh back.
            if (planetFilter != null && planetMesh != null)
            {
                planetFilter.sharedMesh = planetMesh;
            }

            if (cutMesh != null)
            {
                Destroy(cutMesh);
            }

            cutMesh = null;
            planetFilter = null;
            nearby.Clear();
            peeled = null;
            Active = false;
            planetMesh = null;
            root = null;
            faces = null;
            hidden = null;
            shown = null;
        }

        // Concentric half rings: a planet cut open.
        private static Texture2D MakeIcon()
        {
            const int size = 38;
            var pixels = new Color32[size * size];
            float centre = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - centre, dy = y - centre, r = Mathf.Sqrt(dx * dx + dy * dy);
                    bool outline = r >= 15f && r <= 17f;
                    bool cut = dx >= 0 && r < 15f && ((r > 11f && r < 13f) || (r > 6.5f && r < 8.5f) || r < 3f);
                    bool edge = Mathf.Abs(dx) < 1f && r < 17f;
                    pixels[y * size + x] = outline || cut || edge ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            }

            var icon = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "SubterraLayerMapIcon" };
            icon.SetPixels32(pixels);
            icon.Apply(false, false);
            return icon;
        }
    }

    /// <summary>The layer map in the Flight scene's map view.</summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public sealed class LayerMapFlight : LayerMap
    {
    }

    /// <summary>The layer map in the Tracking Station.</summary>
    [KSPAddon(KSPAddon.Startup.TrackingStation, false)]
    public sealed class LayerMapTrackingStation : LayerMap
    {
    }
}
