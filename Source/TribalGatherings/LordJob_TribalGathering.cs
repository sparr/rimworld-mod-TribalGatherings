using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;
using VFETribals;

namespace TribalGatherings
{
    // A tribal gathering or era advancement, shaped like a marriage ceremony: an opening at the
    // gathering spot, then a party. Every colonist is invited and joins voluntarily.
    public class LordJob_TribalGathering : LordJob_Joinable_Gathering
    {
        public const int DefaultDuration = 7500;
        public const float OpeningShare = 0.2f;

        private Thing target;
        private EraAdvancementDef era;
        private int startTick = -1;
        private Sustainer sustainer;

        public LordJob_TribalGathering() { }

        public LordJob_TribalGathering(Thing target, Pawn organizer, EraAdvancementDef era)
            : base(target.Position, organizer, TG_DefOf.TG_TribalGathering)
        {
            this.target = target;
            this.era = era;
            durationTicks = DurationFor(era);
            startTick = Find.TickManager.TicksGame;
        }

        // The duration of VFE Tribals' ritual version, from its behavior def (7500 ticks), which
        // Progression: Core's faster gatherings setting halves for the tribal gathering.
        public static int DurationFor(EraAdvancementDef era)
        {
            string name = era == null ? "VFET_TribalGathering_Behaviour" : "VFET_AdvanceTo" + era.newTechLevel + "_Behaviour";
            RitualBehaviorDef behavior = DefDatabase<RitualBehaviorDef>.GetNamedSilentFail(name);
            return behavior != null ? System.Math.Max(1, behavior.durationTicks.RandomInRange) : DefaultDuration;
        }

        public Thing Target => target;
        public EraAdvancementDef Era => era;
        public string Label => GatheringCommands.Label(era).UncapitalizeFirst();
        public override bool AllowStartNewGatherings => false;
        public override bool OrganizerIsStartingPawn => true;
        public override int TicksLeft => durationTicks - (Find.TickManager.TicksGame - startTick);

        public override string GetReport(Pawn pawn) => "TG_LordReport".Translate();

        protected override LordToil CreateGatheringToil(IntVec3 spot, Pawn organizer, GatheringDef gatheringDef)
        {
            return new LordToil_Party(spot, gatheringDef);
        }

        protected override bool ShouldBeCalledOff()
        {
            return base.ShouldBeCalledOff() || target == null || !target.Spawned;
        }

        public override StateGraph CreateGraph()
        {
            var graph = new StateGraph();
            int openingTicks = (int)(durationTicks * OpeningShare);
            var opening = new LordToil_TribalOpening(spot, gatheringDef, target, organizer);
            graph.AddToil(opening);
            LordToil party = CreateGatheringToil(spot, organizer, gatheringDef);
            graph.AddToil(party);
            var end = new LordToil_End();
            graph.AddToil(end);

            var begin = new Transition(opening, party);
            begin.AddTrigger(new Trigger_TicksPassed(openingTicks));
            begin.AddPreAction(new TransitionAction_Message("TG_OpeningOver".Translate(Label.CapitalizeFirst()), MessageTypeDefOf.NeutralEvent, new TargetInfo(spot, Map)));
            graph.AddTransition(begin);

            timeoutTrigger = new Trigger_TicksPassed(durationTicks - openingTicks);
            var finish = new Transition(party, end);
            finish.AddTrigger(timeoutTrigger);
            finish.AddPreAction(new TransitionAction_Custom(() => Finish(1f)));
            graph.AddTransition(finish);

            // As in VFE Tribals' rituals, whose opening stage is essential (LordJob_Ritual.
            // RitualFinished): ending during the opening calls it off, and ending later finishes it
            // with the share of it that ran.
            var calledOff = new Transition(opening, end);
            calledOff.AddTrigger(new Trigger_TribalCallOff(this));
            calledOff.AddPreAction(new TransitionAction_Custom(() => Messages.Message(
                "TG_CalledOff".Translate(Label, endReason.CapitalizeFirst()), new TargetInfo(spot, Map), MessageTypeDefOf.NegativeEvent)));
            graph.AddTransition(calledOff);

            var endedEarly = new Transition(party, end);
            endedEarly.AddTrigger(new Trigger_TribalCallOff(this));
            endedEarly.AddPreAction(new TransitionAction_Custom(() => Finish(Progress, endReason)));
            graph.AddTransition(endedEarly);
            return graph;
        }

        // Why the gathering is ending early, set by Trigger_TribalCallOff for the message or letter.
        public string endReason;

        // Why ShouldBeCalledOff holds, or null.
        public string CallOffReason()
        {
            if (target == null || !target.Spawned)
                return "TG_ReasonSpotGone".Translate();
            if (organizer != null && !GatheringsUtility.PawnCanStartOrContinueGathering(organizer))
                return OrganizerReason(organizer);
            if (!GatheringsUtility.AcceptableGameConditionsToContinueGathering(Map))
                return "TG_ReasonDanger".Translate();
            return ShouldBeCalledOff() ? "TG_ReasonOther".Translate().ToString() : null;
        }

        // The common causes of GatheringsUtility.PawnCanStartOrContinueGathering failing.
        private static string OrganizerReason(Pawn p)
        {
            string key;
            if (!p.Spawned)
                key = "TG_ReasonOrganizerGone";
            else if (p.Drafted)
                key = "TG_ReasonOrganizerDrafted";
            else if (p.Downed)
                key = "TG_ReasonOrganizerDowned";
            else if (p.InMentalState)
                key = "TG_ReasonOrganizerMentalState";
            else if (p.health.hediffSet.BleedRateTotal > 0.3f || (p.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.BloodLoss)?.Severity ?? 0f) > 0.2f)
                key = "TG_ReasonOrganizerBleeding";
            else
                key = "TG_ReasonOrganizer";
            return key.Translate(p.LabelShort);
        }

        // The share of the duration that has passed.
        public float Progress => UnityEngine.Mathf.Clamp01((float)(Find.TickManager.TicksGame - startTick) / durationTicks);

        // VFE Tribals' sounds for the gathering or era, during the party.
        public override void LordJobTick()
        {
            base.LordJobTick();
            if (!(lord.CurLordToil is LordToil_Party) || target == null || !target.Spawned)
                return;
            bool tribal = era == null || era.newTechLevel == TechLevel.Neolithic;
            if (tribal && organizer != null && organizer.IsHashIntervalTick(240))
                DefDatabase<SoundDef>.GetNamedSilentFail("VFET_RitualSounds_TribalGathering")?.PlayOneShot(new TargetInfo(spot, Map));
            if (sustainer == null || sustainer.Ended)
            {
                SoundDef def = DefDatabase<SoundDef>.GetNamedSilentFail(SustainerName());
                sustainer = def?.TrySpawnSustainer(SoundInfo.InMap(new TargetInfo(spot, Map), MaintenanceType.PerTick));
            }
            sustainer?.Maintain();
        }

        private string SustainerName()
        {
            switch (era?.newTechLevel)
            {
                case TechLevel.Medieval: return "VFET_RitualSustainer_MedievalGathering";
                case TechLevel.Industrial: return "VFET_RitualSustainer_IndustrialGathering";
                case TechLevel.Spacer: return "VFET_RitualSustainer_SpacerGathering";
                case TechLevel.Ultra: return "VFET_RitualSustainer_UltraGathering";
                default: return "VFET_RitualSustainer_TribalGathering";
            }
        }

        // Ticks each pawn spent in the gathering area, over both toils.
        private Dictionary<Pawn, int> Presence()
        {
            var presence = new Dictionary<Pawn, int>();
            foreach (LordToil toil in lord.Graph.lordToils)
            {
                if (!(toil.data is LordToilData_Gathering data))
                    continue;
                foreach (KeyValuePair<Pawn, int> entry in data.presentForTicks)
                {
                    if (entry.Key == null || entry.Value <= 0)
                        continue;
                    presence.TryGetValue(entry.Key, out int ticks);
                    presence[entry.Key] = ticks + entry.Value;
                }
            }
            return presence;
        }

        private void Finish(float progress, string reason = null)
        {
            Dictionary<Pawn, int> presence = Presence();
            List<Pawn> attendees = presence.Keys.Where(p => !p.Dead).ToList();
            if (attendees.Count == 0)
            {
                Messages.Message("TG_NobodyCame".Translate(Label), new TargetInfo(spot, Map), MessageTypeDefOf.NeutralEvent);
                return;
            }
            if (era != null)
                GatheringOutcome.AdvanceEra(this, era);
            else
                GatheringOutcome.Apply(this, attendees, presence, progress, reason);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref target, "target");
            Scribe_Defs.Look(ref era, "era");
            Scribe_Values.Look(ref startTick, "startTick", -1);
        }
    }

    // The conditions that end a gathering early, as a party's (LordJob_Joinable_Party): those of
    // ShouldBeCalledOff, a participant killed (Trigger_PawnKilled), and the organizer leaving
    // (Trigger_PawnLost). Records which one on the lord job.
    public class Trigger_TribalCallOff : Trigger
    {
        private readonly LordJob_TribalGathering job;

        public Trigger_TribalCallOff(LordJob_TribalGathering job)
        {
            this.job = job;
        }

        public override bool ActivateOn(Lord lord, TriggerSignal signal)
        {
            string reason = null;
            if (signal.type == TriggerSignalType.Tick)
                reason = job.CallOffReason();
            else if (signal.type == TriggerSignalType.PawnLost)
            {
                if ((signal.condition == PawnLostCondition.Killed || signal.condition == PawnLostCondition.Incapped) && signal.Pawn.Dead)
                    reason = "TG_ReasonKilled".Translate(signal.Pawn.LabelShort);
                else if (signal.condition == PawnLostCondition.LeftVoluntarily && signal.Pawn == job.Organizer)
                    reason = "TG_ReasonOrganizerLeft".Translate(signal.Pawn.LabelShort);
            }
            if (reason == null)
                return false;
            job.endReason = reason;
            return true;
        }
    }

    // The opening: the organizer stands beside the gathering spot, and everyone else watches it,
    // with the base game's Spectate duty as at a wedding.
    public class LordToil_TribalOpening : LordToil_Gathering
    {
        private readonly Thing target;
        private readonly Pawn organizer;
        private CellRect spectateRect;
        private SpectateRectSide sides = SpectateRectSide.None;
        private IntVec3 organizerCell = IntVec3.Invalid;

        public LordToil_TribalOpening(IntVec3 spot, GatheringDef gatheringDef, Thing target, Pawn organizer)
            : base(spot, gatheringDef)
        {
            this.target = target;
            this.organizer = organizer;
        }

        public override ThinkTreeDutyHook VoluntaryJoinDutyHookFor(Pawn p)
        {
            return p == organizer ? TG_DefOf.TG_OpenGathering.hook : DutyDefOf.Spectate.hook;
        }

        public override void UpdateAllDuties()
        {
            if (sides == SpectateRectSide.None)
                Layout();
            foreach (Pawn pawn in lord.ownedPawns)
            {
                if (pawn == organizer && organizerCell.IsValid)
                {
                    pawn.mindState.duty = new PawnDuty(TG_DefOf.TG_OpenGathering, organizerCell);
                    continue;
                }
                pawn.mindState.duty = new PawnDuty(DutyDefOf.Spectate)
                {
                    spectateRect = spectateRect,
                    spectateRectAllowedSides = sides,
                };
            }
        }

        private void Layout()
        {
            spectateRect = target != null && target.Spawned ? target.OccupiedRect() : CellRect.SingleCell(spot);
            sides = SpectatorCellFinder.FindSingleBestSide(spectateRect, Map);
            if (sides == SpectateRectSide.None)
                sides = SpectateRectSide.All;
            organizerCell = IntVec3.Invalid;
            // The ring of cells around the spot, whatever its size.
            foreach (IntVec3 cell in spectateRect.ExpandedBy(1).EdgeCells)
            {
                if (cell.InBounds(Map) && cell.Standable(Map) && (organizer == null || organizer.CanReach(cell, PathEndMode.OnCell, Danger.Some)))
                {
                    organizerCell = cell;
                    break;
                }
            }
        }
    }
}
