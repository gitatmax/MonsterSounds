# MonsterSounds

Plays audio files (mp3/wav/ogg/aiff) from any monster as it walks, matched by
name. Ships with sounds for the Clown, Upscream, Rugrat, Spewer, Loom, Robe,
Mentalist, Gambit, Oogly, and Chef (who shuffles through a set of three),
all enabled out of the box. Sounds are positional, so you hear where the
monster is and it fades with distance. A clip longer than one step plays
through as a loop while the monster keeps moving, never stacking on itself.

Add your own by dropping audio into the `sounds/` folder and adding a line to
`sounds/monsters.txt`, which documents the format at the top of the file. No
rebuild needed. A monster can have one sound, or several separated by commas
(`chef-1.mp3, chef-2.mp3, chef-3.mp3`, or just `chef-*.mp3`), in which case
each play picks one at random.

## Settings

All in `BepInEx/config/MonsterSounds.cfg`, editable from any config editor
without touching `monsters.txt`. Changes apply immediately, even mid-game.

- **Sound per monster** (`[Monsters]`, `<Monster> Sound`): `Default` plays
  that monster's sounds from `monsters.txt`. Or pick any audio file in the
  `sounds/` folder, so the Clown can have the Chef's sound. Files you add show
  up in the list after a restart.
- **Radar** (one of the `Sound` choices): the monster pings on a timer whether
  or not it is moving, faster the closer it gets, so you can track it by ear.
- **Volume slider per monster** (`[Monsters]`, `<Monster> Volume`): 0 is
  silent, 1 is full. Each starts at that monster's volume from
  `monsters.txt`.
- **On/off switch per monster** (`[Monsters]`): a monster you switch off
  keeps the game's own sounds.
- **HearingDistance** (`[General]`): how far away, in meters, you can hear
  every monster, from 0 to 200. At 0, the default, each monster keeps its own
  distance from `monsters.txt` (25 to 30m for the shipped sounds).
- **Enabled** (`[General]`): turns every sound off at once.

**Requires** [BepInEx](https://thunderstore.io/c/repo/p/BepInEx/BepInExPack/).

**Not host only.** Anyone who wants to hear the sounds installs it. Sounds are
local, so host, guests, and singleplayer all work.

Install by copying the whole `MonsterSounds/` folder, DLL plus its `sounds/`
subfolder, into `BepInEx/plugins/`. General settings live in
`BepInEx/config/MonsterSounds.cfg`, written on first run.

---

Made by [Maxwell White](https://maxwellwhite.org), open to new projects.
