# Berwick Workshop

Berwick Workshop is an editor for *Berwick Saga: Lazberia Chronicle, Chapter 174* on PlayStation 2. It can read the Japanese retail game and the English v2.3 translation.

[Download the latest Windows release](https://github.com/OneTrueHeir-Valentine/BerwickWorkshop/releases/latest). Berwick Workshop needs the [Microsoft .NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). ISO patches also need the [Microsoft Visual C++ Redistributable (x64)](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist), which many PCs already have. Install them first if you do not have them, then extract the archive and run `Berwick Workshop.exe`.

## What you can edit

The Items page covers weapon and equipment stats, durability, resistances, bonuses while equipped, and known special effects. Shop inventories, the Stable, Atelier recipes, and furniture prices have their own editors. Furniture also has experimental effect values and reassignment controls for known effects. The original conditions remain in effect.

Characters have editable levels, classes, stat bonuses, Luck, growth rates, weapon proficiency, horse HP, and item slots. The page also covers bags, partners, bonds, and mercenary fees, with expected stats shown for each level. The Armies page gives similar access to enemies, bosses, guests, and story units, including their items, drops and horse HP. Class base stats, movement types, weapon caps, shield permissions and class skills are edited separately, so changes to a class can affect more than one unit.

Movement costs can be changed for each terrain type, along with terrain avoid, recovery, and the places where flying units may stop. Use Skills to inspect skill behavior and change available settings. Rules contains editable combat, durability, experience and growth settings. Mechanics explains original formulas and links to their controls. Open Original behavior on a skill card for the unmodified game's mechanics, and Technical notes on either page for supporting evidence. The Formula calculator compares selected original and project calculations and links to their editable rule controls.

The Promotions page lists all promotions, including story promotions. It shows the known requirements, promoted class, and related events. Required levels and weapon levels can be changed, and so can the promotion class for characters whose events have been checked for it. The class comparison shows differences in stats, equipment permissions, and potential equipment conflicts, not scripted rewards. Story promotions are currently read-only. Promotion changes have not been tested through a full playthrough.

The Text page includes names, skill explanations, dialogue and other game text. On the English translation it also includes indexed item descriptions; choose **Related in-game help** on an item to find its entry. Most skill cards offer an **In-game description** button for the indexed text on the English disc. An optional reminder can prompt you to review an item description when its properties change; it does not automatically rewrite text. Descriptions can be added, changed, or cleared using supported characters. Some entries are read-only because their characters or formatting cannot currently be preserved safely. Descriptions that fit in the editor may not fit the game's display.

## Appearance and navigation

Use Appearance to switch themes, change text size, or choose compact tables. Use Find a record (Ctrl+Shift+F) to search across supported editors. Back and Forward revisit pages and record selections. Bookmarks and recent records help you return to earlier work. Long equipment lists have a search field with category filters and a stats preview. 

## Bulk edit

Bulk edit (Ctrl+Shift+B) allows you to make many changes at once, such as the range of every bow or the growth rates of a group of characters. The preview shows each record's original, current, and new value and why anything is blocked or left out, and applying them is a single step you can undo. Personal weapons and items whose range differs from the rest of a group are only changed when you name them. Recipes and selections can be saved and reused.

## Randomizer

The Randomizer page changes starting items, character stat bonuses and growth rates, or starting weapon levels and weapon growth. Each option has its own settings and a seed, so the same settings give the same result. A preview lists every change by character before anything is applied. Horses are never handed out as ordinary items, and items that the game's events give to particular characters are left alone. Settings can be saved together as a plan and loaded again later. Occupied starting slots 6–8 can be included explicitly.

## Maps and events

Maps displays the battle maps, terrain, deployment zones, starting units, reinforcements, and event zones. Existing unit positions, deployment zones and limits, and some reinforcement locations and turns can be changed there. Units that have no starting position on the original disc cannot currently be added.

The Events page opens the game's scripts as readable commands. The Dependencies tab searches references to flags, quests, classes, items, and other records. You can edit numbers, individual commands, and complete scripts, including the conditions that determine when units arrive. Some event structures still require direct work in the Events editor rather than the Maps control. Characters, Items, Classes, Promotions, Furniture, Shops, and Dishes provide links or searches for related scripts. Literal references can be conditional, and computed or indirect references may be missed.

## Graphics

Battle Animations plays the sets and palettes assigned to classes and characters, including sets that no class currently uses. Assignments can be changed, and the animation frames can be exported as transparent PNGs or sprite sheets. JSON files record frame order, timing and alignment. Effect artwork has a separate export with its palette and transform information.

## ISO patches

ISO patches (Ctrl+Shift+P) makes a small patch from two disc images or from the open project, and applies one patch or several in order, so changes can be shared without sharing a disc image.

Each patch Workshop makes has a manifest next to it (`<patch>.json`) that records the original image, the patch, and the expected result by SHA-256.

Patches are made and applied by the official xdelta3 3.2.2, which comes in the package's `tools` folder and is checked before every use. It needs the Microsoft Visual C++ Redistributable (x64). The exact program, its source, and its licenses are listed in [third-party/xdelta3](third-party/xdelta3/README.txt).

## Projects and PCSX2

A `.bwproj` file holds the edits, leaving the original ISO untouched. The change review shows what differs from the disc, including changes to scripts and text, and can export a JSON manifest. Export creates a new ISO that can be opened in PCSX2.

Compare lets you inspect item, character and class differences between two discs. When PCSX2 is running on the same computer, the Live Game page can modify units in memory, try rule changes and select a different next sortie. These live changes do not rewrite the disc, saves or memory cards.

Source changes and outstanding bugs are recorded in the [GitHub issues](https://github.com/OneTrueHeir-Valentine/BerwickWorkshop/issues).

## Building

You need the .NET 10 SDK. From the repository root:

```powershell
dotnet build Tests -c Release
dotnet Tests\bin\Release\net10.0\Berwick.Tests.dll "<Japanese ISO>" "<English ISO>"
dotnet publish App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o "..\Berwick Workshop"
```

The ISO arguments are optional. Without them, the tests use their offline fixtures. To run the additional Windows checks and build the application, run `tools/run-local-checks.ps1 -PublishApp` in PowerShell. A third path can check a modified English v2.3 disc. Game image tests make temporary exports and remove them afterward, so allow at least 9 GB of free space.

No game files are needed to build the application. The `Core` project handles formats, editing and export; `App` contains the Windows interface; `Tests` holds the checks. The `reference` folder contains credited source data. Its licensing and attribution details are in [LICENSING.md](LICENSING.md).

## License and contributions

Berwick Workshop's original source code is licensed under the [GNU GPL, version 3 or later](LICENSE). The [licensing notes](LICENSING.md) explain the separate rights for the game's content and credited reference material. To contribute code or corrections, see [Contributing](CONTRIBUTING.md). Contributors retain copyright in their work.
