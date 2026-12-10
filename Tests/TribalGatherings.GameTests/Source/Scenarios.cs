using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using UnityEngine;
using Verse.AI;
using Verse.AI.Group;
using static TribalGatherings.GameTests.Reach;
using static TribalGatherings.GameTests.Tests;

namespace TribalGatherings.GameTests
{
    // Each scenario runs in a new quicktest colony or, for load-*, in a save an earlier scenario
    // made in the same data folder, perhaps in an earlier launch with other mods.
    public static class Scenarios
    {
        private const int GatheringTimeout = 12000;
        private const string OldSave = "tg-without";
        private const string NewSave = "tg-with-idle";
        private const string BusySave = "tg-with-busy";

        public static string SaveToLoad(string scenario)
        {
            if (scenario == "load-into") return OldSave;
            if (scenario == "load-without") return NewSave;
            if (scenario == "load-without-busy") return BusySave;
            return null;
        }

        public static IEnumerator<Wait> Get(string scenario)
        {
            switch (scenario)
            {
                case "gathering": return RunGathering("");
                case "solo": return RunGathering("solo");
                case "prioritized": return RunGathering("prioritized");
                case "advance": return Advance();
                case "early": return EndedEarly();
                case "multi": return Multi();
                case "joiner": return Joiner();
                case "faster": return Faster();
                case "dialog": return ResearchDialog();
                case "area": return AllowedArea();
                case "rightclick": return RightClickDisabled();
                case "schedule": return Schedule();
                case "schedule-auto": return ScheduleAuto();
                case "reload": return Reload();
                case "save-without": return SaveWithout();
                case "load-into": return LoadInto();
                case "save-with": return SaveWith(true);
                case "save-with-idle": return SaveWith(false);
                case "load-without": return LoadWithout(false);
                case "load-without-busy": return LoadWithout(true);
            }
            return null;
        }

        // A quicktest colony has no gathering spot, so one is placed near the colonists.
        private static Thing Setup(TechLevel tech)
        {
            Thing spot = Spot ?? PlaceSpot();
            spot.TryGetComp<CompGatherSpot>().Active = true;
            // Colonists awake, fed, rested, and free at any hour, so any of them can organize.
            foreach (Pawn pawn in CurMap.mapPawns.FreeColonistsSpawned)
            {
                foreach (Need need in pawn.needs.AllNeeds)
                    need.CurLevelPercentage = 1f;
                if (pawn.timetable != null)
                    for (int hour = 0; hour < GenDate.HoursPerDay; hour++)
                        pawn.timetable.SetAssignment(hour, TimeAssignmentDefOf.Anything);
                if (pawn.InBed())
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
            Faction.OfPlayer.def.techLevel = tech;
            // VFE Tribals keeps the tribe's tech level in its game component, which is saved.
            Traverse.Create(Component("GameComponent_Tribals")).Field("playerTechLevel").SetValue(tech);
            // A quicktest colony has the Industrial research done; a tribe starts with none.
            Find.ResearchManager.ResetAllProgress();
            return spot;
        }

        // A party spot near the first colonist.
        private static Thing PlaceSpot()
        {
            Map map = CurMap;
            IntVec3 near = map.mapPawns.FreeColonistsSpawned.First().Position;
            CellFinder.TryFindRandomCellNear(near, map, 10, c => c.Standable(map) && c.GetFirstBuilding(map) == null && c.GetFirstItem(map) == null && !c.Roofed(map), out IntVec3 at);
            Thing spot = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.PartySpot), at, map);
            spot.SetFaction(Faction.OfPlayer);
            return spot;
        }

        private static int Gatherings => CurMap.lordManager.lords.Count(l => l.LordJob.GetType().Name == "LordJob_TribalGathering");

        private static Dictionary<ResearchProjectDef, float> Progress =>
            (Dictionary<ResearchProjectDef, float>)AccessTools.Field(typeof(ResearchManager), "progress").GetValue(Find.ResearchManager);

        // Presses the tribal gathering command and follows the gathering to its outcome.
        private static IEnumerator<Wait> RunGathering(string mode)
        {
            yield return Wait.Ticks(200);
            Thing spot = Setup(TechLevel.Neolithic);
            Map map = CurMap;
            Check("no VFE ritual precepts in a new game", VfeRituals == 0, $"{VfeRituals}");
            if (mode == "solo")
                foreach (Pawn extra in map.mapPawns.FreeColonistsSpawned.Skip(1).ToList())
                    extra.Destroy();
            Pawn cooker = null;
            if (mode == "prioritized")
            {
                // One colonist who can cook, with a prioritized order to cook at a fueled campfire
                // near the spot that has a bill and raw food beside it, as "Prioritize" gives.
                WorkGiverDef cook = DefDatabase<WorkGiverDef>.GetNamed("DoBillsCookCampfire");
                ThingDef food = DefDatabase<ThingDef>.GetNamed("RawPotatoes");
                cooker = map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p => !p.WorkTypeIsDisabled(cook.workType));
                foreach (Pawn extra in map.mapPawns.FreeColonistsSpawned.Where(p => p != cooker).ToList())
                    extra.Destroy();
                RecipeDef recipe = ThingDefOf.Campfire.AllRecipes.FirstOrDefault(r => r.AvailableNow && r.ingredients.Count > 0 && r.ingredients.All(i => i.filter.Allows(food)));
                IntVec3 at = IntVec3.Invalid;
                bool found = cooker != null && recipe != null && CellFinder.TryFindRandomCellNear(spot.Position, map, 8, c => c.Standable(map) && c.GetFirstBuilding(map) == null && c.DistanceTo(spot.Position) >= 5 && (c + IntVec3.East).Standable(map) && (c + IntVec3.East).GetFirstItem(map) == null, out at);
                Check("prioritized: cook, recipe, and campfire cell", found, $"cook {cooker != null}, recipe {recipe?.defName}");
                if (!found) yield break;
                var fire = (Building_WorkTable)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Campfire), at, map);
                fire.SetFaction(Faction.OfPlayer);
                fire.TryGetComp<CompRefuelable>()?.Refuel(1000f);
                fire.BillStack.AddBill(recipe.MakeNewBill());
                Thing potatoes = ThingMaker.MakeThing(food);
                potatoes.stackCount = food.stackLimit;
                GenSpawn.Spawn(potatoes, at + IntVec3.East, map);
                cooker.workSettings?.SetPriority(cook.workType, 1);
                cooker.mindState.priorityWork.Set(at, cook);
                Check("prioritized: the order is set", cooker.mindState.priorityWork.IsPrioritized);
            }

            ResearchProjectDef selected = null;
            int pool = 0;
            if (mode == "")
            {
                selected = DefDatabase<ResearchProjectDef>.AllDefsListForReading.FirstOrDefault(d => d.CanStartNow && d.techLevel == TechLevel.Animal);
                Find.ResearchManager.SetCurrentProject(selected);
                pool = DefDatabase<ResearchProjectDef>.AllDefsListForReading.Count(d => d.CanStartNow && d.techLevel == TechLevel.Animal);
                Info($"selected project {selected?.defName}, {pool} startable Animal projects, Progression {ProgressionLoaded}");
                var alert = new Alert_NeedResearchBench();
                bool bench = map.listerBuildings.ColonistsHaveResearchBench();
                Check("bench alert hidden for a Neolithic tribe with a gathering spot", bench || !alert.GetReport().active);
                Faction.OfPlayer.def.techLevel = TechLevel.Industrial;
                Check("bench alert shown for an Industrial colony", bench || alert.GetReport().active);
                Faction.OfPlayer.def.techLevel = TechLevel.Neolithic;
            }
            float selectedBefore = selected == null ? 0f : Find.ResearchManager.GetProgress(selected);

            Command_Action command = Command(spot, GatheringLabel);
            Check("tribal gathering command is enabled", command != null && !command.Disabled, Describe(command));
            if (command == null || command.Disabled) yield break;
            int errors = LogSeen.Count;
            float research = TotalResearch;
            int letters = Find.LetterStack.LettersListForReading.Count;
            command.action();
            Check("pressing it starts a gathering", Gathering != null);
            Command_Action again = Command(spot, GatheringLabel);
            Check("the command is disabled once started", again != null && again.Disabled, Describe(again));
            if (cooker != null)
                Check("prioritized: the organizer's order is cleared", !cooker.mindState.priorityWork.IsPrioritized);
            yield return new Wait("the gathering to end", () => Gathering == null, GatheringTimeout);

            List<Letter> outcome = LettersSince(letters).Where(l => OutcomeLetterLabels.Contains(l.Label.ToString())).ToList();
            Check("an outcome letter", outcome.Count == 1, string.Join(", ", LettersSince(letters).Select(l => l.Label.ToString())));
            foreach (Letter l in outcome)
                Info("letter: " + l.Label + ": " + (l is ChoiceLetter c ? c.Text.ToString() : ""));
            float gained = TotalResearch - research;
            Check("research gained", gained > 0, $"{gained}");
            if (selected != null)
            {
                float toSelected = Find.ResearchManager.GetProgress(selected) - selectedBefore;
                Info($"research {gained:F0}, to the selected project {toSelected:F0}");
                if (ProgressionLoaded || pool == 1)
                    Check(pool == 1 ? "the only startable project gets every point" : "Progression: all points to the selected project", Mathf.Approximately(toSelected, gained) || selected.IsFinished, $"{toSelected} of {gained}");
                else
                    Check("about half to the selected project", selected.IsFinished || (toSelected >= gained / 2 - 1 && toSelected < gained), $"{toSelected} of {gained}");
            }
            List<Thought_Memory> memories = map.mapPawns.FreeColonistsSpawned.SelectMany(p => p.needs.mood.thoughts.memories.Memories)
                .Where(m => m.def.defName.StartsWith("VFET_") && m.def.defName != "VFET_PreceptBase").ToList();
            Info("memories: " + string.Join(", ", memories.Select(m => $"{m.def.defName} {m.MoodOffset():F1} ({m.GetType().Name})")));
            Check("attendees got a gathering memory", memories.Count > 0);
            Check("memories are plain Thought_Memory", memories.All(m => m.GetType() == typeof(Thought_Memory)));
            Check("no VFE ritual precepts", VfeRituals == 0, $"{VfeRituals}");
            Command_Action after = Command(spot, GatheringLabel);
            Check("cooldown after the gathering", after != null && after.Disabled, Describe(after));
            List<LogMessage> e = Errors(errors);
            Check("no errors during the gathering", e.Count == 0, Tests.Describe(e));
        }

        // Research that finishes one project, then several at once, opens no completion dialog,
        // as in VFE Tribals' ritual.
        private static IEnumerator<Wait> ResearchDialog()
        {
            yield return Wait.Ticks(200);
            Setup(TechLevel.Neolithic);
            // With every Animal project done, the points go to the startable Neolithic ones.
            foreach (ResearchProjectDef d in DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(d => d.techLevel == TechLevel.Animal && !d.IsFinished).ToList())
                Find.ResearchManager.FinishProject(d, doCompletionDialog: false, null, doCompletionLetter: false);
            List<ResearchProjectDef> pool = DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(d => d.CanStartNow && d.techLevel == TechLevel.Neolithic).ToList();
            Info($"{pool.Count} startable Neolithic projects: {string.Join(", ", pool.Select(d => d.defName))}");
            Check("several startable Neolithic projects", pool.Count > 1, $"{pool.Count}");
            if (pool.Count < 2) yield break;
            var give = AccessTools.Method(Type("TribalGatherings.GatheringOutcome"), "GiveResearch");
            int errors = LogSeen.Count;
            foreach (bool several in new[] { false, true })
            {
                Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), doCloseSound: false);
                List<ResearchProjectDef> near = several ? pool : pool.Take(1).ToList();
                foreach (ResearchProjectDef d in near)
                    Progress[d] = d.Cost - 1f;
                // Every share is at least a fifth of the points over the pool's size.
                give.Invoke(null, new object[] { 10 * pool.Count });
                string name = several ? "several" : "one";
                Check($"{name}: the projects are finished", near.All(d => d.IsFinished), string.Join(", ", near.Where(d => !d.IsFinished).Select(d => d.defName)));
                int dialogs = Find.WindowStack.Windows.OfType<Dialog_NodeTree>().Count();
                Check($"{name}: no completion dialog", dialogs == 0, $"{dialogs}");
                // The others are back where they were for the next round.
                foreach (ResearchProjectDef d in pool.Where(d => !near.Contains(d)))
                    Progress[d] = 0f;
            }
            // Research finished outside a gathering still opens vanilla's dialog.
            Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), doCloseSound: false);
            ResearchProjectDef other = DefDatabase<ResearchProjectDef>.AllDefsListForReading.FirstOrDefault(d => d.CanStartNow && !d.IsFinished);
            if (other != null)
            {
                Find.ResearchManager.AddProgress(other, other.Cost);
                Check($"elsewhere: {other.defName} finished with its dialog", other.IsFinished && Find.WindowStack.IsOpen<Dialog_NodeTree>());
            }
            Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), doCloseSound: false);
            List<LogMessage> e = Errors(errors);
            Check("no errors", e.Count == 0, Tests.Describe(e));
        }

        private static IEnumerator<Wait> Advance()
        {
            yield return Wait.Ticks(200);
            Thing spot = Setup(TechLevel.Animal);
            List<ResearchProjectDef> animal = DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(d => d.techLevel == TechLevel.Animal && d.techprintCount == 0).ToList();
            foreach (ResearchProjectDef d in animal.Where(d => !d.IsFinished).ToList())
                Find.ResearchManager.FinishProject(d, doCompletionDialog: false, null, doCompletionLetter: false);
            // Unfinish one project nothing else needs, so it can be started again.
            ResearchProjectDef left = animal.FirstOrDefault(d => !animal.Any(o => o.prerequisites != null && o.prerequisites.Contains(d)));
            Check("an Animal project to leave unfinished", left != null, $"{animal.Count} projects");
            if (left == null) yield break;
            Progress[left] = 0f;
            string label = AdvanceLabel(TechLevel.Neolithic);
            Command_Action command = Command(spot, label);
            Info($"with {left.defName} unfinished: {Describe(command)}; Progression {ProgressionLoaded}");
            if (!ProgressionLoaded)
                Check("advancing needs every startable project", command != null && command.Disabled && command.disabledReason == "TG_ResearchReason".Translate().ToString(), Describe(command));
            Find.ResearchManager.FinishProject(left, doCompletionDialog: false, null, doCompletionLetter: false);
            command = Command(spot, label);
            Check("advance command is enabled once the research is done", command != null && !command.Disabled, Describe(command));
            if (command == null || command.Disabled) yield break;
            string before = DefDatabase<RitualOutcomeEffectDef>.GetNamedSilentFail("VFET_AdvanceToNeolithic_Outcome")?.description;
            Check("the description is VFE Tribals' text from before advancing", before != null && command.Desc.Contains(before), command.Desc);

            GameComponent tribals = Component("GameComponent_Tribals");
            int points = Traverse.Create(tribals).Field("availableCornerstonePoints").GetValue<int>();
            Def era = GenDefDatabase.GetAllDefsInDatabaseForDef(Type("VFETribals.EraAdvancementDef"))
                .FirstOrDefault(d => Traverse.Create(d).Field("newTechLevel").GetValue<TechLevel>() == TechLevel.Neolithic);
            Info($"era {era?.defName}");
            int eraPoints = era == null ? 0 : Traverse.Create(era).Field("cornerstonePoint").GetValue<int>();
            int errors = LogSeen.Count;
            int letters = Find.LetterStack.LettersListForReading.Count;
            command.action();
            Check("pressing it starts a gathering", Gathering != null);
            // As another selected spot's command would be, in the same click.
            command.action();
            Check("pressing it again starts nothing", Gatherings == 1, $"{Gatherings}");
            yield return new Wait("the advancement to end", () => Gathering == null, GatheringTimeout);
            Check("tech level is Neolithic", Faction.OfPlayer.def.techLevel == TechLevel.Neolithic, $"{Faction.OfPlayer.def.techLevel}");
            Check("VFE Tribals' tech level is Neolithic", Traverse.Create(tribals).Field("playerTechLevel").GetValue<TechLevel>() == TechLevel.Neolithic);
            int pointsNow = Traverse.Create(tribals).Field("availableCornerstonePoints").GetValue<int>();
            Check("cornerstone point gained", pointsNow == points + eraPoints, $"{points} -> {pointsNow}, era gives {eraPoints}");
            List<Letter> got = LettersSince(letters);
            Check("an era letter", era != null && got.Any(l => l.Label.ToString() == era.LabelCap.ToString()), string.Join(", ", got.Select(l => l.Label.ToString())));
            Check("next: tribal gathering and advance to Medieval", Command(spot, GatheringLabel) != null && Command(spot, AdvanceLabel(TechLevel.Medieval)) != null,
                string.Join(", ", Commands(spot).Select(c => c.defaultLabel)));
            List<LogMessage> e = Errors(errors);
            Check("no errors during the advancement", e.Count == 0, Tests.Describe(e));
        }

        // Ending early, as VFE Tribals' rituals do: during the opening it is called off with no
        // outcome; after it, the outcome comes, scaled by the share that ran. Each says why.
        private static IEnumerator<Wait> EndedEarly()
        {
            yield return Wait.Ticks(200);
            Thing spot = Setup(TechLevel.Neolithic);
            int errors = LogSeen.Count;
            Command_Action command = Command(spot, GatheringLabel);
            Check("tribal gathering command is enabled", command != null && !command.Disabled, Describe(command));
            if (command == null || command.Disabled) yield break;
            int letters = Find.LetterStack.LettersListForReading.Count;
            command.action();
            Lord lord = Gathering;
            yield return Wait.Ticks(300);
            Pawn organizer = ((LordJob_Joinable_Gathering)lord.LordJob).Organizer;
            organizer.drafter.Drafted = true;
            yield return new Wait("the gathering to be called off", () => Gathering == null, 300);
            List<Letter> got = LettersSince(letters);
            Check("during the opening: no outcome", !got.Any(l => OutcomeLetterLabels.Contains(l.Label.ToString())), string.Join(", ", got.Select(l => l.Label.ToString())));
            string reason = Traverse.Create(lord.LordJob).Field("endReason").GetValue<string>();
            string want = "TG_ReasonOrganizerDrafted".Translate(organizer.LabelShort).ToString();
            Check("the reason: the organizer was drafted", reason == want, reason ?? "none");
            organizer.drafter.Drafted = false;

            Mine.Field("lastGatheringTick").SetValue(-GenDate.TicksPerDay * 2);
            command = Command(spot, GatheringLabel);
            Check("the command is enabled again", command != null && !command.Disabled, Describe(command));
            if (command == null || command.Disabled) yield break;
            letters = Find.LetterStack.LettersListForReading.Count;
            command.action();
            lord = Gathering;
            yield return new Wait("the opening to end", () => lord.CurLordToil is LordToil_Party, 3000);
            yield return Wait.Ticks(2500);
            organizer = ((LordJob_Joinable_Gathering)lord.LordJob).Organizer;
            organizer.Kill(null);
            yield return new Wait("the gathering to end", () => Gathering == null, 300);
            got = LettersSince(letters);
            Letter outcome = got.FirstOrDefault(l => OutcomeLetterLabels.Contains(l.Label.ToString()));
            string text = outcome is ChoiceLetter c ? c.Text.ToString() : "";
            Info("letter: " + text);
            Check("after the opening: an outcome", outcome != null, string.Join(", ", got.Select(l => l.Label.ToString())));
            Check("scaled for ending early", text.Contains("for ending early"), text);
            want = "TG_ReasonKilled".Translate(organizer.LabelShort).ToString();
            Check("the letter gives the reason: the organizer was killed", text.Contains("(" + want + ")"), text);
            List<LogMessage> e = Errors(errors);
            Check("no errors", e.Count == 0, Tests.Describe(e));
        }

        // Two spots selected: one click runs both spots' commands, the others in the group first
        // (GizmoGridDrawer), and only one gathering starts. Then VFE Tribals' wild man and farm
        // animals outcomes.
        private static IEnumerator<Wait> Multi()
        {
            yield return Wait.Ticks(200);
            Thing spot = Setup(TechLevel.Neolithic);
            Thing second = PlaceSpot();
            second.TryGetComp<CompGatherSpot>().Active = true;
            Map map = CurMap;
            int errors = LogSeen.Count;
            Command_Action first = Command(spot, GatheringLabel);
            Command_Action other = Command(second, GatheringLabel);
            Check("both spots' commands are enabled", first != null && !first.Disabled && other != null && !other.Disabled, $"{Describe(first)}; {Describe(other)}");
            if (first == null || first.Disabled || other == null || other.Disabled) yield break;
            int letters = Find.LetterStack.LettersListForReading.Count;
            other.action();
            first.action();
            Check("one gathering for two spots", Gatherings == 1, $"{Gatherings}");
            yield return new Wait("the gathering to end", () => Gathering == null, GatheringTimeout);
            int outcomes = LettersSince(letters).Count(l => OutcomeLetterLabels.Contains(l.Label.ToString()));
            Check("one outcome letter", outcomes == 1, $"{outcomes}");

            letters = Find.LetterStack.LettersListForReading.Count;
            var man = (Pawn)AccessTools.Method(Type("TribalGatherings.GatheringOutcome"), "WildManJoins").Invoke(null, new object[] { map });
            Check("a wild man joins the colony", man != null && man.Spawned && man.Faction == Faction.OfPlayer && man.kindDef.defName == "VFET_Wildperson",
                man == null ? "none" : $"{man.kindDef.defName}, faction {man.Faction}, spawned {man.Spawned}");
            Check("with VFE Tribals' letter", LettersSince(letters).Any(l => l.Label.ToString() == "VFET_WildmanLetterLabel".Translate().ToString()),
                string.Join(", ", LettersSince(letters).Select(l => l.Label.ToString())));

            letters = Find.LetterStack.LettersListForReading.Count;
            int animals = map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Count(p => p.RaceProps.Animal);
            bool wandered = (bool)AccessTools.Method(Type("TribalGatherings.GatheringOutcome"), "FarmAnimalsWanderIn").Invoke(null, new object[] { map });
            int animalsNow = map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Count(p => p.RaceProps.Animal);
            Check("farm animals join the colony", wandered && animalsNow > animals, $"{wandered}, {animals} -> {animalsNow} animals");
            Check("with VFE Tribals' letter too", LettersSince(letters).Any(l => l.Label.ToString() == "VFET_AnimalsLetterLabel".Translate().ToString()),
                string.Join(", ", LettersSince(letters).Select(l => l.Label.ToString())));
            List<LogMessage> e = Errors(errors);
            Check("no errors", e.Count == 0, Tests.Describe(e));
        }

        // With Progression: Core, its setting for it (on by default) asks before a wild man joins,
        // as it does for VFE Tribals' ritual (GatheringJoinerPrompt): accepted, he walks in with VFE
        // Tribals' letter; rejected, he is discarded. With the setting off, he joins at once.
        private static IEnumerator<Wait> Joiner()
        {
            yield return Wait.Ticks(200);
            Setup(TechLevel.Neolithic);
            Map map = CurMap;
            int errors = LogSeen.Count;
            Check("Progression: Core is loaded", ProgressionLoaded);
            if (!ProgressionLoaded) yield break;
            var setting = AccessTools.Field(Type("ProgressionCore.ProgressionCoreSettings"), "promptForGatheringJoiners");
            var join = AccessTools.Method(Type("TribalGatherings.GatheringOutcome"), "WildManJoins");
            string wildLetter = "VFET_WildmanLetterLabel".Translate().ToString();
            string title = "GatheringJoinerPromptTitle".Translate().ToString();
            Dialog_MessageBox Prompt() => Find.WindowStack.Windows.OfType<Dialog_MessageBox>().FirstOrDefault(d => d.title == title);
            bool oldSetting = (bool)setting.GetValue(null);
            try
            {
                setting.SetValue(null, true);
                foreach (bool accept in new[] { true, false })
                {
                    string step = accept ? "accepted" : "rejected";
                    int letters = Find.LetterStack.LettersListForReading.Count;
                    var man = (Pawn)join.Invoke(null, new object[] { map });
                    Dialog_MessageBox prompt = Prompt();
                    Check($"{step}: a prompt opens", prompt != null, man == null ? "no pawn" : $"spawned {man.Spawned}");
                    Check($"{step}: he waits for it", man != null && !man.Spawned, man == null ? "no pawn" : $"spawned {man.Spawned}");
                    Check($"{step}: no letter yet", !LettersSince(letters).Any(l => l.Label.ToString() == wildLetter),
                        string.Join(", ", LettersSince(letters).Select(l => l.Label.ToString())));
                    if (prompt == null || man == null)
                    {
                        if (man != null && man.Spawned) man.Destroy();
                        continue;
                    }
                    (accept ? prompt.buttonAAction : prompt.buttonBAction)();
                    Find.WindowStack.TryRemove(prompt, doCloseSound: false);
                    if (accept)
                    {
                        Check("accepted: he joins the colony", man.Spawned && man.Map == map && man.Faction == Faction.OfPlayer, $"spawned {man.Spawned}, faction {man.Faction}");
                        Check("accepted: with VFE Tribals' letter", LettersSince(letters).Count(l => l.Label.ToString() == wildLetter) == 1,
                            string.Join(", ", LettersSince(letters).Select(l => l.Label.ToString())));
                    }
                    else
                    {
                        Check("rejected: he is discarded", !man.Spawned && man.Discarded, $"spawned {man.Spawned}, discarded {man.Discarded}");
                        Check("rejected: no letter", !LettersSince(letters).Any(l => l.Label.ToString() == wildLetter),
                            string.Join(", ", LettersSince(letters).Select(l => l.Label.ToString())));
                    }
                }

                setting.SetValue(null, false);
                int before = Find.LetterStack.LettersListForReading.Count;
                var direct = (Pawn)join.Invoke(null, new object[] { map });
                Check("setting off: no prompt", Prompt() == null);
                Check("setting off: he joins at once", direct != null && direct.Spawned && direct.Faction == Faction.OfPlayer,
                    direct == null ? "none" : $"spawned {direct.Spawned}");
                Check("setting off: with VFE Tribals' letter", LettersSince(before).Count(l => l.Label.ToString() == wildLetter) == 1,
                    string.Join(", ", LettersSince(before).Select(l => l.Label.ToString())));
            }
            finally
            {
                setting.SetValue(null, oldSetting);
                Dialog_MessageBox left = Prompt();
                if (left != null) Find.WindowStack.TryRemove(left, doCloseSound: false);
            }
            List<LogMessage> e = Errors(errors);
            Check("no errors", e.Count == 0, Tests.Describe(e));
        }

        // With Progression: Core, its faster gatherings setting (on by default) halves VFE Tribals'
        // ritual duration and cooldown defs, which a gathering reads; era advancements keep theirs.
        // Turned off in its settings (WriteSettings reapplies it), both are back to VFE's.
        private static IEnumerator<Wait> Faster()
        {
            yield return Wait.Ticks(200);
            Thing spot = Setup(TechLevel.Neolithic);
            int errors = LogSeen.Count;
            Check("Progression: Core is loaded", ProgressionLoaded);
            if (!ProgressionLoaded) yield break;
            var setting = AccessTools.Field(Type("ProgressionCore.ProgressionCoreSettings"), "fasterTribalGatherings");
            var apply = AccessTools.Method(Type("ProgressionCore.TribalGatheringTuning"), "Apply");
            var durationFor = AccessTools.Method(Type("TribalGatherings.LordJob_TribalGathering"), "DurationFor");
            var cooldown = AccessTools.Property(Type("TribalGatherings.GameComponent_TribalGatherings"), "Cooldown");
            Def era = GenDefDatabase.GetAllDefsInDatabaseForDef(Type("VFETribals.EraAdvancementDef"))
                .FirstOrDefault(d => Traverse.Create(d).Field("newTechLevel").GetValue<TechLevel>() == TechLevel.Neolithic);
            int Duration(Def e) => (int)durationFor.Invoke(null, new object[] { e });
            int Cooldown() => (int)cooldown.GetValue(null);
            bool oldSetting = (bool)setting.GetValue(null);
            Check("the setting is on by default", oldSetting);
            // A wild man from an outcome would open Progression's prompt, which pauses the game
            // (the joiner test covers it).
            var prompt = AccessTools.Field(Type("ProgressionCore.ProgressionCoreSettings"), "promptForGatheringJoiners");
            bool oldPrompt = (bool)prompt.GetValue(null);
            prompt.SetValue(null, false);
            try
            {
                setting.SetValue(null, true);
                apply.Invoke(null, null);
                Check("on: half the duration and cooldown", Duration(null) == 3750 && Cooldown() == 30000, $"{Duration(null)}, {Cooldown()}");
                Check("on: an era advancement keeps its duration", era != null && Duration(era) == 7500, $"{era?.defName}: {(era == null ? 0 : Duration(era))}");

                Command_Action command = Command(spot, GatheringLabel);
                Check("tribal gathering command is enabled", command != null && !command.Disabled, Describe(command));
                if (command == null || command.Disabled) yield break;
                int letters = Find.LetterStack.LettersListForReading.Count;
                command.action();
                Lord lord = Gathering;
                int duration = lord == null ? 0 : ((LordJob_Joinable_Gathering)lord.LordJob).DurationTicks;
                int left = Mine.Property<int>("CooldownLeft").Value;
                Check("on: the gathering lasts half as long", duration == 3750, $"{duration}");
                Check("on: the cooldown is half a day", left > 0 && left <= 30000, $"{left}");
                int start = Find.TickManager.TicksGame;
                yield return new Wait("the gathering to end", () => Gathering == null, GatheringTimeout);
                int took = Find.TickManager.TicksGame - start;
                Check("on: it ends after half the time", took >= 3700 && took <= 3800, $"{took} ticks");
                Check("on: an outcome letter", LettersSince(letters).Any(l => OutcomeLetterLabels.Contains(l.Label.ToString())),
                    string.Join(", ", LettersSince(letters).Select(l => l.Label.ToString())));

                // The schedule holds one every 12 hours, at the hour it was set and 12 hours later.
                int hour = GenLocalDate.HourOfDay(CurMap);
                string twice = "ToCommaListAnd".Translate("TG_ScheduleHour".Translate(Mathf.Min(hour, (hour + 12) % 24)).ToString(),
                    "TG_ScheduleHour".Translate(Mathf.Max(hour, (hour + 12) % 24)).ToString()).Resolve();
                FloatMenuOption scheduleOption = RightClick(spot);
                Check("on: right-click offers both times", scheduleOption?.Label == "TG_ScheduleStart".Translate(twice).ToString(), scheduleOption?.Label ?? "no option");
                scheduleOption?.action();
                int next = Mine.Field("nextTick").GetValue<int>() - Find.TickManager.TicksGame;
                Check("on: the first is within 12 hours", IsScheduled(spot) && next > 0 && next <= 30000, $"in {next} ticks");
                int slot = BringScheduleForward();
                yield return new Wait("the scheduled gathering to start", () => Gathering != null, 600);
                int after = Mine.Field("nextTick").GetValue<int>() - slot;
                Check("on: the next is 12 hours after it", after == 30000, $"{after} ticks");
                yield return new Wait("the scheduled gathering to end", () => Gathering == null, GatheringTimeout);

                setting.SetValue(null, false);
                apply.Invoke(null, null);
                Check("off: VFE Tribals' duration and cooldown", Duration(null) == 7500 && Cooldown() == 60000, $"{Duration(null)}, {Cooldown()}");
                left = Mine.Property<int>("CooldownLeft").Value;
                Check("off: the last gathering's cooldown is a day again", left > 30000 && left <= 60000, $"{left}");
                slot = BringScheduleForward();
                yield return new Wait("the scheduled gathering to start", () => Gathering != null, 600);
                after = Mine.Field("nextTick").GetValue<int>() - slot;
                Check("off: the next is a day after it", after == 60000, $"{after} ticks");
                yield return new Wait("the scheduled gathering to end", () => Gathering == null, GatheringTimeout);
                RightClick(spot)?.action();
                Check("off: unscheduled", !IsScheduled(spot));
            }
            finally
            {
                setting.SetValue(null, oldSetting);
                apply.Invoke(null, null);
                prompt.SetValue(null, oldPrompt);
            }
            List<LogMessage> e = Errors(errors);
            Check("no errors", e.Count == 0, Tests.Describe(e));
        }

        // The organizer must be allowed in the spot's cell: otherwise they leave the gathering on
        // their first think, which calls it off.
        private static IEnumerator<Wait> AllowedArea()
        {
            yield return Wait.Ticks(200);
            Thing spot = Setup(TechLevel.Neolithic);
            Map map = CurMap;
            int errors = LogSeen.Count;
            bool made = map.areaManager.TryMakeNewAllowed(out Area_Allowed area);
            bool found = CellFinder.TryFindRandomCell(map, c => c.Standable(map) && c.DistanceTo(spot.Position) > 20, out IntVec3 far);
            Check("an allowed area away from the spot", made && found);
            if (!made || !found) yield break;
            foreach (IntVec3 c in GenRadial.RadialCellsAround(far, 3f, useCenter: true))
                if (c.InBounds(map))
                    area[c] = true;
            List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned.ToList();
            foreach (Pawn p in colonists)
                p.playerSettings.AreaRestrictionInPawnCurrentMap = area;
            Command_Action command = Command(spot, GatheringLabel);
            Check("disabled when the spot is outside every colonist's area", command != null && command.Disabled && command.disabledReason == "TG_NoOrganizerReason".Translate().ToString(), Describe(command));

            Pawn free = colonists[0];
            free.playerSettings.AreaRestrictionInPawnCurrentMap = null;
            command = Command(spot, GatheringLabel);
            Check("enabled with one colonist allowed there", command != null && !command.Disabled, Describe(command));
            if (command == null || command.Disabled) yield break;
            int letters = Find.LetterStack.LettersListForReading.Count;
            command.action();
            Lord lord = Gathering;
            Pawn organizer = lord == null ? null : Traverse.Create(lord.LordJob).Property("Organizer").GetValue<Pawn>();
            Check("that colonist organizes it", organizer == free, organizer?.LabelShort ?? "no gathering");
            yield return Wait.Ticks(1000);
            Check("still under way after 1,000 ticks", Gathering == lord && lord != null);
            yield return new Wait("the gathering to end", () => Gathering == null, GatheringTimeout);
            Check("an outcome letter", LettersSince(letters).Any(l => OutcomeLetterLabels.Contains(l.Label.ToString())));
            List<LogMessage> e = Errors(errors);
            Check("no errors", e.Count == 0, Tests.Describe(e));
        }

        private static bool IsScheduled(Thing spot) => Mine.Method("IsScheduled", spot).GetValue<bool>();

        // Moves the schedule's time of day to 120 ticks from now, starts it then, and clears the
        // cooldown. Returns that tick.
        private static int BringScheduleForward()
        {
            int slot = Find.TickManager.TicksGame + 120;
            Mine.Field("scheduledDayTick").SetValue((GenLocalDate.DayTick(CurMap) + 120) % GenDate.TicksPerDay);
            Mine.Field("nextTick").SetValue(slot);
            Mine.Field("lastGatheringTick").SetValue(-GenDate.TicksPerDay * 2);
            return slot;
        }

        // The schedule's times for a local day tick, as the mod words them ("6h and 18h").
        private static string Hours(int dayTick) => (string)AccessTools.Method(Type("TribalGatherings.GameComponent_TribalGatherings"), "Hours").Invoke(null, new object[] { dayTick });

        private static FloatMenuOption RightClick(Thing spot)
        {
            return Command(spot, GatheringLabel)?.RightClickFloatMenuOptions.FirstOrDefault();
        }

        private static Rect? drawnAt;
        // The Advance command is the same class; only the Tribal gathering command has the menu.
        private static void Drawn(Command __instance, Rect butRect)
        {
            if (__instance.defaultLabel == GatheringLabel)
                drawnAt = butRect;
        }

        // A real right-click on the command while it is disabled (cooldown) opens the schedule
        // menu. The click comes from xdotool on the game's display, so this needs a GUI pass and
        // an X display (GAME_DISPLAY=gamescope for 1.7); without one it is skipped.
        private static IEnumerator<Wait> RightClickDisabled()
        {
            yield return Wait.Ticks(200);
            Thing spot = Setup(TechLevel.Neolithic);
            int errors = LogSeen.Count;
            Command(spot, GatheringLabel).action();
            Command_Action command = Command(spot, GatheringLabel);
            Check("the command is disabled once started", command != null && command.Disabled, Describe(command));
            new Harmony("sparr.tribalgatherings.gametests.rightclick").Patch(
                AccessTools.Method(Type("TribalGatherings.Command_TribalGathering"), "GizmoOnGUIInt"),
                postfix: new HarmonyMethod(typeof(Scenarios), nameof(Drawn)));
            Find.Selector.ClearSelection();
            Find.Selector.Select(spot);
            drawnAt = null;
            yield return Wait.Ticks(300);
            string display = System.Environment.GetEnvironmentVariable("DISPLAY");
            if (drawnAt == null || display.NullOrEmpty())
            {
                Info($"skipped: no GUI pass or no X display (drawn {drawnAt != null}, DISPLAY '{display}')");
                yield break;
            }
            Rect r = drawnAt.Value;
            int x = Mathf.RoundToInt(r.center.x * Prefs.UIScale), y = Mathf.RoundToInt(r.center.y * Prefs.UIScale);
            Info($"command drawn at {r} with UI scale {Prefs.UIScale}; right-clicking at {x},{y} on {display}");
            System.Diagnostics.Process.Start("xdotool", $"mousemove --sync {x} {y} sleep 0.2 click 3");
            List<string> labels = Enumerable.Range(0, GenDate.HoursPerDay).Select(h => "TG_ScheduleStart".Translate(Hours(h * GenDate.TicksPerHour)).ToString()).ToList();
            FloatMenuOption option = null;
            yield return new Wait("the schedule menu to open", () =>
            {
                FloatMenu menu = Find.WindowStack.FloatMenu;
                option = menu == null ? null : Traverse.Create(menu).Field("options").GetValue<List<FloatMenuOption>>()?.FirstOrDefault(o => labels.Contains(o.Label));
                return option != null;
            }, 20000);
            Check("the command was still disabled", Command(spot, GatheringLabel)?.Disabled == true);
            option.action();
            Find.WindowStack.TryRemove(Find.WindowStack.FloatMenu);
            Check("scheduled from the menu", IsScheduled(spot));
            List<LogMessage> e = Errors(errors);
            Check("no errors", e.Count == 0, Tests.Describe(e));
        }

        // This mod's own daily schedule, through the command's right-click menu.
        private static IEnumerator<Wait> Schedule()
        {
            yield return Wait.Ticks(200);
            Thing spot = Setup(TechLevel.Neolithic);
            int errors = LogSeen.Count;
            FloatMenuOption start = RightClick(spot);
            string want = "TG_ScheduleStart".Translate("TG_ScheduleHour".Translate(GenLocalDate.HourOfDay(CurMap))).ToString();
            Check("right-click offers the daily schedule", start?.Label == want, start?.Label ?? "no option");
            if (start == null) yield break;
            start.action();
            Check("scheduled", IsScheduled(spot));
            Command_Action command = Command(spot, GatheringLabel);
            Check("the command shows the schedule", command.Desc.Contains("TG_ScheduleDescOn".Translate("TG_ScheduleHour".Translate(GenLocalDate.HourOfDay(CurMap))).ToString()), command.Desc);
            // Bring the next start forward instead of waiting a day.
            Mine.Field("nextTick").SetValue(Find.TickManager.TicksGame + 120);
            int letters = Find.LetterStack.LettersListForReading.Count;
            yield return new Wait("the scheduled gathering to start", () => Gathering != null, 600);
            Check("the scheduled gathering started by itself", true);
            yield return new Wait("the scheduled gathering to end", () => Gathering == null, GatheringTimeout);
            Check("an outcome letter", LettersSince(letters).Any(l => OutcomeLetterLabels.Contains(l.Label.ToString())));
            Check("still scheduled for tomorrow", IsScheduled(spot) && Mine.Field("nextTick").GetValue<int>() > Find.TickManager.TicksGame);

            // Blocked by the cooldown at the scheduled time: tried for an hour, then skipped.
            int blocked = Find.TickManager.TicksGame + 60;
            Mine.Field("nextTick").SetValue(blocked);
            int skippedBefore = Find.TickManager.TicksGame;
            // Loading a game saved during the hour of retries resumes them.
            yield return Wait.Ticks(600);
            Component("GameComponent_TribalGatherings").LoadedGame();
            Check("a load during the retries keeps them", Mine.Field("nextTick").GetValue<int>() == blocked, $"{blocked} -> {Mine.Field("nextTick").GetValue<int>()}");
            yield return new Wait("the blocked day to be skipped", () => Mine.Field("nextTick").GetValue<int>() > skippedBefore + GenDate.TicksPerDay / 2, GenDate.TicksPerHour + 600);
            Check("a blocked day is skipped, not started", Gathering == null);
            // A saved time past its retries, as from a game saved while the mod was inactive.
            Mine.Field("nextTick").SetValue(Find.TickManager.TicksGame - GenDate.TicksPerDay * 3);
            Component("GameComponent_TribalGatherings").LoadedGame();
            int next = Mine.Field("nextTick").GetValue<int>() - Find.TickManager.TicksGame;
            Check("a load with a lapsed time recomputes it", next > 0 && next <= GenDate.TicksPerDay, $"in {next} ticks");

            FloatMenuOption stop = RightClick(spot);
            Check("right-click offers stopping it", stop?.Label == "TG_ScheduleStop".Translate().ToString(), stop?.Label ?? "no option");
            stop?.action();
            Check("unscheduled", !IsScheduled(spot));

            // Ends when the tribe moves past Neolithic.
            RightClick(spot).action();
            Faction.OfPlayer.def.techLevel = TechLevel.Medieval;
            Mine.Field("nextTick").SetValue(Find.TickManager.TicksGame + 60);
            yield return new Wait("the schedule to end past Neolithic", () => !IsScheduled(spot), 300);
            Check("the schedule ends past Neolithic", true);

            // Ends when the spot is gone.
            Faction.OfPlayer.def.techLevel = TechLevel.Neolithic;
            RightClick(spot).action();
            Mine.Field("nextTick").SetValue(Find.TickManager.TicksGame + 60);
            spot.Destroy();
            yield return new Wait("the schedule to end without its spot", () => Mine.Field("scheduledSpot").GetValue<Thing>() == null, 300);
            Check("the schedule ends when the spot is gone", true);
            List<LogMessage> e = Errors(errors);
            Check("no errors", e.Count == 0, Tests.Describe(e));
        }

        // VFE Tribals Auto Gathering's schedule, from a game saved with it, is taken over.
        private static IEnumerator<Wait> ScheduleAuto()
        {
            yield return Wait.Ticks(200);
            Thing spot = Setup(TechLevel.Neolithic);
            GameComponent auto = Component("AutoTribalGatheringGameComponent");
            Check("Auto Gathering is loaded", auto != null);
            if (auto == null) yield break;
            int errors = LogSeen.Count;
            // As in a game saved with VFE's rituals: put them back, with the schedule naming one.
            PlantVfeRituals();
            Precept_Ritual planted = Faction.OfPlayer.ideos.PrimaryIdeo.PreceptsListForReading.OfType<Precept_Ritual>().FirstOrDefault(p => p.def.defName == "VFET_TribalGathering");
            var t = Traverse.Create(auto);
            t.Field("scheduledRitual").SetValue(planted);
            t.Field("scheduledTarget").SetValue(new TargetInfo(spot));
            t.Field("scheduledLocalDayTick").SetValue((GenLocalDate.DayTick(CurMap) + 2500) % GenDate.TicksPerDay);
            Component("GameComponent_TribalGatherings").LoadedGame();
            Check("taken over", IsScheduled(spot));
            Check("Auto Gathering's schedule is cleared", t.Field("scheduledRitual").GetValue() == null && !t.Field("scheduledTarget").GetValue<TargetInfo>().HasThing,
                $"ritual {t.Field("scheduledRitual").GetValue() != null}, day tick {t.Field("scheduledLocalDayTick").GetValue<int>()}");
            Check("VFE ritual precepts removed", VfeRituals == 0, $"{VfeRituals}");
            int letters = Find.LetterStack.LettersListForReading.Count;
            yield return new Wait("the taken-over gathering to start", () => Gathering != null, 2500 + 600);
            Check("it starts at Auto Gathering's time", true);
            yield return new Wait("the gathering to end", () => Gathering == null, GatheringTimeout);
            Check("an outcome letter", LettersSince(letters).Any(l => OutcomeLetterLabels.Contains(l.Label.ToString())));
            List<LogMessage> e = Errors(errors);
            Check("no errors", e.Count == 0, Tests.Describe(e));
        }

        private const string ReloadSave = "tg-reload";

        // VFE's ritual precepts on the player's ideoligion, as in an old save: removed on the first
        // load, and not added back on the next.
        private static IEnumerator<Wait> Reload()
        {
            yield return Wait.Ticks(200);
            PlantVfeRituals();
            Info($"planted {VfeRituals} VFE ritual precepts");
            for (int i = 1; i <= 2; i++)
            {
                int seen = LogSeen.Count;
                GameDataSaveLoader.SaveGame(ReloadSave);
                Runner.Loaded = false;
                GameDataSaveLoader.LoadGame(ReloadSave);
                yield return new Wait("the game to load", () => Runner.Loaded, 600);
                yield return Wait.Ticks(10);
                Check($"load {i}: no VFE ritual precepts", VfeRituals == 0, $"{VfeRituals}");
                int missing = Messages(seen, LogMessageType.Warning, "hidden ritual precept was missing").Count;
                Check($"load {i}: no 'hidden ritual precept was missing' warnings", missing == 0, $"{missing}");
                int removed = Messages(seen, LogMessageType.Message, "[TribalGatherings] Removed").Count;
                Check($"load {i}: removal messages", removed == (i == 1 ? 1 : 0), $"{removed}");
                List<LogMessage> e = Errors(seen);
                Check($"load {i}: no errors", e.Count == 0, Tests.Describe(e));
            }
        }

        // An existing VFE Tribals game, without this mod: Neolithic, with VFE's ritual precepts.
        private static IEnumerator<Wait> SaveWithout()
        {
            yield return Wait.Ticks(200);
            Check("TribalGatherings is not loaded", !TribalGatheringsLoaded);
            Setup(TechLevel.Neolithic);
            PlantVfeRituals();
            Info($"VFE ritual precepts {VfeRituals}");
            GameDataSaveLoader.SaveGame(OldSave);
            yield return Wait.Ticks(10);
        }

        // That game, loaded with this mod added.
        private static IEnumerator<Wait> LoadInto()
        {
            yield return Wait.Ticks(60);
            Check("TribalGatherings is loaded", TribalGatheringsLoaded);
            List<LogMessage> load = Errors(ScenarioStart);
            Check("no errors loading the save", load.Count == 0, Tests.Describe(load));
            Check("VFE ritual precepts removed", VfeRituals == 0, $"{VfeRituals}");
            Check("one removal message", Messages(ScenarioStart, LogMessageType.Message, "[TribalGatherings] Removed").Count == 1);
            Info($"tech level after loading {Faction.OfPlayer.def.techLevel}");
            Thing spot = Spot;
            Command_Action command = Command(spot, GatheringLabel);
            Check("tribal gathering command is enabled", command != null && !command.Disabled, Describe(command));
            if (command == null || command.Disabled) yield break;
            int errors = LogSeen.Count;
            int letters = Find.LetterStack.LettersListForReading.Count;
            command.action();
            yield return new Wait("the gathering to end", () => Gathering == null, GatheringTimeout);
            Check("an outcome letter", LettersSince(letters).Any(l => OutcomeLetterLabels.Contains(l.Label.ToString())));
            List<LogMessage> e = Errors(errors);
            Check("no errors during the gathering", e.Count == 0, Tests.Describe(e));
        }

        // A game with this mod's state in it: a schedule, and with "busy", a gathering under way.
        private static IEnumerator<Wait> SaveWith(bool busy)
        {
            yield return Wait.Ticks(200);
            Thing spot = Setup(TechLevel.Neolithic);
            RightClick(spot).action();
            if (busy)
            {
                Command(spot, GatheringLabel).action();
                yield return new Wait("the gathering's second toil", () => Gathering?.CurLordToil is LordToil_Party, 3000);
            }
            Check(busy ? "a gathering under way and a schedule" : "a schedule", IsScheduled(spot) && (Gathering != null) == busy);
            GameDataSaveLoader.SaveGame(busy ? BusySave : NewSave);
            yield return Wait.Ticks(10);
        }

        // That game, loaded with this mod removed. The game's own errors about the missing
        // classes are expected while loading; after that the game should run without errors.
        // Saved mid-gathering ("busy"), the gathering's colonists keep a lord whose job could not
        // be loaded and cannot pick jobs, as with any mod's lord job: a known limitation, reported
        // rather than checked.
        private static IEnumerator<Wait> LoadWithout(bool busy)
        {
            Check("TribalGatherings is not loaded", !TribalGatheringsLoaded);
            // Errors in each 500-tick window, until one has none.
            var windows = new List<int>();
            for (int i = 0; i < 12 && (windows.Count == 0 || windows[windows.Count - 1] > 0); i++)
            {
                int before = LogSeen.Count;
                yield return Wait.Ticks(500);
                windows.Add(Errors(before).Count);
            }
            List<LogMessage> all = Errors(ScenarioStart);
            foreach (var g in all.GroupBy(m => m.text.Split('\n')[0]))
                Info($"{g.Count()} x {g.Key}");
            Info($"errors per 500 ticks after loading: {string.Join(", ", windows)}");
            bool stop = windows[0] == 0 || windows.Count > 1 && windows[1] == 0;
            int stuck = CurMap.mapPawns.FreeColonistsSpawned.Count(p => p.GetLord() != null && p.GetLord().CurLordToil == null);
            if (busy)
                Info($"known limitation: errors stop within 500 ticks {stop}, colonists left in the unloadable gathering {stuck}");
            else
            {
                Check("errors stop within 500 ticks of loading", stop, string.Join(", ", windows));
                Check("no colonist left in a broken lord", stuck == 0, $"{stuck}");
            }
            Check("no lord without a job", CurMap.lordManager.lords.All(l => l.LordJob != null));
            Info($"errors in all {all.Count}, colonists {CurMap.mapPawns.FreeColonistsSpawnedCount}, lords {string.Join(", ", CurMap.lordManager.lords.Select(l => l.LordJob?.GetType().Name ?? "null"))}");
        }
    }
}
