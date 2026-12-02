using RimWorld;
using Verse;

namespace TribalGatherings
{
    // The tribal gathering's daily limit, and its daily schedule: a gathering spot and a local
    // time of day at which a tribal gathering starts by itself.
    public class GameComponent_TribalGatherings : GameComponent
    {
        public const int Cooldown = GenDate.TicksPerDay;
        // How long after the scheduled time a blocked gathering is still tried.
        public const int RetryTicks = GenDate.TicksPerHour;
        private const int CheckInterval = 60;

        public int lastGatheringTick = -Cooldown;
        private Thing scheduledSpot;
        private int scheduledDayTick = -1;
        private int nextTick = -1;

        public GameComponent_TribalGatherings(Game game) { }

        public static GameComponent_TribalGatherings Get() => Current.Game.GetComponent<GameComponent_TribalGatherings>();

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
            if (TribalGatheringsMod.Active)
                VfeRituals.Remove();
        }

        public override void StartedNewGame()
        {
            if (TribalGatheringsMod.Active)
                VfeRituals.Remove();
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref lastGatheringTick, "lastGatheringTick", -Cooldown);
            Scribe_References.Look(ref scheduledSpot, "scheduledSpot");
            Scribe_Values.Look(ref scheduledDayTick, "scheduledDayTick", -1);
            Scribe_Values.Look(ref nextTick, "nextTick", -1);
        }
    }
}
