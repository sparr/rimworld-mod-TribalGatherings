using RimWorld;

namespace TribalGatherings
{
    // VFE Tribals' ritual precepts.
    public static class VfeRituals
    {
        // VFE Tribals' six ritual precepts all derive from VFET_PreceptBase.
        public static bool IsVfeRitual(PreceptDef def) => def != null && def.preceptClass == typeof(Precept_Ritual) && def.defName.StartsWith("VFET_");
    }
}
