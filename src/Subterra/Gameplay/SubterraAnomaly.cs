using KSP.Localization;
using Subterra.Core.Tubes;
using UnityEngine;

namespace Subterra
{
    /// <summary>A named site's skylight as a surface object: SCANsat's anomaly scanner finds it.</summary>
    public sealed class SubterraAnomaly : PQSSurfaceObject
    {
        public string SiteName;
        public string DisplayName;
        public Vector3d Position;

        public override string SurfaceObjectName => SiteName;

        public override string DisplaySurfaceObjectName => DisplayName;

        public override Vector3d PlanetRelativePosition => Position;
    }

    /// <summary>Adds a <see cref="SubterraAnomaly"/> per named site open to the surface (at its first skylight, or its portal) to the body's surface objects.</summary>
    public static class AnomalyRegistrar
    {
        public static void Register(BodyRuntime runtime)
        {
            CelestialBody body = runtime.Body;
            PQS pqs = body.pqsController;
            foreach (TubeNetwork net in runtime.Catalog.Named)
            {
                // The Core Chamber is no surface anomaly (it is found by reaching the centre); nor is a site sealed from the
                // surface (the sealed copies of a named site, blocks and pockets inside the body): those are for the radar and
                // the drill to find. SCANsat showed every copy, under its template's name, as an anomaly of its own.
                if ((net.SiteName != null && net.SiteName.EndsWith("CoreChamber", System.StringComparison.Ordinal)) || !OpenToSurface(net))
                {
                    continue;
                }

                // At its first skylight, or above its portal.
                int portal = net.Site?.Nodes.FindIndex(n => n.Feature == Subterra.Core.Model.NodeFeature.Portal) ?? -1;
                var mouth = net.Nodes[portal >= 0 && portal < net.Nodes.Count ? portal : 0];
                Vector3d position = net.Skylights.Count > 0
                    ? net.ToBody(net.Skylights[0].SurfaceCenter).ToKsp()
                    : (mouth.Up * mouth.SurfaceRadius).ToKsp();
                var go = new GameObject("SubterraAnomaly " + net.SiteName);
                go.transform.SetParent(pqs.transform, false);
                go.transform.localPosition = position;
                SubterraAnomaly anomaly = go.AddComponent<SubterraAnomaly>();
                anomaly.sphere = pqs;
                anomaly.modEnabled = false;
                anomaly.SiteName = net.SiteName;
                anomaly.DisplayName = string.IsNullOrEmpty(net.DisplayName) ? net.SiteName : Localizer.Format(net.DisplayName);
                anomaly.Position = position;
            }

            body.pqsSurfaceObjects = pqs.GetComponentsInChildren<PQSSurfaceObject>(true);
        }

        /// <summary>Whether a site can be seen from the surface: a skylight, or a portal in a cliff or slope.</summary>
        internal static bool OpenToSurface(TubeNetwork net) =>
            net.Skylights.Count > 0 || (net.Site != null && net.Site.Nodes.Exists(n => n.Feature == Subterra.Core.Model.NodeFeature.Portal));
    }
}
