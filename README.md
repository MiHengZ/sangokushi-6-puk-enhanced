# RTK VI Enhanced

**Scenario Editor, Portrait Editor, Save Manager, changeable game rules, room for 51 factions and mod
support for *Romance of the Three Kingdoms VI with Power Up Kit* (三國志VI with パワーアップキット, Steam).**

> **Includes the English Patch 1.6.4.** You don't need to install the patch separately. For details
> about the translation, see its own page:
> [sangokushi-6-puk-english](https://github.com/MiHengZ/sangokushi-6-puk-english).

**[Download the latest release](../../releases/latest)**

![Scenario Editor](docs/screenshots/02_scenario_editor.png)

| | |
|:-:|:-:|
| ![Launcher](docs/screenshots/01_launcher.png) | ![Mods](docs/screenshots/05_mods.png) |
| The launcher | Mods |
| ![Game Rules](docs/screenshots/06_game_rules.png) | ![Select Ruler](docs/screenshots/07_select_ruler.png) |
| Game Rules | 45 rulers in The Heroes Assemble 51 |
| ![Portrait Editor](docs/screenshots/03_portrait_editor.png) | ![Save Files](docs/screenshots/04_save_files.png) |
| Portrait Editor | Save Files |

## Features

### Scenario Editor
- Add new scenarios to the game's list (up to 14 at a time), or change the ten original ones.
- Edit officers, cities, factions and treasures. Click a city on the map to change its owner,
  prefect, numbers and officers, or found a new faction there.
- Turn historical events, the faction intro and ageing on or off for each scenario.
- Choose the Han Emperor: who he is, his portrait, where he lives, his virtue, or no emperor at all.
- Bring in officers of all eras at once for fictional scenarios.
- A Check tab lists anything that would cause trouble in the game, and **Test in Game** starts the
  scenario right away.
- Share scenarios as a single `.zip` file. New portraits they use are included.

### Game Rules (new in 2.0)
Change the rules of the game in one window. Every rule shows its original value.
- **Difficulty:** what sets Beginner and Advanced apart, with a separate value for each: plots,
  recruiting, the vigor of the computer's officers, reinforcements, the Emperor's decrees and more.
- **Disasters:** how often epidemics, locusts, typhoons, floods, and good and poor harvests happen.
- **Dreams and discontent:** how fast officers become discontented, and how well you can calm them.
- **Titles:** what it takes to become Duke, King and Emperor.
- **New factions:** when free officers seize a city and found a faction of their own.
- **Tribes:** how often they attack, how strong they are, and whether they keep the cities they take.

The rules work in new games and in games you have already started, with or without mods.

### 51 factions (new in 2.0)
- The original game has room for 21 rulers and the 6 tribes. Tick **51 factions** in the Mods window and
  every one of the 45 cities can have its own ruler, with 24 new flags.
- The Select Ruler window gets pages when a scenario has more than 18 rulers.
- The Scenario Editor can make such scenarios. They are marked **[51]**, because they only work with
  this setting.
- These games have ten save slots of their own, separate from your normal saves. They are not in the
  Steam Cloud; use Export in Save Files to keep a copy.

### Portrait Editor
- Replace any of the game's 684 portraits, or add up to 300 new ones for created officers and
  scenarios.
- Use pictures of any size: drag and zoom until the face fits, with a preview in the game's colours.
- The *Game look* slider brings photos and paintings closer to the style of the originals.
- Browse portraits by who uses them, back up your own, share them, or restore the originals.

### Save Files
- See the ruler, date, scenario, cities, officers and more for every save.
- Export saves to a `.zip` file and import them on another PC. If a slot is in use, both saves are
  shown side by side.
- Also covers created officers and treasures, and the events you have unlocked.
- Shows how much of the game's Steam Cloud space is used.

> [!WARNING]
> **The game has very little Steam Cloud space: about 3 MB, enough for only four campaign saves**, even
> though it has ten save slots. If you go over that, Steam reports a sync error. This is a limit of the
> game on Steam, with or without this launcher. Keep an eye on the space shown in Save Files, and
> export the saves you want to keep before you delete them.

### Mods
- Tick the mods you want, set their order and start the game. The launcher warns you when two of them
  conflict.
- Import and export mods as `.zip` files.
- Mods are lists of changes, applied to your own game files each time you start the game. The
  original files are never changed, and unticking a mod brings the original back.
- With mods on, a bug of the original game is fixed as well: it no longer freezes when a city is
  defended by an officer without soldiers.

### Included scenarios
All of them are off until you tick them in **Mods**. They then follow the ten original scenarios in
Select Scenario.

| Scenario | Rulers | Needs "51 factions" |
|---|:-:|:-:|
| **The Heroes Assemble:** heroes from 184 to 263 start side by side in January 184, one city per ruler | 21 | No |
| **The Heroes Assemble 51:** the same idea, with a ruler in every city | 45 | Yes |
| **51 Factions Test:** the first campaign (184), with a ruler in every city | 45 | Yes |

Both versions of The Heroes Assemble are modelled on the fictional scenario of the same name in
*Romance of the Three Kingdoms 8 Remake*.

## Installing

You need the Steam version of the game and Windows with the .NET Framework 4 (included in Windows 8,
10 and 11).

1. Download `RTK6_Enhanced_<version>.zip` from [Releases](../../releases) and unpack it
   anywhere.
2. Close the game, run `San6WPK_EN_Patcher.exe` and press **Install**. It finds the game through
   Steam; if it doesn't, use **Browse...** to choose the folder that contains `San6WPK.exe`.
3. In Steam, right-click the game > **Properties** > **General** > **Launch Options**, and paste the
   line the installer shows (it is already on your clipboard).
4. Press **Play** in Steam and pick **English** at the top right of the launcher.

**Updating from version 1.0:** install the new version over it. Your saves, settings and mods are kept.

If you already have the English Patch, install this over it. Your saves and settings are kept.
Installing a separate release of the patch later puts its simple launcher back; install
RTK VI Enhanced again to return to this one.

**Uninstalling:** run `San6WPK_EN_Patcher.exe`, press **Uninstall**, and clear the Launch Options in
Steam. The `Mods` folder stays, so your scenarios and portraits are not lost.

## Good to know

- In scenarios with more than 18 rulers, the three New Ruler buttons of Select Ruler turn the pages
  instead.
- The tools and mods work with the English version. The Japanese version and its launcher buttons stay
  as they are, and you can switch between the two at any time.
- Windows Security (Defender) may report the launcher as a trojan. This is a false positive: it is a
  small unsigned program that starts the game. Its source code is in this repository and in every
  release. If it gets quarantined, restore it under Windows Security > Virus & threat protection >
  Protection history.
- The game draws all portraits with one shared set of 234 colours, mostly browns and skin tones, so
  bright pictures look duller.
- Portraits you *replaced* are not included when you export a scenario. Use **Back Up** in the
  Portrait Editor to share them.

Bug reports with a screenshot are welcome in [Issues](../../issues).

## For modders and developers

| Path | Contents |
|---|---|
| [`docs/MODS.md`](docs/MODS.md) | The mod format, for editing the text files by hand |
| `mods/` | The included scenarios |
| `source/` | Source code of the launcher, the editors and the installer (C#), with `build_release.bat` |

`build_release.bat` uses the C# compiler that comes with Windows. The installer also needs
`San6WPK_EN.patch`, which is in the release `.zip`.

## Credits

- **Motrini**, made with Claude (Anthropic)
- Romance of the Three Kingdoms VI with Power Up Kit © Koei Tecmo. This is an unofficial fan project,
  not affiliated with or endorsed by Koei Tecmo, and it contains no Koei Tecmo game files. 三國志 and
  Romance of the Three Kingdoms are trademarks of Koei Tecmo Games Co., Ltd. You need your own copy
  of the game.
