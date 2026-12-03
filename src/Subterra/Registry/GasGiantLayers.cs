using System.Collections.Generic;
using Subterra.Core.Environment;
using Subterra.Core.Model;

namespace Subterra
{
    /// <summary>
    /// The layers of bodies without terrain (gas and ice giants: Lucas, "the gas giants' interiors as layers"): only what
    /// the layer map needs, their strata and temperatures. No caves, drilling or anything else (there is no ground).
    /// </summary>
    public static class GasGiantLayers
    {
        private static readonly Dictionary<string, (Strata Strata, Geotherm Geotherm)> Bodies = new Dictionary<string, (Strata, Geotherm)>();

        public static void Add(BodySpec spec, CelestialBody body)
        {
            var strata = new Strata(spec.Strata, spec.Inclusions, body.Radius);
            Bodies[body.bodyName] = (strata, new Geotherm(spec.Geotherm, strata));
        }

        public static bool TryGet(CelestialBody body, out Strata strata, out Geotherm geotherm)
        {
            strata = null;
            geotherm = null;
            if (body == null || !Bodies.TryGetValue(body.bodyName, out var entry))
            {
                return false;
            }

            strata = entry.Strata;
            geotherm = entry.Geotherm;
            return true;
        }

        public static void Clear() => Bodies.Clear();
    }
}
