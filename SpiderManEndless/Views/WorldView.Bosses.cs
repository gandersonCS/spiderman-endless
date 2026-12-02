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
                if (changed.Boss == BossId.Electro && changed.Phase >= 2)
                    _climbPromptStart = _clock + BossFight.FloorWarnSeconds;
                break;
            case BossWallBroken broken:
                _effects.Add(new HazardEffect(EffectKind.RockShatter, broken.X + BossWall.Thickness / 2, broken.Y, _clock, 0.8f));
                _popups.Add(new Popup("SMASH!", broken.X, broken.Y - 50, _clock, ShieldBreakColor));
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
        _ => "PHASE " + phase,
    };

    // ================================================================================
    // the boss going by before his stage
    // ================================================================================

    /// <summary>
    /// The boss waiting in the next stage goes by in the background, small and hazy like the
    /// skyline, in the last stretch before the change into his stage
    /// </summary>
    private void DrawBossFlyby(RooftopTrack track)
    {
        var world = _session.World;
        if (_bossArt == null || world.Cutscene != null || world.Stages.NextStageBoss is not BossId boss)
            return;
        double boundary = world.Stages.NextBoundaryMeters;
        double from = boundary - World.FlybyStartMeters, to = boundary - World.FlybyEndMeters;
        float p = (float)((track.DistanceMeters - from) / (to - from));
        if (p <= 0 || p >= 1)
            return;

        var layout = BossSheets.For(boss);
        float x = 880 - 980 * p;
        float y;
        string animation;
        switch (boss)
        {
            case BossId.GreenGoblin:
                animation = "idle";
                y = 150 + 30 * MathF.Sin(p * 9);
                break;
            case BossId.Electro:
                animation = "fly";
                y = 130 + 14 * MathF.Sin(p * 23);
                break;
            case BossId.Venom:
                // swinging from building to building
                animation = "swing";
                float swing = (p * 4) % 1;
                y = 150 + 70 * MathF.Sin(swing * MathF.PI);
                DrawLine(new Vector2(x + 10, y - 70), new Vector2(x + 60 - 120 * swing, -10), Color.White * 0.25f, 1.5f);
                break;
            case BossId.Rhino:
                animation = "run";
                y = 262;
                break;
            case BossId.DocOck:
                animation = "stilts";
                y = 262;
                break;
            default:
                animation = "idle";
                y = 262;
                break;
        }
        var frames = layout[animation];
        int frame = frames[(int)(_clock * BossArt.FramesPerSecond(animation)) % frames.Length];
        var haze = Color.Lerp(Color.White, StageFillColor(track.DistanceMeters), 0.55f) * 0.85f;
        SpriteBatch.Draw(_bossArt.Sheet(boss), new Vector2(MathF.Round(x), MathF.Round(y)), layout.Cell(frame), haze, 0,
            layout.Anchor, layout.Scale * FlybyScale(boss), SpriteEffects.None, 0);
    }

    /// <summary>How small he's drawn going by in the distance (about half Spider-Man's height)</summary>
    private static float FlybyScale(BossId boss) => boss switch
    {
        BossId.Rhino => 0.45f,
        BossId.Venom => 0.5f,
        _ => 0.75f,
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

        foreach (var telegraph in boss.Telegraphs)
        {
            float x = (float)(telegraph.X - track.ScrollX);
            if (telegraph.Kind == BossTelegraphKind.Lane)
                DrawWarningLane(x, telegraph.Y, 8, telegraph.Progress);
            else
                DrawWarningSpot(x, telegraph.Y, telegraph.Progress);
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
        // Doc Ock's always up on his tentacles (unless he's reeling or down)
        if (boss.Id == BossId.DocOck && animation is not ("hurt" or "down"))
            animation = "stilts";
        if (animation != _bossAnimation)
        {
            _bossAnimation = animation;
            _bossAnimationStart = _clock;
        }
        var frames = layout[animation];
        int step = (int)((_clock - _bossAnimationStart) * BossArt.FramesPerSecond(animation));
        int frame = frames[BossArt.Holds(animation) ? Math.Min(step, frames.Length - 1) : step % frames.Length];

        float scale = layout.Scale;
        var at = new Vector2(MathF.Round(boss.X), MathF.Round(boss.Y - boss.StiltLift));

        // going down: he flickers out at the end
        if (boss.Mode == BossMode.Defeated && boss.ModeSeconds > BossFight.DefeatSeconds - 0.8f
            && (int)(_clock * 20) % 2 == 0)
            return;

        // his shadow on the roof
        if (boss.Y < boss.Floor - 4 && !boss.LaunchCinematic)
        {
            float lift = Math.Clamp((boss.Floor - boss.Y) / 260f, 0f, 1f);
            Fill(new RectangleF(at.X - 30 * (1 - lift * 0.5f), boss.Floor - 3, 60 * (1 - lift * 0.5f), 4),
                Color.Black * (0.35f * (1 - lift)));
        }

        // Venom's always hanging off a web when he's up in the air (unless he's mid-leap)
        if (boss.Id == BossId.Venom && boss.Y < boss.Floor - 20 && animation is not ("leap" or "curl" or "down"))
        {
            var hand = at + new Vector2(4, -boss.Info.Height + 2);
            DrawLine(hand, new Vector2(hand.X + 60, -10), Color.Black * 0.35f, 4);
            DrawLine(hand, new Vector2(hand.X + 60, -10), RopeColor, 2);
        }

        // Doc Ock's tentacles, holding him up off the roof
        if (boss.Id == BossId.DocOck && boss.StiltLift > 2)
            DrawStiltLegs(boss, at);

        // Sandman up on his column of sand
        if (boss.Id == BossId.Sandman && boss.Pose == BossPose.Extended && boss.Y < boss.Floor - 6)
            DrawSandColumn(at.X, boss.Y, boss.Floor);

        var silhouette = _bossArt.Silhouette(boss.Id);
        var cell = layout.Cell(frame);

        // a dark edge so he stands out against any background
        DrawSpriteOutline(silhouette, at, cell, 0, layout.Anchor, scale, SpriteEffects.None, Color.Black * 0.75f, 1f);
        if (boss.Id == BossId.Electro && (boss.Phase >= 2 || boss.Pose is BossPose.Charge or BossPose.Energy))
            DrawSpriteOutline(silhouette, at, cell, 0, layout.Anchor, scale, SpriteEffects.None,
                ElectricYellow * (0.5f + 0.3f * MathF.Sin(_clock * 30)), 2.5f);
        // red: he's dangerous, dodge. White: he's open, hit him
        // (thick and bright: it has to read at a glance, on any background)
        if (boss.IsOpen)
        {
            DrawThickOutline(silhouette, at, cell, layout.Anchor, scale, Color.Black * 0.85f, 4);
            DrawThickOutline(silhouette, at, cell, layout.Anchor, scale, Color.White * (0.85f + 0.15f * MathF.Sin(_clock * 10)), 3);
        }
        else if (boss.IsThreatening)
        {
            DrawThickOutline(silhouette, at, cell, layout.Anchor, scale, Color.Black * 0.85f, 4);
            DrawThickOutline(silhouette, at, cell, layout.Anchor, scale, new Color(255, 40, 40) * (0.85f + 0.15f * MathF.Sin(_clock * 16)), 3);
        }

        SpriteBatch.Draw(sheet, at, cell, Color.White, 0, layout.Anchor, scale, SpriteEffects.None, 0);

        // just hit: a white flash over him
        if (boss.SinceHit < 0.14f)
            SpriteBatch.Draw(silhouette, at, cell, Color.White * 0.85f, 0, layout.Anchor, scale, SpriteEffects.None, 0);
    }

    /// <summary>A solid outline <paramref name="width"/> pixels thick around a sprite (its silhouette, stamped all round)</summary>
    private void DrawThickOutline(Texture2D silhouette, Vector2 at, Rectangle cell, Vector2 origin, float scale, Color color, int width)
    {
        for (int r = 1; r <= width; r++)
            for (int i = 0; i < 8; i++)
            {
                float a = i * MathF.PI / 4;
                var offset = new Vector2(MathF.Round(MathF.Cos(a) * r), MathF.Round(MathF.Sin(a) * r));
                SpriteBatch.Draw(silhouette, at + offset, cell, color, 0, origin, scale, SpriteEffects.None, 0);
            }
    }

    /// <summary>Doc Ock's two lower tentacles, from under him down to the roof (or the missile's nose), swaying</summary>
    private void DrawStiltLegs(BossFight boss, Vector2 body)
    {
        float ground = boss.Y;
        for (int leg = 0; leg < 2; leg++)
        {
            float side = leg == 0 ? -1 : 1;
            var top = body + new Vector2(side * 6, -4);
            var foot = new Vector2(body.X + side * 18 + 4 * MathF.Sin(_clock * 2.2f + leg * 2), ground);
            float length = Vector2.Distance(top, foot);
            int links = Math.Max(2, (int)(length / 6));
            for (int i = 0; i <= links; i++)
            {
                float k = i / (float)links;
                var at = Vector2.Lerp(top, foot, k) + new Vector2(5 * MathF.Sin(k * MathF.PI) * side * MathF.Sin(_clock * 1.7f + leg), 0);
                SpriteBatch.Draw(Disk, at, null, SteelDark, 0, new Vector2(16, 16), 9f / 32f, SpriteEffects.None, 0);
                SpriteBatch.Draw(Disk, at - new Vector2(1, 1), null, Steel, 0, new Vector2(16, 16), 6f / 32f, SpriteEffects.None, 0);
            }
            // a claw at the foot
            DrawLine(foot + new Vector2(-6, 0), foot + new Vector2(6, 0), SteelDark, 3);
        }
    }

    /// <summary>Sandman's column of sand, from under his feet down to the roof</summary>
    private void DrawSandColumn(float x, float top, float floor)
    {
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
                case BossStrikeKind.Punch:
                    Fill(new RectangleF(tip, y - 7, from - tip, 14), GooBlack);
                    Fill(new RectangleF(tip, y - 4, from - tip, 4), GooBlue);
                    SpriteBatch.Draw(Disk, new Vector2(tip, y), null, GooBlack, 0, new Vector2(16, 16), 0.9f, SpriteEffects.None, 0);
                    break;
            }
        }
    }

    /// <summary>What he throws and shoots (in the air, then sitting on the roof once it's landed)</summary>
    private void DrawBossShots(RooftopTrack track)
    {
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
                    var nose = shot.IsLanded ? new Vector2(0.3f, 1) : direction;
                    nose.Normalize();
                    var side = new Vector2(-nose.Y, nose.X);
                    var tip = shot.IsLanded ? at + new Vector2(0, shot.Radius) : at;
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
                    // a chunk of roof: a rough slab of concrete and brick
                    float spin = shot.IsLanded ? 0.15f : shot.Age * 7;
                    var half = new Vector2(shot.Radius + 2, shot.Radius * 0.7f);
                    for (int i = 0; i < 4; i++)
                    {
                        float a = spin + i * MathF.PI / 2;
                        var corner = at + new Vector2(MathF.Cos(a) * half.X - MathF.Sin(a) * half.Y, MathF.Sin(a) * half.X + MathF.Cos(a) * half.Y);
                        DrawLine(at, corner, new Color(110, 100, 95), 9);
                    }
                    SpriteBatch.Draw(Disk, at, null, new Color(140, 128, 118), 0, center, size * 0.8f, SpriteEffects.None, 0);
                    Fill(new RectangleF(at.X - 4, at.Y - 2, 8, 3), new Color(170, 70, 50));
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
                        if (shot.IsLanded)
                            a = MathF.PI + (hash % 314) / 100f;     // up from the roof
                        var end = at + new Vector2(MathF.Cos(a), MathF.Sin(a)) * (shot.Radius + 8 + hash % 6);
                        var mid = Vector2.Lerp(at, end, 0.5f) + new Vector2((hash >> 4) % 7 - 3, (hash >> 8) % 7 - 3);
                        DrawLine(at, mid, ElectricYellow, 2);
                        DrawLine(mid, end, Color.White, 1.5f);
                    }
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

    /// <summary>The floor crackling as it charges up, then live: yellow lightning along every roof</summary>
    private void DrawLiveFloor(RooftopTrack track, Runner runner, float left, float right)
    {
        var boss = _session.World.Boss;
        if (boss == null || boss.Id != BossId.Electro || boss.Phase < 2 || boss.Mode == BossMode.Defeated)
            return;
        bool live = runner.FloorIsLive;
        float charge = live ? 1 : Math.Clamp(boss.ModeSeconds / BossFight.FloorWarnSeconds, 0f, 1f);
        foreach (var building in track.Buildings)
        {
            float x0 = (float)(building.StartColumn * RooftopTrack.TileSize - track.ScrollX);
            float x1 = (float)(building.EndColumn * RooftopTrack.TileSize - track.ScrollX);
            if (x1 < left || x0 > right)
                continue;
            float roof = building.TopRow * RooftopTrack.TileSize;
            float flicker = 0.6f + 0.4f * MathF.Sin(_clock * (live ? 40 : 10 + 30 * charge) + x0);
            Fill(new RectangleF(x0, roof - 5, x1 - x0, 10), ElectricYellow * ((live ? 0.8f : 0.3f * charge) * flicker));
            if (live)
                Fill(new RectangleF(x0, roof - 1, x1 - x0, 3), Color.White * (0.8f * flicker));
            // zigzag bolts along it
            if (!live && (int)(_clock * 8) % 2 == 0)
                continue;
            int seed = (int)(_clock * 14);
            for (float x = x0; x < x1 - 10; x += 22)
            {
                uint hash = (uint)((seed * 31 + (int)(x + track.ScrollX)) * 2654435761u);
                float h = 6 + hash % (live ? 22u : 12u);
                DrawLine(new Vector2(x, roof - 2), new Vector2(x + 11, roof - h), Color.White * (0.9f * charge), 2);
                DrawLine(new Vector2(x + 11, roof - h), new Vector2(x + 22, roof - 2), ElectricYellow * charge, 2.5f);
            }
        }
    }

    /// <summary>
    /// Up in the sky on Doc Ock's missile: draws the sky instead of the stage's backdrop. Returns
    /// false if the fight isn't up there
    /// </summary>
    private bool DrawSkyArena(RooftopTrack track, float left, float right, float top, float bottom)
    {
        var boss = _session.World.Boss;
        if (boss == null || !boss.SkyArena)
            return false;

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
        const string text = "WEB CLIMB:  HOLD JUMP";
        var size = _font.MeasureString(text) * scale * pop;
        Fill(new RectangleF(center.X - size.X / 2 - 34, center.Y - size.Y / 2 - 4, size.X + 46, size.Y + 8), Color.Black * 0.6f);
        Fill(new RectangleF(center.X - size.X / 2 - 34, center.Y - size.Y / 2 - 4, 3, size.Y + 8), ElectricYellow);
        DrawOutlined(text, center + new Vector2(8, 0), _font.MeasureString(text) / 2, Color.White, scale * pop);
        // an arrow going up a strand of web, bobbing
        var strand = new Vector2(center.X - size.X / 2 - 18, center.Y);
        DrawLine(strand + new Vector2(0, 10), strand + new Vector2(0, -12), RopeColor, 1.5f);
        float bob = 3 * MathF.Sin(_clock * 9);
        DrawLine(strand + new Vector2(-6, 2 + bob), strand + new Vector2(0, -5 + bob), ElectricYellow, 2.5f);
        DrawLine(strand + new Vector2(6, 2 + bob), strand + new Vector2(0, -5 + bob), ElectricYellow, 2.5f);
    }
}
