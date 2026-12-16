# Assets & Credits

Where every asset in this project came from and what license it's under, including the ones I made
myself. Content files live in `SpiderManEndless.Content/Assets/`.

This is a non-commercial fan project made for a university class (CIS 580, Kansas State University).
Spider-Man and all related characters belong to Marvel. Some assets below (the Spider-Man sprites, the
music and the app icon) are owned by Marvel, Activision or Gameloft and are used without permission,
only for this class project. It isn't for sale and isn't meant to be published or distributed.

## Starter code and tools

- **CIS 580 Game Architecture starter project** - the base this game is built on (the `CIS580/`
  framework, app flow, menus, input, audio, settings, tests, and the docs in `Docs/`), by Professor
  Nathan Bean and the K-State CIS 580 course staff. <https://github.com/ksu-cis-580/game-architecture>
- **MonoGame 3.8** (DesktopGL) - game framework. <https://monogame.net>, Microsoft Public License (Ms-PL).
- **.NET 9** - Microsoft. <https://dotnet.microsoft.com>
- **AI assistance** - Claude (Anthropic) was used to help write and edit parts of the code and
  comments, and wrote the one-off scripts used to cut, recolor and pack some of the art and to synthesize and
  process some of the sound effects (noted below; the scripts aren't part of the project). <https://claude.ai>

## Art

### Made by me

- `Textures/task_force_pylon.png` - the task force pylons.
- `Textures/spider_sense.png` - the spider sense warning.
- `Textures/daily_bugle_board.png` - the Daily Bugle news board (3 frames, the lamp glinting).

### Drawn in code (no image files)

- Spider-Essence orbs (`Views/EssenceArt.cs`).
- Bullets, drop shadows, jetpack flames, aim lasers, explosions and dust (`Views/WorldView.Hazards.cs`).

### From other people

- `Textures/dawn1-7.png`, `Textures/night1-5.png` - parallax city layers (sky first, then buildings
  far to near), used by `Views/CityBackdrop.cs` for the dusk and night skylines. `dawn7.png` is a
  flattened preview of the whole dusk scene and isn't loaded.
  From **Free City Backgrounds Pixel Art** by Free Game Assets (CraftPix):
  <https://free-game-assets.itch.io/free-city-backgrounds-pixel-art>. Free download; the store page
  doesn't list license terms, so use is per the license file included with the pack.
- `Textures/day1-6.png` - the daytime skyline. Recolored copies of `dawn1-6.png` (each layer's
  brightness remapped onto a blue day palette), so same source and license as the dawn layers.

- `Textures/tileset_city_free.png` - building tileset (16x16 tiles), and
  `Textures/background_tileset_city_free.png` - the city skyline used for parallax.
  From the **Free Retro City asset pack** by MariaParraGames ("FREE TILESET by MP" on the image).
  <https://mariaparragames.itch.io/free-retro-city-assetpack>
  License (from the itch.io page): free for personal and commercial use, can be edited,
  can't be redistributed or resold. Credit is optional, but here it is anyway.

- `Textures/spiderman.png` - Spider-Man sprites from the Game Boy Advance game
  *Spider-Man: The Movie* (Activision, 2002). Sheet ripped by ZiggytheNinja (credit is printed on
  the sheet), downloaded from The Spriters Resource:
  <https://www.spriters-resource.com/game_boy_advance/spidermanthemovie/asset/58021/>
  I removed the green background and the web lines that were baked into the sheet.
  Marvel/Activision property, used without permission for this class project only.
- `Textures/Game Boy Advance - Spider-Man_ The Movie - Playable Characters - Spider-Man.png` -
  the original unedited sheet from the same link. Not loaded by the game.
- `Textures/spiderman_symbiote.png` - Symbiote Suit costume. A recolor of `spiderman.png`
  (generated with a script: red/blue suit colors remapped to black with silver highlights, silver
  lenses, motion trails turned silver, and a small white spider logo hand-placed on the chest of every
  frame the game draws). Same source as `spiderman.png`.
- `Textures/spiderman_ironspider.png` - Iron Spider Suit costume. A recolor of `spiderman.png` in
  my red-and-gold palette (recolored with a script): one red suit with gold
  only on the eyes, the spider symbol (its top legs are the shoulder pads, on his chest or back
  depending on which side faces us), a cuff at each wrist and the boots. Every gold spot is placed by
  hand per frame. Same source as `spiderman.png`.
- `Textures/spiderman_ironspider_arms.png` - Iron Spider's gold spider arms, drawn behind him on the
  attack frames (one padded cell per frame, see `Views/SpiderArms.cs`). Made with a script.

- `Textures/suit_classic.png`, `Textures/suit_symbiote.png` and `Textures/suit_ironspider.png` - costume card artwork shown in the
  Closet's Outfits screen, cropped and scaled down from fan art:
  - `suit_classic.png` by Giuliano224, based on the *Amazing Spider-Man* (Vol. 6) #42 Marvel
    Masterpieces III variant cover by Greg Hildebrandt and Tim Hildebrandt:
    <https://www.reddit.com/r/Spiderman/comments/1mzz90i/ive_turned_this_cover_art_into_raimis_spiderman/>
  - `suit_symbiote.png` by justartsketches: <https://www.instagram.com/p/CtCMsJsSWEL/>
  - `suit_ironspider.png` - "[OC] Iron Spider drawing" by u/AidenMcFaden
    (<https://www.reddit.com/user/AidenMcFaden/>; signature in the bottom-left corner of the
    original), posted to r/Spiderman:
    <https://www.reddit.com/r/Spiderman/comments/1fqrr55/oc_iron_spider_drawing/>.
  Used without permission for this class project only.

- The boss-reward suits and Peter Parker - recolors of `spiderman.png` (same frame layout), all recolored
  with a script from the same hand-placed per-frame marks as Iron Spider (eyes, head, torso,
  forearms, hands, boots and knees). Same source as `spiderman.png`:
  - `spiderman_armor.png` - Spider-Armor MK I (Rhino's reward): silver plates, black legs and gloves
  - `spiderman_ff.png` - Future Foundation suit (Sandman's): white, black side panels, eyes and spider
  - `spiderman_damaged.png` - Battle Damaged suit (Green Goblin's): scuffed classic suit, mask torn
    open over his hair and face, rips at the shoulder, forearm and knee
  - `spiderman_electroproof.png` - Electro-Proof suit (Electro's): navy with orange pads
  - `spiderman_ultimate.png` - Ultimate black suit (Venom's): purple-sheened black with a big white
    spider front and back (his webs are purple in game)
  - `spiderman_superior.png` - Superior Spider-Man suit (Doctor Octopus's): red and black, black spider;
    `spiderman_superior_arms.png` is Iron Spider's arm overlay redrawn in red (his robot arms, on attacks)
  - `spiderman_peter.png` - Peter Parker in street clothes, colored after the sheet's own "Level
    Entrance" frames (brown jacket, blue shirt, black trousers, his face and hair)
- Costume card artwork for those suits, cropped and scaled down to 320x400 from images supplied by
  the developer (fan art and official Marvel art). Sources traced by reverse image search on
  December 10, 2026. Used without permission for this class project only:
  - `suit_ultimate.png` - black suit Spider-Man leaping in front of the moon with bats and a
    graveyard (artist's monogram bottom middle of the original). Artist unknown. Found via
    <https://www.reddit.com/r/Spiderman/comments/1twx6dz/important_questionhow_long_should_spiderman_have/>
  - `suit_ff.png` - Future Foundation Spider-Man fan art, signed on a scroll in the bottom left.
    Artist unknown. Found via <https://www.pinterest.com/pin/427349452122357606/>
  - `suit_superior.png` - **Humberto Ramos**, his variant cover for *Superior Spider-Man* (2013) #1
    (Marvel). The same figure as the published cover, but the published cover has a city behind
    him, not the crowd of Doc Ock heads, so this is an edited or alternate version of it.
    <https://marvel.fandom.com/wiki/Superior_Spider-Man_Vol_1_1>
  - `suit_electroproof.png` - Electro-proof suit art from *Spider-Man Unlimited* (Gameloft)
  - `suit_armor.png` - a Spider-Armor MK I recolor of **Mike Wieringo and Karl Kesel**'s variant
    cover for *The Amazing Spider-Man* Vol. 2 #525 (Marvel, December 2005; signed "Ringo! / Kesel"),
    where he's in his classic suit. Recolorist unknown.
    <https://marvel.fandom.com/wiki/Amazing_Spider-Man_Vol_2_525>
  - `suit_damaged.png` - battle damaged Spider-Man by **Jim Cheung**, signed "Morales" (probably
    inker Mark Morales). Found via
    <https://www.reddit.com/r/Spiderman/comments/giwwyh/battle_damaged_spidey_by_jim_cheung/>
  - `suit_peter.png` - Peter Parker with his camera (comic panel on an orange city backdrop).
    Original publication unknown. Found via
    <https://www.reddit.com/r/Spiderman/comments/1heutst/how_is_peter_parker_as_a_photographer/>

- `Textures/task_force_soldier.png` - the task force soldiers. Cut out of **Open Gunner Hero
  Version 2** by Master484 (credit and license are printed on the sheet), OpenGameArt:
  <https://opengameart.org/content/open-gunner-starter-kit>. License: **CC-BY 3.0**,
  so the credit has to stay. I removed the purple background and packed just the left-facing
  frames I use (run cycle, stand, duck, jump, hurt, aim up/down) into a 64x64 grid,
  then darkened them so they still read red and blue like
  Spider-Man, but murkier and more military.
  The original sheet is kept unedited in `Textures/Originals/open_gunner_hero_v2.png` (not loaded).

- `Textures/pumpkin_bomb.png` - **Mini Pumpkin 16x (Minecraft style)** by JoeEnderman, OpenGameArt:
  <https://opengameart.org/content/mini-pumpkin-16x-minecraft-style>. License: **CC0** (public domain).

- `Textures/Bosses/*.png` - the six boss sprite sheets (Rhino, Green Goblin, Electro, Sandman,
  Doctor Octopus, Venom). Cut out of sprite rips from [The Spriters Resource](https://www.spriters-resource.com),
  kept unedited in `Textures/Originals/Bosses/`:
  - `rhino_snes.png`, `green_goblin_snes.png`, `doctor_octopus_snes.png` - SNES rips
  - `venom_separation_anxiety_snes.png` - Venom (Eddie Brock) from *Venom/Spider-Man: Separation
    Anxiety* (SNES), Playable Characters sheet
  - `electro_custom.png` - Custom / Edited, Marvel Comics Customs, Spider-Man Characters: Electro
  - `sandman_arcade.png` - arcade rip

  Sliced, cleaned of their backgrounds, flipped to face left, resized so everyone but Rhino and Venom
  is about Spider-Man's size, and packed into even cells with a script, which also wrote the frame list and face spots in
  `SpiderManEndless/Views/BossSheets.Generated.cs`.
  The other rips in that folder (Hobgoblin, the GBA Sandman, the arcade Electro and Venom,
  *Lethal Foes* Venom, ripped by Neon Streak) are alternates and aren't used. Marvel property, used without
  permission for this class project only.
- `Textures/Bosses/rock_pile.png` - the rubble Rhino throws. **Rock Pile** by FunwithPixels,
  OpenGameArt: <https://opengameart.org/content/rock-pile>. License: **CC-BY 4.0**.
- `Textures/Bosses/boss_bar_frame.png` and `boss_bar_fill.png` - the boss health bar. **Edited by me** from
  **Futuristic Health Bar** by **CharlExMachina**, OpenGameArt:
  <https://opengameart.org/content/futuristic-health-bar> (**CC0**). The originals and my Aseprite
  files are in `Textures/Originals/HealthBar/`. The same script
  recolored the fill from blue to red and blanks the "HP" box, where the game draws the boss's face.
- `Textures/Bosses/electro_beam.png` - Electro's crossing beams. A copy of the Grid's yellow lightning
  sheet (`Textures/Originals/Lightning_Yellow.png`) laid out like `grid_beam.png`, so same source.

- `Textures/spiderman_darkspider.png` - the Dark Spider suit (the final boss, and the costume you win
  for beating him), based on the Dark Suit from *Marvel's Spider-Man* (Insomniac Games, 2018). **Made by
  me**: a recolor of `spiderman.png` (same frame layout), so the same GBA sprites underneath. The red
  long-legged spider on his chest and back is stamped on every frame (the boss's own frames too) with a
  script, using the same per-frame marks.
- `Textures/dark_spider_logo.png` - the final boss's dark spider logo (on his pylons, all over 2099
  during his fight, and in the credits). **Made by me**.
- `Textures/Bosses/dark_spider.png` - the final boss's frames, cut out of `spiderman_darkspider.png`,
  flipped to face left and packed with a script (which also wrote
  `SpiderManEndless/Views/BossSheets.DarkSpider.Generated.cs`). Peter Parker at the end is the
  "Level Entrance" frames of the same sheet.
- `Textures/suit_darkspider.png` (the Outfits card) - a comic panel of Spider-Man alone in his
  black and red "Black Widow" suit (Deadpool isn't in the panel or the game), from the comic series
  **Spider-Man/Deadpool** (Marvel, 2016) by Joe Kelly (writer), Ed
  McGuinness (pencils), Mark Morales (inks) and Jason Keith (colors). The suit debuted in
  *Spider-Man/Deadpool* #8 (August 2016) and is the Dark Suit in *Marvel's Spider-Man* (2018),
  unlocked by finishing Black Cat's stakeouts. The exact issue and page of this panel are unknown. Found on a
  ComicVine forum thread:
  <https://comicvine.gamespot.com/forums/battles-7/spider-man-new-suit-vs-black-panther-and-wolverine-1813819/>.
  Marvel's, not mine; used only for this class project.
- `Textures/Credits/darkspiderman.jpeg` - "Stealth Suit" Spider-Man fan art by **Glen Canlas**
  (signed on the right side of the picture). Used without permission for this class project only.
- `Textures/Credits/dark_spider_lineup.png` (shown in the credits) - put together with a script
  from my sheet and logo.
- `Textures/Credits/` - pictures shown during the credits (any .png, .jpg or .jpeg dropped in here is shown).
- `Textures/webnet.png` - Spider-Man's web net, shot over each boss in the credits' ending. **Made by me**.
- `Textures/Bosses/spider_mech.png` - the final boss's spider mech (head, body, and the two halves of a
  leg; the game puts the eight legs together and walks it). **Made by me**.
- `Textures/Bosses/peter_unmasked.png` - Peter Parker knocked flying at the end of the final boss.
  **Made by me** (scaled back down to 1x from a screenshot of the original).

- `Textures/background.png` (submenu background) and `Textures/gradient.png` (message box fill) -
  procedurally generated placeholders that came with the starter project, public domain.

## Main menu and campaign

Peter's apartment (the main menu) and the campaign's comic book on his desk.

- `Textures/Menu/furniture.png` - the apartment's furniture (desk, wardrobe, bookshelf, TV, cabinet,
  computer), drawn at 3x. **Pixel Furniture** by OblivionStudio:
  <https://oblivionstudio.itch.io/furniture>. Name-your-own-price; the page says it can be used in any
  game, commercial too.
- `Textures/Menu/indoor_tiles.png` - the floor, rug, window frame, clock and picture. **Indoor
  Tileset** by Jana Ochse (2D!PIXX, www.2dpixx.de): <https://opengameart.org/content/indoor-tileset>.
  CC-BY 4.0 (from the LICENSE.TXT that comes with it).
- `Textures/Menu/ui_button.png`, `ui_button_hover.png`, `ui_arrow.png`, `ui_arrow_hover.png` - the
  blue tech buttons and arrows. **UI Set** by Gumichan01: <https://opengameart.org/content/ui-set>.
  CC-BY-SA 3.0.
- `Textures/Menu/node_ring.png`, `node_gem.png` - the campaign's chapter nodes: **Turtle Shell
  Ring** by AntumDeluge (Jordan Irwin): <https://opengameart.org/content/turtle-shell-ring>.
  CC-BY 3.0 / OGA-BY 3.0. Split into the ring and a grey gem (so the game can color the gem per stage)
  by a script.
- `Models/closed_book.obj` - the closed comic book. **3D Book Template**:
  <https://opengameart.org/content/3d-book-template>. OGA-BY 3.0.
  `Textures/Menu/book_closed.png` is its texture, made by a script: the comic cover on the front,
  a red web on the back, page edges and the spine.
- `Models/open_book.obj` and `Textures/Menu/book_open.png` - the open book (the first, red book of
  the 16) and its quarter of the texture, exported from `booksexport.blend`. **Open Books** (made for
  the AnyRPG Engine): <https://opengameart.org/content/open-books>. CC0 (public domain).
- `Textures/Menu/comic_cover.png` - the comic's cover: *Web of Spider-Man* #1 (Marvel, 2024), cover
  art by Greg Capullo, colors by FCO Plascencia. Marvel property, used without permission for this
  class project only.
- `Textures/Menu/desk_wood.png` - the desk's wood. Generated by a script (Claude). Public domain.
- The comic pages (panels, caption boxes, stamps, halftone dots) are drawn in code
  (`Views/ComicPages.cs`), using the stage backdrops, boss sheets and suit portraits listed elsewhere here.
- The room's wall, door, window blinds and padlock, the Daily Bugle clipping, the corner web and the
  suit HUD are drawn in code (`UI/ApartmentScene.cs`, `UI/MainMenuLayer.cs`).
- `Audio/Sfx/Zap.wav` and `Audio/Sfx/GunShot.wav` - Electro's shocks and the final boss's pistol. Generated by a script (Claude). Public domain.
- `Audio/Sfx/BookFlip1-13.wav` (not 7) - the book's page turns and its cover opening and closing.
  **Book Flip Sounds**: <https://opengameart.org/content/book-flip-sounds>. CC0 (public domain).

## Controls icons

- `Textures/Keys/key_*.png` - every key from **Gerald's Keys** (letters, numbers, Shift, Ctrl, Alt,
  Space, Esc, and the blank keys other keys' names are written on):
  <https://opengameart.org/content/geralds-keys-0>. CC0 (thanks, Gerald!).
- `Textures/Keys/mouse_left.png` - the left-click half of **Mouse Click Icon**:
  <https://opengameart.org/content/mouse-click-icon>. CC0.
- `Textures/Keys/pad_*.png` - the gamepad buttons (A, B, X, Y, bumpers, triggers, sticks, d-pad,
  Back, Start), cut from **Gaming Console Controller [Buttons]** by **zaphgames**:
  <https://opengameart.org/content/xbox-360-controller-buttons-0>. CC0 (thanks, zaphgames!).

## Music

Main menu and in-run music is from **Spider-Man Unlimited** (Gameloft, 2014, Android/iOS/Windows
Phone), composed by Pascal Dion. The tracks are from the game rip on KHInsider:
<https://downloads.khinsider.com/game-soundtracks/album/spider-man-unlimited-gamerip-2014-android-ios-windows>
Gameloft/Marvel own the music. The game was shut down in 2019 and can't be downloaded from the offical source or played anymore;
it's used here without permission for this class project only.

| File | Track | Used for |
|---|---|---|
| `Audio/Music/Title Loading.mp3` | "Title Loading" | Title screen ("press any button") |
| `Audio/Music/Title Menu.mp3` | "Title Menu" | Main menu |
| `Audio/Music/Title Submenu.mp3` | "Title Submenu" | Options and pause menus |
| `Audio/Music/Levelup.mp3` | "Levelup" | Jingle for a new best distance |
| `Audio/Loops/Action A.wav` | "Action A" | Run music (random pick) |
| `Audio/Loops/Action B.wav` | "Action B" | Run music (random pick) |
| `Audio/Loops/Tutorial.wav` | "Tutorial" | Run music (random pick) |
| `Audio/Loops/Boss A.wav` | "Boss A" | Every boss fight (loops from 20.132 s) |
| `Audio/Music/Super Attack Preparation.mp3` | "Super Attack Preparation" | A beaten boss's last hits (mash attack) |
| `Audio/Music/Super Attack 01.mp3`, `Super Attack 02.mp3` | "Super Attack 01/02" | A boss defeated (one or the other) |
| `Audio/Loops/Mechtopus Part1-4.wav` | "Mechtopus Part 1-4" | The final boss, one part per phase (each part's intro, then the loop they share) |
| `Audio/Music/Mechtopus KO Preparation.mp3` | "Mechtopus KO Preparation" | The final boss's last hits (mash attack) |
| `Audio/Music/Mechtopus KO.mp3` | "Mechtopus KO" | The final boss defeated (his ending) |
| `Audio/Music/Mothership In.mp3` | "Mothership In" | The credits |
| `Audio/Music/Mothership Out.mp3` | "Mothership Out" | After the credits (Continue Run / Main Menu) |

The `Loops/` files are the same songs converted to 16-bit .wav so the game can loop them past the
intro (loop points are in `Audio/GameAudio.cs`).

The other .mp3 files in `Audio/Music/` (Subway, Mission Complete, etc.) are from
the same rip. They aren't built into the game (`Builder.cs` only builds the tracks above); they're
saved for boss fights and other screens later.

`Audio/Music/menu_loop.wav` and `Audio/Music/game_loop.wav` are the starter project's placeholder
loops (procedurally generated, public domain). They still get built but the game doesn't play them.

## Sound effects

### Made by me

- `Audio/Sfx/WebThwip1-4.wav` - web shooting. Designed by me in Thwip Lab, a synthesizer page Claude
  built for this project (all synthesized, no samples). The settings are saved in
  `Audio/Sfx_Originals/thwip-settings.json`.
- `Audio/Sfx/AirDash.wav` (close-call whoosh), `LaserBurst.wav` (task force gunshots) and
  `Pickup4.wav` (a soldier bursting into essence) - made by me in **bfxr**
  (<https://www.bfxr.net>). `Hit.wav` and `Jump.wav` are older bfxr sounds that aren't played anymore.
  Originals are in `Audio/Sfx_Originals/`.

### Synthesized by scripts Claude wrote (no samples)

- `Audio/Sfx/WebWhoosh1-4.wav` (swing swoosh), `NimbleJump1-5.wav` (jump) and `WebTension.wav` /
  `WebTension1-3.wav` (web pulled taut) - filtered noise and sine sweeps.
- `Audio/Sfx/PumpkinBlast.wav` (pumpkin bomb explosion) and `PylonSlam.wav` (pylon landing) -
  sine partials and filtered noise.
- `Audio/Sfx/SpiderSense.wav` - "Spider-Man Ultimate Spider Sense" from myinstants.com
  (<https://www.myinstants.com/en/instant/spider-man-ultimate-spider-sense-73763/>), trimmed,
  faded out at the end and turned up, as 44.1 kHz mono.

### From other people, processed by a script

- `Audio/Sfx/PunchLight1-4.wav`, `PunchHeavy1-4.wav` - trimmed and normalized from the
  **37 hits/punches** pack by Independent.nu (Ljudbank), OpenGameArt:
  <https://opengameart.org/content/37-hitspunches>. License: **CC0**.
  Light = hits 10, 11, 14, 17; heavy = hits 23, 28, 31, 22.
- `Audio/Sfx/EssencePickup.wav` - the main pop of `bubbles-single1.wav`, pitched up a fifth, layered
  with a high-passed `gem-gather-orig.wav` (layered by a script).
  - `bubbles-single1.wav` from **Bubble Sound Effects** by BMacZero (Brian MacIntosh), OpenGameArt:
    <https://opengameart.org/node/118339>. License: **CC0**.
  - `gem-gather-orig.wav` from **gem collect sfx** by Bobjt, OpenGameArt:
    <https://opengameart.org/content/gem-collect-sfx>. License: **CC0**.
- `Audio/Sfx/ui_blip.wav` - trimmed from `beep.wav` (a plain 5.4 kHz tone, 0.1 s), supplied by
  me during development. Where it was downloaded from is unknown.
- `Audio/Sfx/spiderman-screaming-no.mp3` - Spider-Man's "no!" scream, from *Spider-Man: The
  Animated Series* (1994, Marvel Films / Saban). Downloaded from Myinstants:
  <https://www.myinstants.com/en/instant/spiderman-screaming-no-38073/>.
  Marvel property, used without permission for this class project only.
  `Audio/Sfx/ScreamFall.wav` is that clip processed by a script (pitch glide, muffling, fade and
  a synthetic echo tail).
- `Audio/Sfx/Missile Takeoff.wav` - Doc Ock's missile lifting off: 15.5 s to 26 s of
  `295080-07-airplane_take_off-ground_woosh.wav` (the takeoff roar), faded and normalized.
  **Jet airplane take off with strong ground whoosh** by **Soundsnap**, OpenGameArt:
  <https://opengameart.org/content/jet-airplane-take-off-with-strong-ground-whoosh>.
  License: **GPL 3.0**.
- `Audio/Sfx/Missile Rumble.wav` - under it: 4 s to 11 s of `deep_rumble.mp3`, faded.
  **underwater or space engine rumble** by **gmason**, OpenGameArt:
  <https://opengameart.org/content/underwater-or-space-engine-rumble>. License: **CC0**.
- The unedited downloads are kept in `Audio/Sfx_Originals/`.

### From the starter project

- `Audio/Sfx/ui_move.wav`, `ui_confirm.wav`, `ui_back.wav`, `player_join.wav`, `player_leave.wav` -
  placeholder sounds, procedurally generated (synthesized, no samples), public domain.

## Stages

Everything a stage looks like is in `Textures/Stages/`, made with a script out of the packs below. New York and VenomWorld reuse the city art above. Where a pack's
license wasn't on its page, its use follows the license file that came with it.

- **Free Futuristic City Pixel Art Backgrounds** by CraftPix (`future_day*`, `future_night*`, the
  2099 skyline, with its greens and pinks turned blue and violet by the script):
  <https://craftpix.net/freebies/free-futuristic-city-pixel-art-backgrounds/>
- **Free Underwater World Pixel Art Backgrounds** by CraftPix (`underwater*`, the mines):
  <https://craftpix.net/freebies/free-underwater-world-pixel-art-backgrounds/>
- **Power Station Free Tileset Pixel Art** by CraftPix (`grid_day*`, `grid_night*`, with the sky
  swapped for `techy-bg.png`): <https://craftpix.net/freebies/power-station-free-tileset-pixel-art/>
- `techy-tiles-alpha.png` and `techy-bg.png` (the Grid's tiles and sky): **Sci-fi sidescroller
  background** by **Emcee Flesher**, OpenGameArt:
  <https://opengameart.org/content/sci-fi-sidescroller-background>. License: **OGA-BY 3.0**.
- `oscorp1` (the lab's back wall, pipes and chemical channel) is drawn by the script.
- **Factory Asset v.2 - Chemical Lab** by **Blood_seller** (`oscorp2`, `oscorp3`, `oscorp_tank`:
  the tanks; their liquids turned green in the backdrop), itch.io, free:
  <https://blood-seller.itch.io/factory-asset-v2-chemical-lab>
- **Seoul Subway - Free Mini Pack** v1.0.0 (`subway_tiles`, `subway2`, `subway3`,
  `subway_turnstile`, and `Audio/Sfx/TrainArrive.wav`). Free for commercial use, no attribution
  required (LICENSE.txt in the pack), credited anyway. The tunnel's station wall (`subway2`,
  `subway3`) was laid out by the script from the pack's tiles and icons.
- `png_bg.png` (the cave tunnel behind the subway, `subway1`): **Cave Background (Horizontal
  Tiling)** by **Trex0n** (Cal McEachern), OpenGameArt:
  <https://opengameart.org/content/cave-background-horizontal-tiling>. License: **CC0**.
- `cave_texture_nucron.png` (the gravel under the track): from **nucron** on itch.io, most likely
  the **Cave Is Dark** pack: <https://nucron.itch.io/cave-is-dark>. The stalactites (`subway_stalactite`) and
  the rubble they leave (`subway_rubble`) are drawn by the script in the cave's colors.
- `Textures/Stages/underwater_breakwall.png` - the wall at the end of the subway he breaks through
  into the base under the bay, tiled from `Textures/Originals/UnderwaterWall/underwater_tiles.png`
  (most likely from **Water+** by **SciGho**, itch.io: <https://ninjikin.itch.io/water>.
  License: **CC-BY 4.0**).
- Subway train (`subway_train`): **Sci Fi Train** by **FiveBrosStopMosYT** (first frame of the
  engine, passenger car and cargo car GIFs), OpenGameArt: <https://opengameart.org/node/121615>.
  License: **CC-BY 4.0**.
- Under the Bay's flooded-sewer stone (`underwater_tiles`) and Oscorp's factory floor
  (`oscorp_tiles`, with the hazard stripes drawn by the script) are made from the **Power Station**
  pack's tiles; Oscorp's back wall pipes are its tube objects.
- VenomWorld's skies (`venom_day*`, `venom_dusk*`, `venom_night*`) are New York's own layers
  turned dark gray in a haze (sickly green-gray by day, orange-red at dusk, near black at night)
  by the script, which also draws the black symbiote tendrils over the buildings. The symbiote task
  force (this game's soldier sprite, tiny and dark) swarms far off in the sky. Its buildings
  (`venom_tiles`) are New York's tileset in dark gray.
- **Tiny Slime** by **gustavoasilveira** (`slime.png`, 2 frames), OpenGameArt:
  <https://opengameart.org/content/tiny-slime>. License: **CC0**. Recolored black for the flying
  goo that replaces VenomWorld's pumpkin bombs (`venom_flying_goo`).
- `Slime` (Individual Sprites) pack: the blob slime with the red eye, recolored black, for the
  symbiote soldiers' goo bullets (`venom_bullet`). Most likely **Pixel art animated Slime** by
  **rvros**, OpenGameArt: <https://opengameart.org/content/pixel-art-animated-slime>. License: **CC0**.
- **Oscorp Guards** and **Oscorp Guards (Beta)** from Spider-Man (SNES), ripped by **Neon Streak**
  ("Feel free to use, but please give credit"), from The Spriters Resource. The rooftop guards in
  Under the Bay (`oscorp_guard`) and Oscorp Labs (`oscorp_guard_beta`); the original sheets are
  in `Textures/Originals/`, and the script flips them to face left and lines the frames up.
- `symbiotepod.png` (`venom_pod`, the pods that replace pylons in VenomWorld). **Made by me.**
- `slime.png` (`venom_goo`, the symbiote goo covering VenomWorld's roofs and splattered down
  their walls, recolored black). **Made by me**, based on one of the CC0 slime sprites above.
- Recolors of this game's own art, by the script: `venom_soldier` (the task force as symbiotes,
  with the eyes and grin added on every frame), `future_soldier`, `future_tiles`,
  `underwater_tiles`, `future_pylon`, `underwater_pylon`, `grid_pylon`.

Stage music is from the same **Spider-Man Unlimited** rip as the run music (Gameloft, composed by
Pascal Dion), used without permission for this class project only. `Audio/Music/VenomWorld.mp3`
is "VenomWorld" from YouTube:
<https://www.youtube.com/watch?v=xXABezZH1TY&list=PLvyguDubdB89XKSAkfjd1ptTgPv4Xjk2Z&index=23>.

| File | Stage |
|---|---|
| `Audio/Loops/VenomWorld.wav` | VenomWorld |
| `Audio/Loops/Subway.wav` | The Subway |
| `Audio/Loops/Chemical Lab.wav` | Oscorp Labs |
| `Audio/Loops/Mothership In.wav` | (kept for the secret final stage) |
| `Audio/Loops/Tech Lab.wav` | The Grid |
| `Audio/Loops/Underwater.wav` | Under the Bay |
| `Audio/Loops/Action A 2099.wav` | Nueva York 2099 |

These rips play through once instead of repeating. Each .wav (32 kHz, like the run music) plays
to the end of the file, then jumps back to just after its intro. The loop is a whole number of
beats long (found from each song's tempo), so the rhythm carries straight on, and the last 30 ms
of each file are blended into what leads up to the loop start. Subway plays all the way to the end of
the file (its ending is written to lead back in) and goes back to 2.0 s, the end of its intro. Tech Lab is cut at 64.5 s, before its outro. VenomWorld (39.85 s back to 4.0 s) and Mothership In
(52.65 s back to 8.0 s) are cut where the song starts its main part over, so they loop the way
the songs do. Chemical Lab loops from the end of its 2 s intro (1.97 s) to right where the song
stops (93.47 s). The
run music (Action A/B,
Tutorial) works the same way. The loop starts are in `Audio/GameAudio.cs`.

### Stage changes and the Grid's lightning

- `Textures/Stages/portal.png` - the free "Portal" pack (Portal_For_Kroote, `Textures/Originals/Portal`:
  "free to use in personal or commercial projects"), its 16 frames halved and put on one sheet.
- `Textures/Stages/grid_beam.png` - `Textures/Originals/Lightning_Cyan.png` (there's a yellow
  version too, `Lightning_Yellow.png`, for later), turned a quarter so the bolts shoot sideways.
  **Pixel Lightning** by **Marco L.**, OpenGameArt: <https://opengameart.org/content/pixel-lightning>.
  License: **CC-BY 4.0**.
- `Textures/Stages/portal_red.png` - the same portal with its light turned red (the way into VenomWorld).
- `Textures/Stages/tentacles_symbiote.png`, `tentacles_tech.png` - `Textures/Originals/tentacle4.png`
  (**Tentacle** by **SomeUnusualGames**, OpenGameArt: <https://opengameart.org/content/tentacle>,
  **CC0**), recolored black for the symbiote and banded steel-blue
  for the robotic 2099 legs.
- `Textures/Stages/missile.png` - the free missile pack in `Textures/Originals/Missile`, stood on
  end, nose up; 8 frames of its engine lighting. **Missile** by **samoliver**, OpenGameArt: <https://opengameart.org/content/missile-0>.
  License: **CC0** ("No need to credit"), credited anyway.
- The web zip, the wall breaking and the rest of the cutscenes are drawn in code
  (`Views/WorldView.Cutscene.cs`) with Spider-Man's own frames.

## Fonts

All from DaFont, free for personal use: <https://www.dafont.com/theme.php?cat=102>

- `Fonts/KOMIKAX_.ttf` (Komika Axis) - used by `menufont.spritefont`.
- `Fonts/Super Squad.ttf` - used by `gamefont.spritefont`.
- `Fonts/Action Comics Black.ttf` - used by `buttonfont.spritefont`. (`Action Comics.ttf` is the
  regular weight, not used.)
- `Fonts/The Amazing Spider-Man.ttf` - used by `titlefont.spritefont`.

`Fonts/LiberationSans-Regular.ttf` - Liberation Sans 2.1.5 from the Liberation Fonts project,
<https://github.com/liberationfonts/liberation-fonts>, SIL Open Font License 1.1
(see `Fonts/LiberationSans-LICENSE.txt`). Came with the starter project; not used anymore.

## Application icon

- `SpiderManEndless/spideyicon.ico` - the game's window and .exe icon. Made from the cover of
  *The Amazing Spider-Man* (Vol. 5, 2018 series) #54, "Last Remains" Part Five, Marvel Comics,
  published December 9, 2020. Cover art by Patrick Gleason, colors by Edgar Delgado.
  <https://www.marvel.com/comics/issue/77122/the_amazing_spider-man_2018_54>.
  © Marvel. Used without permission as a fan/educational placeholder; not for distribution.
- `SpiderManEndless/Icon.ico` and `SpiderManEndless/Icon.bmp` - the default icons from the MonoGame
  project templates (<https://monogame.net>), Microsoft Public License (Ms-PL).
