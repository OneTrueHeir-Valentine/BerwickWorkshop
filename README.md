# Berwick Workshop

An editor for *Berwick Saga: Lazberia Chronicle, Chapter 174* (PS2). Works with the Japanese retail disc and the English v2.3 translation.

**[Download the latest release](https://github.com/OneTrueHeir-Valentine/BerwickWorkshop/releases/latest)** (Windows)

## Getting started

1. Install the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if you don't have it. For ISO patches you also need the [Visual C++ Redistributable (x64)](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist), which most PCs already have.
2. Extract the zip and run `Berwick Workshop.exe`. Keep the `tools` folder next to it.
3. Open your ISO. Your edits go in a project file (`.bwproj`); the ISO itself is never changed.
4. Export a new ISO and play it in PCSX2, or make a patch to share.

## What you can edit

- **Items:** stats, durability, resistances, equip bonuses, and known special effects. Shops, the Stable, Atelier recipes and furniture prices have their own editors.
- **Characters:** level, class, stat bonuses, Luck, growths, weapon levels, horse HP and items, plus bags, partners, bonds and mercenary fees. Expected stats are shown for each level.
- **Armies:** enemies, bosses, guests and story units, including their items, drops and horse HP.
- **Classes:** base stats, movement type, weapon caps, shield permissions and class skills. A class change affects every unit in that class.
- **Movement and terrain:** move costs per terrain, terrain avoid and recovery, and where flying units can stop.
- **Skills, Rules and Mechanics:** skill settings, combat and growth rules, durability and experience, with the original formulas explained. The Formula calculator compares the original game with your project.
- **Promotions:** requirements and promoted classes, including story promotions (view only for now).
- **Text:** names, dialogue, skill text and, on the English disc, item descriptions. Some entries can't be edited yet because their formatting can't be kept safely.
- **Maps:** unit positions, deployment zones and limits, and some reinforcements.
- **Events:** the game's scripts as readable commands. You can edit values, single commands or whole scripts. The Dependencies tab finds what uses a flag, quest, class or item.
- **Battle animations:** play the animation sets, reassign them, and export frames as PNGs or sprite sheets.

## Other tools

- **Bulk edit** (Ctrl+Shift+B): change many records at once, like the range of every bow. You get a preview of every change first, and it's a single undo step.
- **Randomizer:** starting items, stat bonuses, growths and weapon levels, with seeds and a preview. Horses and event items are left alone.
- **ISO patches** (Ctrl+Shift+P): make an xdelta patch from your project or from two discs, and apply patches. Uses the official [xdelta3 3.2.2](third-party/xdelta3/README.txt), which ships in the `tools` folder.
- **Compare:** see item, character and class differences between two discs.
- **Live Game:** with PCSX2 running, edit units in memory, try rule changes or pick the next sortie. Nothing is written to your disc, saves or memory cards.
- **Find** (Ctrl+Shift+F), bookmarks, Back and Forward, and light and dark themes.

## Known issues

- Promotion changes haven't been tested through a full playthrough.
- Units that don't start on a map can't be added to it yet.
- The Dependencies search can miss references the game works out at runtime.
- Text that fits in the editor might still overflow the window in the game.
- Anything marked experimental hasn't been tested in play. Try it on a spare ISO first.

Found a bug or have a request? [Open an issue](https://github.com/OneTrueHeir-Valentine/BerwickWorkshop/issues).

## Building

You need the .NET 10 SDK. From the repository root:

```powershell
dotnet build Tests -c Release
dotnet Tests\bin\Release\net10.0\Berwick.Tests.dll "<Japanese ISO>" "<English ISO>"
dotnet publish App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o "..\Berwick Workshop"
```

The ISO paths are optional; without them the tests use offline fixtures. `tools/run-local-checks.ps1 -PublishApp` runs the extra Windows checks and builds the app. The disc tests write temporary exports, so leave about 9 GB free.

No game files are needed to build. `Core` handles the file formats and editing, `App` is the Windows UI, `Tests` has the checks, and `reference` holds credited source data (see [LICENSING.md](LICENSING.md)).

## License and contributing

The source code is [GPL-3.0-or-later](LICENSE). The game's content and the credited reference material have their own terms, covered in [LICENSING.md](LICENSING.md). Contributions are welcome; see [CONTRIBUTING.md](CONTRIBUTING.md). You keep the copyright on your work.
