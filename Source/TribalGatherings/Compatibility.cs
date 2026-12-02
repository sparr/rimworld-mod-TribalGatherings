using System.Linq;
using RimWorld;
using Verse;

namespace TribalGatherings
{
    // VFE Tribals' ritual precepts on ideoligions.
    public static class VfeRituals
    {
        // VFE Tribals' six ritual precepts all derive from VFET_PreceptBase.
        public static bool IsVfeRitual(PreceptDef def) => def != null && def.preceptClass == typeof(Precept_Ritual) && def.defName.StartsWith("VFET_");

        // Without Ideology: removes them from every ideoligion, for games saved with them.
        public static void Remove()
        {
            int removed = 0;
            foreach (Ideo ideo in Find.IdeoManager.IdeosListForReading)
            {
                foreach (Precept precept in ideo.PreceptsListForReading.Where(p => IsVfeRitual(p.def)).ToList())
                {
                    ideo.RemovePrecept(precept);
                    removed++;
                }
            }
            if (removed > 0)
                Log.Message($"[TribalGatherings] Removed {removed} VFE Tribals ritual precepts; this mod's gatherings replace them without Ideology.");
        }
        // With Ideology active again, the game puts them back itself: Ideo.ExposeData adds missing
        // hidden rituals to every ideoligion on load.
    }
}
