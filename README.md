# Endless Web

A 2D Spider-Man endless runner made for CIS 580 (Game Programming) at Kansas State University.

Spider-Man is on the run across the rooftops of New York: a task force is hunting him as a suspect in
crimes he didn't commit, and he doesn't know why. Run, jump and web-swing as far as you can, take
down The Vigilante Task Force, dodge bullets, pylons and pumpkin bombs, and collect Spider-Essence to spend on
continues, upgrades and new suits in The Closet.

Built with MonoGame 3.8.6 (DesktopGL) and .NET 9, on top of the CIS 580
[game architecture starter project](https://github.com/ksu-cis-580/game-architecture).

## How to play

| | Keyboard | Gamepad |
|---|---|---|
| Jump (hold for a higher jump) | Space or A | A or right trigger |
| Web swing: press again in the air and hold, let go to release | Space or A | A or right trigger |
| Attack (what he's doing picks the move) | E or left click | X or right bumper |
| Pause | Esc | Start |

- Attack soldiers to take them out: a jab on a roof, an upward kick going up (reaches flyers), a
  dive kick coming down, a swing kick on a web. Landing on a soldier's head works too. Running into
  one without attacking ends the run, but going over or under one is always fine.
- Shielded soldiers block jabs and upward kicks: dive kick down over the shield, swing kick them,
  or just go over them. Oscorp guards throw a punch: get your jab in first, or kick from the air.
- Right after a hit you plow through: the next soldier you run into goes down too (great for
  VenomWorld's swarms).
- Your spider sense flashes before a threat hits. Shots are dodged by changing height, pylons are
  jumped over (or onto), and pumpkin bombs fly along the line you're on, so get off it.
- Falling into a gap or running into a wall ends the run. You can spend Spider-Essence to continue
  (up to 4 times a run).
- Spend Spider-Essence in **The Closet** on new outfits.

### Bosses

Every time you're about to enter a new stage there's a chance (40% at first, +8% for each stage
without one, up to 90%) that its boss goes past you in the background, on his way into it (gliding, swinging, a wave of
sand, flying, charging, striding on his tentacles). Shortly after you arrive, the
stage clears out into a flat arena and the fight starts: the boss's attacks are the only obstacles,
one hit still ends the run, and his health bar runs along the bottom of the screen.

| Stage | Boss |
|---|---|
| New York | Rhino |
| Oscorp Labs | Green Goblin |
| Subway | Sandman |
| The Grid | Electro |
| VenomWorld | Venom |
| Underwater | Doctor Octopus |

Nobody tells you how to beat them, but they all fight to the same rhythm:

- A run of 3 to 5 attacks. Each one winds up first, with a warning of exactly where it'll go: a red
  line along the height something will come at (low: jump it; high: stay down), a red target on
  the roof where something will land (it sits there: jump it), or a red ring in the air where
  something will hang or go off. Some shots are aimed like the soldiers' guns: the line follows you,
  then holds still for a moment, and that's when to move. If you're up in the air swinging, his
  lines and rings come at your height, so staying airborne is no way out. While he's dangerous he's
  outlined **red**. The warnings get shorter the further you've run.
- Then he comes right up to you, worn out, outlined **white**: any hit lands (punch, kick, come down
  on him, or just run into him). Hit him and he backs off and starts again.

Touching a boss is only deadly while he's red and coming at you himself (the Goblin's glider dive,
Venom springing at you, Rhino's charge, which runs right past you and only needs a jump). A dash
through the air never comes low enough to touch the roof, so getting down onto it always works.

The last hit knocks him up into the middle of the screen, stunned, and Spider-Man leaps up to him:
**MASH ATTACK!** For four seconds every press of attack (or jump) is a hit, adding to your combo
and to the Spider-Essence he'll pay out. Once he's defeated, all of it (his reward plus everything
the hits knocked out of him) counts into your total. Beating Doc Ock up on his missile ends with
Spider-Man diving off it, back down into the next stage.

Bosses take 3 to 12 hits depending on distance and difficulty, and change phase as their health
drops. Beating one pays Spider-Essence and adds his file to the **Codex** in The Closet (stages are
added when you first visit them).

Debug keys while running (number row or numpad): **1-7** jump to a stage (New York, VenomWorld,
Subway, Oscorp, Grid, Underwater, 2099), **Shift+1-7** the same with its boss waiting there, **8**
skips to the next stage, **9** brings in the current stage's boss right now, **0** continues after
a death for free (whatever your essence or continues left).

Your save (essence, best runs, outfits, Codex) is `%LOCALAPPDATA%\SpiderManEndless\save.json` on
Windows (`~/.local/share/SpiderManEndless/save.json` on Linux, `~/Library/Application
Support/SpiderManEndless/save.json` on macOS). Delete it, with the game closed, to start over.

## Building and running

```sh
dotnet build SpiderManEndless.slnx                   # build everything, including content
dotnet run --project SpiderManEndless                # run the game
dotnet run --project SpiderManEndless -- --play      # skip the menus and start a run
dotnet test SpiderManEndless.slnx                    # run the tests
```

## Project layout

| Folder | What's in it |
|---|---|
| `SpiderManEndless.Simulation/` | The game rules: the runner and web-swing physics (`Runner.cs`), the rooftop generator (`RooftopTrack.cs`), enemies, hazards and the spawn director (`HazardField.cs`), essence (`EssenceField.cs`), the bosses (`Bosses.cs`, `BossFight.cs`) |
| `SpiderManEndless/` | The MonoGame side: drawing (`Views/`), menus, The Closet and the Codex (`UI/`), audio, input and save data |
| `SpiderManEndless.Content/` | Art, sound, music and fonts, plus the content builder |
| `CIS580/` | The starter project's framework (app flow, input, audio, UI, settings) |
| `Tests/` | Unit tests for the simulation and the framework |
| `Docs/` | The starter project's documentation for the framework |

## Credits

Every asset's source and license is listed in [ASSETS.md](ASSETS.md). Spider-Man and all related
characters belong to Marvel. This is a non-commercial fan project made for a class.
