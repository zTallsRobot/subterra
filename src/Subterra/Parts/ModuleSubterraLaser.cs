using System;
using System.Linq;
using KSP.Localization;
using Subterra.Core.Excavation;
using Subterra.Core.Geo;
using Subterra.Core.Model;
using Subterra.Core.Numerics;
using UnityEngine;

namespace Subterra
{
    /// <summary>
    /// The SB-L ablation lasers, which replace the tunnel borer (Lucas: an instrument that vaporises the rock in whatever
    /// direction you want, aimed with a window that opens and closes; electricity, and a stronger version that uses
    /// xenon, as excimer lasers do). The beam carves a persistent tunnel (ExcavationService) from its face the way it is
    /// aimed (heading and elevation from the vessel's nose): it cuts where the beam meets rock, up to <see cref="reach"/>
    /// metres from the emitter. Aimed into the end of its tunnel it goes on with it, following the aim; aimed anywhere else it
    /// starts a new tunnel there (one that meets another joins it). Drive on and keep firing to go further. Continuous beam; a smaller bore goes faster. [Claude, revisar]
    /// Saved crafts with the old SB-T borer keep their part (same name, same mount) and get this module.
    /// </summary>
    public sealed class ModuleSubterraLaser : PartModule
    {
        /// <summary>Metres per second through soft rock with a <see cref="ReferenceRadius"/> m bore (DrillMath.Rate).</summary>
        [KSPField] public float baseRate = 0.6f;

        /// <summary>Electric charge per second while firing.</summary>
        [KSPField] public float powerUse = 20f;

        /// <summary>Xenon per second while firing (the excimer version; 0 = none). Without it the beam does not fire.</summary>
        [KSPField] public float xenonUse = 0f;

        /// <summary>Farthest (m) the beam reaches from the emitter to the tunnel's face.</summary>
        [KSPField] public float reach = 40f;

        [KSPField] public float maxRockTemp = 1500f;
        [KSPField] public float minRadius = 1f;
        [KSPField] public float maxRadius = 5f;

        /// <summary>Beam colour (r, g, b).</summary>
        [KSPField] public Vector3 beamColour = new Vector3(1f, 0.15f, 0.1f);

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "#Subterra_Laser_Radius", guiUnits = " m", guiFormat = "F1")]
        [UI_FloatRange(minValue = 1f, maxValue = 5f, stepIncrement = 0.25f)]
        public float radius = 2.5f;

        /// <summary>
        /// Aim: degrees right of the vessel's nose, and up (+) or down (−) from the horizontal. In the part's menu too (and in
        /// the editor), not only in the aim window (Lucas: the lasers could not be aimed).
        /// </summary>
        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "#Subterra_Laser_Heading", guiUnits = "°", guiFormat = "F0")]
        [UI_FloatRange(minValue = -180f, maxValue = 180f, stepIncrement = 1f)]
        public float heading;

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "#Subterra_Laser_Elevation", guiUnits = "°", guiFormat = "F0")]
        [UI_FloatRange(minValue = -90f, maxValue = 90f, stepIncrement = 1f)]
        public float elevation = -15f;

        [KSPField(isPersistant = true)] public bool firing;
        [KSPField(isPersistant = true)] public string excavationId = "";

        [KSPField(guiActive = true, guiName = "#Subterra_Borer_Length", guiFormat = "F1", guiUnits = " m")]
        public float uiLength;

        [KSPField(guiActive = true, guiName = "#Subterra_Drill_Layer")]
        public string uiLayer = "-";

        [KSPField(guiActive = true, guiName = "#Subterra_Drill_Rate", guiFormat = "F3", guiUnits = " m/s")]
        public float uiRate;

        [KSPField(guiActive = true, guiName = "#Subterra_Drill_Status")]
        public string uiStatus = "";

        /// <summary>The bore radius baseRate is given for; a smaller bore goes faster (the same power on less rock).</summary>
        private const float ReferenceRadius = 2.5f;

        /// <summary>Metres per dig step, and where a new tunnel starts ahead of the emitter (past its radius).</summary>
        private const float Step = 1f, StartMargin = 1f;

        private double progress;
        private bool aimOpen;
        private Rect aimRect = new Rect(300, 200, 280, 10);
        private LineRenderer beam;
        private Light glow;

        public ExcavationSpec Tunnel => string.IsNullOrEmpty(excavationId) ? null : ExcavationService.Find(excavationId);

        [KSPEvent(guiActive = true, guiName = "#Subterra_Laser_Fire")]
        public void StartFiring()
        {
            firing = true;
            UpdateEvents();
        }

        [KSPEvent(guiActive = true, guiName = "#Subterra_Laser_Cease")]
        public void StopFiring()
        {
            firing = false;
            UpdateEvents();
        }

        [KSPEvent(guiActive = true, guiName = "#Subterra_Laser_Aim")]
        public void ToggleAim() => aimOpen = !aimOpen;

        [KSPEvent(guiActive = true, guiName = "#Subterra_Borer_New")]
        public void NewTunnel()
        {
            excavationId = "";
            uiLength = 0;
        }

        [KSPAction("#Subterra_Laser_Fire")]
        public void FireAction(KSPActionParam p) => StartFiring();

        [KSPAction("#Subterra_Laser_Cease")]
        public void CeaseAction(KSPActionParam p) => StopFiring();

        [KSPAction("#Subterra_Laser_Toggle")]
        public void ToggleAction(KSPActionParam p)
        {
            firing = !firing;
            UpdateEvents();
        }

        public override void OnStart(StartState state)
        {
            foreach (UI_Control c in new[] { Fields[nameof(radius)].uiControlEditor, Fields[nameof(radius)].uiControlFlight })
            {
                if (c is UI_FloatRange range)
                {
                    range.minValue = minRadius;
                    range.maxValue = maxRadius;
                }
            }

            radius = Mathf.Clamp(radius, minRadius, maxRadius);
            UpdateEvents();
        }

        public override string GetInfo() => Localizer.Format(xenonUse > 0 ? "#Subterra_Laser_InfoXenon" : "#Subterra_Laser_Info",
            baseRate.ToString("F2"), powerUse.ToString("F0"), reach.ToString("F0"), minRadius.ToString("F1"), maxRadius.ToString("F1"), xenonUse.ToString("F3"));

        private void UpdateEvents()
        {
            Events[nameof(StartFiring)].active = !firing;
            Events[nameof(StopFiring)].active = firing;
        }

        /// <summary>The beam's direction in world space: the aim turned from the vessel's nose (levelled).</summary>
        public Vector3d AimDirection()
        {
            Vector3 up = (vessel.CoM - vessel.mainBody.position).normalized;
            Vector3 nose = Vector3.ProjectOnPlane(vessel.ReferenceTransform.up, up);
            if (nose.sqrMagnitude < 1e-4f)
            {
                nose = Vector3.ProjectOnPlane(-vessel.ReferenceTransform.forward, up);
            }

            nose.Normalize();
            Vector3 level = Quaternion.AngleAxis(heading, up) * nose;
            Vector3 side = Vector3.Cross(up, level).normalized;
            return Quaternion.AngleAxis(-elevation, side) * level;
        }

        private void FixedUpdate()
        {
            if (!HighLogic.LoadedSceneIsFlight || vessel == null || !vessel.loaded)
            {
                return;
            }

            try
            {
                Fire(TimeWarp.fixedDeltaTime);
            }
            catch (Exception e)
            {
                firing = false;
                UpdateEvents();
                Log.Error($"Laser on {vessel.GetDisplayName()} stopped: {e}");
            }
        }

        private Vector3d? beamEnd;

        /// <summary>Where the aim meets rock now (world), for the preview line; null when nothing is in reach.</summary>
        private Vector3d? aimHit;

        /// <summary>Layers the beam stops on: the terrain and the cave walls (Subterra's colliders share the terrain's layer).</summary>
        private const int RockMask = 1 << ChunkObject.Layer;

        /// <summary>
        /// Where the beam meets rock along the aim: the face of this laser's tunnel when the aim runs into it (its collider may
        /// be rebuilding after the last cut), else the first terrain or cave wall a ray hits, within <see cref="reach"/>.
        /// Returns false when nothing is in reach (the beam goes into the air or the open cave).
        /// </summary>
        private bool FindTarget(CelestialBody body, ExcavationSpec tunnel, Vector3d emitterWorld, Vector3d dirWorld, out Vec3d hit, out bool onFace, out bool onGround)
        {
            hit = default;
            onFace = false;
            onGround = false;
            Vec3d emitter = Frames.ToBody(body, emitterWorld);
            Vec3d dir = (Frames.ToBody(body, emitterWorld + dirWorld) - emitter).Normalized;
            double faceAlong = double.MaxValue;
            Vec3d face = default;
            if (tunnel != null)
            {
                face = Axis(tunnel, tunnel.Points.Count - 1);
                Vec3d to = face - emitter;
                double along = Vec3d.Dot(to, dir);
                double off = (to - dir * along).Length;
                // Aimed into the tunnel's end (within its radius of the axis there), not behind the emitter.
                if (along > -tunnel.Radius && along <= reach + tunnel.Radius && off <= tunnel.Radius)
                {
                    faceAlong = Math.Max(0, along);
                }
            }

            double rayAlong = double.MaxValue;
            bool rayGround = false;
            if (Physics.Raycast(emitterWorld, dirWorld, out RaycastHit ray, reach, RockMask, QueryTriggerInteraction.Ignore))
            {
                rayAlong = ray.distance;
                rayGround = ray.collider == null || ray.collider.gameObject.name != "SubterraCollider";
            }

            // The face wins unless the ray meets other rock clearly before it.
            if (faceAlong < double.MaxValue && !(rayAlong < faceAlong - 2 * tunnel.Radius))
            {
                hit = face;
                onFace = true;
                return true;
            }

            if (rayAlong < double.MaxValue)
            {
                hit = emitter + dir * rayAlong;
                onGround = rayGround;
                return true;
            }

            return false;
        }

        /// <summary>A tunnel's axis at point <paramref name="index"/> (an excavation stores its floor centre, a radius under the axis).</summary>
        private static Vec3d Axis(ExcavationSpec tunnel, int index)
        {
            Vec3d floor = tunnel.ToBody(tunnel.Points[index]);
            return floor + floor.Normalized * tunnel.Radius;
        }

        private void Fire(double dt)
        {
            beamEnd = null;
            if (!firing)
            {
                uiStatus = Localizer.Format("#Subterra_Drill_Idle");
                return;
            }

            if (!Settings.Current.Excavation || !BodyRegistry.Instance.TryGet(vessel.mainBody, out BodyRuntime runtime))
            {
                uiStatus = Localizer.Format("#Subterra_Borer_Disabled");
                return;
            }

            CelestialBody body = vessel.mainBody;
            Vector3d dirWorld = AimDirection();
            Vector3d emitterWorld = part.transform.position;
            Vec3d emitter = Frames.ToBody(body, emitterWorld);
            Vec3d dir = (Frames.ToBody(body, emitterWorld + dirWorld) - emitter).Normalized;

            ExcavationSpec tunnel = Tunnel;
            if (tunnel != null && (tunnel.Body != body.bodyName || tunnel.Shape != ExcavationShape.Tunnel || tunnel.Points.Count == 0))
            {
                tunnel = null;
            }

            // The beam cuts where it meets rock (Lucas: it could not be aimed, and it bored from the far end of the old tunnel
            // whatever the aim). Into the end of this laser's tunnel it goes on with it; anywhere else it starts a new one.
            if (!FindTarget(body, tunnel, emitterWorld, dirWorld, out Vec3d target, out bool onFace, out bool onGround))
            {
                beamEnd = emitterWorld + dirWorld * reach;
                uiStatus = Localizer.Format("#Subterra_Laser_NothingInReach");
                return;
            }

            if (!onFace)
            {
                tunnel = null;
            }

            BodyFrame.ToLatLon(target.Normalized, out double lat, out double lon);
            double ground = KspSampler.SurfaceRadius(body, lat, lon);
            double depth = Math.Max(0, ground - target.Length);
            string biome = KspSampler.Biome(body, lat, lon);
            LayerSpec layer = runtime.Strata.LayerAt(depth, biome);
            double limit = DrillMath.VoidLimit(Settings.Current.VoidStrengthMPa * runtime.Spec.VoidStrengthScale, layer?.Density ?? 2.7, body.gravParameter / (body.Radius * body.Radius));
            beamEnd = Frames.ToWorld(body, target);
            if (depth > limit && !ModuleSubterraCoreDrill.FreeBlasting)
            {
                uiStatus = Localizer.Format("#Subterra_Borer_TooDeep", limit.ToString("F0"));
                return;
            }

            if (ExcavationService.All.Where(s => s.Body == body.bodyName).Sum(s => s.PieceCount) >= Settings.Current.MaxTunnelSegments)
            {
                uiStatus = Localizer.Format("#Subterra_Borer_Limit");
                return;
            }

            double need = powerUse * dt;
            if (need > 0 && part.RequestResource("ElectricCharge", need) < need * 0.99)
            {
                uiStatus = Localizer.Format("#Subterra_Drill_NoPower");
                return;
            }

            if (xenonUse > 0 && part.RequestResource("XenonGas", xenonUse * dt) < xenonUse * dt * 0.99)
            {
                uiStatus = Localizer.Format("#Subterra_Laser_NoXenon");
                return;
            }

            float r = tunnel?.Radius ?? radius;
            double rate = DrillMath.Rate(baseRate, layer?.Hardness ?? 0.5, runtime.Geotherm?.Temperature(depth, biome), CheatOptions.IgnoreMaxTemperature ? 0 : maxRockTemp)
                * (ReferenceRadius / r) * (ReferenceRadius / r) * Settings.Current.DigSpeed;
            uiRate = (float)rate;
            uiLayer = layer == null ? "-" : string.IsNullOrEmpty(layer.DisplayName) ? layer.Name : Localizer.Format(layer.DisplayName);
            if (rate <= 0)
            {
                uiStatus = Localizer.Format("#Subterra_Drill_TooHard");
                return;
            }

            uiStatus = Localizer.Format("#Subterra_Laser_Firing");
            progress += rate * dt;
            if (progress < Step)
            {
                return;
            }

            progress -= Step;
            Vec3d face;
            if (tunnel == null)
            {
                // A new tunnel where the beam meets the rock. On open ground, aimed level or gently down, its floor starts at
                // the ground (a ramp a rover can drive into); aimed steeply, or at a cave wall, its axis starts on the rock.
                Vec3d start = target;
                bool gentle = Vec3d.Dot(dir, target.Normalized) > -0.5;
                if (onGround && gentle)
                {
                    start = target.Normalized * (ground - 0.1 + radius);
                }

                tunnel = ExcavationService.Start(runtime, start - start.Normalized * radius, radius);
                excavationId = tunnel.Id;
                uiLength = 0;
                face = start;
                Log.Info($"Tunnel {tunnel.Id} started by {vessel.GetDisplayName()} (laser, radius {radius:F1} m, {(onGround ? "ground" : "cave wall")})");
            }
            else
            {
                face = target;
            }

            // On from the face the way the beam points: the tunnel follows the aim.
            Vec3d next = face + dir * Step;
            ExcavationService.Dig(runtime, tunnel, next - next.Normalized * tunnel.Radius);
            uiLength += Step;
        }

        // Twice a second while the aim window is open and the beam is off: where it would cut (the preview line).
        private float nextPreview;

        private void UpdatePreview()
        {
            if (!aimOpen || firing || !HighLogic.LoadedSceneIsFlight || vessel == null || !BodyRegistry.Instance.TryGet(vessel.mainBody, out BodyRuntime _))
            {
                aimHit = null;
                return;
            }

            if (Time.realtimeSinceStartup < nextPreview)
            {
                return;
            }

            nextPreview = Time.realtimeSinceStartup + 0.2f;
            ExcavationSpec tunnel = Tunnel;
            if (tunnel != null && (tunnel.Body != vessel.mainBody.bodyName || tunnel.Shape != ExcavationShape.Tunnel || tunnel.Points.Count == 0))
            {
                tunnel = null;
            }

            Vector3d dirWorld = AimDirection();
            Vector3d emitterWorld = part.transform.position;
            aimHit = FindTarget(vessel.mainBody, tunnel, emitterWorld, dirWorld, out Vec3d hit, out _, out _)
                ? Frames.ToWorld(vessel.mainBody, hit)
                : emitterWorld + dirWorld * reach;
        }

        private void LateUpdate()
        {
            UpdatePreview();
            bool preview = !firing && aimHit.HasValue;
            bool show = HighLogic.LoadedSceneIsFlight && vessel != null && ((firing && beamEnd.HasValue) || preview);
            if (!show)
            {
                if (beam != null)
                {
                    beam.enabled = false;
                    glow.enabled = false;
                }

                return;
            }

            if (beam == null)
            {
                var go = new GameObject("SubterraLaserBeam");
                beam = go.AddComponent<LineRenderer>();
                Shader shader = Shader.Find("KSP/Particles/Additive") ?? Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Sprites/Default");
                var colour = new Color(beamColour.x, beamColour.y, beamColour.z, 1f);
                beam.material = new Material(shader) { color = colour };
                beam.startColor = beam.endColor = colour;
                beam.startWidth = 0.12f;
                beam.endWidth = 0.06f;
                beam.positionCount = 2;
                beam.useWorldSpace = true;
                beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                beam.receiveShadows = false;
                glow = new GameObject("SubterraLaserGlow").AddComponent<Light>();
                glow.type = LightType.Point;
                glow.color = colour;
                glow.range = 12f;
                glow.intensity = 3f;
                glow.shadows = LightShadows.None;
            }

            Vector3d end = preview ? aimHit.Value : beamEnd.Value;
            beam.SetPosition(0, part.transform.position);
            beam.SetPosition(1, end);
            // The aim preview: a thin faint line, no glow.
            beam.startWidth = preview ? 0.03f : 0.12f;
            beam.endWidth = preview ? 0.03f : 0.06f;
            Color c = new Color(beamColour.x, beamColour.y, beamColour.z, preview ? 0.35f : 1f);
            beam.startColor = beam.endColor = c;
            glow.transform.position = end;
            if (preview)
            {
                beam.enabled = true;
                glow.enabled = false;
                return;
            }

            // Down a hole it leaves the terrain out (it lit the ground over the hole through the rock: Lucas), the cave still lit.
            bool under = UndergroundPartLights.Underground(vessel.mainBody, beamEnd.Value);
            glow.cullingMask = under ? ~(1 << ChunkObject.Layer) : ~0;
            beam.enabled = true;
            glow.enabled = true;
        }

        private void OnGUI()
        {
            if (!aimOpen || !HighLogic.LoadedSceneIsFlight || vessel != FlightGlobals.ActiveVessel)
            {
                return;
            }

            aimRect = GUILayout.Window(GetInstanceID(), aimRect, AimWindow, Localizer.Format("#Subterra_Laser_AimTitle"));
        }

        private void AimWindow(int id)
        {
            GUILayout.Label(Localizer.Format("#Subterra_Laser_Heading") + ": " + heading.ToString("F0") + "°");
            heading = Mathf.Round(GUILayout.HorizontalSlider(heading, -180f, 180f));
            GUILayout.Label(Localizer.Format("#Subterra_Laser_Elevation") + ": " + elevation.ToString("F0") + "°");
            elevation = Mathf.Round(GUILayout.HorizontalSlider(elevation, -90f, 90f));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("↓"))
            {
                elevation = -90f;
            }

            if (GUILayout.Button("—"))
            {
                elevation = 0f;
            }

            if (GUILayout.Button("↑"))
            {
                elevation = 90f;
            }

            GUILayout.EndHorizontal();
            if (GUILayout.Button(Localizer.Format(firing ? "#Subterra_Laser_Cease" : "#Subterra_Laser_Fire")))
            {
                firing = !firing;
                UpdateEvents();
            }

            GUILayout.Label(Localizer.Format("#Subterra_Laser_AimHint"));
            GUILayout.Label(uiStatus);
            if (GUILayout.Button(Localizer.Format("#Subterra_Laser_Close")))
            {
                aimOpen = false;
            }

            GUI.DragWindow();
        }

        private void OnDestroy()
        {
            // Unity objects already destroyed with the scene compare equal to null.
            if (beam != null)
            {
                Destroy(beam.material);
                Destroy(beam.gameObject);
            }

            if (glow != null)
            {
                Destroy(glow.gameObject);
            }
        }
    }
}
