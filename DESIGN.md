# Design

Vanilla Factions Expanded - Tribals (VFE Tribals) builds its tribal gathering and its five era advancements on the game's ritual system (`Precept_Ritual`, `Dialog_BeginRitual`, `LordJob_Ritual`, ritual outcome workers). This mod gives players without Ideology, whether or not they have other expansions, the same events through the base game's gathering system (parties, marriage ceremonies), and turns VFE Tribals' ritual versions off for them.

## When it is active

Only when Ideology is not active (`ModsConfig.IdeologyActive` is false). With Ideology, VFE Tribals' rituals are left alone and this mod's changes do nothing.

## What it changes in VFE Tribals

- VFE Tribals' six ritual precepts (`VFET_TribalGathering` and the five `VFET_AdvanceTo*`) are not created. They reach an ideoligion only because VFE Tribals marks them `classic`; Core defines no ritual precept that can be instantiated, so without an expansion `Precept_Ritual` never runs, and a mod supplying the data does not change that. A patch (`Common/Patches/Precepts.xml`) sets `classic` to false on their parent, `VFET_PreceptBase`, so new ideoligions do not get them, and `visible` to true, so that `Ideo.ExposeData` does not add them back on every load: in `PostLoadInit` it adds any hidden (`visible` false) `Precept_Ritual` whose pattern an ideoligion lacks, and while `IdeoManager.classicMode` is set, only those marked `classic`. VFE Tribals sets `classicMode` (saved with the game) whenever a game starts or loads before its Culture project (`VFET_Culture`) is finished (`GameComponent_Tribals.FinalizeInit`), and without Ideology nothing clears it, so in most VFE Tribals games it is set and either change alone would keep them out. In a game where it is not set, only `visible` does. `visible` is otherwise read only by Ideology's ideoligion screens and by `IssueDef.HasDefaultPrecept`, which counts only precepts with a `defaultSelectionWeight`, which these have not. On loading a game saved with them, they are removed from every ideoligion (`Ideo.RemovePrecept`, which calls nothing on the precept). With Ideology active again, the same loop in `Ideo.ExposeData` gives every ideoligion back any that are missing, since the patch no longer applies.
- `Precept_Ritual.ShouldShowGizmo` is skipped (a prefix returning false) for those precepts, in case one is still present.
- The four tribal gathering mood memories (`VFET_Ineffective`, `VFET_Uninspiring`, `VFET_Encouraging`, `VFET_Inspiring`) use `Thought_AttendedRitual`, which only DLC content runs. Without Ideology they are patched to `Thought_Memory`.
- `GameComponent_Tribals.TryRegisterAdvancementObligation` is skipped. VFE Tribals calls it when a game loads, after research, and on era changes, to register obligations for its advancement rituals; without Ideology `Precept_Ritual.AddObligation` refuses them with an error. This replaces VFE Tribals PR #16's guard in `RitualObligationTrigger_TargetTechlevel`, and PR #16's outcome worker fixes are not needed because the ritual outcomes never run.
- Nothing else in VFE Tribals is patched. Era advancement sets the same public state VFE Tribals' `GameComponent_Tribals.AdvanceToEra` sets (faction tech level, `playerTechLevel`, cornerstone points), without the obligation registration that method also does, which walks the ritual precepts.

## Starting a gathering

Every active gathering spot (`CompGatherSpot`: party spots, campfires, and anything else with the comp) gets up to two commands, added by a postfix on `CompGatherSpot.CompGetGizmosExtra`:

- **Tribal gathering**, while the player faction's tech level is Neolithic or lower. One per day (60,000 ticks), the ritual's cooldown, read from VFE Tribals' `VFET_TribalGathering` ability group def.
- **Advance to <era>**, when VFE Tribals has an `EraAdvancementDef` for the next tech level. Disabled, with the reason, while a project at the current tech level that needs no techprints can still be started, as for VFE Tribals' advancement rituals. With Progression: Core, its setting for the share of those projects that must be finished applies instead (see Compatibility). Its description ends with VFE Tribals' text for the advancement ritual, from its outcome def (`VFET_AdvanceTo<level>_Outcome`); the era's own description is the text of the letter sent after advancing.

Both are disabled while another gathering or ritual is running on the map (and Advance while another advancement is running on any map), while the map is in danger, or when no colonist can organize. There is no dialog. Pressing a command checks these again, because with several spots selected the game runs every selected spot's command: the first one starts, and the rest are stopped by the running gathering or the cooldown. An advancement also does nothing if the tribe has already reached its era.

A random colonist who can organize organizes it: one who passes the base game's organizer test (`GatheringsUtility.FindRandomGatheringOrganizer`), may enter the spot's cell (allowed area), can reach the spot, and has nothing blocking social interaction. The last three are the conditions under which a member leaves a gathering (`LordJob_Joinable_Gathering.VoluntaryJoinPriorityFor`), which would call it off at once; the base game's gatherings ensure them by choosing the spot for the organizer (`GatheringsUtility.ValidateGatheringSpot`). Every colonist of the player faction is invited, as with a party. Colonists join voluntarily (`LordJob_VoluntarilyJoinable`), so they come when nothing more important is going on. The organizer's prioritized work order and job queue are cleared, as a ritual clears its participants' (`LordToil_Ritual.UpdateAllDuties`): the party toil's `Party` duty is a medium-priority duty, below the think tree's emergency work, which carries out a prioritized order and leaves a joinable gathering when it does, and the organizer leaving calls the gathering off.

## Schedule

VFE Tribals Auto Gathering (`sk.tribalsautogathering`) lets a right-click on the ritual's gizmo start the tribal gathering at that spot every day at the same local time. The game's ritual system has no such feature (obligations only make a ritual due; the player always starts it), and Auto Gathering's implementation is all ritual code (`Command_Ritual` patches, `Dialog_BeginRitual.CreateRitualRoleAssignments`, `RitualBehaviorWorker.TryExecuteOn`), so this mod has its own:

- The Tribal gathering command's right-click menu (Core's `Gizmo.RightClickFloatMenuOptions`) holds it at that spot every day at the current hour, or stops that. It holds one per cooldown: once a day, or at that hour and 12 hours later with Progression: Core's faster gatherings (the interval is the cooldown, at most a day). The menu, description, and messages list the hours. One spot at a time, as in Auto Gathering. A scheduled spot's command shows Core's schedule icon and the hours in its description. Core ignores any click on a disabled command (`Command.GizmoOnGUIInt`), and the command is disabled during the cooldown, which a schedule restarts every day, so the command handles a right-click as if it were enabled.
- At the scheduled time the gathering starts as if the command were pressed. If it can't start then (cooldown, danger, another gathering), it is tried again for an hour, then skipped until the next time with a message. Each next time is computed from the current interval, so changing Progression's setting takes effect from the next gathering on. The time is saved with the game, so loading a game saved during that hour resumes the tries. A saved time already past its hour, as in a game saved while the mod was inactive, is replaced by the next scheduled time.
- The schedule ends, with a message, when the spot is gone, no longer the player's, or inactive, or the tribe is past Neolithic.

Auto Gathering's own settings (leaving out slaves, pawns needing medical rest, and pawns with forced jobs) have no counterpart: attendance is voluntary, as at a party.

When Auto Gathering is loaded, its game component's tick is stopped, so an old schedule can't start the ritual. On loading a game, its schedule (spot and time of day) is taken over, if this mod has none, and cleared there, before VFE's ritual precepts, which it refers to, are removed.

## Running it

`LordJob_TribalGathering` derives from Core's `LordJob_Joinable_Gathering`. It lasts as long as its VFE Tribals ritual, read from that ritual's behavior def (`VFET_TribalGathering_Behaviour`, or `VFET_AdvanceTo<level>_Behaviour` for an era; all 7,500 ticks), in two toils, in the shape of a marriage ceremony:

1. **Opening** (the first 20%): the organizer stands beside the gathering spot (in the ring of cells around it) and socializes (a duty made of Core job givers: go to the cell, then `JobGiver_StandAndBeSociallyActive`). Everyone else watches the spot with Core's `Spectate` duty, whose cells are chosen with `SpectatorCellFinder`, as at a wedding.
2. **Gathering** (the rest): Core's `LordToil_Party`, with the `Party` duty: talking, eating, recreation, and joy, in the gathering area.

VFE Tribals' sounds for each kind play during the second toil.

A gathering ends early under the same conditions as a party: the organizer can no longer continue, high danger, a participant killed, or the organizer leaving; and when its spot is gone. As in VFE Tribals' rituals, whose opening stage is essential (`LordJob_Ritual.RitualFinished`), ending during the opening calls it off with a message and no outcome, and ending later finishes it, with no message, on the share of it that ran. A tribal gathering's quality level is then multiplied as a ritual's quality is (`RitualOutcomeEffectWorker_FromQuality.ProgressToQualityMapping`): by 25% just after starting, rising linearly to 100% at the end, rounded, before the inspiration's levels. An advancement advances as if it had run to the end. The message, or the letter's quality breakdown, gives the reason, which neither VFE Tribals' rituals nor the base game's parties and weddings do: which condition ended it, with the organizer's state (gone, drafted, downed, in a mental state, or losing blood) when the organizer can no longer continue. A custom trigger (`Trigger_TribalCallOff`) checks the same conditions as the base game's triggers and records which one held.

Attendance is the number of ticks each pawn spent in the gathering area (`LordToilData_Gathering.presentForTicks`), summed over both toils.

## Outcome of a tribal gathering

The result is one of VFE Tribals' four outcomes: ineffective, uninspiring, encouraging, or inspiring. It is rolled with the base game's crafting quality roll, `QualityUtility.GenerateQualityCreatedByPawn(level, inspired)`, a skewed Gaussian centered by skill level. VFE Tribals' formula is not reimplemented. The level is:

- 1, plus a quarter of the attendees' mean Intellectual skill, rounded,
- plus 1 with at least 5 attendees, and 2 with at least 10,
- plus 1 when the spot is a fire: a campfire, a VFE large fire, or anything else listed in the campfire bonus of VFE Tribals' gathering outcome (`VFET_TribalGathering_Outcome`), which Progression: Core extends with pyres, hearths, and fireplaces. Only that def's data is read.

`inspired` is true when the organizer has a creativity inspiration, which the gathering does not consume. Awful maps to ineffective, poor to uninspiring, normal and good to encouraging, and excellent or better to inspiring.

What this approximates: VFE Tribals' outcome weights are fixed for the two bad outcomes and scale with quality for the two good ones, so a small, unskilled tribe mostly gets uninspiring gatherings and a large, skilled one settles at 5%, 25%, 60%, and 10%. The level formula above was fitted to those odds. `Tests/odds.py` prints both side by side. The differences: inspiring is rarer (about 1% for small tribes, against VFE's 4 to 6%), and a large, skilled tribe does better than VFE's ceiling (fewer uninspiring gatherings).

Effects:
- Each attendee gets the outcome's memory, scaled by attendance as a party scales its memory.
- Research: 2, 4, 8, or 12 points per attendee (the numbers in VFE Tribals' description), given to the startable Animal-level projects, or Neolithic ones when no Animal ones remain. The current project, if it is one of them, gets half; the rest is split among the others in random shares. With Progression: Core's setting for it (on by default), the current project gets every point when it is an Animal or Neolithic project that can be researched. Projects that complete open no research completion dialog, as in VFE Tribals' ritual, which finishes them with `doCompletionDialog` false; a prefix on `ResearchManager.FinishProject` turns it off while the points are given through `ResearchManager.AddProgress`. Letters and the rest of `FinishProject` are unchanged.
- Visitors, with VFE Tribals' odds (`RitualOutcomeEffectWorker_TribalGathering.Apply`): half the time, a wild man joins, with a 25% chance on an encouraging outcome and 50% on an inspiring one; the other half, farm animals arrive, with a 10% chance on an uninspiring outcome, 25% on an encouraging one, and 50% on an inspiring one. VFE Tribals does both inside its ritual outcome worker, so they are copied rather than called. The wild man is a `VFET_Wildperson` of the player's faction, generated with Core's `PawnGenerator`, who walks in from the map edge; with Progression: Core, he may wait for the player's answer first (see Compatibility). The farm animals come from Core's `FarmAnimalsWanderIn` incident. Each sends VFE Tribals' letter, and the farm animals letter is sent only if the incident ran.
- A letter with the outcome, the quality level and its parts, and the research given.

## Research bench alert

Core's `Alert_NeedResearchBench` shows whenever a project is selected and the colony has no research bench. A postfix on its `GetReport` hides it when this mod is active, the player faction is Neolithic or lower, a player home map has an active player-owned gathering spot, and a tribal gathering would give the selected project points (`GatheringOutcome.Receives`, the same rules as the research effect above). Once the tribe is past Neolithic, or for a project the gatherings would not research, the alert shows as usual. `Alert_NeedResearchProject` needs no change: it shows only when the colony has a bench.

## Outcome of an era advancement

No roll. If anyone attended, the faction advances to the era's tech level and gains its cornerstone point, with a letter carrying VFE Tribals' text for the era.

## Compatibility

Progression: Core (`ferny.progressioncore`) changes VFE Tribals' ritual versions with transpilers on its ritual classes, which this mod's gatherings do not use. When it is loaded, two of its settings are read by reflection from `ProgressionCore.ProgressionCoreSettings`, a third is followed by calling its own code, and a fourth through the defs it changes:
- `researchComplectionPercent` (default 100%): the share of the current tech level's projects, without techprints, that must be finished before advancing, when some can still be started.
- `allPointsToSelectedProject` (default on): see the research effect above.
- `fasterTribalGatherings` (default on): Progression halves `VFET_TribalGathering_Behaviour`'s duration and the `VFET_TribalGathering` ability group's cooldown in the def database, at startup and when its settings are saved. The tribal gathering reads both defs, so it lasts 3,750 ticks with a half-day cooldown. Era advancements keep their duration, as Progression's do. A gathering keeps the duration it started with, and the cooldown left after the last gathering follows the current setting.
- `promptForGatheringJoiners` (default on): a wild man from a gathering asks to join first. Progression replaces the ritual's `GenSpawn.Spawn` of the wild man with `ProgressionCore.GatheringJoinerPrompt.SpawnJoiner`, and this mod calls that same method, by reflection, where it would spawn him. With the setting on, it opens Progression's prompt and drops VFE Tribals' letter, which this mod sends right after; accepting spawns him and sends that letter, rejecting discards him (`PawnDiscardDecideMode.Discard`). With the setting off, it spawns him at once.

Its "ready to advance" letter does not involve rituals and works as it does without this mod.

## Not covered

- Progression: Core's `gatheringGrowthPoints` (growth points for children, with Biotech) is not followed.
- Ritual mods (RitualFilter, Do The Rituals Yourselves, Ritual Size Attenuation) do not affect these gatherings.
- The organizer's "sharing ideas" interaction and the ritual's speech are not reproduced; the organizer socializes instead.
