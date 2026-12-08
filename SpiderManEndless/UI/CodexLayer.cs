using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Input;
using CIS580.UI;
using CIS580.UI.Widgets;
using CIS580.Views;
using SpiderManEndless.Settings;
using SpiderManEndless.Simulation;
using SpiderManEndless.Views;

namespace SpiderManEndless.UI;

/// <summary>
/// The Codex (opened from The Closet): what Spider-Man has pieced together so far. Two tabs:
/// Bosses (one entry for each of the Sinister Six, unlocked by beating him, plus the one who hired
/// them, always a question mark for now) and Locations (unlocked by getting there). Each entry is a
/// lore drop: the story is only ever told through these and the backgrounds
/// </summary>
/// <remarks>
/// Left/right picks an entry, Up goes up to the tabs (left/right or Confirm switches tab), Down goes
/// to Back. The mouse can click a tab, hover an entry to read it, and click Back
/// </remarks>
public class CodexLayer : MenuLayer
{
    private enum Tab { Bosses, Locations }
    private enum Focus { Tabs, Entries, Back }

    private const float CardGap = 12;
    private const float CardHeight = 150;
    private const float TabWidth = 170, TabHeight = 38;
    private const float LoreScale = 0.62f;

    private static readonly Color CardColor = new(17, 24, 40);
    private static readonly Color LockedColor = new(8, 10, 16);
    private static readonly Color LoreColor = new(210, 218, 232);

    /// <summary>A codex entry: what it's of, whether it's unlocked, its name and its lore</summary>
    private readonly record struct Entry(BossId? Boss, StageId? Stage, bool Unlocked, string Name, string Subtitle, string Lore);

    private readonly List<Entry> _bosses = new();
    private readonly List<Entry> _locations = new();
    private readonly Dictionary<StageId, Texture2D[]> _thumbnails = new();
    private readonly List<Rectangle> _cardBounds = new();
    private readonly Rectangle[] _tabBounds = new Rectangle[2];

    private SaveFile _save;
    private BossArt _bossArt;
    private Tab _tab;
    private Focus _focus = Focus.Entries;
    private int _selected;
    private float _clock;
    private float _backFade;

    public CodexLayer() : base("Codex")
    {
        DimBackground = true;
        FitToScreen = false;
        Menu.Add(new ButtonItem("Back", _ => Close()));
    }

    private List<Entry> Entries => _tab == Tab.Bosses ? _bosses : _locations;

    protected override void Load()
    {
        base.Load();
        _save = Game.Services.GetService<SaveFile>();
        _bossArt = new BossArt(Game.Content);

        foreach (var boss in Bosses.SinisterSix)
        {
            var info = Bosses.InfoFor(boss);
            bool unlocked = _save?.HasDefeated(boss) ?? false;
            string stage = StageDirector.ProfileFor(info.Stage).Name;
            _bosses.Add(new Entry(boss, null, unlocked, unlocked ? info.Name : "???",
                unlocked ? $"Found in {TitleCase(stage)}" : $"Lurks somewhere in {TitleCase(stage)}",
                unlocked ? BossLore(boss) : "Beat him in a run to unlock his file."));
        }
        bool revealed = _save?.FinalBossRevealed ?? false;
        // beaten: the mask's off, and his whole file opens up
        if (_save?.HasDefeated(BossId.FinalBoss) == true)
            _bosses.Add(new Entry(BossId.FinalBoss, null, true, "THE DARK SPIDER", "Peter Parker of 2099-B",
                BossLore(BossId.FinalBoss)));
        else
        _bosses.Add(new Entry(BossId.FinalBoss, null, false, "???",
            revealed ? "The one who hired them" : "Whoever is behind all of this",
            revealed
                ? "All six talked. Same story every time: a man in a mask, paying in tech nobody on Earth can build. "
                  + "He knows every move I'm going to make before I make it. He wears my face. He's waiting at the end of the line."
                : "Somebody hired the Sinister Six, and somebody framed me. Gotta beat all six to find out who."));

        foreach (StageId stage in Enum.GetValues(typeof(StageId)))
        {
            bool unlocked = _save?.HasVisited(stage) ?? false;
            string name = TitleCase(StageDirector.ProfileFor(stage).Name);
            string boss = Bosses.ForStage(stage) is BossId b ? $"Boss: {Bosses.InfoFor(b).Name}" : "No boss here... yet";
            _locations.Add(new Entry(null, stage, unlocked, unlocked ? name : "???",
                unlocked ? boss : "Not visited yet", unlocked ? LocationLore(stage) : "Get there in a run to unlock it."));
            _thumbnails[stage] = LoadThumbnail(stage);
        }
    }

    /// <summary>A stage's backdrop layers (sky first), stacked up into a little picture of it</summary>
    private Texture2D[] LoadThumbnail(StageId stage)
    {
        var (prefix, count) = stage switch
        {
            StageId.NewYork => ("Textures/day", 6),
            StageId.VenomWorld => ("Textures/Stages/venom_day", 6),
            StageId.Subway => ("Textures/Stages/subway", 3),
            StageId.Oscorp => ("Textures/Stages/oscorp", 3),
            StageId.Grid => ("Textures/Stages/grid_day", 5),
            StageId.Underwater => ("Textures/Stages/underwater", 5),
            _ => ("Textures/Stages/future_day", 8),
        };
        var layers = new Texture2D[count];
        for (int i = 0; i < count; i++)
            layers[i] = Game.Content.Load<Texture2D>(prefix + (i + 1));
        return layers;
    }

    private static string TitleCase(string upper)
    {
        var words = upper.ToLowerInvariant().Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            if (words[i].Length > 0 && (i == 0 || words[i] != "the"))
                words[i] = char.ToUpperInvariant(words[i][0]) + words[i][1..];
        }
        return string.Join(' ', words).Replace("Venomworld", "VenomWorld");
    }

    // ---------------------------------------------------------------- the lore

    private static string BossLore(BossId boss) => boss switch
    {
        BossId.GreenGoblin =>
            "Norman Osborn swears he never left his penthouse that night. His glider says otherwise. "
            + "The pumpkin bombs he threw at me had no Oscorp serial numbers. Someone else built them, and built them better.",
        BossId.Rhino =>
            "Aleksei didn't even want the money. He said the man who hired him promised he'd never have to go back "
            + "inside the suit again. Then he charged me anyway. Some guys only know one direction.",
        BossId.Sandman =>
            "Flint Marko was hiding in the tunnels when a stranger found him. Paid him to keep me underground. "
            + "He said the guy talked like he already knew how the fight would end.",
        BossId.Electro =>
            "Max Dillon's been feeding the whole Grid to someone. Terawatts, every night, going nowhere I can trace. "
            + "Whatever's being powered, it's big. And it isn't from around here.",
        BossId.Venom =>
            "The symbiote remembers me. It also remembers someone else, someone it's never met. "
            + "When I finally tore it loose it whispered one thing: \"He's you.\"",
        BossId.DocOck =>
            "Otto had a missile pointed at the city and a timer he didn't set. He said his employer called it "
            + "\"an even greater response.\" He also said that this was a distraction from something bigger. " + "Even Otto looked scared saying it.",
        BossId.FinalBoss =>
            "Me, from 2099-B, where Uncle Ben never got to tell him what power means. His rule: \"Great power requires "
            + "an even greater response.\" He took over his New York to control crime, then came back through time for "
            + "mine: framed me, armed the task force, and paid the Sinister Six to stall me while Electro's power opened "
            + "his portals. They're shut now. I could've been him, if it weren't for Ben.",
        _ => "",
    };

    private static string LocationLore(StageId stage) => stage switch
    {
        StageId.NewYork =>
            "Home. Every billboard has my face on it now, under the word WANTED. The task force patrols the rooftops "
            + "I grew up swinging through.",
        StageId.VenomWorld =>
            "The same skyline, swallowed in black. The symbiote spread across it like it was looking for someone. "
            + "Someone's opening portals to different dimensions and tearing the city apart.",
        StageId.Subway =>
            "The old tunnels under the city. Collapsed, flooded and forgotten. A perfect place to hide something. "
            + "Or someone.",
        StageId.Oscorp =>
            "Oscorp's labs. Half the tech the task force uses came out of here. The other half didn't come from "
            + "anywhere on Earth.",
        StageId.Grid =>
            "The power grid that keeps New York lit. Lately it's been feeding something else. The meters read numbers "
            + "that shouldn't be possible.",
        StageId.Underwater =>
            "Flooded tunnels under the bay, mined and guarded. In the middle of it all, a missile on a launch pad that "
            + "nobody admits to building.",
        StageId.Future =>
            "New York, nearly a hundred years from now. Not my future, though: his. Timeline 2099-B, where every tower "
            + "wears his dark spider. I shouldn't be able to get here. This is where all the power has been going.",
        _ => "",
    };

    // ---------------------------------------------------------------- input

    public override void HandleInput(GameTime gameTime)
    {
        if (HandleMouse())
            return;

        if (Ui.WasPressed(UiControl.Cancel, out var cancelSource))
        {
            Theme.Sounds.Play(UiSound.Cancel);
            OnCancel(cancelSource);
            return;
        }

        switch (_focus)
        {
            case Focus.Tabs:
                if (Ui.WasPressed(UiControl.Left) || Ui.WasPressed(UiControl.Right) || Ui.WasPressed(UiControl.Confirm))
                    SwitchTab(_tab == Tab.Bosses ? Tab.Locations : Tab.Bosses);
                if (Ui.WasPressed(UiControl.Down))
                    Move(Focus.Entries);
                break;
            case Focus.Entries:
                if (Ui.WasPressed(UiControl.Left) && _selected > 0)
                {
                    _selected--;
                    Theme.Sounds.Play(UiSound.Move);
                }
                if (Ui.WasPressed(UiControl.Right) && _selected < Entries.Count - 1)
                {
                    _selected++;
                    Theme.Sounds.Play(UiSound.Move);
                }
                if (Ui.WasPressed(UiControl.Up))
                    Move(Focus.Tabs);
                if (Ui.WasPressed(UiControl.Down))
                    Move(Focus.Back);
                break;
            case Focus.Back:
                if (Ui.WasPressed(UiControl.Up))
                    Move(Focus.Entries);
                else if (Ui.WasPressed(UiControl.Confirm))
                {
                    Theme.Sounds.Play(UiSound.Cancel);
                    Close();
                }
                break;
        }
    }

    private void Move(Focus focus)
    {
        _focus = focus;
        Theme.Sounds.Play(UiSound.Move);
    }

    private void SwitchTab(Tab tab)
    {
        if (tab == _tab)
            return;
        _tab = tab;
        _selected = 0;
        Theme.Sounds.Play(UiSound.Confirm);
    }

    /// <returns>True if the mouse clicked something</returns>
    private bool HandleMouse()
    {
        if (Ui.MouseSource == null)
            return false;
        var mouse = Input.MousePosition;

        for (int i = 0; i < _tabBounds.Length; i++)
        {
            if (!_tabBounds[i].Contains(mouse))
                continue;
            Stack.RequestHandCursor();
            if (Input.WasLeftClicked)
            {
                _focus = Focus.Tabs;
                SwitchTab((Tab)i);
                return true;
            }
            return false;
        }

        for (int i = 0; i < _cardBounds.Count; i++)
        {
            if (_cardBounds[i].Contains(mouse) && Input.MouseMoved && (i != _selected || _focus != Focus.Entries))
            {
                _selected = i;
                _focus = Focus.Entries;
                Theme.Sounds.Play(UiSound.Move);
            }
        }

        if (Menu.IsClickableAt(mouse))
        {
            Stack.RequestHandCursor();
            if (Input.MouseMoved && _focus != Focus.Back)
                Move(Focus.Back);
            if (Input.WasLeftClicked)
            {
                Theme.Sounds.Play(UiSound.Cancel);
                Close();
                return true;
            }
        }
        return false;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        _clock = (float)gameTime.TotalGameTime.TotalSeconds;
        float step = (float)gameTime.ElapsedGameTime.TotalSeconds * 8;
        _backFade = Math.Clamp(_backFade + (_focus == Focus.Back ? step : -step), 0f, 1f);
    }

    // ---------------------------------------------------------------- drawing

    public override void Draw(GameTime gameTime)
    {
        var viewport = Stack.Screen;
        float centerX = viewport.Width / 2f;
        float alpha = Transition.Alpha;
        float slide = Transition.Offset * 60;
        var font = Theme.TextFont;

        DrawBackdrop(gameTime);
        SpriteBatch.Begin(samplerState: SamplerState.PointClamp);

        // the tabs
        float tabsTop = Theme.TitleTop + 44 + slide;
        for (int i = 0; i < 2; i++)
        {
            var area = new RectangleF(centerX - TabWidth - 6 + i * (TabWidth + 12), tabsTop, TabWidth, TabHeight);
            bool active = (int)_tab == i;
            bool focused = active && _focus == Focus.Tabs;
            Fill(area, (active ? new Color(40, 24, 30) : ClosetLayer.PanelColor) * (0.92f * alpha));
            Fill(new RectangleF(area.X, area.Y + area.Height - 3, area.Width, 3),
                (active ? ClosetLayer.AccentColor : ClosetLayer.LabelColor * 0.4f) * alpha);
            if (focused)
                DrawOutline(area, ClosetLayer.AccentColor * alpha, 2);
            string text = i == 0 ? "BOSSES" : "LOCATIONS";
            var size = font.MeasureString(text);
            SpriteBatch.DrawString(font, text, new Vector2(area.X + area.Width / 2, area.Y + area.Height / 2),
                (active ? Theme.SelectedColor : Theme.TextColor) * alpha, 0, size / 2, 0.8f, SpriteEffects.None, 0);
            _tabBounds[i] = new Rectangle((int)area.X, (int)area.Y, (int)area.Width, (int)area.Height);
        }

        // the entries, in a row
        var entries = Entries;
        _selected = Math.Clamp(_selected, 0, entries.Count - 1);
        float cardsWidth = MathF.Min(viewport.Width - 60, 1100);
        float cardWidth = (cardsWidth - CardGap * (entries.Count - 1)) / entries.Count;
        float cardsLeft = centerX - cardsWidth / 2;
        float cardsTop = tabsTop + TabHeight + 18;
        _cardBounds.Clear();
        for (int i = 0; i < entries.Count; i++)
        {
            var area = new RectangleF(cardsLeft + i * (cardWidth + CardGap), cardsTop, cardWidth, CardHeight);
            DrawCard(entries[i], area, i == _selected && _focus == Focus.Entries, i == _selected, alpha);
            _cardBounds.Add(new Rectangle((int)area.X, (int)area.Y, (int)area.Width, (int)area.Height));
        }

        // the selected entry's file
        var entry = entries[_selected];
        float backY = viewport.Height - font.LineSpacing - 4;
        float panelTop = cardsTop + CardHeight + 12;
        var panel = new RectangleF(cardsLeft, panelTop, cardsWidth, MathF.Max(80, backY - 6 - panelTop));
        Fill(panel, ClosetLayer.PanelColor * (0.9f * alpha));
        Fill(new RectangleF(panel.X, panel.Y, 4, panel.Height), ClosetLayer.AccentColor * alpha);
        const float nameScale = 0.8f, subScale = 0.55f;
        SpriteBatch.DrawString(font, entry.Name, new Vector2(panel.X + 20, panel.Y + 8),
            (entry.Unlocked ? ClosetLayer.ValueColor : ClosetLayer.LabelColor) * alpha, 0, Vector2.Zero, nameScale, SpriteEffects.None, 0);
        float subY = panel.Y + 8 + font.LineSpacing * nameScale;
        SpriteBatch.DrawString(font, entry.Subtitle, new Vector2(panel.X + 20, subY),
            ClosetLayer.LabelColor * alpha, 0, Vector2.Zero, subScale, SpriteEffects.None, 0);
        // shrink the lore until it fits the panel
        float loreTop = subY + font.LineSpacing * subScale + 6;
        float loreRoom = panel.Y + panel.Height - 8 - loreTop;
        float loreScale = LoreScale;
        string lore = TextLayout.Wrap(font, entry.Lore, panel.Width - 40, loreScale);
        while (loreScale > 0.3f && font.MeasureString(lore).Y * loreScale * 1.35f > loreRoom)
        {
            loreScale -= 0.03f;
            lore = TextLayout.Wrap(font, entry.Lore, panel.Width - 40, loreScale);
        }
        SpriteBatch.DrawString(font, lore, new Vector2(panel.X + 20, loreTop),
            LoreColor * alpha, 0, Vector2.Zero, loreScale, SpriteEffects.None, 0);

        // Back
        DrawBack(new Vector2(centerX, backY), alpha, gameTime);

        var titleFont = Theme.TitleFont;
        SpriteBatch.DrawString(titleFont, Title, new Vector2(centerX, Theme.TitleTop - Transition.Offset * 100),
            Theme.TitleColor * alpha, 0, titleFont.MeasureString(Title) / 2, Theme.TitleScale, SpriteEffects.None, 0);

        SpriteBatch.End();
    }

    private void DrawCard(Entry entry, RectangleF area, bool focused, bool selected, float alpha)
    {
        Fill(area, (entry.Unlocked ? CardColor : LockedColor) * (0.92f * alpha));
        if (selected)
            DrawOutline(area, (focused ? ClosetLayer.AccentColor : ClosetLayer.LabelColor * 0.6f) * alpha, focused ? 2 : 1);

        var picture = new RectangleF(area.X + 6, area.Y + 6, area.Width - 12, area.Height - 36);
        Fill(picture, Color.Black * (0.6f * alpha));
        if (entry.Boss is BossId boss)
            DrawBossPicture(boss, entry.Unlocked, picture, alpha);
        else if (entry.Stage is StageId stage)
            DrawStagePicture(stage, entry.Unlocked, picture, alpha);

        var font = Theme.TextFont;
        float scale = TextLayout.FitScale(font, entry.Name, area.Width - 10, 0.55f);
        var size = font.MeasureString(entry.Name) * scale;
        SpriteBatch.DrawString(font, entry.Name, new Vector2(area.X + area.Width / 2 - size.X / 2, area.Y + area.Height - 26),
            (entry.Unlocked ? ClosetLayer.ValueColor : ClosetLayer.LabelColor) * alpha, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    /// <summary>The boss standing in his idle animation, or his black silhouette with a question mark if he's locked</summary>
    private void DrawBossPicture(BossId boss, bool unlocked, RectangleF area, float alpha)
    {
        if (boss == BossId.FinalBoss && !unlocked)
        {
            DrawMysteryHead(area, alpha);
            return;
        }
        var layout = BossSheets.For(boss);
        var frames = layout["idle"];
        int frame = unlocked ? frames[(int)(_clock * BossArt.FramesPerSecond("idle")) % frames.Length] : frames[0];
        // fit him in the box (whole pixels where it can), standing on its bottom
        float scale = MathF.Min(area.Height * 0.95f / layout.CellHeight, area.Width / layout.CellWidth * 1.4f);
        if (scale >= 1)
            scale = MathF.Floor(scale);
        var feet = new Vector2(area.X + area.Width / 2, area.Y + area.Height - 2);
        var texture = unlocked ? _bossArt.Sheet(boss) : _bossArt.Silhouette(boss);
        var color = unlocked ? Color.White : new Color(24, 28, 40);
        SpriteBatch.Draw(texture, feet, layout.Cell(frame), color * alpha, 0, layout.Anchor, scale, SpriteEffects.None, 0);
        if (!unlocked)
            DrawQuestionMark(new Vector2(area.X + area.Width / 2, area.Y + area.Height / 2), alpha);
    }

    /// <summary>The classic anonymous silhouette: a head and shoulders in shadow, a question mark on it</summary>
    private void DrawMysteryHead(RectangleF area, float alpha)
    {
        var shadow = new Color(34, 38, 52) * alpha;
        float cx = area.X + area.Width / 2, bottom = area.Y + area.Height;
        float head = MathF.Min(area.Width, area.Height) * 0.26f;
        // shoulders: a wide rounded hump at the bottom
        for (int i = 0; i < (int)(head * 1.4f); i++)
        {
            float t = i / (head * 1.4f);
            float half = head * (1.1f + 0.9f * MathF.Sqrt(t));
            Fill(new RectangleF(cx - half, bottom - head * 1.4f + i, half * 2, 1), shadow);
        }
        // neck and head: a disk
        Fill(new RectangleF(cx - head * 0.35f, bottom - head * 1.9f, head * 0.7f, head * 0.6f), shadow);
        float headY = bottom - head * 2.6f;
        for (int y = (int)-head; y <= head; y++)
        {
            float half = MathF.Sqrt(head * head - y * y) * 0.85f;
            Fill(new RectangleF(cx - half, headY + y, half * 2, 1), shadow);
        }
        DrawQuestionMark(new Vector2(cx, headY), alpha);
    }

    private void DrawQuestionMark(Vector2 center, float alpha)
    {
        var font = Theme.TextFont;
        float pulse = 0.85f + 0.15f * MathF.Sin(_clock * 3);
        var size = font.MeasureString("?");
        const float scale = 2.4f;
        SpriteBatch.DrawString(font, "?", center + new Vector2(3, 3), Color.Black * (0.6f * alpha), 0, size / 2, scale,
            SpriteEffects.None, 0);
        SpriteBatch.DrawString(font, "?", center, ClosetLayer.AccentColor * (pulse * alpha), 0, size / 2, scale,
            SpriteEffects.None, 0);
    }

    /// <summary>The stage's backdrop, its layers stacked into a little picture (dark with a question mark if it's locked)</summary>
    private void DrawStagePicture(StageId stage, bool unlocked, RectangleF area, float alpha)
    {
        if (!unlocked)
        {
            DrawQuestionMark(new Vector2(area.X + area.Width / 2, area.Y + area.Height / 2), alpha);
            return;
        }
        foreach (var layer in _thumbnails[stage])
        {
            // crop the layers to the box's shape, from their middle
            float aspect = area.Width / area.Height;
            int sourceHeight = layer.Height;
            int sourceWidth = (int)MathF.Min(layer.Width, sourceHeight * aspect);
            var source = new Rectangle((layer.Width - sourceWidth) / 2, 0, sourceWidth, sourceHeight);
            SpriteBatch.Draw(layer, new Vector2(area.X, area.Y), source, Color.White * alpha, 0, Vector2.Zero,
                new Vector2(area.Width / sourceWidth, area.Height / sourceHeight), SpriteEffects.None, 0);
        }
    }

    private void DrawBack(Vector2 topCenter, float alpha, GameTime gameTime)
    {
        var item = Menu.Items[0];
        var font = Theme.TextFont;
        float pulse = (float)Math.Sin(gameTime.TotalGameTime.TotalSeconds * 6) + 1;
        var size = font.MeasureString(item.Text);
        var center = new Vector2(topCenter.X, topCenter.Y + font.LineSpacing / 2f);
        SpriteBatch.DrawString(font, item.Text, center, Color.Lerp(Theme.TextColor, Theme.SelectedColor, _backFade) * alpha,
            0, size / 2, 1 + pulse * 0.05f * _backFade, SpriteEffects.None, 0);
        float clickWidth = Math.Max(size.X, 120) + 40;
        Menu.ClearItemBounds();
        Menu.SetItemBounds(item, new Rectangle((int)(center.X - clickWidth / 2), (int)topCenter.Y, (int)clickWidth, font.LineSpacing));
    }

    private void DrawOutline(RectangleF area, Color color, float thickness)
    {
        Fill(new RectangleF(area.X, area.Y, area.Width, thickness), color);
        Fill(new RectangleF(area.X, area.Y + area.Height - thickness, area.Width, thickness), color);
        Fill(new RectangleF(area.X, area.Y, thickness, area.Height), color);
        Fill(new RectangleF(area.X + area.Width - thickness, area.Y, thickness, area.Height), color);
    }

    private void Fill(RectangleF area, Color color)
        => SpriteBatch.Draw(Stack.BlankTexture, new Vector2(area.X, area.Y), null, color, 0, Vector2.Zero,
            new Vector2(area.Width, area.Height), SpriteEffects.None, 0);
}
