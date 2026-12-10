using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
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

    // Progression: Core changes VFE Tribals' ritual versions with three settings and more fires
    // for the campfire bonus. These follow them, so this mod's gatherings keep the same rules.
    public static class Progression
    {
        private static readonly System.Type Settings = AccessTools.TypeByName("ProgressionCore.ProgressionCoreSettings");
        private static readonly FieldInfo CompletionField = Settings == null ? null : AccessTools.Field(Settings, "researchComplectionPercent");
        private static readonly FieldInfo SelectedField = Settings == null ? null : AccessTools.Field(Settings, "allPointsToSelectedProject");
        private static readonly System.Type JoinerPrompt = AccessTools.TypeByName("ProgressionCore.GatheringJoinerPrompt");
        private static readonly MethodInfo SpawnJoinerMethod = JoinerPrompt == null ? null : AccessTools.Method(JoinerPrompt, "SpawnJoiner",
            new[] { typeof(Thing), typeof(IntVec3), typeof(Map), typeof(WipeMode) });
        private static HashSet<ThingDef> fires;

        // The share of the current tech level's projects (without techprints) that must be finished
        // before advancing, when not every project is done. 1 without Progression.
        public static float RequiredCompletion => CompletionField != null ? (float)CompletionField.GetValue(null) : 1f;

        // Whether a gathering gives all its points to the selected project, when it can take them.
        public static bool AllPointsToSelected => SelectedField != null && (bool)SelectedField.GetValue(null);

        // Spawns a wild man who joins after a gathering. Progression's setting for it (on by
        // default) asks the player first, with its own prompt, which spawns him if accepted and
        // discards him if not. The prompt drops the letter sent right after this and
        // sends it itself if he is accepted. Without Progression he spawns at once.
        public static void SpawnJoiner(Pawn pawn, IntVec3 cell, Map map)
        {
            if (SpawnJoinerMethod != null)
                SpawnJoinerMethod.Invoke(null, new object[] { pawn, cell, map, WipeMode.Vanish });
            else
                GenSpawn.Spawn(pawn, cell, map);
        }

        // The things that count as a campfire: the list in VFE Tribals' gathering outcome def, which
        // Progression extends with pyres, hearths, and fireplaces. Only the def's data is read.
        public static bool IsFire(ThingDef def)
        {
            if (fires == null)
            {
                fires = new HashSet<ThingDef> { ThingDefOf.Campfire };
                ThingDef large = DefDatabase<ThingDef>.GetNamedSilentFail("VFET_LargeFire");
                if (large != null)
                    fires.Add(large);
                RitualOutcomeEffectDef outcome = DefDatabase<RitualOutcomeEffectDef>.GetNamedSilentFail("VFET_TribalGathering_Outcome");
                if (outcome?.comps != null)
                    foreach (RitualOutcomeComp comp in outcome.comps)
                        if (comp is RitualOutcomeComp_RitualTargetDefs targets && targets.defs != null)
                            fires.UnionWith(targets.defs.Where(d => d != null));
            }
            return def != null && fires.Contains(def);
        }
    }
}
