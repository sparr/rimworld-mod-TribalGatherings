using HarmonyLib;
using RimWorld;
using Verse;

namespace TribalGatherings
{
    // The tribal gathering's daily limit, and its daily schedule: a gathering spot and a local
    // time of day at which a tribal gathering starts by itself.
    public class GameComponent_TribalGatherings : GameComponent
    {
        // Before any gathering: far enough back for any cooldown.
        private const int NeverTick = -10 * GenDate.TicksPerYear;
        // How long after the scheduled time a blocked gathering is still tried.
        public const int RetryTicks = GenDate.TicksPerHour;
        private const int CheckInterval = 60;

        public int lastGatheringTick = NeverTick;
        private Thing scheduledSpot;
        private int scheduledDayTick = -1;
        private int nextTick = -1;

        public GameComponent_TribalGatherings(Game game) { }

        public static GameComponent_TribalGatherings Get() => Current.Game.GetComponent<GameComponent_TribalGatherings>();

        // VFE Tribals' cooldown for its ritual version (a day), read from its ability group def,
        // which Progression: Core's faster gatherings setting halves.
        public static int Cooldown => DefDatabase<AbilityGroupDef>.GetNamedSilentFail("VFET_TribalGathering")?.cooldownTicks ?? GenDate.TicksPerDay;

        public int CooldownLeft => lastGatheringTick + Cooldown - Find.TickManager.TicksGame;

        public bool IsScheduled(Thing spot) => spot != null && scheduledSpot == spot;

        public int ScheduledHour => scheduledDayTick / GenDate.TicksPerHour;

        public void Schedule(Thing spot)
        {
            scheduledSpot = spot;
            scheduledDayTick = GenLocalDate.DayTick(spot.Map);
            nextTick = NextAfter(Find.TickManager.TicksGame);
            Messages.Message("TG_ScheduleOn".Translate(ScheduledHour), spot, MessageTypeDefOf.NeutralEvent, historical: false);
        }

        public void Unschedule(string messageKey = "TG_ScheduleOff")
        {
            scheduledSpot = null;
            scheduledDayTick = -1;
            nextTick = -1;
            Messages.Message(messageKey.Translate(), MessageTypeDefOf.NeutralEvent, historical: false);
        }

        // The first game tick after `after` at the scheduled local time of day.
        private int NextAfter(int after)
        {
            int wait = scheduledDayTick - GenLocalDate.DayTick(scheduledSpot.Map);
            if (wait <= 0)
                wait += GenDate.TicksPerDay;
            return after + wait;
        }

        public override void GameComponentTick()
        {
            if (scheduledSpot == null || !TribalGatheringsMod.Active)
                return;
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0 || now < nextTick)
                return;
            CompGatherSpot comp = scheduledSpot.TryGetComp<CompGatherSpot>();
            if (!scheduledSpot.Spawned || scheduledSpot.Faction != Faction.OfPlayer || comp == null || !comp.Active)
            {
                Unschedule("TG_ScheduleCancelled");
                return;
            }
            if (Faction.OfPlayer.def.techLevel > TechLevel.Neolithic)
            {
                Unschedule("TG_ScheduleCancelledTech");
                return;
            }
            if (GatheringCommands.Start(scheduledSpot, null))
                nextTick += GenDate.TicksPerDay;
            else if (now >= nextTick + RetryTicks)
            {
                Messages.Message("TG_ScheduleSkipped".Translate(GatheringCommands.CannotStartReason(scheduledSpot, null)), scheduledSpot, MessageTypeDefOf.NeutralEvent, historical: false);
                nextTick += GenDate.TicksPerDay;
            }
        }

        public override void LoadedGame()
        {
            // The saved time is kept, so a game saved during the hour of retries resumes them. It is
            // recomputed when missing or past that hour, as in a game saved while the mod was inactive.
            int now = Find.TickManager.TicksGame;
            if (scheduledSpot != null && scheduledSpot.Spawned)
            {
                if (nextTick < 0 || now >= nextTick + RetryTicks)
                    nextTick = NextAfter(now);
            }
            else
                scheduledSpot = null;
            // Auto Gathering's schedule refers to a ritual precept, so it is taken over first.
            TakeOverAutoGathering();
            if (TribalGatheringsMod.Active)
                VfeRituals.Remove();
        }

        public override void StartedNewGame()
        {
            if (TribalGatheringsMod.Active)
                VfeRituals.Remove();
        }

        // Takes over VFE Tribals Auto Gathering's schedule, which names a ritual, and clears it there.
        private void TakeOverAutoGathering()
        {
            if (!TribalGatheringsMod.Active)
                return;
            GameComponent other = Current.Game.components.Find(c => c.GetType().FullName == AutoGathering_GameComponentTick_Patch.ComponentType);
            if (other == null)
                return;
            var fields = Traverse.Create(other);
            TargetInfo target = fields.Field("scheduledTarget").GetValue<TargetInfo>();
            int dayTick = fields.Field("scheduledLocalDayTick").GetValue<int>();
            if (!target.HasThing || dayTick < 0)
                return;
            if (scheduledSpot == null && target.Thing.Spawned && target.Thing.TryGetComp<CompGatherSpot>() != null)
            {
                scheduledSpot = target.Thing;
                scheduledDayTick = dayTick;
                nextTick = NextAfter(Find.TickManager.TicksGame);
                Messages.Message("TG_ScheduleTakenOver".Translate(ScheduledHour), scheduledSpot, MessageTypeDefOf.NeutralEvent, historical: false);
            }
            AccessTools.Method(other.GetType(), "ClearSchedule")?.Invoke(other, null);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref lastGatheringTick, "lastGatheringTick", NeverTick);
            Scribe_References.Look(ref scheduledSpot, "scheduledSpot");
            Scribe_Values.Look(ref scheduledDayTick, "scheduledDayTick", -1);
            Scribe_Values.Look(ref nextTick, "nextTick", -1);
        }
    }
}
