using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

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
            if (Faction.OfPlayer.def.techLevel <= TechLevel.Neolithic)
                yield return Command(spot);
        }

        public static string Label => "TG_GatheringLabel".Translate().ToString();

        private static Command_Action Command(Thing spot)
        {
            var command = new Command_Action
            {
                defaultLabel = Label,
                defaultDesc = "TG_GatheringDesc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get(IconFolder + "Ritual_TribalGathering", reportFailure: false) ?? BaseContent.BadTex,
                action = () => Start(spot),
            };
            string reason = CannotStartReason(spot);
            if (reason != null)
                command.Disable(reason);
            return command;
        }

        public static string CannotStartReason(Thing spot)
        {
            Map map = spot.Map;
            int left = GameComponent_TribalGatherings.Get().CooldownLeft;
            if (left > 0)
                return "TG_CooldownReason".Translate(left.ToStringTicksToPeriod());
            if (map.lordManager.lords.Any(l => l.LordJob is LordJob_TribalGathering) || GatheringsUtility.AnyLordJobPreventsNewGatherings(map))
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

        public static bool Start(Thing spot)
        {
            // With several spots selected, a click runs every spot's command. The first one starts,
            // and this stops the others.
            if (CannotStartReason(spot) != null)
                return false;
            Map map = spot.Map;
            Pawn organizer = Organizers(spot).RandomElement();
            var job = new LordJob_TribalGathering(spot, organizer);
            LordMaker.MakeNewLord(Faction.OfPlayer, job, map, new[] { organizer });
            GameComponent_TribalGatherings.Get().lastGatheringTick = Find.TickManager.TicksGame;
            Messages.Message("TG_Started".Translate(Label.UncapitalizeFirst().Named("GATHERING"), organizer.Named("ORGANIZER")), spot, MessageTypeDefOf.PositiveEvent);
            return true;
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
            return new LordJob_TribalGathering(thing, organizer);
        }
    }
}
