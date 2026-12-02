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

Every time you're about to enter a new stage there's a chance (14% at first, +8% for each stage
without one, up to 75%) that its boss flies past in the background. Shortly after you arrive, the
stage clears out into a flat arena and the fight starts: the boss's attacks are the only obstacles,
one hit still ends the run, and his health bar runs along the bottom of the screen.

| Stage | Boss | How to hit him |
|---|---|---|
| New York | Rhino | Only from above (stomp or dive kick), and not while he's charging hard |
| Oscorp Labs | Green Goblin | Jump-kick him when he swoops in close |
| Subway | Sandman | Jab him when he comes close; punch through his sand walls |
| The Grid | Electro | Kick him in the air. Phase 2: the floor is live, hold to web up |
| VenomWorld | Venom | Hit him when he lunges in; jump his goo dash |
| Underwater | Doctor Octopus | Hit him up close; in phase 3 the fight moves onto his missile |

Bosses take 3 to 12 hits depending on distance and difficulty, and change phase as their health
drops. Beating one pays Spider-Essence and adds his file to the **Codex** in The Closet (stages are
added when you first visit them).

Debug keys while running: **F9** brings in the current stage's boss, **Shift+F1-F7** jumps to a
stage with its boss waiting.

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
