# RTK VI Enhanced — mod format

A mod is a folder inside `Mods\` in the game folder. Mods hold **changes**, never Koei files: the launcher applies
them to the player's own game files each time the game starts, so mods can be shared freely and combined.

```
San6WPK\
  Mods\
    LiuBeiVolunteers\
      mod.ini          required: name, author, description, EXE patches
      SNDATA01.txt     changes to scenario file 1 (one file per scenario the mod changes)
      NEW_MyScenario.txt  a new scenario added to the list (any number, optional)
      Portraits\          changed and new portraits (optional)
        0060 Cao Cao.png
        0685F Lady Zhen.png
```

## mod.ini

```ini
[Mod]
Name=Liu Bei's Volunteers
Author=Motrini
Version=1.0
Description=Liu Bei rules his own faction from Xinye in 184.

[Exe]
; Number of factions that get a button in Select Ruler, per campaign scenario (1-10).
; Stock: 11, 18, 18, 10, 13, 3, 3, 17, 8, 5. Maximum 18. Needed when a mod adds a playable faction.
RulerLimit.Campaign1=12
; Raw EXE patches: file offset (hex) = original bytes > new bytes. Applied only if the original bytes match.
; Patch.1=3764A0 = 0B > 0C
```

`[Exe]` is optional. All other lines are optional except `Name`.

## Scenario change files (`SNDATAnn.txt`)

One change per line: `<Table> <Index> <Field> = <Value>`. Everything after `;` is a comment.

```
Scenario Year = 184                  ; the header has no index
Officer 448 Position = 0             ; Liu Bei: Ruler
Officer 448 Force = 11
Officer 448 Location = 29            ; Xinye
Faction 11 Ruler = 448
Faction 11 Rel 4 = 20                ; field names may contain spaces
City 29 Owner = 11
Item 5 Owner = 448
```

- **Tables:** `Scenario`, `Officer` (0-649), `Faction` (0-20 rulers, 21-26 tribes, 27-50 additional rulers), `City` (0-50), `Item` (0-79), `Emperor` (0).
- **Fields:** the names the scenario editor writes. To find the one you need, change the value in the editor, save, and look in the file.
  Strength is `STR`; `WAR`, its name before translation patch 1.6.4, still works.
- **Values:** plain numbers (decimal or `0x` hex). References are slot / index numbers, `-1` = none. Packed
  fields (Duty, Growth, ...) take the value of that field only; flag sets (Abilities, Duel Tactics) take a bit mask.
- **Emperor 0:** `City` (where he lives), `Virtue` (0-100), `Portrait`, `Flags` (16384 = the Han has ended, there is no
  emperor) and `Name 0`-`Name 4`. The city he lives in also has bit 16384 in `0x44`, its owner bit 4 in `0xA8`.
- **Text** (`Emperor Name`, `Faction State`) is stored two bytes per field. The scenario editor writes it for you.
- **Options:** the file can also have the lines `Events`, `Intro`, `Ageless` and `EmperorName` of an added scenario (below).
- **Select Ruler:** a faction in a new slot gets its button automatically; `RulerLimit` is not needed for it.
- The scenario editor writes these files too: Open... > Original scenarios.
- **Computed automatically, not allowed in change files:** checksums, the city officer lists (Next in City,
  First Officer) and the faction city lists (Next City, First City) and the rank holder lists. The launcher rebuilds them from Location and
  Owner after applying all mods.

## Added scenarios (`NEW_*.txt`)

A new scenario shown after the ten original ones. The scenario editor (`San6WPK_ScenarioEditor.exe`) writes these files.

```
Base = 1                             ; scenario file it starts from: 1-7 or 16-18
Title = Brothers of Zhuo             ; up to 30 plain letters, digits and punctuation
Rulers = 12                          ; optional, up to 18; leave it out, it is worked out automatically
Events = Off                         ; optional: no historical events (default On)
Intro = Off                          ; optional: no opening story for the player's ruler (default On)
EmperorName = Zhuge Liang            ; optional: an emperor of your own, up to 12 letters, digits, spaces and . , ' ( ) -
Ageless = On                         ; optional: everyone counts as 30, is at full ability, never dies of old age (default Off)
Officer 448 Force = 11               ; then normal change lines
```

- Up to 14 added scenarios can be active at once. They are written to `SNADDnn.MD`.
- The scenario keeps the rules and historical events of its base, unless `Events` is off.
- It starts from the original base file; changes that other mods make to the base scenario are not included.
- The game's speech windows stay blank when the speaker's name has more than 4 letters. So the launcher stores a longer emperor
  name as a code of 4 letters and adds the full name to the name dictionary in `San6WPK_MOD.exe`. This also repairs names of
  5-8 letters in scenarios made before. With the mod switched off, a save of that scenario shows the code (such as `~a1b`).
- Saves made in an added scenario also load in the unmodded English game, but `Events`, `Intro` and `Ageless` only work with the mod on.

## More than 21 rulers

A scenario that uses a faction from 27 to 50 needs the setting **51 factions** at the bottom of the Mods window. The launcher
marks it [51] and offers to turn the setting on when you tick the mod. The scenario editor uses these numbers by itself once
0-20 are taken.

- With the setting on, there is room for relations between all 51 factions (`Faction 27 Rel 4 = 20`, `Rel 0`-`Rel 50`).
- With more than 18 rulers, the Select Ruler window has pages. This does not need the setting: 19 to 21 rulers get two pages.
- The games have their own saves in `Documents\KOEI\RTK VI Enhanced`. A normal save can be imported there, not the other way round.
- The flags of the additional factions are in `SAN6F51.S6`, which the launcher writes.

Game rules are not part of a mod. The launcher keeps the player's own in `San6WPK_EN_Rules.ini` and puts them into
`San6WPK_MOD.exe` together with the mods.

## Portraits (`Portraits\*.png`)

One PNG of exactly 96 x 120 pixels per portrait. The number at the start of the name decides what it is; text after it is a note.
The launcher's Portrait Editor makes these files (in the mod `MyPortraits`) and fits pictures of any size.

- `0001`-`0684` replaces that portrait of the game, for everyone who uses it.
- `0685M`-`0984M` or `0685F`-`0984F` adds a portrait: `M` puts it with the men, `F` with the women in Create Officer.
  Scenarios can use it too (`Officer 238 Portrait = 685`). At most 300, for all ticked mods together.
- All portraits share one palette of 234 colours (numbers 12-245 of `Palette.S6`). Other colours become the nearest one.
- Two mods with a different picture for the same number conflict; the later one wins.

| Numbers | Used for |
|---|---|
| 1-520 | officers of history, one each, the same in every scenario |
| 521-538 | nobody (copies of the tribal portraits: 521/522 Xiongnu, 523/524 Wuhuan, 525/526 Qiang, 527/528 Shanyue, 529 Di King, 530-538 Di Officer) |
| 539-550 | tribes: king and officers of Nanman, Xiongnu, Shanyue, Wuhuan, Qiang, Di |
| 551-620 / 621-650 | Create Officer: men / women |
| 651-684 | events, searches, envoys, bandits (Hua Tuo, Diaochan, the emperors...) |

651-684 can also be chosen in Create Officer after a double-click on the empty spot in the top right corner of its "Born" box.

## Sharing mods

Export (Mods window or scenario editor) writes one `.zip` holding the mod folder; Import adds it. Any zip with a
`mod.ini` works, so a hand-made one is fine too. Only `mod.ini`, `SNDATAnn.txt`, `NEW_*.txt`, `README*.txt` and the
portraits are exported and imported; everything else is ignored. New portraits that a scenario uses but that belong to another ticked
mod (such as `MyPortraits`) are put into the package. **Replaced** portraits (1-684) of another mod are not: whoever gets the
scenario sees the original faces, unless you also send your portraits (Portrait Editor > Back Up).
Import gives a new portrait another number, in the picture's name and in the scenario, when its number is already taken by a
different picture of an installed mod. Players need a launcher with mod support. Importing a mod with raw EXE patches asks for confirmation first.

## Conflicts

Two ticked mods conflict when both set the same value of the same **original** scenario (`SNDATAnn.txt`), or the same
EXE byte, to different values, or when both bring a different picture for the same portrait. The later mod wins. Added scenarios (`NEW_*.txt`) are separate files and cannot
conflict. Only identical fields are compared: two mods can still contradict each other in meaning without a warning.

## How the launcher applies mods

1. Enabled mods are applied in load order. If two mods set the same field (or EXE byte) to different values,
   the launcher warns and the later mod wins. Ruler limits take the highest value asked for.
2. For every scenario a mod changes: stock `SNDATAnn.S6` + changes → lists rebuilt → checksums fixed →
   `SNDATAnn.MD`.
3. `San6WPK_EN.exe` is copied to `San6WPK_MOD.exe`; the scenario file names of changed scenarios are redirected
   to `.MD`, ruler limits and raw patches applied. The game is started from `San6WPK_MOD.exe`.
4. Changed portraits are put into a copy of `Kaodata.s6`, `KAODATA.MD`. New ones go into `KAOADD.MD`, which the game program
   reads through a small addition to `San6WPK_MOD.exe`.
5. Nothing original is modified. With no mods enabled (or in Japanese), the normal EXE is started.

## Making a mod

Use the Scenario Editor and the Portrait Editor; they write all of these files. Editing the text files by hand is only
needed for things the editors do not offer. The Mods window shows what is wrong with a file that has a mistake.
