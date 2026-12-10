using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using VFETribals;

namespace TribalGatherings
{
    // The commands on a gathering spot, and starting a gathering from one.
    public static class GatheringCommands
    {
        private const string IconFolder = "UI/Icons/Rituals/";

        public static IEnumerable<Gizmo> For(CompGatherSpot comp)
        {
            Thing spot = comp.parent;
            if (!spot.Spawned || spot.Faction != Faction.OfPlayer || !comp.Active)
                yield break;
            TechLevel tech = Faction.OfPlayer.def.techLevel;
            if (tech <= TechLevel.Neolithic)
                yield return Command(spot, null);
            EraAdvancementDef next = NextEra();
            if (next != null)
                yield return Command(spot, next);
        }

        public static EraAdvancementDef NextEra()
        {
            TechLevel tech = Faction.OfPlayer.def.techLevel;
            return DefDatabase<EraAdvancementDef>.AllDefsListForReading.FirstOrDefault(d => d.newTechLevel == tech + 1);
        }

        public static string Label(EraAdvancementDef era)
        {
            return era == null ? "TG_GatheringLabel".Translate().ToString() : "TG_AdvanceLabel".Translate(era.newTechLevel.ToStringHuman()).ToString();
        }

        private static Command_Action Command(Thing spot, EraAdvancementDef era)
        {
            var command = new Command_TribalGathering(spot)
            {
                defaultLabel = Label(era),
                defaultDesc = era == null
                    ? "TG_GatheringDesc".Translate().ToString()
                    : "TG_AdvanceDesc".Translate(era.newTechLevel.ToStringHuman(), AdvanceDescription(era)).ToString(),
                icon = ContentFinder<Texture2D>.Get(IconFolder + (era == null ? "Ritual_TribalGathering" : "Ritual_" + era.defName.Replace("VFET_", "")), reportFailure: false) ?? BaseContent.BadTex,
                action = () => Start(spot, era),
            };
            if (era == null)
            {
                GameComponent_TribalGatherings schedule = GameComponent_TribalGatherings.Get();
                command.scheduled = schedule.IsScheduled(spot);
                command.defaultDesc += "\n\n" + (command.scheduled == true
                    ? "TG_ScheduleDescOn".Translate(schedule.ScheduledHours)
                    : "TG_ScheduleDescOff".Translate(GameComponent_TribalGatherings.Hours(GenLocalDate.DayTick(spot.Map))));
            }
            string reason = CannotStartReason(spot, era);
            if (reason != null)
                command.Disable(reason);
            return command;
        }

        // The era's description is the letter sent after advancing. Before it, VFE Tribals' ritual
        // shows its outcome def's description, which this reads (data only).
        public static string AdvanceDescription(EraAdvancementDef era)
        {
            RitualOutcomeEffectDef outcome = DefDatabase<RitualOutcomeEffectDef>.GetNamedSilentFail("VFET_AdvanceTo" + era.newTechLevel + "_Outcome");
            return outcome?.description ?? era.description;
        }

        public static string CannotStartReason(Thing spot, EraAdvancementDef era)
        {
            Map map = spot.Map;
            if (era == null)
            {
                int left = GameComponent_TribalGatherings.Get().CooldownLeft;
                if (left > 0)
                    return "TG_CooldownReason".Translate(left.ToStringTicksToPeriod());
            }
            else
            {
                string research = ResearchReason();
                if (research != null)
                    return research;
            }
            if (map.lordManager.lords.Any(l => l.LordJob is LordJob_TribalGathering) || GatheringsUtility.AnyLordJobPreventsNewGatherings(map))
                return "TG_BusyReason".Translate();
            // One advancement at a time, on any map.
            if (era != null && Find.Maps.Any(m => m.lordManager.lords.Any(l => l.LordJob is LordJob_TribalGathering job && job.Era != null)))
                return "TG_BusyReason".Translate();
            if (map.dangerWatcher.DangerRating != StoryDanger.None)
                return "TG_DangerReason".Translate();
            if (!Organizers(spot).Any())
                return "TG_NoOrganizerReason".Translate();
            return null;
        }

        // Colonists who can organize a gathering at the spot: the base game's test for an organizer
        // (GatheringsUtility.FindRandomGatheringOrganizer), and the conditions under which a
        // gathering's member leaves it (LordJob_Joinable_Gathering.VoluntaryJoinPriorityFor), since
        // the organizer leaving calls it off. The base game's gatherings check the second part by
        // choosing a spot for the organizer (GatheringsUtility.ValidateGatheringSpot).
        private static IEnumerable<Pawn> Organizers(Thing spot)
        {
            foreach (Pawn p in spot.Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
            {
                if (p.RaceProps.Humanlike && !p.Suspended && !p.InBed() && !p.InMentalState && !p.IsSubhuman && p.GetLord() == null
                    && GatheringsUtility.ShouldPawnKeepGathering(p, TG_DefOf.TG_TribalGathering)
                    && GatheringsUtility.PawnCanStartOrContinueGathering(p)
                    && !spot.Position.IsForbidden(p)
                    && !p.health.hediffSet.hediffs.Any(h => h.def.blocksSocialInteraction)
                    && p.CanReach(spot, PathEndMode.Touch, Danger.Some))
                    yield return p;
            }
        }

        // VFE Tribals' requirement: no project of the current tech level (without techprints) can
        // still be started. With Progression: Core, its share of finished projects is enough.
        public static string ResearchReason()
        {
            TechLevel tech = Faction.OfPlayer.def.techLevel;
            List<ResearchProjectDef> projects = DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(p => p.techLevel == tech && p.techprintCount == 0).ToList();
            if (!projects.Any(p => p.CanStartNow))
                return null;
            float required = Progression.RequiredCompletion;
            float done = projects.Count(p => p.IsFinished) / (float)projects.Count;
            if (done >= required)
                return null;
            return required >= 1f
                ? "TG_ResearchReason".Translate().ToString()
                : "TG_ResearchReasonShare".Translate(required.ToStringPercent(), done.ToStringPercent()).ToString();
        }

        public static bool Start(Thing spot, EraAdvancementDef era)
        {
            // With several spots selected, a click runs every spot's command. The first one starts,
            // and this stops the others.
            if (CannotStartReason(spot, era) != null)
                return false;
            Map map = spot.Map;
            Pawn organizer = Organizers(spot).RandomElement();
            var job = new LordJob_TribalGathering(spot, organizer, era);
            LordMaker.MakeNewLord(Faction.OfPlayer, job, map, new[] { organizer });
            // A prioritized work order would take the organizer away once the party toil's
            // medium-priority duty begins, calling the gathering off. Rituals clear it the same way
            // (LordToil_Ritual.UpdateAllDuties).
            organizer.mindState.priorityWork.ClearPrioritizedWorkAndJobQueue();
            organizer.jobs?.CheckForJobOverride();
            if (era == null)
                GameComponent_TribalGatherings.Get().lastGatheringTick = Find.TickManager.TicksGame;
            Messages.Message("TG_Started".Translate(Label(era).UncapitalizeFirst().Named("GATHERING"), organizer.Named("ORGANIZER")), spot, MessageTypeDefOf.PositiveEvent);
            return true;
        }
    }

    // The tribal gathering command's right-click menu holds it every day at the current hour, as
    // VFE Tribals Auto Gathering does for the ritual, and a scheduled spot's command has a marker.
    // The advancement command has neither.
    [StaticConstructorOnStartup]
    public class Command_TribalGathering : Command_Action
    {
        private static readonly Texture2D ScheduledTex = ContentFinder<Texture2D>.Get("UI/Icons/DrugPolicy/Schedule", reportFailure: false);

        private readonly Thing spot;
        public bool? scheduled;

        public Command_TribalGathering(Thing spot)
        {
            this.spot = spot;
        }

        public override IEnumerable<FloatMenuOption> RightClickFloatMenuOptions
        {
            get
            {
                if (scheduled == null)
                    yield break;
                GameComponent_TribalGatherings schedule = GameComponent_TribalGatherings.Get();
                if (scheduled == true)
                    yield return new FloatMenuOption("TG_ScheduleStop".Translate(), () => schedule.Unschedule());
                else
                    yield return new FloatMenuOption("TG_ScheduleStart".Translate(GameComponent_TribalGatherings.Hours(GenLocalDate.DayTick(spot.Map))), () => schedule.Schedule(spot));
            }
        }

        // Core ignores every click on a disabled command (Command.GizmoOnGUIInt), which would hide
        // this menu during the cooldown, and a schedule restarts the cooldown at each of its times. A
        // right-click is handled as if the command were enabled.
        protected override GizmoResult GizmoOnGUIInt(Rect butRect, GizmoRenderParms parms)
        {
            Event e = Event.current;
            if (!disabled || scheduled == null || !e.isMouse || e.button != 1)
                return base.GizmoOnGUIInt(butRect, parms);
            disabled = false;
            try
            {
                return base.GizmoOnGUIInt(butRect, parms);
            }
            finally
            {
                disabled = true;
            }
        }

        public override void DrawIcon(Rect rect, Material buttonMat, GizmoRenderParms parms)
        {
            base.DrawIcon(rect, buttonMat, parms);
            if (scheduled == true && ScheduledTex != null)
                GUI.DrawTexture(new Rect(rect.xMax - 24f, rect.yMin + 4f, 20f, 20f), ScheduledTex);
        }
    }

    // Lets dev tools and other mods start a tribal gathering through the base game's gathering API.
    public class GatheringWorker_TribalGathering : GatheringWorker
    {
        protected override bool TryFindGatherSpot(Pawn organizer, out IntVec3 spot)
        {
            spot = IntVec3.Invalid;
            CompGatherSpot comp = organizer.Map.gatherSpotLister.activeSpots.Where(c => c.parent.Faction == Faction.OfPlayer).RandomElementWithFallback();
            if (comp == null)
                return false;
            spot = comp.parent.Position;
            return true;
        }

        protected override LordJob CreateLordJob(IntVec3 spot, Pawn organizer)
        {
            Thing thing = spot.GetThingList(organizer.Map).FirstOrDefault(t => t.TryGetComp<CompGatherSpot>() != null);
            return new LordJob_TribalGathering(thing, organizer, null);
        }
    }
}
