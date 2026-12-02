using RimWorld;
using Verse;

namespace TribalGatherings
{
    // The tribal gathering's daily limit.
    public class GameComponent_TribalGatherings : GameComponent
    {
        public const int Cooldown = GenDate.TicksPerDay;

        public int lastGatheringTick = -Cooldown;

        public GameComponent_TribalGatherings(Game game) { }

        public static GameComponent_TribalGatherings Get() => Current.Game.GetComponent<GameComponent_TribalGatherings>();

        public int CooldownLeft => lastGatheringTick + Cooldown - Find.TickManager.TicksGame;

        public override void LoadedGame()
        {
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
        }
    }
}
