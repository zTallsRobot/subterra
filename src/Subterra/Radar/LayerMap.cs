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
        private Material material;
        private readonly List<Band> bands = new List<Band>();
        private Rect keyRect = new Rect(Screen.width - 380, 120, 340, 10);
        private static readonly Dictionary<Color, Texture2D> Swatches = new Dictionary<Color, Texture2D>();

        private sealed class Band
        {
            public string Name;
            public double Top, Bottom;
            public double? Temperature;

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
            if (material != null)
            {
                Destroy(material);
            }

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

        /// <summary>Degrees the camera may swing from the cut's middle before the cut turns to face it again.</summary>
        private const float Refacing = 50f;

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

            // The cut turns to face the camera when it has swung round the planet.
            float facing = CameraLongitude();
            if (Mathf.Abs(Mathf.DeltaAngle(facing, wedgeStart + 45f)) > Refacing)
            {
                Cut(shown, facing - 45f);
            }

            if (Time.time >= nextShade)
            {
                nextShade = Time.time + 2f;
                Shade();
            }

            // Each face lit as rock in sunlight would be (darker turned away from the sun).
            Vector3 toSun = (ScaledSpace.LocalToScaledSpace(FlightGlobals.Bodies[0].position) - root.transform.position).normalized;
            for (int k = 0; k < faces.Length; k++)
            {
                Vector3 normal = faces[k].transform.TransformDirection(FaceNormal(k)).normalized;
                float light = 0.45f + 0.55f * Mathf.Max(0, Vector3.Dot(normal, toSun));
                faces[k].GetComponent<MeshRenderer>().sharedMaterial.color = new Color(light, light, light, 1);
            }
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

            var renderers = new List<Renderer>(shown.scaledBody.GetComponentsInChildren<Renderer>());
            // The atmosphere's sphere is not under the scaled body (Lucas: the striped bands were its shader seen from inside).
            if (shown.afg != null)
            {
                renderers.AddRange(shown.afg.GetComponentsInChildren<Renderer>());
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

        private readonly List<Renderer> nearby = new List<Renderer>();
        private readonly HashSet<string> loggedHidden = new HashSet<string>();
        private float nextNearby;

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
            foreach (LayerSpec layer in layerStrata.Column(null))
            {
                float[] t = layer.Tint ?? new[] { 0.5f, 0.5f, 0.5f };
                double bottom = System.Math.Min(layer.Bottom, body.Radius);
                bands.Add(new Band
                {
                    Name = string.IsNullOrEmpty(layer.DisplayName) ? layer.Name : Localizer.Format(layer.DisplayName),
                    Top = layer.Top,
                    Bottom = bottom,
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
            Cut(body, CameraLongitude() - 45f);
            Active = true;
            Log.Info(Invariant($"Layer map: {bands.Count} bands of {body.bodyName}, cut open"));
        }

        // (Re)builds the cut: the planet's surface without the quarter from `start` to `start` + 90 degrees, and its two faces.
        private void Cut(CelestialBody body, float start)
        {
            wedgeStart = start;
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

                Destroy(child.gameObject);
            }

            // The surface: the planet's own mesh, less the triangles wholly inside the quarter, drawn by its own renderer.
            if (cutMesh != null)
            {
                Destroy(cutMesh);
            }

            cutMesh = Shell(planetMesh, start);
            // Peeled down to a layer: the planet's surface is not drawn at all (KSP keeps its renderer on, so an empty mesh).
            if (emptyMesh == null)
            {
                emptyMesh = new Mesh { name = "SubterraLayerMapEmpty" };
            }

            planetFilter.sharedMesh = peel >= 0 ? emptyMesh : cutMesh;

            // The two faces of the cut, in the meridian planes at its two sides.
            faces = new GameObject[2];
            for (int k = 0; k < 2; k++)
            {
                faces[k] = new GameObject("face" + k) { layer = root.layer };
                faces[k].transform.SetParent(root.transform, false);
                faces[k].transform.localRotation = Quaternion.Euler(0, -(start + 90f * k), 0);
                faces[k].AddComponent<MeshFilter>().sharedMesh = Face(body, k == 0, start + 90f * k);
                var fr = faces[k].AddComponent<MeshRenderer>();
                var m = new Material(Shader.Find("Hidden/Internal-Colored"));
                m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                m.SetInt("_ZWrite", 1);
                m.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
                m.renderQueue = 2000;
                fr.sharedMaterial = m;
                fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
        private Mesh emptyMesh;
        private GameObject peeled;
        private float nextShade;

        private const int SphereLat = 45, SphereLon = 90;

        // A band's top radius (m) at a latitude: the ocean's ceiling shell for the ocean, else its depth under the datum.
        private double TopRadius(Band b, double lat) => b.IsOcean && ocean != null ? ocean.CeilingRadius(lat) : shown.Radius - b.Top;

        private void Spheres(CelestialBody body, float start)
        {
            peeled = null;
            if (peel >= 0 && peel < bands.Count)
            {
                peeled = SphereObject("peeled", Sphere(bands[peel], start + 90f, 270f, bands[peel].Colour, 1f), opaque: true);
                Shade();
            }

            foreach (int i in glass)
            {
                if (i < bands.Count && (peel < 0 || bands[i].Top > bands[peel].Top))
                {
                    Color c = bands[i].Colour;
                    SphereObject("glass" + i, Sphere(bands[i], 0f, 360f, new Color(c.r, c.g, c.b, 0.3f), 1f), opaque: false, queue: 3000 + i);
                }
            }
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
        // cut's quarter out), its vertices coloured.
        private Mesh Sphere(Band b, float from, float span, Color colour, float alpha)
        {
            var vertices = new List<Vector3>();
            var colours = new List<Color>();
            var triangles = new List<int>();
            int lons = Mathf.Max(8, Mathf.RoundToInt(SphereLon * span / 360f));
            float scale = (float)heightScale;
            for (int i = 0; i <= SphereLat; i++)
            {
                double lat = -90 + 180.0 * i / SphereLat;
                double radius = TopRadius(b, lat) * scale;
                double cl = Math.Cos(lat * Math.PI / 180), sl = Math.Sin(lat * Math.PI / 180);
                for (int j = 0; j <= lons; j++)
                {
                    double lon = (from + span * j / lons) * Math.PI / 180;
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

        // The peeled sphere lit by the sun: each vertex its colour times how much it faces the sun.
        private void Shade()
        {
            if (peeled == null || peel < 0 || peel >= bands.Count)
            {
                return;
            }

            Mesh mesh = peeled.GetComponent<MeshFilter>().sharedMesh;
            Vector3 toSun = root.transform.InverseTransformDirection(
                (ScaledSpace.LocalToScaledSpace(FlightGlobals.Bodies[0].position) - root.transform.position).normalized).normalized;
            Vector3[] v = mesh.vertices;
            var colours = new Color[v.Length];
            Color c = bands[peel].Colour;
            for (int i = 0; i < v.Length; i++)
            {
                float light = 0.35f + 0.65f * Mathf.Max(0, Vector3.Dot(v[i].normalized, toSun));
                colours[i] = new Color(c.r * light, c.g * light, c.b * light, 1);
            }

            mesh.colors = colours;
        }

        private void SetPeel(int i)
        {
            peel = peel == i ? -1 : i;
            if (shown != null && root != null)
            {
                Cut(shown, wedgeStart);
            }
        }

        private void SetGlass(int i, bool on)
        {
            if (on ? glass.Add(i) : glass.Remove(i))
            {
                if (shown != null && root != null)
                {
                    Cut(shown, wedgeStart);
                }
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

            // The ground along the cut (Lucas: the outer layers should meet the terrain; on Minmus its relief is large beside
            // its radius): the terrain's radius at each step of the face, from pole to pole at the face's longitude (the
            // scaled body's frame is the geographic one: x longitude 0, y north, z longitude 90).
            var ground = new double[Segments + 1];
            for (int s = 0; s <= Segments; s++)
            {
                double lat = -90 + 180.0 * s / Segments;
                ground[s] = body.pqsController != null ? KspSampler.SurfaceRadius(body, lat, longitude) : r;
            }

            // A depth's radius at step s: the relief carried down, fading out by a quarter of the radius (the core stays round).
            double At(double depth, int s)
            {
                if (depth >= r - 1)
                {
                    return 0;
                }

                // Only the shallow layers follow the ground (Lucas: the inner layers looked ragged, worst round the oceans):
                // the relief is gone a few km down (3 km plus 1 % of the radius, at most a quarter of it).
                double fade = Math.Max(0, 1 - depth / Math.Min(0.25 * r, 3000 + 0.01 * r));
                return Math.Max(0, r - depth + (ground[s] - r) * fade);
            }

            void Annulus(double outerDepth, double innerDepth, Color colour, float lift) =>
                Ring(s => Over(outerDepth, s), s => Over(innerDepth, s), colour, lift);

            // Over an ocean, the layers above it lie between the ground and the ocean's ceiling (Lucas, on Minmus: a contact that
            // followed the relief ran down into the smooth ceiling and merged with it): a depth is its share of the ice over the
            // ocean there, so the relief fades into the ceiling's shape instead of cutting through it; a contact deeper than the
            // ceiling at that latitude lies in the ocean (hidden) or under it, never over it. [Claude, revisar]
            double Over(double depth, int s)
            {
                if (ocean == null || depth <= 0)
                {
                    return At(depth, s);
                }

                double ceiling = Math.Min(ocean.CeilingRadius(Latitude(s)), ground[s]);
                double ceilingDepth = r - ocean.CeilingRadius(Latitude(s));
                return depth < ceilingDepth
                    ? ground[s] - (ground[s] - ceiling) * depth / ceilingDepth
                    : Math.Min(At(depth, s), ceiling);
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

            // Under the ocean is rock, not the ice over it (Lucas: Eeloo's water ice looked bugged): its floor is shallower away
            // from the equator than the ice layer's bottom, so the layer under the ocean rises to meet the floor there.
            double oceanFloorDepth = ocean != null ? r - ocean.FloorRadius(0) : double.NaN;
            bool UnderOcean(Band b) => ocean != null && !b.IsOcean && b.Top >= oceanFloorDepth - 1;
            bool Above(Band b) => peel >= 0 && peel < bands.Count && !ReferenceEquals(b, bands[peel]) && b.Top < bands[peel].Top;

            for (int k = 0; k < bands.Count; k++)
            {
                Band b = bands[k];
                // Peeled: the layers over the one shown as a sphere are gone.
                if (Above(b))
                {
                    continue;
                }

                if (b.IsOcean && ocean != null)
                {
                    Ring(s => Math.Min(ocean.CeilingRadius(Latitude(s)), ground[s]), s => ocean.FloorRadius(Latitude(s)), b.Colour, 0.02f);
                }
                else if (UnderOcean(b))
                {
                    Ring(s => Math.Max(At(b.Top, s), ocean.FloorRadius(Latitude(s))), s => At(b.Bottom, s), b.Colour, 0.01f);
                }
                else
                {
                    Annulus(b.Top, b.Bottom, b.Colour, 0f);
                }
            }

            var line = new Color(0.06f, 0.06f, 0.06f, 1);
            double px = r * 0.0015;
            for (int k = 0; k < bands.Count; k++)
            {
                Band b = bands[k];
                if (Above(b))
                {
                    continue;
                }

                if (b.IsOcean && ocean != null)
                {
                    // The ocean's ceiling and floor lines follow its shells too.
                    Ring(s => ocean.CeilingRadius(Latitude(s)) + px, s => ocean.CeilingRadius(Latitude(s)) - px, line, 0.045f);
                    Ring(s => ocean.FloorRadius(Latitude(s)) + px, s => ocean.FloorRadius(Latitude(s)) - px, line, 0.045f);
                }
                else if (b.Bottom < r - 1 && !(ocean != null && Math.Abs(b.Bottom - oceanFloorDepth) < 1))
                {
                    // (A layer ending at the ocean's floor: that line is the ocean's own.) None inside the ocean.
                    double bottom = b.Bottom;
                    Ring(s => { double c = Over(bottom, s); return InOcean(c, s) ? c : c + px; },
                        s => { double c = Over(bottom, s); return InOcean(c, s) ? c : c - px; }, line, 0.04f);
                }
            }

            if (peel < 0)
            {
                Annulus(-px * 0.5, px * 1.5, new Color(0.95f, 0.95f, 0.95f, 1), 0.05f);
            }

            // The blocks the face goes through: a lumpy disc where its plane cuts each (the face's x along its longitude, y north).
            var axisX = new Vector3(Mathf.Cos(longitude * Mathf.Deg2Rad), 0, Mathf.Sin(longitude * Mathf.Deg2Rad));
            var normal = new Vector3(-axisX.z, 0, axisX.x);
            foreach (Block block in blocks)
            {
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
            foreach (Band b in bands)
            {
                if (peel >= 0 && peel < bands.Count && !ReferenceEquals(b, bands[peel]) && b.Top < bands[peel].Top)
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

            keyRect.width = 460;
            keyRect.height = KeyTop + (bands.Count + blocks.Count) * KeyRow + 44;
            keyRect = GUI.Window(GetInstanceID(), keyRect, Key, Localizer.Format("#Subterra_LayerMap_Title", shown.displayName.LocalizeRemoveGender()));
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
        // its colours as tiny pixels: a 1x1 texture drawn at its own size).
        private const float KeyRow = 21, KeyTop = 26;

        private void Key(int id)
        {
            for (int i = 0; i < bands.Count; i++)
            {
                Band b = bands[i];
                float y = KeyTop + i * KeyRow;
                // The peeled layer stands out; a click on a row peels down to it (or back), the box shows it as a glass sphere.
                if (i == peel)
                {
                    GUI.Box(new Rect(4, y, keyRect.width - 8, KeyRow), GUIContent.none);
                }

                GUI.DrawTexture(new Rect(10, y + 3, 18, 14), Swatch(b.Colour), ScaleMode.StretchToFill);
                if (GUI.Button(new Rect(34, y, keyRect.width - 120, KeyRow),
                    Invariant($"{b.Name}: {Km(b.Top)}–{Km(b.Bottom)}{(b.Temperature.HasValue ? ", " + Kelvin(b.Temperature.Value) : "")}"), GUI.skin.label))
                {
                    SetPeel(i);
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
                GUI.Label(new Rect(34, y, keyRect.width - 42, KeyRow), Localizer.Format("#Subterra_LayerMap_Block", k.Name,
                    Km(k.Spec.Depth), Km(2 * k.Spec.Radius), k.Spec.Lat.ToString("F0"), k.Spec.Lon.ToString("F0")));
            }

            GUI.Label(new Rect(10, KeyTop + (bands.Count + blocks.Count) * KeyRow + 2, keyRect.width - 20, 36), Localizer.Format("#Subterra_LayerMap_Hint"), hintStyle ?? (hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true }));
            GUI.DragWindow();
        }

        private GUIStyle hintStyle;

        private sealed class Block
        {
            public Core.Model.InclusionSpec Spec;
            public string Name;
            public Color Colour;
        }

        private readonly List<Block> blocks = new List<Block>();

        private static string Km(double m) => m >= 10000 ? Invariant($"{m / 1000:F0} km") : m >= 1000 ? Invariant($"{m / 1000:F1} km") : Invariant($"{m:F0} m");

        // A temperature for the key: millions of kelvin as such (the Sun's core: 15.7 million K, not 15700000 K).
        private static string Kelvin(double k) => k >= 1e6 ? Invariant($"{k / 1e6:0.#} MK") : Invariant($"{k:F0} K");

        private static Texture2D Swatch(Color c)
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
