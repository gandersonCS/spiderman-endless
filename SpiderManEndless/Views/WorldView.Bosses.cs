using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.UI;
using CIS580.Views;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// The bosses: the one going by in the background before his stage, the fight itself (him, what
/// he throws, his walls and tentacles, Electro's live floor, the sky on top of Doc Ock's missile),
/// and his health bar along the bottom of the screen
/// </summary>
public partial class WorldView
{
    private BossArt _bossArt;
    private Texture2D _disk;

    // what the boss's animation is and when it started (so each one plays from its first frame)
    private string _bossAnimation;
    private float _bossAnimationStart;

    // the health bar: what it shows (eases down after a hit) and the chunk that drains behind it
    private float _barShown;
    private float _barTrail;
    private float _barTrailHold;
    private float _barAlpha;
    private float _barClock;
    private BossId _barBoss;
    private int _barMaxHits = 1;
    private int _barPhases = 1;
    private int _barPhase = 1;

    // the big text across the middle (his name coming in, a phase change, him going down)
    private string _bannerTitle;
    private string _bannerLine;
    private float _bannerStart = -10;
    private float _bannerSeconds;
    private Color _bannerColor = Color.White;

    private float _flashStart = -10;
    private float _launchStart = -100;
    private float _climbPromptStart = -100;

    // the finisher: when it started, and the comic-book words popping up where the hits land
    private float _finisherStart = -100;
    private readonly System.Collections.Generic.List<Comic> _comics = new();
    private readonly record struct Comic(string Word, double X, float Y, float Start, bool Yellow);
    private static readonly string[] ComicWords = { "WHAK!", "POW!", "BAM!", "THWAK!", "KRAK!", "BIFF!", "SMAK!", "ZOK!", "WHAM!", "KAPOW!" };

    /// <summary>The twinkle that marks where he can be hit</summary>
    private static readonly Color GlintColor = new(255, 250, 210);
    private static readonly Color GlintWebColor = new(170, 235, 255);

    private static readonly Color SandLight = new(236, 204, 128);
    private static readonly Color SandDark = new(176, 132, 64);
    private static readonly Color GooBlack = new(20, 18, 30);
    private static readonly Color GooBlue = new(60, 80, 150);
    private static readonly Color Steel = new(150, 158, 170);
    private static readonly Color SteelDark = new(80, 86, 98);
    private static readonly Color ElectricYellow = new(255, 230, 70);
    private static readonly Color ArmorRed = new(255, 60, 40);
    private static readonly Color BossNameColor = new(240, 232, 214);
    private static readonly Color DefeatColor = new(255, 214, 80);

    /// <summary>The final boss's colors: his black suit, and the red of his eyes and spider</summary>
    private static readonly Color DarkSuit = new(16, 16, 20);
    private static readonly Color DarkRed = new(220, 20, 30);

    /// <summary>A plain white disk, for balls and blobs</summary>
    private Texture2D Disk
    {
        get
        {
            if (_disk != null)
                return _disk;
            const int size = 32;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x - size / 2f + 0.5f, dy = y - size / 2f + 0.5f;
                    pixels[y * size + x] = dx * dx + dy * dy <= size * size / 4f ? Color.White : Color.Transparent;
                }
            _disk = new Texture2D(Game.GraphicsDevice, size, size);
            _disk.SetData(pixels);
            return _disk;
        }
    }

    private bool ElectroFight => _session.World.Boss?.Id == BossId.Electro;

    // ================================================================================
    // events
    // ================================================================================

    private void OnBossEvent(GameEvent gameEvent)
    {
        switch (gameEvent)
        {
            case BossFightStarted started:
            {
                var info = Bosses.InfoFor(started.Boss);
                _barBoss = started.Boss;
                _barMaxHits = started.MaxHits;
                _barPhases = started.Phases;
                _barPhase = 1;
                _barShown = 0;
                _barTrail = 0;
                ShowBanner(info.Name, null, BossNameColor, 3.2f);
                break;
            }
            case BossHit hit:
                _effects.Add(new HazardEffect(EffectKind.HitFlash, hit.X, hit.Y, _clock, 0.22f));
                _popups.Add(new Popup(hit.HitsLeft > 0 ? "HIT!" : "K.O.!", hit.X, hit.Y - 50, _clock, ComboColor));
                _barTrailHold = 0.45f;
                break;
            case BossBlocked blocked:
                _effects.Add(new HazardEffect(EffectKind.HitFlash, blocked.X, blocked.Y, _clock, 0.1f));
                _popups.Add(new Popup("BLOCKED!", blocked.X, blocked.Y - 40, _clock, BlockedColor));
                break;
            case BossPhaseChanged changed:
                _barPhase = changed.Phase;
                if (changed.Boss == BossId.DocOck && changed.Phase >= 3)
                {
                    // the launch has its own warning (the alarm); the flash hides the cut to the sky
                    _launchStart = _clock;
                    _flashStart = _clock + BossFight.LaunchSkyAt - 0.15f;
                }
                else
                    ShowBanner(PhaseTitle(changed.Boss, changed.Phase), null, ArmorRed, 2.6f);
                break;
            case BossFinisherStarted:
                _finisherStart = _clock;
                _comics.Clear();
                break;
            case BossFinisherHit finisherHit:
            {
                // a comic-book sound effect where it lands, a different one every time
                uint hash = (uint)(finisherHit.Hits * 2654435761u);
                string word = ComicWords[(int)(hash % (uint)ComicWords.Length)];
                if (_comics.Count >= 4)
                    _comics.RemoveAt(0);
                // spread around him, so they don't stack up on each other
                float angle = finisherHit.Hits * 2.4f;
                _comics.Add(new Comic(word, finisherHit.X + 30 + 70 * MathF.Cos(angle), finisherHit.Y - 10 + 55 * MathF.Sin(angle), _clock,
                    (hash >> 8) % 2 == 0));
                _effects.Add(new HazardEffect(EffectKind.HitFlash, finisherHit.X, finisherHit.Y, _clock, 0.15f));
                break;
            }
            case BossWallBroken broken:
                _effects.Add(new HazardEffect(EffectKind.RockShatter, broken.X + BossWall.Thickness / 2, broken.Y, _clock, 0.8f));
                _popups.Add(new Popup("SMASH!", broken.X, broken.Y - 50, _clock, ShieldBreakColor));
                break;
            case BossUnmasked:
                // the dark suit comes apart: a flash, and it's him
                _flashStart = _clock;
                ShowBanner("PETER PARKER - EARTH-2099 B", null, Color.White, 4.2f);
                break;
            case BossDefeated defeated:
            {
                bool newEntry = _save != null && !(_save.Data.BossesDefeated?.Contains(defeated.Boss.ToString()) ?? false);
                ShowBanner($"{Bosses.InfoFor(defeated.Boss).Name} DEFEATED!",
                    newEntry ? $"+{defeated.Essence} Spider-Essence    New Codex entry in The Closet" : $"+{defeated.Essence} Spider-Essence",
                    DefeatColor, 3f);
                _effects.Add(new HazardEffect(EffectKind.PumpkinBlast, defeated.X, defeated.Y, _clock, 0.55f));
                break;
            }
        }
    }

    // ================================================================================
    // the finisher
    // ================================================================================

    /// <summary>
    /// The finisher: the world dims, and comic-book speed lines burst out from the boss hanging
    /// in the middle of the screen
    /// </summary>
    private void DrawFinisherBackdrop(BossFight boss)
    {
        float t = _clock - _finisherStart;
        float strength;
        if (boss.InFinisher)
            strength = Math.Clamp(t / 0.25f, 0f, 1f);
        else if (boss.Mode == BossMode.Defeated && boss.WasFinished)
            strength = Math.Clamp(1 - boss.ModeSeconds / 0.5f, 0f, 1f);
        else
            return;
        if (strength <= 0)
            return;
        Fill(new RectangleF(-200, -200, World.Width + 400, World.Height + 400), Color.Black * (0.45f * strength));
        var center = new Vector2(BossFight.FinisherX, BossFight.FinisherMidY);
        for (int i = 0; i < 40; i++)
        {
            uint hash = (uint)((i + 7) * 2654435761u + (uint)(_clock * 12) * 97u);
            float a = i * MathF.Tau / 40 + (hash % 100) / 400f;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            float inner = 90 + hash % 60;
            DrawLine(center + dir * inner, center + dir * 700, Color.White * (0.16f * strength), 2 + (hash >> 7) % 4);
        }
        // a glow behind him
        SpriteBatch.Draw(Disk, center, null, new Color(255, 230, 120) * (0.18f * strength), 0, new Vector2(16, 16), 130 / 16f,
            SpriteEffects.None, 0);
    }

    /// <summary>
    /// The finisher's words and counters: comic-book words where the hits land, how many hits, a
    /// "mash it" prompt and how long's left
    /// </summary>
    private void DrawFinisherHud(RooftopTrack track)
    {
        var boss = _session.World.Boss;
        // the words pop and fade (they outlast the finisher by a moment)
        _comics.RemoveAll(c => _clock - c.Start > 0.45f);
        foreach (var comic in _comics)
        {
            float t = (_clock - comic.Start) / 0.45f;
            float pop = t < 0.15f ? 0.6f + 0.6f * (t / 0.15f) : 1.2f - 0.2f * t;
            float alpha = t < 0.7f ? 1 : 1 - (t - 0.7f) / 0.3f;
            var at = new Vector2((float)(comic.X - track.ScrollX), comic.Y);
            DrawComicBurst(at, 30 * pop, comic.Yellow ? new Color(255, 225, 60) : new Color(255, 120, 40), alpha);
            DrawOutlined(comic.Word, at, _font.MeasureString(comic.Word) / 2, (comic.Yellow ? ArmorRed : Color.White) * alpha, 0.62f * pop);
        }

        if (boss == null || !(boss.InFinisher || (boss.Mode == BossMode.Defeated && boss.ModeSeconds < 0.6f && boss.FinisherHits > 0)))
            return;

        // hits so far, big, up top, and the essence they've knocked out of him (he gets it once
        // the boss is down)
        if (boss.FinisherHits > 0)
        {
            string hits = boss.FinisherHits == 1 ? "1 HIT" : $"{boss.FinisherHits} HITS";
            float bump = boss.SinceHit < 0.1f ? 1.25f - 2.5f * boss.SinceHit : 1;
            DrawOutlined(hits, new Vector2(World.Width / 2f, 70), _font.MeasureString(hits) / 2, new Color(255, 225, 60), 1.0f * bump);
            string worth = $"+{boss.FinisherEssence} SPIDER-ESSENCE";
            DrawOutlined(worth, new Vector2(World.Width / 2f, 100), _font.MeasureString(worth) / 2, Color.White, 0.45f);
        }
        if (!boss.InFinisher)
            return;

        // mash it! (slamming in as he leaps up, then flashing), and a bar for the time left
        // (the attack button as a picture: the player's key, or their gamepad's button)
        const string prompt = "MASH {ATTACK}!";
        if (boss.FinisherHitting)
        {
            float flash = (int)(_clock * 8) % 2 == 0 ? 1 : 0.55f;
            DrawOutlinedWithIcons(prompt, new Vector2(World.Width / 2f, 352), Color.White * flash, 0.7f);
            float left = boss.FinisherSecondsLeft / BossFight.FinisherSeconds;
            var bar = new RectangleF(World.Width / 2f - 110, 374, 220, 8);
            Fill(new RectangleF(bar.X - 2, bar.Y - 2, bar.Width + 4, bar.Height + 4), Color.Black * 0.7f);
            Fill(new RectangleF(bar.X, bar.Y, bar.Width * left, bar.Height), Color.Lerp(ArmorRed, new Color(255, 225, 60), left));
        }
        else
        {
            float t = _clock - _finisherStart;
            float slam = 1 + 0.5f * MathF.Max(0, 1 - t / 0.2f);
            DrawOutlinedWithIcons(prompt, new Vector2(World.Width / 2f, 352), new Color(255, 225, 60), 0.8f * slam);
        }
    }

    /// <summary>
    /// Little jagged bolts of lightning jumping around something (a new set every few frames), for
    /// Electro supercharged
    /// </summary>
    private void DrawCrackle(Vector2 center, float halfWidth, float halfHeight)
    {
        uint seed = (uint)(_clock * 20) * 2654435761u;
        for (int bolt = 0; bolt < 5; bolt++)
        {
            uint hash = seed ^ (uint)(bolt * 40503 + 17);
            hash *= 2246822519u;
            float a = (hash % 628) / 100f;
            var from = center + new Vector2(MathF.Cos(a) * halfWidth * 0.6f, MathF.Sin(a) * halfHeight * 0.7f);
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var at = from;
            int segments = 3 + (int)(hash >> 20) % 3;
            for (int i = 0; i < segments; i++)
            {
                hash = hash * 1664525u + 1013904223u;
                float jag = ((hash >> 16) % 100 / 100f - 0.5f) * 1.6f;
                var step = new Vector2(dir.X * MathF.Cos(jag) - dir.Y * MathF.Sin(jag), dir.X * MathF.Sin(jag) + dir.Y * MathF.Cos(jag));
                var next = at + step * (7 + (hash >> 8) % 7);
                DrawLine(at, next, ElectricYellow * 0.5f, 3.5f);
                DrawLine(at, next, Color.White, 1.5f);
                at = next;
            }
        }
    }

    /// <summary>A comic-book starburst behind a sound-effect word</summary>
    private void DrawComicBurst(Vector2 center, float radius, Color color, float alpha)
    {
        const int spikes = 12;
        for (int pass = 0; pass < 2; pass++)
        {
            var c = pass == 0 ? Color.Black * alpha : color * alpha;
            float grow = pass == 0 ? 3 : 0;
            for (int i = 0; i < spikes; i++)
            {
                float a = i * MathF.Tau / spikes + 0.13f;
                float r = (i % 2 == 0 ? radius * 1.25f : radius) + grow;
                DrawLine(center, center + new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.75f) * r, c, radius * 0.5f + grow);
            }
            SpriteBatch.Draw(Disk, center, null, c, 0, new Vector2(16, 16), new Vector2(radius + grow, (radius + grow) * 0.75f) / 16f,
                SpriteEffects.None, 0);
        }
    }

    private void ShowBanner(string title, string line, Color color, float seconds)
    {
        _bannerTitle = title;
        _bannerLine = line;
        _bannerColor = color;
        _bannerStart = _clock;
        _bannerSeconds = seconds;
    }

    private static string PhaseTitle(BossId boss, int phase) => (boss, phase) switch
    {
        (BossId.GreenGoblin, _) => "THE GOBLIN GETS RECKLESS!",
        (BossId.Electro, _) => "ELECTRO SUPERCHARGES!",
        (BossId.Venom, 2) => "VENOM IS LOSING CONTROL!",
        (BossId.Venom, _) => "VENOM UNLEASHED!",
        (BossId.DocOck, 2) => "OCK CALLS IN BACKUP!",
        (BossId.DocOck, _) => "MISSILE LAUNCH!",
        (BossId.FinalBoss, 2) => "HE PULLS A GUN!",
        (BossId.FinalBoss, 3) => "NO MORE HOLDING BACK!",
        (BossId.FinalBoss, _) => "THE FINAL STAND!",
        _ => "PHASE " + phase,
    };

    // ================================================================================
    // the boss going by before his stage
    // ================================================================================

    /// <summary>
    /// The boss waiting in the next stage goes by in the background, in the last stretch before
    /// the change into his stage: in from the left, past Spider-Man and on ahead (into his stage),
    /// getting about the way he does (gliding, swinging, a wave of sand, flying, charging, striding
    /// on his tentacles). Small and hazy, like the skyline
    /// </summary>
    private void DrawBossFlyby(RooftopTrack track)
    {
        var world = _session.World;
        if (_bossArt == null || world.Cutscene != null || world.Stages.NextStageBoss is not BossId boss)
            return;
        // he goes by once, quickly (whatever the speed), starting when he's first sighted
        double boundary = world.Stages.NextBoundaryMeters;
        if (track.DistanceMeters < boundary - World.FlybyStartMeters || track.DistanceMeters >= boundary)
            return;
        if (_flybyBoundary != boundary)
        {
            _flybyBoundary = boundary;
            _flybyStart = _clock;
        }
        float p = (_clock - _flybyStart) / FlybySeconds;
        if (p <= 0 || p >= 1)
            return;

        var layout = BossSheets.For(boss);
        float x = -140 + 1100 * p;
        float y;
        float tilt = 0;
        string animation;
        switch (boss)
        {
            case BossId.GreenGoblin:
                // on the glider, swooping
                animation = "dive";
                y = 150 + 34 * MathF.Sin(p * 8);
                tilt = 0.18f * MathF.Cos(p * 8);
                break;
            case BossId.Electro:
                // flying on the power lines
                animation = "fly";
                y = 130 + 14 * MathF.Sin(p * 23);
                break;
            case BossId.Venom:
            {
                // swinging from building to building
                animation = "swing";
                float swing = (p * 4) % 1;
                y = 120 + 70 * MathF.Sin(swing * MathF.PI);
                var hand = new Vector2(x + 6, y - 66 * FlybyScale(boss));
                DrawLine(hand, new Vector2(x + 130 * FlybyScale(boss) * 2 * (0.5f - swing) + 40, -10), Color.White * 0.25f, 1.5f);
                break;
            }
            case BossId.FinalBoss:
            {
                // swinging high over the roofs, like Spider-Man: someone in a dark suit
                animation = "swing";
                float swing = (p * 4.5f) % 1;
                y = 110 + 70 * MathF.Sin(swing * MathF.PI);
                var hand = new Vector2(x + 4, y - 64 * FlybyScale(boss));
                DrawLine(hand, new Vector2(x + 130 * FlybyScale(boss) * 2 * (0.5f - swing) + 40, -10), Color.White * 0.25f, 1.5f);
                break;
            }
            case BossId.Sandman:
                // a wave of sand rolling along the roofs
                animation = layout.Has("wave") ? "wave" : "idle";
                y = 262;
                break;
            case BossId.Rhino:
                animation = "run";
                y = 262;
                break;
            case BossId.DocOck:
                // striding along on his tentacles
                animation = "stilts";
                y = 262 + 6 * MathF.Abs(MathF.Sin(p * 30));
                break;
            default:
                animation = "idle";
                y = 262;
                break;
        }
        var frames = layout[animation];
        int frame = frames[(int)(_clock * BossArt.FramesPerSecond(animation)) % frames.Length];
        var haze = Color.Lerp(Color.White, StageFillColor(track.DistanceMeters), 0.3f) * 0.95f;
        // his sheet faces left; going right, he's flipped (and so is where his feet are)
        var cell = layout.Cell(frame);
        var origin = new Vector2(layout.CellWidth - layout.Anchor.X, layout.Anchor.Y);
        SpriteBatch.Draw(_bossArt.Sheet(boss), new Vector2(MathF.Round(x), MathF.Round(y)), cell, haze, tilt, origin,
            layout.Scale * FlybyScale(boss), SpriteEffects.FlipHorizontally, 0);
    }

    /// <summary>How long he takes to go by</summary>
    private const float FlybySeconds = 3.5f;

    private double _flybyBoundary = double.NaN;
    private float _flybyStart;

    /// <summary>How big he's drawn going by in the background (a bit smaller than in his fight)</summary>
    private static float FlybyScale(BossId boss) => boss switch
    {
        BossId.Rhino => 0.6f,
        BossId.Venom => 0.7f,
        BossId.DocOck => 0.65f,
        BossId.Sandman => 0.8f,
        BossId.FinalBoss => 0.75f,
        _ => 0.9f,
    };

    // ================================================================================
    // the fight
    // ================================================================================

    /// <summary>Things that go behind him: his walls, the warnings of what he's about to do</summary>
    private void DrawBossBehind(RooftopTrack track)
    {
        var boss = _session.World.Boss;
        if (boss == null)
            return;

        DrawFinisherBackdrop(boss);

        foreach (var wall in boss.Walls)
            DrawWall(track, wall);

        // a strike's line: a red band along it, flashing faster as it's about to come
        foreach (var strike in boss.Strikes)
        {
            if (!strike.IsWarning)
                continue;
            float ready = Math.Clamp(strike.Age / strike.WarnSeconds, 0f, 1f);
            DrawWarningLane(strike.FromX, strike.Y, strike.HalfHeight, ready);
        }

        DrawCloseStrike(boss, track);

        foreach (var telegraph in boss.Telegraphs)
        {
            float x = (float)(telegraph.X - track.ScrollX);
            if (telegraph.Kind == BossTelegraphKind.Lane)
                DrawWarningLane(x, telegraph.Y, telegraph.Radius, telegraph.Progress);
            else if (telegraph.Kind == BossTelegraphKind.Air)
                DrawWarningAir(x, telegraph.Y, telegraph.Radius, telegraph.Progress);
            else
                DrawWarningSpot(x, telegraph.Y, telegraph.Progress);
        }

        // aiming at him like a soldier with a gun: the line his shot will go along. It follows him,
        // then once it locks it flashes (the last chance to get off it)
        if (boss.IsAiming)
        {
            var from = new Vector2(boss.AimFromX, boss.AimFromY);
            var to = from + new Vector2(boss.AimX, boss.AimY) * 900;
            var color = boss.Id switch
            {
                BossId.GreenGoblin => new Color(150, 255, 120),
                BossId.Electro => ElectricYellow,
                BossId.FinalBoss when boss.Move == BossMove.GunShot => DarkRed,
                _ => Color.White,
            };
            float alpha = boss.AimLocked ? ((int)(_clock * 30) % 2 == 0 ? 0.95f : 0.35f) : 0.15f + 0.45f * boss.AimProgress;
            DrawLine(from, to, Color.Black * (alpha * 0.5f), boss.AimLocked ? 4.5f : 3.5f);
            DrawLine(from, to, color * alpha, boss.AimLocked ? 2.5f : 1.5f);
            SpriteBatch.Draw(Disk, from, null, color * alpha, 0, new Vector2(16, 16), (6 + 6 * boss.AimProgress) / 16f,
                SpriteEffects.None, 0);
        }
    }

    /// <summary>"Something's going to end up here, in the air": a red target, closing in as it's about to</summary>
    private void DrawWarningAir(float x, float y, float size, float ready)
    {
        if (x < -40 || x > World.Width + 40)
            return;
        float flicker = 0.65f + 0.35f * MathF.Sin(_clock * (12 + 30 * ready));
        float radius = size + 12 * (1 - ready);
        var center = new Vector2(x, y);
        const int segments = 24;
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * MathF.Tau / segments, a1 = (i + 1) * MathF.Tau / segments;
            var p0 = center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * radius;
            var p1 = center + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * radius;
            DrawLine(p0, p1, Color.Black * (0.5f * flicker), 4);
            DrawLine(p0, p1, WarnColor * flicker, 2);
        }
        SpriteBatch.Draw(Disk, center, null, WarnColor * ((0.1f + 0.2f * ready) * flicker), 0, new Vector2(16, 16), radius / 16f,
            SpriteEffects.None, 0);
        // cross hairs
        for (int i = 0; i < 4; i++)
        {
            var dir = new Vector2(MathF.Cos(i * MathF.PI / 2), MathF.Sin(i * MathF.PI / 2));
            DrawLine(center + dir * (radius - 6), center + dir * (radius + 6), WarnColor * flicker, 2);
        }
    }

    /// <summary>
    /// "Something's coming along here": a red band from him to the left edge, with arrows
    /// running along it, flashing faster as it's about to come
    /// </summary>
    private void DrawWarningLane(float fromX, float y, float halfHeight, float ready)
    {
        float flicker = 0.65f + 0.35f * MathF.Sin(_clock * (12 + 30 * ready));
        Fill(new RectangleF(0, y - halfHeight, fromX, halfHeight * 2), WarnColor * ((0.12f + 0.22f * ready) * flicker));
        Fill(new RectangleF(0, y - halfHeight, fromX, 1), WarnColor * (0.5f * flicker));
        Fill(new RectangleF(0, y + halfHeight - 1, fromX, 1), WarnColor * (0.5f * flicker));
        float scroll = _clock * 180 % 30;
        for (float x = fromX - 14 - scroll; x > 4; x -= 30)
        {
            DrawLine(new Vector2(x, y), new Vector2(x + 7, y - 5), WarnColor * flicker, 2);
            DrawLine(new Vector2(x, y), new Vector2(x + 7, y + 5), WarnColor * flicker, 2);
        }
    }

    /// <summary>"Something's landing here": a red target on the roof, closing in as it's about to land</summary>
    private void DrawWarningSpot(float x, float roof, float ready)
    {
        if (x < -30 || x > World.Width + 30)
            return;
        float flicker = 0.65f + 0.35f * MathF.Sin(_clock * (12 + 30 * ready));
        float radius = 26 - 12 * ready;
        var center = new Vector2(x, roof - 3);
        // a flat ring on the roof (squashed: it's lying on it) and a cross in the middle
        const int segments = 20;
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * MathF.Tau / segments, a1 = (i + 1) * MathF.Tau / segments;
            DrawLine(center + new Vector2(MathF.Cos(a0) * radius, MathF.Sin(a0) * radius * 0.35f),
                center + new Vector2(MathF.Cos(a1) * radius, MathF.Sin(a1) * radius * 0.35f), WarnColor * flicker, 2);
        }
        DrawLine(center - new Vector2(7, 0), center + new Vector2(7, 0), WarnColor * flicker, 2);
        DrawLine(center - new Vector2(0, 3), center + new Vector2(0, 3), WarnColor * flicker, 2);
        // and a dashed line up from it: it's coming down from above
        for (float y = roof - 16; y > roof - 90; y -= 12)
            Fill(new RectangleF(x - 1, y - 5, 2, 6), WarnColor * (flicker * (0.3f + 0.5f * ready) * (1 - (roof - y) / 100f)));
    }

    private void DrawBoss(RooftopTrack track)
    {
        var boss = _session.World.Boss;
        if (boss == null || _bossArt == null || boss.Mode == BossMode.Gone)
            return;

        var layout = BossSheets.For(boss.Id);
        var sheet = _bossArt.Sheet(boss.Id);
        string animation = BossArt.AnimationFor(boss.Id, boss.Pose, boss.Move);
        // Venom flinging one of his pods onto the roof ahead
        if (boss.Id == BossId.Venom && boss.Move == BossMove.None && boss.Mode == BossMode.Fighting && VenomJustThrew())
            animation = "fling";
        // Doc Ock up on his tentacles: his body (from whatever he's doing) held up on the two long
        // tentacles from his stilts frame, stretched down to the roof
        bool stilts = boss.Id == BossId.DocOck && boss.StiltLift > 6 && animation is not ("hurt" or "down");
        if (stilts && animation is "idle" or "walk" or "taunt")
            animation = "stilts";
        // Venom up in the air is swinging on a web (hanging there when he's not going anywhere)
        if (boss.Id == BossId.Venom && boss.Y < boss.Floor - 20 && animation is "idle" or "walk" or "crouch" or "taunt" or "spread")
            animation = boss.Pose == BossPose.Move ? "swing" : "hang";
        // the final boss up in the air is swinging on a web too, like Spider-Man
        if (boss.Id == BossId.FinalBoss && boss.Y < boss.Floor - 20 && animation is "idle" or "crouch")
            animation = "swing";
        // his ending: knocked down out of the air, on his knees while he's beaten, then Peter Parker
        if (boss.EndingCinematic)
            animation = boss.Unmasked ? "peter" : boss.ModeSeconds < BossFight.EndingFallSeconds ? "tumble" : "kneel";
        if (animation != _bossAnimation)
        {
            _bossAnimation = animation;
            _bossAnimationStart = _clock;
        }
        var frames = layout[animation];
        int step = (int)((_clock - _bossAnimationStart) * BossArt.FramesPerSecond(animation));
        int frame = frames[BossArt.Holds(animation) ? Math.Min(step, frames.Length - 1) : step % frames.Length];

        float scale = layout.Scale;
        var at = new Vector2(MathF.Round(boss.X), MathF.Round(boss.Y));

        // going down: he flickers out at the end (not the final boss: he stays for his ending)
        if (boss.Mode == BossMode.Defeated && !boss.EndingCinematic && boss.ModeSeconds > BossFight.DefeatSeconds - 0.8f
            && (int)(_clock * 20) % 2 == 0)
            return;

        // his shadow on the roof
        if (boss.Y < boss.Floor - 4 && !boss.LaunchCinematic)
        {
            float lift = Math.Clamp((boss.Floor - boss.Y) / 260f, 0f, 1f);
            Fill(new RectangleF(at.X - 30 * (1 - lift * 0.5f), boss.Floor - 3, 60 * (1 - lift * 0.5f), 4),
                Color.Black * (0.35f * (1 - lift)));
        }

        // Venom's always hanging off a web when he's up in the air (unless he's mid-leap): one arm
        // up, the web from that hand up off the top of the screen
        if ((boss.Id == BossId.Venom && boss.Y < boss.Floor - 20 && animation is not ("leap" or "curl" or "down"))
            || (boss.Id == BossId.FinalBoss && animation == "swing" && !boss.EndingCinematic))
        {
            var top = _bossArt.Top(boss.Id, frame);
            var hand = at + (new Vector2(top.X, top.Y) - layout.Anchor) * scale + new Vector2(0, 2);
            DrawLine(hand, new Vector2(hand.X + 60, -10), Color.Black * 0.35f, 4);
            DrawLine(hand, new Vector2(hand.X + 60, -10), RopeColor, 2);
        }

        // Sandman up on his column of sand
        if (boss.Id == BossId.Sandman && boss.Pose == BossPose.Extended && boss.Y < boss.Floor - 6)
            DrawSandColumn(at.X, boss.Y, boss.Floor);

        var silhouette = _bossArt.Silhouette(boss.Id);
        var cell = layout.Cell(frame);

        // draws him (or his silhouette, for outlines and flashes), nudged by an offset
        void Sprite(Texture2D texture, Vector2 offset, Color color)
        {
            if (!stilts)
            {
                SpriteBatch.Draw(texture, at + offset, cell, color, 0, layout.Anchor, scale, SpriteEffects.None, 0);
                return;
            }
            // he's always walking (the city goes by under him): his legs are the tentacle-walk
            // frames' stepping tentacles (everything below his boots), stretched to reach from
            // under him down to the roof, and his body sits still on top of them
            var walkFrames = layout["stilts"];
            int still = walkFrames[1];
            int split = _bossArt.BodyBottom(BossId.DocOck, still) + 1;
            var walkCell = layout.Cell(walkFrames[1 + (int)(_clock * 7) % (walkFrames.Length - 1)]);
            float bootY = at.Y - boss.StiltLift;
            var legs = new Rectangle(walkCell.X, walkCell.Y + split, walkCell.Width, (int)layout.Anchor.Y + 1 - split);
            if (legs.Height > 0 && boss.StiltLift > 1)
                SpriteBatch.Draw(texture, new Vector2(at.X, bootY) + offset, legs, color, 0, new Vector2(layout.Anchor.X, 0),
                    new Vector2(scale, boss.StiltLift / (legs.Height * scale)), SpriteEffects.None, 0);
            int bodyFrame = animation == "stilts" ? still : frame;
            var bodyCell = layout.Cell(bodyFrame);
            int bottom = animation == "stilts" ? split - 1 : _bossArt.BodyBottom(BossId.DocOck, bodyFrame);
            var body = new Rectangle(bodyCell.X, bodyCell.Y, bodyCell.Width, bottom + 1);
            SpriteBatch.Draw(texture, new Vector2(at.X, bootY) + offset, body, color, 0, new Vector2(layout.Anchor.X, bottom), scale,
                SpriteEffects.None, 0);
        }

        // a solid outline this many pixels thick (his silhouette, stamped all round)
        void Outline(Color color, int width)
        {
            for (int r = 1; r <= width; r++)
                for (int i = 0; i < 8; i++)
                {
                    float a = i * MathF.PI / 4;
                    Sprite(silhouette, new Vector2(MathF.Round(MathF.Cos(a) * r), MathF.Round(MathF.Sin(a) * r)), color);
                }
        }

        // the suit's come off: Peter Parker, punched away spinning (like a soldier knocked off a
        // roof, without blowing up)
        if (boss.EndingCinematic && boss.Unmasked && _bossArt.PeterUnmasked is Texture2D peter)
        {
            float knock = boss.EndingKnockSeconds;
            float spin = knock > 0 ? knock * 11 : 0;
            var middle = new Vector2(MathF.Round(boss.X), MathF.Round(boss.Y - peter.Height));
            var center = new Vector2(peter.Width / 2f, peter.Height / 2f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * MathF.PI / 4;
                SpriteBatch.Draw(peter, middle + new Vector2(MathF.Round(MathF.Cos(a)), MathF.Round(MathF.Sin(a))), null, Color.Black * 0.8f,
                    spin, center, 2f, SpriteEffects.None, 0);
            }
            SpriteBatch.Draw(peter, middle, null, Color.White, spin, center, 2f, SpriteEffects.None, 0);
            return;
        }

        // a dark edge so he stands out against any background (the final boss, black on dark red,
        // gets a faint light rim instead, like a backlight)
        if (boss.Id == BossId.FinalBoss)
            Outline(new Color(175, 165, 205) * 0.55f, 2);
        Outline(Color.Black * 0.75f, 1);
        if (boss.Id == BossId.Electro && boss.Pose is BossPose.Charge or BossPose.Energy)
            Outline(ElectricYellow * (0.5f + 0.3f * MathF.Sin(_clock * 30)), 2);
        // red: he's dangerous, dodge. White: he's open, hit him
        // (thick and bright: it has to read at a glance, on any background)
        if (boss.IsOpen)
        {
            Outline(Color.Black * 0.85f, 4);
            Outline(Color.White * (0.85f + 0.15f * MathF.Sin(_clock * 10)), 3);
        }
        else if (boss.IsThreatening)
        {
            Outline(Color.Black * 0.85f, 4);
            Outline(new Color(255, 40, 40) * (0.85f + 0.15f * MathF.Sin(_clock * 16)), 3);
        }

        Sprite(sheet, Vector2.Zero, Color.White);

        // Electro supercharged: lit up yellow all over, flickering, and crackling with lightning
        if (boss.Id == BossId.Electro && boss.Phase >= 2 && boss.Mode is BossMode.Fighting or BossMode.PhaseChange)
        {
            float flicker = 0.55f + 0.25f * MathF.Sin(_clock * 23) + 0.1f * MathF.Sin(_clock * 61);
            Sprite(silhouette, Vector2.Zero, ElectricYellow * flicker);
            Rebegin(_camera, BlendState.Additive, SamplerState.PointClamp);
            Outline(ElectricYellow * (0.35f + 0.2f * MathF.Sin(_clock * 37)), 3);
            Rebegin(_camera, BlendState.AlphaBlend, SamplerState.PointClamp);
            DrawCrackle(new Vector2(boss.X, boss.Y - boss.Info.Height / 2), boss.Info.HalfWidth + 10, boss.Info.Height / 2 + 6);
        }

        // just hit: a white flash over him (in the finisher, with hits coming fast, just a flicker)
        if (boss.InFinisher ? boss.SinceHit < 0.04f : boss.SinceHit < 0.14f)
            Sprite(silhouette, Vector2.Zero, Color.White * (boss.InFinisher ? 0.5f : 0.85f));
    }

    /// <summary>
    /// His close strike (the opening): while he winds up, arrows on Spider-Man show the way out of
    /// it (up: jump it, down: stay on the roof). When it lands, a flash along its band
    /// </summary>
    private void DrawCloseStrike(BossFight boss, RooftopTrack track)
    {
        if (boss.Move != BossMove.Approach)
            return;
        if (boss.IsOpen)
        {
            float pulse = 0.6f + 0.4f * MathF.Sin(_clock * 14);
            float x = RooftopTrack.RunnerX;
            float y = boss.StrikeIsHigh ? boss.Floor - BossFight.HighStrikeBottom + 12 : boss.Floor - BossFight.LowStrikeTop - 46;
            for (int i = 0; i < 2; i++)
            {
                float dy = boss.StrikeIsHigh ? i * 10 : -i * 10;
                float dir = boss.StrikeIsHigh ? 1 : -1;     // pointing down (stay down) or up (jump)
                var tip = new Vector2(x, y + dy + dir * 8);
                DrawLine(tip, tip + new Vector2(-9, -dir * 9), Color.Black * 0.6f, 5);
                DrawLine(tip, tip + new Vector2(9, -dir * 9), Color.Black * 0.6f, 5);
                DrawLine(tip, tip + new Vector2(-9, -dir * 9), Color.White * pulse, 3);
                DrawLine(tip, tip + new Vector2(9, -dir * 9), Color.White * pulse, 3);
            }
        }
        else if (boss.IsStriking)
        {
            var box = boss.StrikeBoxOn(track);
            var rect = new RectangleF((float)(box.Left - track.ScrollX), box.Top, (float)(box.Right - box.Left), box.Bottom - box.Top);
            Fill(rect, new Color(255, 40, 40) * 0.45f);
            Fill(new RectangleF(rect.X, rect.Y + rect.Height / 2 - 2, rect.Width, 4), Color.White * 0.9f);
        }
    }

    // ---- Sandman's sand, built from the sand tile sheet ----

    private const int SandTile = 16;
    private const float SandScale = 2f;
    private static Rectangle SandSource(int column, int row) => new(column * 17, row * 17, SandTile, SandTile);
    private static readonly Rectangle SandFill = SandSource(1, 1), SandTop = SandSource(1, 0),
        SandTopLeft = SandSource(2, 0), SandTopRight = SandSource(2, 1), SandLeft = SandSource(0, 1), SandRight = SandSource(0, 2);

    /// <summary>
    /// A block of sand from the tile sheet: rounded top corners, edges down the sides, sand in the
    /// middle. The sides are half tiles so even a narrow block (a mound the size of a pylon) has
    /// both edges. Drawn at 2x like everything else; the bottom row is cut off at the floor.
    /// False if the sheet isn't loaded
    /// </summary>
    private bool DrawSandBlock(float left, float top, float width, float height, Color tint)
    {
        var sheet = _bossArt?.SandTiles;
        if (sheet == null || width <= 0 || height <= 0)
            return false;

        const float tile = SandTile * SandScale;
        const int half = SandTile / 2;
        left = MathF.Round(left);
        top = MathF.Round(top);
        for (float y = 0; y < height; y += tile)
        {
            bool topRow = y == 0;
            int rows = (int)MathF.Min(SandTile, MathF.Ceiling((height - y) / SandScale));
            var at = new Vector2(left, top + y);

            // left edge: the left half of its tile
            var piece = topRow ? SandTopLeft : SandLeft;
            SpriteBatch.Draw(sheet, at, new Rectangle(piece.X, piece.Y, half, rows), tint, 0, Vector2.Zero, SandScale,
                SpriteEffects.None, 0);

            // middle: whole tiles, the last one cut to fit
            float middle = width - 2 * half * SandScale;
            for (float x = 0; x < middle; x += tile)
            {
                int columns = (int)MathF.Min(SandTile, MathF.Ceiling((middle - x) / SandScale));
                piece = topRow ? SandTop : SandFill;
                SpriteBatch.Draw(sheet, at + new Vector2(half * SandScale + x, 0), new Rectangle(piece.X, piece.Y, columns, rows),
                    tint, 0, Vector2.Zero, SandScale, SpriteEffects.None, 0);
            }

            // right edge: the right half of its tile
            piece = topRow ? SandTopRight : SandRight;
            SpriteBatch.Draw(sheet, at + new Vector2(width - half * SandScale, 0), new Rectangle(piece.X + half, piece.Y, half, rows),
                tint, 0, Vector2.Zero, SandScale, SpriteEffects.None, 0);
        }
        return true;
    }

    /// <summary>Sandman's column of sand, from under his feet down to the roof</summary>
    private void DrawSandColumn(float x, float top, float floor)
    {
        if (DrawSandBlock(x - 22, top - 4, 44, floor - top + 4, Color.White))
        {
            // grains pouring down it
            for (float gy = top + (_clock * 70 % 16); gy < floor; gy += 16)
                Fill(new RectangleF(x - 14 + (int)(gy * 7) % 24, MathF.Round(gy), 2, 2), SandDark * 0.8f);
            return;
        }
        float height = floor - top;
        Fill(new RectangleF(x - 22, top - 4, 44, height + 4), SandDark);
        Fill(new RectangleF(x - 16, top - 4, 30, height + 4), SandLight);
        // grains sliding down it
        for (int i = 0; i < 14; i++)
        {
            uint hash = (uint)((i + 1) * 2654435761u);
            float gx = x - 18 + hash % 36;
            float gy = top + (hash / 36 % 1000 / 1000f * height + _clock * 90) % height;
            Fill(new RectangleF(MathF.Round(gx), MathF.Round(gy), 2, 2), i % 2 == 0 ? SandDark : Color.White * 0.6f);
        }
        // a heap where it meets the roof
        SpriteBatch.Draw(Disk, new Vector2(x, floor), null, SandDark, 0, new Vector2(16, 16), new Vector2(2.4f, 0.7f),
            SpriteEffects.None, 0);
    }

    private void DrawWall(RooftopTrack track, BossWall wall)
    {
        float x = (float)(wall.X - track.ScrollX);
        if (x > World.Width + 60 || x < -80)
            return;
        float top = wall.Top, bottom = wall.Floor, w = BossWall.Thickness;
        if (wall.IsBroken)
        {
            // bursts apart into chunks
            float t = wall.BrokenSeconds;
            for (int i = 0; i < 22; i++)
            {
                uint hash = (uint)((i + 7) * 2654435761u);
                float cx = x + hash % (uint)w + ((hash >> 8) % 200 - 60) * t * 2.2f;
                float cy = top + (hash >> 4) % (uint)MathF.Max(1, bottom - top) + 500 * t * t - 120 * t;
                var c = wall.IsSymbiote ? (i % 3 == 0 ? GooBlue : GooBlack) : (i % 3 == 0 ? SandDark : SandLight);
                Fill(new RectangleF(cx, cy, 8, 8), c * (1 - t / 0.6f));
            }
            return;
        }

        // the white "hit this" outline every punchable thing has
        float pulse = 0.85f + 0.15f * MathF.Sin(_clock * 5);
        Fill(new RectangleF(x - 2, top - 2, w + 4, bottom - top + 2), PunchableOutline * (0.55f * pulse));
        if (wall.IsSymbiote)
        {
            Fill(new RectangleF(x, top, w, bottom - top), GooBlack);
            for (float y = top + 10; y < bottom; y += 26)
            {
                float wobble = 4 * MathF.Sin(_clock * 3 + y * 0.05f);
                Fill(new RectangleF(x + 8 + wobble, y, 6, 16), GooBlue);
                Fill(new RectangleF(x + 26 - wobble, y + 10, 5, 12), GooBlue * 0.8f);
            }
        }
        else if (DrawSandBlock(x, top, w, bottom - top, Color.White))
        {
            // a pillar of sand, grains pouring down it
            for (float y = top + (_clock * 70 % 16); y < bottom; y += 16)
                Fill(new RectangleF(x + 8 + (int)(y * 7) % (int)(w - 16), MathF.Round(y), 3, 3), SandDark * 0.7f);
        }
        else
        {
            // a lumpy pillar of sand, grains pouring down it
            Fill(new RectangleF(x, top, w, bottom - top), SandDark);
            for (float y = top; y < bottom; y += 13)
            {
                uint hash = (uint)((int)(y - top) * 2654435761u + (uint)wall.X);
                float bulge = 3 + hash % 6;
                SpriteBatch.Draw(Disk, new Vector2(x + 2, y), null, SandDark, 0, new Vector2(16, 16), (bulge + 6) / 16f, SpriteEffects.None, 0);
                SpriteBatch.Draw(Disk, new Vector2(x + w - 2, y + 6), null, SandDark, 0, new Vector2(16, 16), (bulge + 5) / 16f, SpriteEffects.None, 0);
            }
            Fill(new RectangleF(x + 6, top, w - 12, bottom - top), SandLight);
            for (float y = top + (_clock * 70 % 16); y < bottom; y += 16)
                Fill(new RectangleF(x + 8 + (int)(y * 7) % 14, MathF.Round(y), 4, 4), SandDark * 0.7f);
        }
    }

    /// <summary>His strikes once they're out: Doc Ock's tentacles, Sandman's club of sand, Venom's punch</summary>
    private void DrawStrikes(RooftopTrack track)
    {
        var boss = _session.World.Boss;
        if (boss == null)
            return;
        foreach (var strike in boss.Strikes)
        {
            if (strike.IsWarning || strike.Extension <= 0)
                continue;
            float tip = strike.TipX, from = strike.FromX, y = strike.Y;
            switch (strike.Kind)
            {
                case BossStrikeKind.Tentacle:
                {
                    // a chain of steel segments, wavy, with the claw at the tip
                    for (float x = from; x > tip; x -= 9)
                    {
                        float k = (from - x) / MathF.Max(1, from - tip);
                        float wave = 5 * MathF.Sin(k * 9 + _clock * 12) * (1 - k);
                        var at = new Vector2(x, y + wave);
                        SpriteBatch.Draw(Disk, at, null, SteelDark, 0, new Vector2(16, 16), 0.42f, SpriteEffects.None, 0);
                        SpriteBatch.Draw(Disk, at - new Vector2(0, 1), null, Steel, 0, new Vector2(16, 16), 0.3f, SpriteEffects.None, 0);
                    }
                    // the claw: three prongs
                    for (int i = -1; i <= 1; i++)
                        DrawLine(new Vector2(tip + 4, y), new Vector2(tip - 12, y + i * 9), SteelDark, 4);
                    break;
                }
                case BossStrikeKind.SandFist:
                    Fill(new RectangleF(tip, y - strike.HalfHeight, from - tip, strike.HalfHeight * 2), SandDark);
                    Fill(new RectangleF(tip, y - strike.HalfHeight + 4, from - tip, strike.HalfHeight * 2 - 8), SandLight);
                    SpriteBatch.Draw(Disk, new Vector2(tip, y), null, SandDark, 0, new Vector2(16, 16), 1.55f, SpriteEffects.None, 0);
                    SpriteBatch.Draw(Disk, new Vector2(tip + 2, y - 2), null, SandLight, 0, new Vector2(16, 16), 1.3f, SpriteEffects.None, 0);
                    break;
                case BossStrikeKind.Punch when boss.Id == BossId.FinalBoss:
                {
                    // his fist, too fast to see: a black streak with a red edge, and a burst at the tip
                    Fill(new RectangleF(tip, y - 6, from - tip, 12), DarkSuit * 0.85f);
                    Fill(new RectangleF(tip, y - 6, from - tip, 2), DarkRed);
                    Fill(new RectangleF(tip, y + 4, from - tip, 2), DarkRed);
                    SpriteBatch.Draw(Disk, new Vector2(tip, y), null, DarkSuit, 0, new Vector2(16, 16), 0.75f, SpriteEffects.None, 0);
                    for (int i = 0; i < 6; i++)
                    {
                        float a = MathF.PI * (0.5f + i / 5f);
                        DrawLine(new Vector2(tip, y), new Vector2(tip, y) + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 14, Color.White * 0.7f, 2);
                    }
                    break;
                }
                case BossStrikeKind.Punch:
                    Fill(new RectangleF(tip, y - 7, from - tip, 14), GooBlack);
                    Fill(new RectangleF(tip, y - 4, from - tip, 4), GooBlue);
                    SpriteBatch.Draw(Disk, new Vector2(tip, y), null, GooBlack, 0, new Vector2(16, 16), 0.9f, SpriteEffects.None, 0);
                    break;
                case BossStrikeKind.MechLaser:
                    DrawMechLaserStrike(strike);
                    break;
                case BossStrikeKind.WebLine:
                {
                    // a long line of web from his hand, straight across along its line
                    var hand = new Vector2(boss.X - boss.Info.HalfWidth, boss.Y - boss.Info.Height * 0.66f);
                    var start = new Vector2(from, y);
                    DrawLine(hand, start, Color.Black * 0.35f, 4);
                    DrawLine(hand, start, RopeColor, 2);
                    DrawLine(new Vector2(tip, y), start, Color.Black * 0.4f, 5);
                    DrawLine(new Vector2(tip, y), start, RopeColor, 2.5f);
                    // strands twisting along it
                    for (float x = from - 6; x > tip; x -= 14)
                    {
                        float wave = 2.5f * MathF.Sin(x * 0.3f + _clock * 20);
                        DrawLine(new Vector2(x, y + wave), new Vector2(x - 8, y - wave), Color.White * 0.6f, 1);
                    }
                    // the splat at the front
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i * MathF.Tau / 6 + _clock * 4;
                        DrawLine(new Vector2(tip, y), new Vector2(tip, y) + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 9, RopeColor, 1.5f);
                    }
                    break;
                }
            }
        }
    }

    /// <summary>What he throws and shoots (in the air, then sitting on the roof once it's landed)</summary>
    /// <summary>VenomWorld's symbiote pod (what Venom throws), or null before the art's loaded</summary>
    private PylonArt VenomPodArt => _stageArt != null && _stageArt.TryGetValue(StageId.VenomWorld, out var art) ? art.Pylon : null;

    /// <summary>VenomWorld's flying goo (Venom's web shot), or null before the art's loaded</summary>
    private Texture2D VenomGoo => _stageArt != null && _stageArt.TryGetValue(StageId.VenomWorld, out var art) ? art.Pumpkin : null;

    /// <summary>How long Venom's thrown pod is in the air before it sits on the roof</summary>
    private const float ThrownPodSeconds = 0.5f;

    /// <summary>
    /// Venom's pods on their way: from his hand, spinning up and over, out to where they land on
    /// the roof ahead (just past the right of the screen)
    /// </summary>
    private void DrawThrownPods(RooftopTrack track)
    {
        var boss = _session.World.Boss;
        if (boss == null || boss.Id != BossId.Venom || VenomPodArt is not PylonArt pod)
            return;
        var hand = new Vector2(boss.X - 10, boss.Y - boss.Info.Height * 0.75f);
        foreach (var obstacle in _session.World.Hazards.Pylons)
        {
            if (obstacle.Skin != ObstacleSkin.VenomPod || obstacle.Age >= ThrownPodSeconds)
                continue;
            float k = obstacle.Age / ThrownPodSeconds;
            var land = new Vector2((float)(obstacle.X - track.ScrollX), obstacle.Y);
            var at = Vector2.Lerp(hand, land, k) - new Vector2(0, 140 * MathF.Sin(MathF.PI * k));
            for (int i = 0; i < obstacle.Stack; i++)
                SpriteBatch.Draw(pod.Texture, at - new Vector2(0, i * Pylon.Height * 0.8f), pod.Frame(pod.FrameFor(obstacle)),
                    Color.White, k * 7, new Vector2(pod.FrameWidth / 2f, pod.FrameHeight / 2f), pod.Scale, SpriteEffects.None, 0);
        }
    }

    /// <summary>True for a moment after Venom's thrown a pod (he's drawn throwing)</summary>
    private bool VenomJustThrew()
    {
        foreach (var obstacle in _session.World.Hazards.Pylons)
            if (obstacle.Skin == ObstacleSkin.VenomPod && obstacle.Age < 0.35f)
                return true;
        return false;
    }

    private void DrawBossShots(RooftopTrack track)
    {
        DrawThrownPods(track);
        var boss = _session.World.Boss;
        if (boss == null || boss.Shots.Count == 0)
            return;
        var center = new Vector2(16, 16);
        foreach (var shot in boss.Shots)
        {
            var at = new Vector2(MathF.Round((float)(shot.X - track.ScrollX)), MathF.Round(shot.Y));
            var direction = new Vector2(shot.VelocityX, shot.VelocityY);
            float angle = MathF.Atan2(direction.Y, direction.X);
            if (direction.LengthSquared() > 1)
                direction.Normalize();
            else
                direction = new Vector2(-1, 0);
            float size = shot.Radius * 2 / 32f;
            float blink = 0.6f + 0.4f * MathF.Sin(_clock * 14 + (float)shot.X * 0.05f);
            // a red ring: it's deadly (like every other hazard)
            SpriteBatch.Draw(Disk, at, null, DangerOutline * (shot.IsLanded ? 0.45f * blink : 0.6f), 0, center, size * 1.4f,
                SpriteEffects.None, 0);
            switch (shot.Kind)
            {
                case BossShotKind.Zap:
                    DrawLine(at - direction * 26, at, new Color(150, 255, 120) * 0.8f, 3);
                    SpriteBatch.Draw(Disk, at, null, new Color(190, 255, 140), 0, center, size, SpriteEffects.None, 0);
                    SpriteBatch.Draw(Disk, at, null, Color.White, 0, center, size * 0.5f, SpriteEffects.None, 0);
                    break;

                case BossShotKind.Bolt:
                {
                    var layout = BossSheets.Electro;
                    var frames = layout["bolt"];
                    int frame = frames[(int)(shot.Age * 14) % frames.Length];
                    SpriteBatch.Draw(_bossArt.Sheet(BossId.Electro), at, layout.Cell(frame), Color.White, angle + MathF.PI,
                        new Vector2(layout.Anchor.X, layout.Anchor.Y - 12), 1f, SpriteEffects.None, 0);
                    SpriteBatch.Draw(Disk, at, null, ElectricYellow, 0, center, size, SpriteEffects.None, 0);
                    break;
                }

                case BossShotKind.Sandball:
                    if (shot.IsLanded)
                    {
                        // a lump of sand on the roof
                        SpriteBatch.Draw(Disk, at + new Vector2(0, 3), null, SandDark, 0, center, new Vector2(size * 1.3f, size * 0.8f),
                            SpriteEffects.None, 0);
                        SpriteBatch.Draw(Disk, at + new Vector2(-2, 1), null, SandLight, 0, center, new Vector2(size, size * 0.6f),
                            SpriteEffects.None, 0);
                        break;
                    }
                    SpriteBatch.Draw(Disk, at, null, SandDark, 0, center, size, SpriteEffects.None, 0);
                    SpriteBatch.Draw(Disk, at - new Vector2(2, 2), null, SandLight, 0, center, size * 0.78f, SpriteEffects.None, 0);
                    for (int i = 1; i <= 4; i++)
                        Fill(new RectangleF(at.X - direction.X * i * 7, at.Y - direction.Y * i * 7, 3, 3), SandLight * (1 - i / 5f));
                    break;

                case BossShotKind.Bullet:
                    // a tracer: a bright streak along the way it's going
                    DrawLine(at - direction * 22, at, new Color(255, 200, 120) * 0.5f, 3);
                    DrawLine(at - direction * 12, at, Color.White, 2);
                    SpriteBatch.Draw(Disk, at, null, new Color(255, 230, 170), 0, center, size, SpriteEffects.None, 0);
                    break;

                case BossShotKind.Web when boss.Id == BossId.FinalBoss:
                {
                    // his web: a white spider web ball, spinning (a splat, once it's stuck to the roof)
                    float spin = shot.IsLanded ? 0 : shot.Age * 7;
                    float squash = shot.IsLanded ? 0.45f : 1;
                    var middle = shot.IsLanded ? at + new Vector2(0, shot.Radius * 0.5f) : at;
                    float r = shot.Radius + 6;
                    for (int i = 0; i < 8; i++)
                    {
                        float a = spin + i * MathF.PI / 4;
                        DrawLine(middle, middle + new Vector2(MathF.Cos(a), MathF.Sin(a) * squash) * r, Color.Black * 0.4f, 3);
                        DrawLine(middle, middle + new Vector2(MathF.Cos(a), MathF.Sin(a) * squash) * r, RopeColor, 1.5f);
                    }
                    for (int ring = 1; ring <= 2; ring++)
                        for (int i = 0; i < 8; i++)
                        {
                            float a0 = spin + i * MathF.PI / 4, a1 = a0 + MathF.PI / 4, rr = r * ring / 2.4f;
                            DrawLine(middle + new Vector2(MathF.Cos(a0), MathF.Sin(a0) * squash) * rr,
                                middle + new Vector2(MathF.Cos(a1), MathF.Sin(a1) * squash) * rr, RopeColor * 0.85f, 1.2f);
                        }
                    break;
                }

                case BossShotKind.Web when !shot.IsLanded && shot.Gravity == 0 && VenomGoo is Texture2D goo:
                {
                    // his web shot: VenomWorld's flying goo, its round top leading the way it's going
                    float heading = MathF.Atan2(shot.VelocityY, shot.VelocityX) + MathF.PI / 2;
                    var frame = new Rectangle((int)(shot.Age * 6) % StageArt.PumpkinFrames * StageArt.PumpkinFrameWidth, 0,
                        StageArt.PumpkinFrameWidth, StageArt.PumpkinFrameHeight);
                    SpriteBatch.Draw(goo, at, frame, Color.White, heading,
                        new Vector2(StageArt.PumpkinFrameWidth / 2f, StageArt.PumpkinFrameHeight * 0.6f), 1.4f, SpriteEffects.None, 0);
                    break;
                }

                case BossShotKind.Web when VenomPodArt is PylonArt pod:
                {
                    // thrown onto the roof ahead: a symbiote pod, spinning through the air, then sat
                    // on the roof pulsing (drawn the size of what you have to clear)
                    float scale = shot.Radius * 2.6f / pod.FrameHeight;
                    int frame = (int)(shot.Age * 7) % HazardSprites.PylonFrames;
                    if (shot.IsLanded)
                        SpriteBatch.Draw(pod.Texture, at + new Vector2(0, shot.Radius), pod.Frame(frame), Color.White, 0, pod.Bottom,
                            scale, SpriteEffects.None, 0);
                    else
                        SpriteBatch.Draw(pod.Texture, at, pod.Frame(frame), Color.White, shot.Age * 8,
                            new Vector2(pod.FrameWidth / 2f, pod.FrameHeight / 2f), scale, SpriteEffects.None, 0);
                    break;
                }

                case BossShotKind.Web:
                {
                    // black symbiote webbing: a spinning glob in the air, a splat stuck to the roof
                    float spin = shot.IsLanded ? 0 : shot.Age * 6;
                    float squash = shot.IsLanded ? 0.45f : 1;
                    var middle = shot.IsLanded ? at + new Vector2(0, shot.Radius * 0.5f) : at;
                    for (int i = 0; i < 8; i++)
                    {
                        float a = spin + i * MathF.PI / 4;
                        var dir = new Vector2(MathF.Cos(a), MathF.Sin(a) * squash);
                        DrawLine(middle, middle + dir * (shot.Radius + 8), i % 2 == 0 ? Color.White : GooBlack, 2);
                    }
                    for (int i = 0; i < 8; i++)
                    {
                        float a0 = spin + i * MathF.PI / 4, a1 = a0 + MathF.PI / 4;
                        float r = shot.Radius + 1;
                        DrawLine(middle + new Vector2(MathF.Cos(a0), MathF.Sin(a0) * squash) * r,
                            middle + new Vector2(MathF.Cos(a1), MathF.Sin(a1) * squash) * r, Color.White * 0.8f, 1.2f);
                    }
                    SpriteBatch.Draw(Disk, middle, null, GooBlack, 0, center, new Vector2(size * 0.7f, size * 0.7f * squash),
                        SpriteEffects.None, 0);
                    break;
                }

                case BossShotKind.SpikeBall:
                {
                    float spin = shot.IsLanded ? -(float)(shot.X * 0.08) : shot.Age * 10;
                    for (int i = 0; i < 8; i++)
                    {
                        float a = spin + i * MathF.PI / 4;
                        var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
                        DrawLine(at, at + dir * (shot.Radius + 5), SteelDark, 3);
                    }
                    SpriteBatch.Draw(Disk, at, null, SteelDark, 0, center, size, SpriteEffects.None, 0);
                    SpriteBatch.Draw(Disk, at - new Vector2(2, 2), null, Steel, 0, center, size * 0.7f, SpriteEffects.None, 0);
                    break;
                }

                case BossShotKind.Missile:
                {
                    // a little missile nose first; once it's landed it's stuck in the roof, fizzing
                    // (one that's stopped in the air hangs there pointing at him, fizzing)
                    bool stuck = shot.IsLanded && !shot.Floats;
                    var nose = stuck ? new Vector2(0.3f, 1) : shot.IsLanded ? new Vector2(-1, 0.08f * MathF.Sin(_clock * 9)) : direction;
                    nose.Normalize();
                    var side = new Vector2(-nose.Y, nose.X);
                    var tip = stuck ? at + new Vector2(0, shot.Radius) : at;
                    var flame = shot.IsLanded ? new Color(255, 220, 90) * blink : new Color(255, 170, 60) * (0.6f + 0.4f * MathF.Sin(_clock * 40));
                    DrawLine(tip - nose * 26, tip - nose * 38, flame, 6);
                    DrawLine(tip - nose * 26, tip + nose * 2, SteelDark, 9);
                    DrawLine(tip - nose * 24, tip, Steel, 5);
                    DrawLine(tip - nose * 2, tip + nose * 6, ArmorRed, 5);
                    DrawLine(tip - nose * 24 + side * 6, tip - nose * 18, SteelDark, 3);
                    DrawLine(tip - nose * 24 - side * 6, tip - nose * 18, SteelDark, 3);
                    break;
                }

                case BossShotKind.Pumpkin:
                {
                    // the Goblin's pumpkin bomb: orange, a jack-o'-lantern face, a fuse light blinking
                    SpriteBatch.Draw(Disk, at, null, new Color(190, 90, 20), 0, center, size, SpriteEffects.None, 0);
                    SpriteBatch.Draw(Disk, at - new Vector2(1, 1), null, new Color(250, 140, 40), 0, center, size * 0.8f, SpriteEffects.None, 0);
                    Fill(new RectangleF(at.X - 5, at.Y - 3, 3, 3), new Color(255, 230, 90));
                    Fill(new RectangleF(at.X + 2, at.Y - 3, 3, 3), new Color(255, 230, 90));
                    Fill(new RectangleF(at.X - 4, at.Y + 2, 8, 2), new Color(255, 230, 90));
                    Fill(new RectangleF(at.X - 1, at.Y - shot.Radius - 3, 2, 4), new Color(70, 120, 40));
                    if (shot.IsLanded && blink > 0.8f)
                        SpriteBatch.Draw(Disk, at - new Vector2(0, shot.Radius + 3), null, ArmorRed, 0, center, 0.18f, SpriteEffects.None, 0);
                    break;
                }

                case BossShotKind.Rubble:
                {
                    // a pile of rock torn out of the roof, tumbling through the air (sitting still once it's down)
                    var rock = _bossArt.RockPile;
                    float spin = shot.IsLanded ? 0 : shot.Age * 7;
                    float rockScale = shot.Radius * 2.6f / rock.Width;
                    var origin = new Vector2(rock.Width / 2f, shot.IsLanded ? rock.Height * 0.62f : rock.Height / 2f);
                    SpriteBatch.Draw(rock, at, null, Color.Black * 0.6f, spin, origin, rockScale * 1.08f, SpriteEffects.None, 0);
                    SpriteBatch.Draw(rock, at, null, Color.White, spin, origin, rockScale, SpriteEffects.None, 0);
                    break;
                }

                case BossShotKind.Shock:
                {
                    // a ball of electricity: arcs crackling off it (along the roof, once it's down)
                    SpriteBatch.Draw(Disk, at, null, ElectricYellow * 0.5f, 0, center, size * 1.3f, SpriteEffects.None, 0);
                    SpriteBatch.Draw(Disk, at, null, Color.White, 0, center, size * 0.6f, SpriteEffects.None, 0);
                    for (int i = 0; i < 5; i++)
                    {
                        uint hash = (uint)((i + 1) * 2654435761u + (uint)(_clock * 20));
                        float a = (hash % 628) / 100f;
                        if (shot.IsLanded && !shot.Floats)
                            a = MathF.PI + (hash % 314) / 100f;     // up from the roof
                        var end = at + new Vector2(MathF.Cos(a), MathF.Sin(a)) * (shot.Radius + 8 + hash % 6);
                        var mid = Vector2.Lerp(at, end, 0.5f) + new Vector2((hash >> 4) % 7 - 3, (hash >> 8) % 7 - 3);
                        DrawLine(at, mid, ElectricYellow, 2);
                        DrawLine(mid, end, Color.White, 1.5f);
                    }
                    break;
                }

                case BossShotKind.SandBurst:
                {
                    // a sand grenade going off: a cloud of sand puffing out, then thinning
                    float k = Math.Clamp(shot.LandedSeconds / BossShot.BurstSeconds, 0f, 1f);
                    float r = shot.Radius * (0.6f + 0.5f * MathF.Sqrt(k));
                    float fade = 1 - k * k;
                    for (int i = 0; i < 9; i++)
                    {
                        uint hash = (uint)((i + 3) * 2654435761u);
                        float a = (hash % 628) / 100f;
                        float d = r * (0.25f + (hash >> 9) % 60 / 100f);
                        var puff = at + new Vector2(MathF.Cos(a), MathF.Sin(a)) * d;
                        float pr = r * (0.45f + (hash >> 5) % 30 / 100f);
                        SpriteBatch.Draw(Disk, puff, null, (i % 2 == 0 ? SandDark : SandLight) * fade, 0, center, pr / 16f,
                            SpriteEffects.None, 0);
                    }
                    SpriteBatch.Draw(Disk, at, null, SandLight * fade, 0, center, r * 0.7f / 16f, SpriteEffects.None, 0);
                    break;
                }

                case BossShotKind.Wave:
                {
                    // a shockwave along the roof: a crest of dust and a crack under it
                    float crest = 14 + 3 * MathF.Sin(_clock * 30);
                    for (int i = 0; i < 4; i++)
                    {
                        float back = i * 9;
                        float h = crest * (1 - i * 0.22f);
                        DrawLine(new Vector2(at.X + back, at.Y + shot.Radius), new Vector2(at.X + back + 5, at.Y + shot.Radius - h),
                            Color.Lerp(new Color(230, 220, 200), DangerOutline, 0.3f) * (1 - i * 0.2f), 3);
                    }
                    SpriteBatch.Draw(Disk, at + new Vector2(6, 2), null, new Color(210, 200, 180) * 0.6f, 0, center,
                        new Vector2(size * 1.4f, size * 0.7f), SpriteEffects.None, 0);
                    break;
                }
            }
        }
    }

    // ================================================================================
    // Electro's live floor, Doc Ock's missile
    // ================================================================================

    /// <summary>
    /// Up in the sky on Doc Ock's missile: draws the sky instead of the stage's backdrop. Returns
    /// false if the fight isn't up there
    /// </summary>
    private bool DrawSkyArena(RooftopTrack track, float left, float right, float top, float bottom)
    {
        var boss = _session.World.Boss;
        // (or diving off it, back down into the city)
        var dive = _session.World.Cutscene is { Kind: TransitionKind.SkyDive, Switched: false } diving ? diving : null;
        if ((boss == null || !boss.SkyArena) && dive == null)
            return false;
        float fall = dive?.Seconds ?? 0;

        // a sky going dark toward the top (high up), and clouds rushing past below
        for (int i = 0; i < 12; i++)
        {
            float y0 = top + (bottom - top) * i / 12f;
            var c = Color.Lerp(new Color(30, 50, 110), new Color(130, 180, 235), i / 11f);
            Fill(new RectangleF(left, y0, right - left, (bottom - top) / 12f + 1), c);
        }
        var glow = _essenceArt?.Glow;
        if (glow != null)
        {
            var origin = new Vector2(glow.Width / 2f, glow.Height / 2f);
            for (int i = 0; i < 16; i++)
            {
                uint hash = (uint)((i + 11) * 2654435761u);
                float speed = 500 + hash % 600;
                float span = right - left + 400;
                float x = right + 200 - ((float)(track.ScrollX * speed / 450) + hash % 997) % span;
                float y = 200 + (hash >> 10) % 260;
                if (dive != null)
                {
                    // diving down through them: they rush up past him
                    float vertical = 480 + 400 + (hash >> 6) % 200;
                    y = bottom + 100 - ((fall * (900 + (hash >> 3) % 500) + (hash >> 10) % 997) % vertical);
                }
                float w = 90 + (hash >> 4) % 140;
                SpriteBatch.Draw(glow, new Vector2(x, y), null, Color.White * 0.55f, 0, origin,
                    new Vector2(w, w * 0.35f) / glow.Width * 2, SpriteEffects.None, 0);
            }
        }
        return true;
    }

    /// <summary>The roofs, up in the sky: the missile's hull he's running along</summary>
    private void DrawMissileHull(RooftopTrack track, float left, float right)
    {
        foreach (var building in track.Buildings)
        {
            float x0 = (float)(building.StartColumn * RooftopTrack.TileSize - track.ScrollX);
            float x1 = (float)(building.EndColumn * RooftopTrack.TileSize - track.ScrollX);
            if (x1 < left || x0 > right)
                continue;
            float roof = building.TopRow * RooftopTrack.TileSize;
            // a cylinder: bands of shading top to bottom
            float[] shades = { 0.95f, 0.85f, 0.72f, 0.6f, 0.5f, 0.42f, 0.36f, 0.3f };
            for (int i = 0; i < shades.Length; i++)
                Fill(new RectangleF(x0, roof + i * 9, x1 - x0, 9), Color.Lerp(SteelDark, Color.White, shades[i] - 0.25f));
            // panel seams and rivets scrolling by
            for (float x = x0 - (float)(track.ScrollX % 64); x < x1; x += 64)
            {
                if (x < x0)
                    continue;
                Fill(new RectangleF(x, roof + 2, 2, 68), SteelDark);
                for (float y = roof + 8; y < roof + 66; y += 14)
                    Fill(new RectangleF(x + 6, y, 2, 2), Color.White * 0.5f);
            }
            // a red warning stripe
            Fill(new RectangleF(x0, roof + 30, x1 - x0, 6), ArmorRed * 0.7f);
            Fill(new RectangleF(x0, roof - 1, x1 - x0, 2), Color.White * 0.6f);
        }
        // the exhaust trailing off the back, below the hull
        var glow = _essenceArt?.Glow;
        if (glow == null)
            return;
        var origin = new Vector2(glow.Width / 2f, glow.Height / 2f);
        float floor = _session.World.Boss?.Floor ?? 352;
        for (int i = 0; i < 10; i++)
        {
            float age = (_clock * 1.4f + i / 10f) % 1;
            float x = left + 40 - age * 160;
            float y = floor + 40 + 30 * age;
            SpriteBatch.Draw(glow, new Vector2(x, y), null, Color.White * (0.45f * (1 - age)), 0, origin,
                (30 + 70 * age) / glow.Width * 2, SpriteEffects.None, 0);
        }
    }

    // ================================================================================
    // the health bar and the banner
    // ================================================================================

    // the bar's source art (Textures/Bosses/boss_bar_frame, 254x32): the face box on the left, the
    // trough the fill goes in, and the cap on the right
    private const int BarSourceLeft = 40, BarSourceRight = 250, BarSourceHeight = 32;
    private const int TroughTop = 10, TroughHeight = 12;
    private static readonly Rectangle FaceBox = new(4, 8, 32, 16);
    private const float BarScale = 2f;
    private const float BarMargin = 40;

    /// <summary>
    /// The boss's health bar along the bottom of the screen, Elden Ring style: his name over it, his
    /// face (wincing when he's hit) in the box on the left, red health draining with a pale chunk
    /// behind it, a tick for each hit, and a pip for each phase
    /// </summary>
    private void DrawBossBar(Camera2D camera)
    {
        var world = _session.World;
        var boss = world.Boss;
        float dt = Math.Clamp(_clock - _barClock, 0f, 0.1f);
        _barClock = _clock;
        bool show = boss != null && boss.Mode != BossMode.Gone && world.Runner.State != RunnerState.Dead;
        _barAlpha = Math.Clamp(_barAlpha + (show ? 4 : -2) * dt, 0f, 1f);
        if (_barAlpha <= 0 || _bossArt == null)
            return;

        if (boss != null)
        {
            _barBoss = boss.Id;
            float target = boss.Mode == BossMode.Entering
                ? Math.Clamp(boss.ModeSeconds / BossFight.EnterSeconds, 0f, 1f)
                : boss.HitsLeft / (float)boss.MaxHits;
            if (boss.Mode == BossMode.Entering)
            {
                _barShown = target;
                _barTrail = target;
            }
            else
            {
                _barShown += (target - _barShown) * (1 - MathF.Exp(-14 * dt));
                if (_barTrailHold > 0)
                    _barTrailHold -= dt;
                else
                    _barTrail += (_barShown - _barTrail) * (1 - MathF.Exp(-3 * dt));
                _barTrail = MathF.Max(_barTrail, _barShown);
            }
        }

        float alpha = _barAlpha;
        var frame = _bossArt.BarFrame;
        float height = BarSourceHeight * BarScale;
        float x0 = BarMargin, x1 = World.Width - BarMargin;
        float y0 = World.Height - height - 8;
        float leftWidth = BarSourceLeft * BarScale, rightWidth = (frame.Width - BarSourceRight) * BarScale;
        float middle = x1 - x0 - leftWidth - rightWidth;

        Rebegin(camera, BlendState.AlphaBlend, SamplerState.PointClamp);
        var tint = Color.White * alpha;
        // three slices: the face box, the long middle (stretched), the cap
        DrawStretched(frame, new RectangleF(x0, y0, leftWidth, height),
            new Rectangle(0, 0, BarSourceLeft, BarSourceHeight), tint);
        DrawStretched(frame, new RectangleF(x0 + leftWidth, y0, middle, height),
            new Rectangle(BarSourceLeft, 0, BarSourceRight - BarSourceLeft, BarSourceHeight), tint);
        DrawStretched(frame, new RectangleF(x0 + leftWidth + middle, y0, rightWidth, height),
            new Rectangle(BarSourceRight, 0, frame.Width - BarSourceRight, BarSourceHeight), tint);

        // the health: a pale chunk that drains behind, then the red
        var fill = _bossArt.BarFill;
        float troughY = y0 + TroughTop * BarScale, troughH = TroughHeight * BarScale;
        float troughX = x0 + leftWidth;
        if (_barTrail > _barShown)
            Fill(new RectangleF(troughX + middle * _barShown, troughY, middle * (_barTrail - _barShown), troughH),
                new Color(255, 236, 190) * (0.85f * alpha));
        if (_barShown > 0)
        {
            int sourceWidth = Math.Max(1, (int)MathF.Round(fill.Width * _barShown));
            DrawStretched(fill, new RectangleF(troughX, troughY, middle * _barShown, troughH),
                new Rectangle(0, 0, sourceWidth, fill.Height), tint);
        }
        // a notch for every hit he can take
        for (int i = 1; i < _barMaxHits; i++)
            Fill(new RectangleF(MathF.Round(troughX + middle * i / _barMaxHits) - 1, troughY, 2, troughH), Color.Black * (0.45f * alpha));

        DrawBarFace(boss, x0, y0, alpha);

        // his name above the bar, and a pip for each phase (lit up to the one he's in)
        Rebegin(camera, BlendState.AlphaBlend, SamplerState.LinearClamp);
        var info = Bosses.InfoFor(_barBoss);
        DrawOutlined(info.Name, new Vector2(x0 + leftWidth + 4, y0 - 2), new Vector2(0, _font.LineSpacing * 0.55f),
            BossNameColor * alpha, 0.5f);
        if (_barPhases > 1)
        {
            for (int i = 0; i < _barPhases; i++)
            {
                float px = x1 - 14 - (_barPhases - 1 - i) * 16;
                var center = new Vector2(px, y0 - 14);
                bool lit = i < (boss?.Phase ?? _barPhase);
                DrawLine(center + new Vector2(-6, 0), center + new Vector2(6, 0), Color.Black * alpha, 9);
                DrawLine(center + new Vector2(-4, 0), center + new Vector2(4, 0), (lit ? ArmorRed : Color.Gray) * alpha, 6);
            }
        }
    }

    /// <summary>His face in the box on the left of the bar: live from his idle animation, wincing for a moment after a hit</summary>
    private void DrawBarFace(BossFight boss, float x0, float y0, float alpha)
    {
        var layout = BossSheets.For(_barBoss);
        var (idle, hurt, faceHeight) = BossArt.FaceFor(_barBoss);
        bool wince = boss == null || boss.SinceHit < 0.7f || boss.Mode == BossMode.Defeated;
        var frames = wince ? layout["hurt"] : layout["idle"];
        int frame = wince ? frames[0] : frames[(int)(_clock * BossArt.FramesPerSecond("idle")) % frames.Length];
        var face = wince ? hurt : idle;
        var cell = layout.Cell(frame);
        int faceWidth = faceHeight * FaceBox.Width / FaceBox.Height;
        var source = new Rectangle(cell.X + face.X - faceWidth / 2, cell.Y + face.Y - faceHeight / 2, faceWidth, faceHeight);
        var box = new RectangleF(x0 + FaceBox.X * BarScale, y0 + FaceBox.Y * BarScale, FaceBox.Width * BarScale,
            FaceBox.Height * BarScale);
        // a jolt when he's hit
        float shake = boss != null && boss.SinceHit < 0.25f ? 3 * MathF.Sin(_clock * 90) : 0;
        var tint = (wince && boss?.SinceHit < 0.2f ? Color.Lerp(Color.White, ArmorRed, 0.5f) : Color.White) * alpha;
        DrawStretched(_bossArt.Sheet(_barBoss), new RectangleF(box.X + shake, box.Y, box.Width, box.Height),
            source, tint);
    }

    /// <summary>Draws part of a texture stretched over an area (world units)</summary>
    private void DrawStretched(Texture2D texture, RectangleF area, Rectangle source, Color color)
        => SpriteBatch.Draw(texture, new Vector2(area.X, area.Y), source, color, 0, Vector2.Zero,
            new Vector2(area.Width / source.Width, area.Height / source.Height), SpriteEffects.None, 0);

    /// <summary>The big text across the middle: his name as he comes in, a phase change, him going down</summary>
    private void DrawBossBanner()
    {
        if (_bannerTitle == null || _clock - _bannerStart > _bannerSeconds)
            return;
        float t = _clock - _bannerStart;
        float alpha = Math.Clamp(MathF.Min(t / 0.2f, (_bannerSeconds - t) / 0.4f), 0f, 1f);
        float slam = 1 + 0.4f * MathF.Max(0, 1 - t / 0.18f);
        var center = new Vector2(World.Width / 2, 150);
        Fill(new RectangleF(0, center.Y - 34, World.Width, 78), Color.Black * (0.45f * alpha));
        Fill(new RectangleF(0, center.Y - 34, World.Width, 2), _bannerColor * alpha);
        Fill(new RectangleF(0, center.Y + 42, World.Width, 2), _bannerColor * alpha);
        DrawOutlined(_bannerTitle, center, _font.MeasureString(_bannerTitle) / 2, _bannerColor * alpha, 0.95f * slam);
        if (!string.IsNullOrEmpty(_bannerLine))
            DrawOutlined(_bannerLine, center + new Vector2(0, 30), _font.MeasureString(_bannerLine) / 2, Color.White * alpha, 0.42f);
    }

    /// <summary>The white flash as Doc Ock's missile launches (it hides the change to the sky)</summary>
    /// <summary>The end of the final boss's ending: the screen goes black (the credits come up out of it)</summary>
    private void DrawEndingFade(float left, float right, float top, float bottom)
    {
        float fade = _session.World.Boss?.EndingFade ?? 0;
        if (fade > 0)
            Fill(new RectangleF(left, top, right - left, bottom - top), Color.Black * fade);
    }

    private void DrawLaunchFlash(float left, float right, float top, float bottom)
    {
        DrawLaunchAlarm(left, right, top, bottom);
        float t = _clock - _flashStart;
        if (t < -0.25f || t > 0.6f)
            return;
        float alpha = t < 0 ? 1 + t / 0.25f : 1 - t / 0.6f;
        Fill(new RectangleF(left, top, right - left, bottom - top), Color.White * Math.Clamp(alpha, 0f, 1f));
    }

    /// <summary>The launch alarm: the screen's edges pulsing red, and a warning across the top</summary>
    private void DrawLaunchAlarm(float left, float right, float top, float bottom)
    {
        var boss = _session.World.Boss;
        if (boss == null || !boss.LaunchCinematic || boss.SkyArena)
            return;
        float t = boss.ModeSeconds;
        if (t > BossFight.LaunchAlarmSeconds + 0.3f)
            return;
        float beat = (t % BossFight.AlarmEvery) / BossFight.AlarmEvery;
        float pulse = MathF.Max(0, 1 - beat * 2);
        for (int i = 0; i < 6; i++)
        {
            float a = 0.28f * pulse * (1 - i / 6f);
            Fill(new RectangleF(left, top + i * 8, right - left, 8), ArmorRed * a);
            Fill(new RectangleF(left, bottom - (i + 1) * 8, right - left, 8), ArmorRed * a);
            Fill(new RectangleF(left + i * 8, top, 8, bottom - top), ArmorRed * a);
            Fill(new RectangleF(right - (i + 1) * 8, top, 8, bottom - top), ArmorRed * a);
        }
        if (_font == null || beat > 0.6f)
            return;
        const string text = "WARNING:  MISSILE LAUNCH";
        var center = new Vector2(World.Width / 2f, 112);
        Fill(new RectangleF(left, center.Y - 16, right - left, 32), Color.Black * 0.55f);
        DrawOutlined(text, center, _font.MeasureString(text) / 2, ArmorRed, 0.6f);
    }

    /// <summary>
    /// Over Electro's live floor his web works differently (hold to climb it, let go to drop), so
    /// while it does a badge says so: big at first, then small up in the corner
    /// </summary>
    private void DrawClimbPrompt(Runner runner)
    {
        if (_font == null || !runner.IsFlappy)
            return;
        float t = _clock - _climbPromptStart;
        if (t < 0)
            return;
        bool big = t < 3.5f;
        float scale = big ? 0.62f : 0.42f;
        var center = big ? new Vector2(World.Width / 2f, 96) : new Vector2(World.Width - 120, 24);
        float pop = big && t < 0.2f ? 1 + 0.6f * (1 - t / 0.2f) : 1;
        const string text = "WEB CLIMB:  HOLD {JUMP}";
        var size = new Vector2(MeasureWithIcons(text, scale * pop), _font.LineSpacing * scale * pop);
        Fill(new RectangleF(center.X - size.X / 2 - 34, center.Y - size.Y / 2 - 4, size.X + 46, size.Y + 8), Color.Black * 0.6f);
        Fill(new RectangleF(center.X - size.X / 2 - 34, center.Y - size.Y / 2 - 4, 3, size.Y + 8), ElectricYellow);
        DrawOutlinedWithIcons(text, center + new Vector2(8, 0), Color.White, scale * pop);
        // an arrow going up a strand of web, bobbing
        var strand = new Vector2(center.X - size.X / 2 - 18, center.Y);
        DrawLine(strand + new Vector2(0, 10), strand + new Vector2(0, -12), RopeColor, 1.5f);
        float bob = 3 * MathF.Sin(_clock * 9);
        DrawLine(strand + new Vector2(-6, 2 + bob), strand + new Vector2(0, -5 + bob), ElectricYellow, 2.5f);
        DrawLine(strand + new Vector2(6, 2 + bob), strand + new Vector2(0, -5 + bob), ElectricYellow, 2.5f);
    }

    // ---- outlined text with {CONTROL} button pictures in it ----

    /// <summary>How wide <see cref="DrawOutlinedWithIcons"/> draws a line</summary>
    private float MeasureWithIcons(string text, float scale)
        => _hazardSprites?.Keys is KeyIcons keys ? keys.Measure(_font, text, scale) : _font.MeasureString(StripTokens(text)).X * scale;

    /// <summary>
    /// A line of outlined text centered on a point, with each {CONTROL} drawn as the player's
    /// button for it (see KeyIcons): the words keep their outline, the buttons sit between them
    /// </summary>
    private void DrawOutlinedWithIcons(string text, Vector2 center, Color color, float scale)
    {
        if (_hazardSprites?.Keys is not KeyIcons keys)
        {
            string plain = StripTokens(text);
            DrawOutlined(plain, center, _font.MeasureString(plain) / 2, color, scale);
            return;
        }
        float x = center.X - keys.Measure(_font, text, scale) / 2;
        float top = center.Y - _font.LineSpacing * scale / 2;
        int i = 0;
        while (i < text.Length)
        {
            int open = text.IndexOf('{', i);
            int close = open < 0 ? -1 : text.IndexOf('}', open);
            string words = open < 0 || close < 0 ? text[i..] : text[i..open];
            if (words.Length > 0)
            {
                DrawOutlined(words, new Vector2(MathF.Round(x), MathF.Round(top)), Vector2.Zero, color, scale);
                x += _font.MeasureString(words).X * scale;
            }
            if (open < 0 || close < 0)
                break;
            string button = text[open..(close + 1)];
            x += keys.DrawLine(SpriteBatch, _font, button, new Vector2(MathF.Round(x), MathF.Round(top)), scale,
                Color.White * (color.A / 255f));
            i = close + 1;
        }
    }

    private static string StripTokens(string text) => text.Replace("{", "").Replace("}", "");
}
