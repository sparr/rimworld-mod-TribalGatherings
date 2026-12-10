# TribalGatherings

Replaces VFE Tribals' ritual-based tribal gathering and era advancements with base-game gatherings when Ideology is not active. `DESIGN.md` is the design, including why (Ludeon's rule against running expansion code for players without the expansion) and what each part reuses from the base game. Keep it current with the code.

Any new use of base-game code must be code the base game itself runs without an expansion (used by Core Defs or Core-only systems, such as parties and weddings). Check the decompiled game, for each supported version, for who calls it before relying on it.

## Layout

- `Source/TribalGatherings/TribalGatheringsMod.cs`: Harmony setup, `Active` (Ideology not active), and the patches: hide VFE's ritual gizmos, add commands to `CompGatherSpot`, skip VFE's `TryRegisterAdvancementObligation`, stop VFE Tribals Auto Gathering's component tick, hide the "Need research bench" alert while gatherings research the selected project, and turn off the research completion dialog for projects a gathering finishes, as VFE Tribals' ritual does (the patch is in `GatheringOutcome.cs`).
- `Source/TribalGatherings/GameComponent_TribalGatherings.cs`: the cooldown, the schedule (once per cooldown), and taking over Auto Gathering's schedule.
- `Source/TribalGatherings/GatheringCommands.cs`: the commands (with the schedule's right-click menu and marker), their disabled reasons, and starting a gathering. Also a `GatheringWorker` for the `TG_TribalGathering` def.
- `Source/TribalGatherings/LordJob_TribalGathering.cs`: the lord job (opening toil, then Core's `LordToil_Party`), sounds, attendance, and the opening toil.
- `Source/TribalGatherings/Compatibility.cs`: removing VFE's ritual precepts, and Progression: Core's settings, fire list, and wild man prompt.
- `Source/TribalGatherings/GatheringOutcome.cs`: the quality level, the roll (`QualityUtility.GenerateQualityCreatedByPawn`), memories, research, visitors, era advancement, and letters.
- `Common/Defs/Gatherings.xml`: the `GatheringDef` and the organizer's opening duty.
- `Common/Patches/Thoughts.xml`: VFE's four gathering memories become `Thought_Memory` without Ideology.
- `Common/Patches/Precepts.xml`: VFE's ritual precepts stop being `classic` without Ideology, so new ideoligions don't get them.
- `Languages/English/Keyed/`: all text.
- `Tests/odds.py`: prints VFE Tribals' outcome odds beside this mod's for a range of tribes.
- `Tests/TribalGatherings.GameTests/`: the in-game test mod (`Runner.cs`, the harness; `Scenarios.cs`, the scenarios), run by `test.sh`.
- `Tests/rimworld-env.sh`: shared launch helper for `play.sh` and `test.sh`.
- `Tests/build.sh`: builds the mod and stages it in `Tests/out/build/` for `play.sh` and `test.sh`.

## Building

    RIMWORLD_WORKSHOP=<steamapps/workshop/content/294100> dotnet build -c Release Source/TribalGatherings/TribalGatherings.csproj

The project builds for 1.6 (`net48`) and 1.7 (`net10.0`) into `Source/TribalGatherings/bin/<version>/`, and references Harmony and VFE Tribals' DLL from their Workshop folders. `play.sh` and `test.sh` build it with `Tests/build.sh`, which stages it with the mod's files as a mod folder in `Tests/out/build/`.

`1.6/Assemblies/` and `1.7/Assemblies/` are committed, and only change in a release's commit, with the version in `About/About.xml` and the project: `dotnet build -c Release -p:ReleaseBuild=true ...` writes them.

## Playing

`./play.sh` builds and starts 1.7 with Harmony, Vanilla Expanded Framework, VFE Tribals (from the Workshop), and this mod, isolated from the real profile and Steam. Paths come from `local.env` (see `local.env.example`).

## Testing

`./test.sh [1.7] [1.6] [-- test...]` builds the mod and its test mod, `Tests/TribalGatherings.GameTests/`, then runs the tests in game, isolated as `play.sh` is, with Harmony, Vanilla Expanded Framework, and VFE Tribals from the Workshop. The script's header lists the tests: the gathering (plain, one colonist, a colonist with a prioritized order, the research completion dialog, ending early, two spots pressed in one click, and the spot outside colonists' allowed areas), the era advancement, the wild man and farm animals outcomes (and, with Progression: Core, its prompt before the wild man joins and its faster gatherings), the schedule (including a real right-click on the disabled command, which needs a display: `GAME_DISPLAY=gamescope` on 1.7), taking over VFE Tribals Auto Gathering's schedule (with that mod), removing VFE's ritual precepts on load, adding the mod to a VFE Tribals save, and removing it from a save. The test mod reaches this mod and VFE Tribals by reflection, so it loads without them. A launch runs several scenarios, each from the main menu in a new quicktest colony or a save, and returns to the main menu between them; each mod set (without this mod, with it, with Auto Gathering, and with Progression: Core) is a separate launch. Each scenario writes a report of PASS, FAIL, and INFO lines to `Tests/out/<game version>/report-<scenario>.txt`, beside each launch's `Player-<launch>.log`.

1.6 sometimes segfaults while it reads the mods' XML, in `GC_mark_from` during an incremental collection (Unity's `gc-max-time-slice=3` in `boot.config`), before any mod code runs: 2 of 30 launches with Harmony, Vanilla Expanded Framework, and VFE Tribals, none of 60 without the mods, and none of 60 with them and that `boot.config` line removed (2026-12-02). `test.sh` retries such a launch once and keeps its `Player-<launch>-crash<n>.log` and `stdout-<launch>-crash<n>.txt`; `coredumpctl` has the native stack.

Removing the mod from a game saved during a gathering leaves its colonists in a lord the game cannot load, so they log errors every tick and take no jobs. `remove-busy` reports this rather than checking it; the README tells players to remove the mod only when no gathering is under way.

Progression: Core changes two rules and adds the wild man prompt (`Compatibility.cs`), and halves the gathering's duration and cooldown defs, which the gathering reads (`LordJob_TribalGathering.DurationFor`, `GameComponent_TribalGatherings.Cooldown`). `test.sh` covers the prompt and the halving (`joiner` and `faster`, a launch with Progression: Core); the two rules' branches are not covered.
