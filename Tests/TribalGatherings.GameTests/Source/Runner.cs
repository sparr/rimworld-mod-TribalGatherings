using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace TribalGatherings.GameTests
{
    // Started with -tgtest=<scenario>,<scenario>... -tgreport=<dir>: runs each scenario
    // (Scenarios.cs) in turn from the main menu, in a new quicktest colony or a loaded save,
    // writes its report (PASS, FAIL, and INFO lines, then DONE) to <dir>/report-<scenario>.txt,
    // and returns to the main menu, then quits after the last. Otherwise does nothing.
    [StaticConstructorOnStartup]
    public static class Tests
    {
        public static string Scenario;
        private static readonly Queue<string> Queue = new Queue<string>();
        private static readonly string ReportDir;
        private static readonly List<string> Report = new List<string>();
        public static int Failed;
        // LogSeen's count when the current scenario began.
        public static int ScenarioStart;
        private static int lastEnd;
        // Scenarios set the player faction's tech level on its def, which outlives the game.
        private static TechLevel playerTech;

        // Every log message from mod loading on, which the game's own queue caps at 1,000.
        public static List<LogMessage> LogSeen
        {
            get
            {
                // On 1.7, messages logged off the main thread (an asynchronous load) reach the
                // queue only when its messages are read on the main thread.
                _ = Log.Messages;
                return seen;
            }
        }
        private static readonly List<LogMessage> seen = new List<LogMessage>();
        private static bool capturing;

        static Tests()
        {
            if (!GenCommandLine.TryGetCommandLineArg("tgtest", out string list))
                return;
            GenCommandLine.TryGetCommandLineArg("tgreport", out ReportDir);
            foreach (string s in list.Split(','))
                Queue.Enqueue(s);
            playerTech = FactionDefOf.PlayerColony.techLevel;
            seen.AddRange(Log.Messages);
            capturing = true;
            var harmony = new Harmony("sparr.tribalgatherings.gametests");
            harmony.Patch(
                AccessTools.Method(typeof(LogMessageQueue), nameof(LogMessageQueue.Enqueue), new[] { typeof(LogMessage), typeof(bool).MakeByRefType() }),
                postfix: new HarmonyMethod(typeof(Tests), nameof(Captured)));
            harmony.Patch(AccessTools.Method(typeof(Root_Entry), nameof(Root_Entry.Update)), postfix: new HarmonyMethod(typeof(Tests), nameof(AtMainMenu)));
        }

        private static void Captured(LogMessage msg)
        {
            if (capturing && !seen.Contains(msg))
                seen.Add(msg);
        }

        // Starts the next scenario once the main menu is up with nothing loading.
        private static void AtMainMenu()
        {
            if (Scenario != null || Queue.Count == 0 || LongEventHandler.AnyEventNowOrWaiting || Current.Game != null)
                return;
            Scenario = Queue.Dequeue();
            Report.Clear();
            Failed = 0;
            Runner.Reset();
            FactionDefOf.PlayerColony.techLevel = playerTech;
            Info($"RimWorld {VersionControl.CurrentVersionStringWithRev}, scenario {Scenario}, mods: {string.Join(", ", LoadedModManager.RunningModsListForReading.Select(m => m.PackageId))}");
            List<LogMessage> before = Errors(lastEnd);
            Check(lastEnd == 0 ? "no errors while loading the mods" : "no errors returning to the main menu", before.Count == 0, Describe(before));
            ScenarioStart = LogSeen.Count;
            string save = Scenarios.SaveToLoad(Scenario);
            if (save != null)
            {
                Info($"loading {save}");
                GameDataSaveLoader.LoadGame(save);
            }
            else
                LongEventHandler.QueueLongEvent(() =>
                {
                    Root_Play.SetupForQuickTestPlay();
                    PageUtility.InitGameStart();
                }, "GeneratingMap", doAsynchronously: true, GameAndMapInitExceptionHandlers.ErrorWhileGeneratingMap);
        }

        public static List<LogMessage> Errors(int since) => LogSeen.Skip(since).Where(m => m.type == LogMessageType.Error).ToList();

        public static List<LogMessage> Messages(int since, LogMessageType type, string text) => LogSeen.Skip(since).Where(m => m.type == type && m.text.Contains(text)).ToList();

        public static string Describe(List<LogMessage> errors)
        {
            return errors.Count == 0 ? "" : $"{errors.Count} errors, first: {errors[0].text.Split('\n')[0]}";
        }

        public static void Check(string name, bool passed, string message = "")
        {
            if (!passed) Failed++;
            Add((passed ? "PASS " : "FAIL ") + name + (passed || message.NullOrEmpty() ? "" : ": " + message));
        }

        public static void Info(string text) => Add("INFO " + text.Replace("\n", " "));

        private static void Add(string line)
        {
            Report.Add(line);
            Log.Message("[TGTest] " + line);
        }

        // Ends the current scenario: writes its report, then goes on to the next or quits.
        public static void Finish(string by)
        {
            if (Scenario == null) return;
            Add($"DONE {by}, {Failed} failed");
            if (ReportDir != null)
                File.WriteAllLines(Path.Combine(ReportDir, $"report-{Scenario}.txt"), Report);
            Scenario = null;
            lastEnd = LogSeen.Count;
            if (Queue.Count > 0)
                GenScene.GoToMainMenu();
            else
                Application.Quit();
        }
    }

    // A step of a scenario waits until a condition holds, failing the scenario after a timeout.
    public class Wait
    {
        public readonly string What;
        public readonly Func<bool> Until;
        public readonly int Timeout;

        public Wait(string what, Func<bool> until, int timeout)
        {
            What = what;
            Until = until;
            Timeout = timeout;
        }

        public static Wait Ticks(int ticks)
        {
            int end = Find.TickManager.TicksGame + ticks;
            return new Wait($"{ticks} ticks", () => Find.TickManager.TicksGame >= end, ticks + 1);
        }
    }

    // Drives the current scenario from game ticks. A scenario survives saving and loading, which
    // make a new instance of this component.
    public class Runner : GameComponent
    {
        private static IEnumerator<Wait> script;
        private static Wait waiting;
        private static int waitStart;
        public static bool Loaded;

        public Runner(Game game) { }

        public static void Reset()
        {
            script = null;
            waiting = null;
        }

        public override void LoadedGame() => Loaded = true;

        public override void GameComponentTick()
        {
            if (Tests.Scenario == null)
                return;
            if (Find.TickManager.CurTimeSpeed != TimeSpeed.Ultrafast)
                Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
            int now = Find.TickManager.TicksGame;
            try
            {
                if (script == null)
                {
                    // A loading scenario checks the errors from loading itself.
                    if (Scenarios.SaveToLoad(Tests.Scenario) == null)
                    {
                        List<LogMessage> start = Tests.Errors(Tests.ScenarioStart);
                        if (Reach.TribalGatheringsLoaded)
                            Tests.Check("no errors starting the game", start.Count == 0, Tests.Describe(start));
                        else
                            // VFE Tribals logs an error about ritual obligations without Ideology.
                            Tests.Info($"without TribalGatherings, errors starting the game: {start.Count} {Tests.Describe(start)}");
                    }
                    script = Scenarios.Get(Tests.Scenario);
                    if (script == null)
                    {
                        Tests.Check("scenario exists", false, Tests.Scenario);
                        Tests.Finish("unknown scenario");
                        return;
                    }
                }
                if (waiting != null)
                {
                    if (!waiting.Until())
                    {
                        if (now - waitStart > waiting.Timeout)
                        {
                            Tests.Check("waiting for " + waiting.What, false, $"timed out after {waiting.Timeout} ticks");
                            Tests.Finish("timeout");
                        }
                        return;
                    }
                    waiting = null;
                }
                if (script.MoveNext())
                {
                    waiting = script.Current;
                    waitStart = now;
                }
                else
                    Tests.Finish("end of scenario");
            }
            catch (Exception e)
            {
                Tests.Check("no exception in the scenario", false, e.ToString().Replace("\n", " | "));
                Tests.Finish("exception");
            }
        }
    }

    // Reaching TribalGatherings, VFE Tribals, and Auto Gathering by name, so this mod loads without them.
    public static class Reach
    {
        public static Type Type(string name) => GenTypes.GetTypeInAnyAssembly(name);

        public static bool TribalGatheringsLoaded => Type("TribalGatherings.GameComponent_TribalGatherings") != null;

        public static GameComponent Component(string typeName) => Current.Game.components.Find(c => c.GetType().Name == typeName);

        public static Traverse Mine => Traverse.Create(Component("GameComponent_TribalGatherings"));

        public static Map CurMap => Find.CurrentMap;

        public static Thing Spot => CurMap.listerThings.ThingsOfDef(ThingDefOf.PartySpot).FirstOrFallback();

        public static List<Command_Action> Commands(Thing spot) => spot.GetGizmos().OfType<Command_Action>().ToList();

        public static string GatheringLabel => "TG_GatheringLabel".Translate().ToString();

        public static string AdvanceLabel(TechLevel to) => "TG_AdvanceLabel".Translate(to.ToStringHuman()).ToString();

        public static Command_Action Command(Thing spot, string label) => Commands(spot).FirstOrDefault(c => c.defaultLabel == label);

        public static string Describe(Command_Action c) => c == null ? "missing" : c.Disabled ? "disabled: " + c.disabledReason : "enabled";

        public static Lord Gathering => CurMap.lordManager.lords.FirstOrDefault(l => l.LordJob.GetType().Name == "LordJob_TribalGathering");

        public static int VfeRituals => Find.IdeoManager.IdeosListForReading.Sum(i => i.PreceptsListForReading.Count(p => p is Precept_Ritual && p.def.defName.StartsWith("VFET_")));

        public static float TotalResearch => DefDatabase<ResearchProjectDef>.AllDefsListForReading.Sum(d => Find.ResearchManager.GetProgress(d));

        public static bool ProgressionLoaded => Type("ProgressionCore.ProgressionCoreSettings") != null;

        public static void PlantVfeRituals()
        {
            foreach (PreceptDef d in DefDatabase<PreceptDef>.AllDefsListForReading.Where(d => d.preceptClass == typeof(Precept_Ritual) && d.defName.StartsWith("VFET_")))
                if (!Faction.OfPlayer.ideos.PrimaryIdeo.PreceptsListForReading.Any(p => p.def == d))
                    Faction.OfPlayer.ideos.PrimaryIdeo.AddPrecept(PreceptMaker.MakePrecept(d), init: true, null, d.ritualPatternBase);
        }

        public static string[] OutcomeLetterLabels => new[] { "Ineffective", "Uninspiring", "Encouraging", "Inspiring" }
            .Select(o => "TG_OutcomeLetterLabel".Translate(("TG_Outcome_" + o).Translate()).CapitalizeFirst().ToString()).ToArray();

        public static List<Letter> LettersSince(int count) => Find.LetterStack.LettersListForReading.Skip(count).ToList();
    }
}
