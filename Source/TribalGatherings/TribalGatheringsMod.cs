using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TribalGatherings
{
    [StaticConstructorOnStartup]
    public static class TribalGatheringsMod
    {
        static TribalGatheringsMod()
        {
            new Harmony("sparr.tribalgatherings").PatchAll(typeof(TribalGatheringsMod).Assembly);
        }

        // VFE Tribals' rituals are used when Ideology is active; this mod's gatherings otherwise.
        public static bool Active => !ModsConfig.IdeologyActive;
    }

    [DefOf]
    public static class TG_DefOf
    {
        public static GatheringDef TG_TribalGathering;
        public static DutyDef TG_OpenGathering;

        static TG_DefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(TG_DefOf));
        }
    }

    // Without Ideology, VFE Tribals' ritual precepts are not created (Patches/Precepts.xml) and are
    // removed from loaded games (VfeRituals.Remove). If one is still there, this keeps its gizmo
    // check, and the ritual code behind it, from running.
    [HarmonyPatch(typeof(Precept_Ritual), nameof(Precept_Ritual.ShouldShowGizmo))]
    public static class Precept_Ritual_ShouldShowGizmo_Patch
    {
        [HarmonyPriority(Priority.First)]
        public static bool Prefix(Precept_Ritual __instance, ref bool __result)
        {
            if (!TribalGatheringsMod.Active || !VfeRituals.IsVfeRitual(__instance.def))
                return true;
            __result = false;
            return false;
        }
    }

    // Adds the gathering commands to every gathering spot.
    [HarmonyPatch(typeof(CompGatherSpot), nameof(CompGatherSpot.CompGetGizmosExtra))]
    public static class CompGatherSpot_CompGetGizmosExtra_Patch
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> gizmos, CompGatherSpot __instance)
        {
            foreach (Gizmo gizmo in gizmos)
                yield return gizmo;
            if (!TribalGatheringsMod.Active)
                yield break;
            foreach (Gizmo gizmo in GatheringCommands.For(__instance))
                yield return gizmo;
        }
    }

    // VFE Tribals registers ritual obligations for its advancement rituals when a game loads and
    // after research. Without Ideology the game refuses them with an error, and this mod's
    // advancements need none.
    [HarmonyPatch(typeof(VFETribals.GameComponent_Tribals), nameof(VFETribals.GameComponent_Tribals.TryRegisterAdvancementObligation))]
    public static class GameComponent_Tribals_TryRegisterAdvancementObligation_Patch
    {
        public static bool Prefix() => !TribalGatheringsMod.Active;
    }

    // VFE Tribals Auto Gathering starts the ritual version on its schedule. This mod takes the
    // schedule over (GameComponent_TribalGatherings.TakeOverAutoGathering), so its tick is stopped.
    [HarmonyPatch]
    public static class AutoGathering_GameComponentTick_Patch
    {
        public const string ComponentType = "VFE_Tribals_Auto_Gathering.AutoTribalGatheringGameComponent";

        public static bool Prepare() => AccessTools.TypeByName(ComponentType) != null;

        public static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName(ComponentType), nameof(GameComponent.GameComponentTick));

        public static bool Prefix() => !TribalGatheringsMod.Active;
    }

    // Vanilla's "Need research bench" alert fires whenever a project is selected and the colony
    // has no research bench. A tribe that can hold tribal gatherings at a gathering spot, and whose
    // gatherings would give the selected project points, does not need one for it.
    [HarmonyPatch(typeof(Alert_NeedResearchBench), nameof(Alert_NeedResearchBench.GetReport))]
    public static class Alert_NeedResearchBench_GetReport_Patch
    {
        public static void Postfix(ref AlertReport __result)
        {
            if (!__result.active || !TribalGatheringsMod.Active || Faction.OfPlayer.def.techLevel > TechLevel.Neolithic)
                return;
            if (!Find.Maps.Any(m => m.IsPlayerHome && m.gatherSpotLister.activeSpots.Any(s => s.parent.Faction == Faction.OfPlayer)))
                return;
            if (GatheringOutcome.Receives(Find.ResearchManager.GetProject()))
                __result = false;
        }
    }
}
