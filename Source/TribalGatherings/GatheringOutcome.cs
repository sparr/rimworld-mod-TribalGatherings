using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using VFETribals;

namespace TribalGatherings
{
    // Outcomes of a finished gathering. See DESIGN.md.
    public static class GatheringOutcome
    {
        private static readonly string[] Outcomes = { "Ineffective", "Uninspiring", "Encouraging", "Inspiring" };
        private static readonly int[] PointsPerAttendee = { 2, 4, 8, 12 };
        private static readonly float[] WildManChance = { 0f, 0f, 0.25f, 0.5f };
        private static readonly float[] FarmAnimalsChance = { 0f, 0.1f, 0.25f, 0.5f };

        public static void AdvanceEra(LordJob_TribalGathering job, EraAdvancementDef era)
        {
            if (Faction.OfPlayer.def.techLevel >= era.newTechLevel)
                return;
            // What GameComponent_Tribals.AdvanceToEra sets, without its ritual obligations.
            Faction.OfPlayer.def.techLevel = era.newTechLevel;
            GameComponent_Tribals tribals = Current.Game.GetComponent<GameComponent_Tribals>();
            if (tribals != null)
            {
                tribals.playerTechLevel = era.newTechLevel;
                tribals.OffsetAvailableCornerstonePoints(era.cornerstonePoint);
            }
            Find.LetterStack.ReceiveLetter(era.LabelCap, era.description, LetterDefOf.PositiveEvent, new LookTargets(job.Target));
        }

        // The quality level for the base game's crafting quality roll, and its parts for the letter.
        public static int Level(List<Pawn> attendees, Thing target, out string parts)
        {
            List<int> skills = attendees.Where(p => p.skills != null).Select(p => p.skills.GetSkill(SkillDefOf.Intellectual).Level).ToList();
            float mean = skills.Count > 0 ? (float)skills.Average() : 0f;
            int fromSkill = 1 + Mathf.RoundToInt(mean / 4f);
            int attendance = (attendees.Count >= 5 ? 1 : 0) + (attendees.Count >= 10 ? 1 : 0);
            bool fire = target != null && Progression.IsFire(target.def);
            var list = new List<string> { "TG_QualityMeanSkill".Translate(fromSkill, mean.ToString("0.#")) };
            if (attendance > 0)
                list.Add("TG_QualityAttendance".Translate(attendance, attendees.Count));
            if (fire)
                list.Add("TG_QualityFire".Translate(target.def.label));
            parts = list.ToCommaList();
            return Mathf.Clamp(fromSkill + attendance + (fire ? 1 : 0), 0, 20);
        }

        // A gathering that ended early scales its level as a ritual scales its quality: from 25%,
        // just after starting, to 100% (RitualOutcomeEffectWorker_FromQuality.ProgressToQualityMapping).
        public static float ProgressFactor(float progress) => Mathf.Lerp(0.25f, 1f, progress);

        public static int Roll(int level, bool inspired)
        {
            QualityCategory quality = QualityUtility.GenerateQualityCreatedByPawn(level, inspired);
            if (quality <= QualityCategory.Awful) return 0;
            if (quality == QualityCategory.Poor) return 1;
            if (quality <= QualityCategory.Good) return 2;
            return 3;
        }

        public static void Apply(LordJob_TribalGathering job, List<Pawn> attendees, Dictionary<Pawn, int> presence, float progress, string reason = null)
        {
            Map map = job.Map;
            bool inspired = job.Organizer?.InspirationDef == InspirationDefOf.Inspired_Creativity;
            int level = Level(attendees, job.Target, out string parts);
            if (progress < 1f)
            {
                float factor = ProgressFactor(progress);
                level = Mathf.RoundToInt(level * factor);
                parts += ", " + (reason == null
                    ? "TG_QualityProgress".Translate(progress.ToStringPercent(), factor.ToStringPercent())
                    : "TG_QualityProgressReason".Translate(progress.ToStringPercent(), factor.ToStringPercent(), reason));
            }
            // The roll adds the inspiration's levels itself.
            if (inspired)
                parts += ", " + "TG_QualityInspired".Translate();
            int outcome = Roll(level, inspired);

            ThoughtDef memory = DefDatabase<ThoughtDef>.GetNamedSilentFail("VFET_" + Outcomes[outcome]);
            if (memory != null)
                foreach (Pawn pawn in attendees)
                    GiveMemory(pawn, memory, presence[pawn], job.DurationTicks);

            int points = PointsPerAttendee[outcome] * attendees.Count;
            int given = GiveResearch(points);

            // VFE Tribals' odds (RitualOutcomeEffectWorker_TribalGathering.Apply): half the time a
            // chance of a wild man, otherwise a chance of farm animals.
            if (Rand.Bool)
            {
                if (Rand.Chance(WildManChance[outcome]))
                    WildManJoins(map);
            }
            else if (Rand.Chance(FarmAnimalsChance[outcome]))
                FarmAnimalsWanderIn(map);

            string outcomeLabel = ("TG_Outcome_" + Outcomes[outcome]).Translate();
            Find.LetterStack.ReceiveLetter(
                "TG_OutcomeLetterLabel".Translate(outcomeLabel).CapitalizeFirst(),
                "TG_OutcomeLetterText".Translate(outcomeLabel, attendees.Select(p => p.LabelShort).ToCommaList(useAnd: true), given, level, parts),
                outcome >= 2 ? LetterDefOf.PositiveEvent : LetterDefOf.NeutralEvent,
                new LookTargets(job.Target));
        }

        // VFE Tribals' wild man outcome: a VFET_Wildperson of the player's faction walks in from the
        // map edge, with VFE Tribals' letter (RitualOutcomeEffectWorker_TribalGathering). With
        // Progression: Core, he may wait for the player's answer, unspawned (Progression.SpawnJoiner).
        public static Pawn WildManJoins(Map map)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("VFET_Wildperson");
            if (kind == null || !CellFinder.TryFindRandomEdgeCellWith(c => map.reachability.CanReachColony(c) && !c.Fogged(map), map, CellFinder.EdgeRoadChance_Neutral, out IntVec3 cell))
                return null;
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Faction.OfPlayer, PawnGenerationContext.NonPlayer,
                forceGenerateNewPawn: true, colonistRelationChanceFactor: 20f));
            Progression.SpawnJoiner(pawn, cell, map);
            Find.LetterStack.ReceiveLetter("VFET_WildmanLetterLabel".Translate(), "VFET_WildmanLetter".Translate(), LetterDefOf.PositiveEvent, new LookTargets(pawn));
            return pawn;
        }

        // VFE Tribals' farm animals outcome: Core's FarmAnimalsWanderIn incident, with VFE Tribals'
        // letter beside the incident's own.
        public static bool FarmAnimalsWanderIn(Map map)
        {
            IncidentDef incident = IncidentDefOf.FarmAnimalsWanderIn;
            if (!incident.Worker.TryExecute(StorytellerUtility.DefaultParmsNow(incident.category, map)))
                return false;
            Find.LetterStack.ReceiveLetter("VFET_AnimalsLetterLabel".Translate(), "VFET_AnimalsLetter".Translate(), LetterDefOf.PositiveEvent);
            return true;
        }

        // A full memory for attending the whole gathering, less for part of it, as at a party.
        private static void GiveMemory(Pawn pawn, ThoughtDef def, int ticks, int duration)
        {
            if (pawn.needs?.mood == null)
                return;
            var thought = (Thought_Memory)ThoughtMaker.MakeThought(def);
            thought.moodPowerFactor = Mathf.Min(1f, 0.5f + (float)ticks / duration);
            pawn.needs.mood.thoughts.memories.TryGainMemory(thought);
        }

        // Whether a gathering is giving research (GiveResearch).
        internal static bool givingResearch;

        // Splits the points over the startable Animal-level projects, or Neolithic ones once no
        // Animal ones are left. The current project, if it is one, takes half. As in VFE Tribals'
        // ritual, projects it finishes open no completion dialog.
        public static int GiveResearch(int points)
        {
            givingResearch = true;
            try
            {
                return GiveResearchTo(points);
            }
            finally
            {
                givingResearch = false;
            }
        }

        private static int GiveResearchTo(int points)
        {
            List<ResearchProjectDef> pool = ResearchPool();
            if (pool.Count == 0)
                return 0;
            ResearchProjectDef current = Find.ResearchManager.GetProject();
            if (TakesAllPoints(current))
            {
                Find.ResearchManager.AddProgress(current, points);
                return points;
            }
            int left = points;
            if (current != null && pool.Contains(current))
            {
                int half = pool.Count > 1 ? left / 2 : left;
                Find.ResearchManager.AddProgress(current, half);
                left -= half;
                pool.Remove(current);
            }
            if (pool.Count == 0 || left == 0)
                return points;
            List<float> weights = pool.Select(_ => Rand.Range(0.2f, 1f)).ToList();
            float total = weights.Sum();
            int remaining = left;
            for (int i = 0; i < pool.Count; i++)
            {
                int share = i == pool.Count - 1 ? remaining : Mathf.Min(remaining, Mathf.RoundToInt(left * weights[i] / total));
                remaining -= share;
                if (share > 0)
                    Find.ResearchManager.AddProgress(pool[i], share);
            }
            return points;
        }

        // Whether a gathering would give the project any points.
        public static bool Receives(ResearchProjectDef project)
        {
            return project != null && (TakesAllPoints(project) || ResearchPool().Contains(project));
        }

        // Progression: Core's setting (on by default) gives every point to the selected project.
        private static bool TakesAllPoints(ResearchProjectDef project)
        {
            return Progression.AllPointsToSelected && project != null && project.CanStartNow
                && (project.techLevel == TechLevel.Animal || project.techLevel == TechLevel.Neolithic);
        }

        private static List<ResearchProjectDef> ResearchPool()
        {
            List<ResearchProjectDef> pool = Startable(TechLevel.Animal);
            return pool.Count > 0 ? pool : Startable(TechLevel.Neolithic);
        }

        private static List<ResearchProjectDef> Startable(TechLevel level)
        {
            return DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(p => p.techLevel == level && p.CanStartNow).ToList();
        }
    }

    // AddProgress finishes a project with its completion dialog. VFE Tribals' ritual finishes
    // them without one (RitualOutcomeEffectWorker_TribalGathering.Apply), and so does a gathering.
    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
    public static class ResearchManager_FinishProject_Patch
    {
        public static void Prefix(ref bool doCompletionDialog)
        {
            if (GatheringOutcome.givingResearch)
                doCompletionDialog = false;
        }
    }
}
