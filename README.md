# VFE Tribals: Gatherings Without Ideology

A RimWorld mod for [Vanilla Factions Expanded - Tribals](https://steamcommunity.com/sharedfiles/filedetails/?id=3079786283) players who don't have the Ideology expansion.

VFE Tribals' tribal gathering and its era advancements are rituals, and the ritual system belongs to RimWorld's expansions. Without Ideology, this mod replaces them with simpler gatherings built on the base game's parties and weddings:

- Every gathering spot and campfire gets a **Tribal gathering** command (Neolithic and earlier, once a day, or twice with Progression: Core's faster gatherings) and an **Advance to** command for the next era, available once the current era's research is done.
- Every colonist is invited and joins when free, as with a party. The organizer opens the gathering beside the spot while the others watch, and then everyone socializes.
- A tribal gathering's result (ineffective, uninspiring, encouraging, or inspiring) depends on the attendees' Intellectual skill, their number, and whether it is held at a campfire. It gives VFE Tribals' mood memories, research points for the earliest available projects, and a chance of a wild man joining or farm animals arriving. Projects it completes open no research completion dialog, as with VFE Tribals' ritual.
- A gathering called off during its opening has no result; one that ends later still has one, scaled down for ending early. The message or letter says why it ended.
- Right-click the Tribal gathering command to hold it there every day at that hour (and 12 hours later with Progression: Core's faster gatherings).
- An advancement moves the tribe to the next tech level and gives VFE Tribals' cornerstone point.
- The "Need research bench" alert stays hidden while a tribe with a gathering spot has selected a project its gatherings research.

## Other mods

- **Progression: Core**: its settings for the share of an era's research needed to advance, for giving a gathering's research to the selected project, for faster gatherings (half the length and cooldown), and for asking before a wild person from a gathering joins all apply, and the fires it adds to the campfire bonus (Medieval Overhaul's pyres and hearth, ReBuild: Doors and Corners' fireplaces, and VFE Medieval 2's hearths) count.
- **VFE Tribals Auto Gathering**: its daily schedule is taken over.
- **Ideology**: with it active, this mod does nothing and VFE Tribals' rituals are used.

Requires Harmony and Vanilla Factions Expanded - Tribals. Supports RimWorld 1.6 and 1.7. VFE Tribals lists Ideology as a required mod, so the mod list warns that it is missing; with this mod, that warning can be ignored.

Safe to add to an existing save. Remove it only when no gathering is under way: colonists who were at a gathering when the game was saved are left stuck without it.

## Development

`./play.sh` starts a game with the current build, and `./test.sh` runs the in-game tests. Both read this machine's paths from `local.env` (see `local.env.example`). `AGENTS.md` has the details.

`DESIGN.md` describes how it works.

Portions of the materials used to create this mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This mod is not official and is not endorsed by Ludeon.
