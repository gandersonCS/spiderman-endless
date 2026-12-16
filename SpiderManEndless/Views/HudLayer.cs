using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Input;
using CIS580.UI;
using SpiderManEndless.Simulation;

namespace SpiderManEndless.Views;

/// <summary>
/// The heads-up display drawn over the world during play.
/// </summary>
/// <remarks>
/// The HUD is a popup (the world stays visible beneath it) that never takes input itself. It
/// shows a pause button in the top right (which can be clicked, and lists the player's current
/// pause bindings) and, only when several people are playing, when players join or leave.
/// (Single player games shouldn't show multiplayer details.) The game state checks for clicks
/// on <see cref="PauseButton"/>, since pausing is up to it.
/// It also slides in achievement cards from the top of the screen (<see cref="ShowAchievement"/>),
/// like beating a boss for the first time and winning his suit.
/// </remarks>
public class HudLayer : Layer
{
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(2.5);
    private static readonly Color ButtonColor = new(13, 19, 32);
    private static readonly Color HighlightColor = new(232, 72, 60);

    private const float Margin = 12;
    private const float LabelScale = 0.75f;

    private readonly IReadOnlyList<LocalPlayer> _players;
    private readonly Func<bool> _showPause;
    private readonly Func<bool> _buttonsActive;
    private readonly List<(string Text, TimeSpan Shown)> _messages = new();
    private readonly Queue<Achievement> _achievements = new();
    private Achievement _achievement;
    private float _achievementTime;
    private TimeSpan _now;
    private Rectangle? _pauseButton;

    /// <param name="players">The players on this machine</param>
    /// <param name="showPause">Whether to show the pause button right now (e.g. not on the death screen)</param>
    /// <param name="buttonsActive">Whether the button can be clicked right now (e.g. not while paused)</param>
    public HudLayer(IReadOnlyList<LocalPlayer> players, Func<bool> showPause = null, Func<bool> buttonsActive = null)
    {
        _players = players ?? throw new ArgumentNullException(nameof(players));
        _showPause = showPause ?? (() => true);
        _buttonsActive = buttonsActive ?? (() => true);
        IsPopup = true;
        InputMode = InputMode.None;
    }

    /// <summary>
    /// Where the pause button is on screen, or null if it isn't showing
    /// </summary>
    public Rectangle? PauseButton => _showPause() ? _pauseButton : null;

    private bool IsMultiplayer => _players.Count > 1;

    private bool IsHovered => PauseButton is Rectangle bounds && _buttonsActive() && Game.IsActive
                              && bounds.Contains(Input.MousePosition);

    /// <summary>
    /// Reacts to something that happened in the simulation
    /// </summary>
    public void OnGameEvent(GameEvent gameEvent)
    {
        if (!IsMultiplayer)
            return;

        switch (gameEvent)
        {
            case PlayerJoined joined:
                _messages.Add(($"Player {joined.Player.Value} joined", _now));
                break;
            case PlayerLeft left:
                _messages.Add(($"Player {left.Player.Value} left", _now));
                break;
        }
    }

    // ---------------------------------------------------------------- achievements

    private const float AchievementSlide = 0.35f;     // seconds to slide in (and out)
    private const float AchievementHold = 4.5f;       // seconds it stays up
    private static readonly Color AchievementGold = new(255, 196, 64);

    private sealed record Achievement(string Title, string Line, Texture2D Icon);

    /// <summary>
    /// Slides an achievement card in at the top of the screen ("ACHIEVEMENT UNLOCKED", a title and
    /// a line under it, and an optional picture on the left). If one is already up, this one waits
    /// its turn
    /// </summary>
    public void ShowAchievement(string title, string line, Texture2D icon = null)
    {
        _achievements.Enqueue(new Achievement(title, line, icon));
        if (_achievement == null)
            NextAchievement();
    }

    private void NextAchievement()
    {
        _achievement = _achievements.Count > 0 ? _achievements.Dequeue() : null;
        _achievementTime = 0;
        if (_achievement != null)
            Theme.Sounds.Play(UiSound.Confirm);
    }

    private void UpdateAchievement(float dt)
    {
        if (_achievement == null)
            return;
        _achievementTime += dt;
        if (_achievementTime >= AchievementSlide * 2 + AchievementHold)
            NextAchievement();
    }

    private void DrawAchievement(Viewport viewport, float alpha)
    {
        if (_achievement == null)
            return;
        var font = Theme.TextFont;
        float t = _achievementTime;
        float total = AchievementSlide * 2 + AchievementHold;
        // 0 = hidden above the screen, 1 = all the way in (eased)
        float shown = t < AchievementSlide ? t / AchievementSlide
            : t > total - AchievementSlide ? (total - t) / AchievementSlide : 1;
        shown = 1 - (1 - shown) * (1 - shown);

        const float iconW = 48, iconH = 60, pad = 10, headerScale = 0.5f, titleScale = 0.8f, lineScale = 0.55f;
        float textWidth = MathF.Max(font.MeasureString(_achievement.Title).X * titleScale,
            MathF.Max(font.MeasureString(_achievement.Line).X * lineScale, font.MeasureString("ACHIEVEMENT UNLOCKED").X * headerScale));
        float width = pad + (_achievement.Icon != null ? iconW + pad : 0) + textWidth + pad;
        float height = MathF.Max(iconH, font.LineSpacing * (headerScale + titleScale + lineScale)) + pad * 2;
        float x = MathF.Round((viewport.Width - width) / 2);
        float y = MathF.Round(Margin - (height + Margin + 4) * (1 - shown));
        var card = new Rectangle((int)x, (int)y, (int)width, (int)height);

        Fill(card, ButtonColor * (0.92f * alpha));
        Fill(new Rectangle(card.X, card.Y, card.Width, 3), AchievementGold * alpha);
        Fill(new Rectangle(card.X, card.Bottom - 2, card.Width, 2), AchievementGold * (0.5f * alpha));

        float textX = card.X + pad;
        if (_achievement.Icon != null)
        {
            var iconBounds = new Rectangle(card.X + (int)pad, card.Y + (int)((height - iconH) / 2), (int)iconW, (int)iconH);
            SpriteBatch.Draw(_achievement.Icon, iconBounds, Color.White * alpha);
            Fill(new Rectangle(iconBounds.X, iconBounds.Bottom, iconBounds.Width, 1), AchievementGold * (0.6f * alpha));
            textX += iconW + pad;
        }
        float textY = card.Y + pad;
        SpriteBatch.DrawString(font, "ACHIEVEMENT UNLOCKED", new Vector2(textX, textY), AchievementGold * alpha, 0,
            Vector2.Zero, headerScale, SpriteEffects.None, 0);
        textY += font.LineSpacing * headerScale;
        SpriteBatch.DrawString(font, _achievement.Title, new Vector2(textX, textY), Color.White * alpha, 0,
            Vector2.Zero, titleScale, SpriteEffects.None, 0);
        textY += font.LineSpacing * titleScale;
        SpriteBatch.DrawString(font, _achievement.Line, new Vector2(textX, textY), Color.White * (0.75f * alpha), 0,
            Vector2.Zero, lineScale, SpriteEffects.None, 0);
    }

    public override void Update(GameTime gameTime)
    {
        UpdateAchievement((float)gameTime.ElapsedGameTime.TotalSeconds);
        _now = gameTime.TotalGameTime;
        _messages.RemoveAll(m => _now - m.Shown > MessageDuration);

        if (IsHovered)
            Stack.RequestHandCursor();
    }

    public override void Draw(GameTime gameTime)
    {
        var font = Theme.TextFont;
        var viewport = Stack.Screen;
        float alpha = Transition.Alpha;

        SpriteBatch.Begin();

        if (_showPause())
            DrawPauseButton(font, viewport, alpha);
        else
            _pauseButton = null;

        // Join and leave messages, fading out, in the bottom left
        float lineHeight = font.LineSpacing * LabelScale;
        var position = new Vector2(Margin, viewport.Height - Margin - lineHeight);
        foreach (var (text, shown) in Enumerable.Reverse(_messages))
        {
            float fade = 1f - (float)((_now - shown) / MessageDuration);
            SpriteBatch.DrawString(font, text, position, Theme.TextColor * (fade * alpha), 0, Vector2.Zero, LabelScale,
                SpriteEffects.None, 0);
            position.Y -= lineHeight;
        }

        DrawAchievement(viewport, alpha);

        SpriteBatch.End();
    }

    /// <summary>
    /// A small "II PAUSE (Esc)" button in the top right, built from the first player's bindings
    /// </summary>
    private void DrawPauseButton(SpriteFont font, Viewport viewport, float alpha)
    {
        // the button that pauses, as a picture: the player's key, or their gamepad's button
        _keys ??= new KeyIcons(Game.Content);
        string label = SpiderManEndless.Input.InputGlyphs.BindingFor("PAUSE") != null ? "PAUSE  {PAUSE}" : "PAUSE";

        var textSize = new Vector2(_keys.Measure(font, label, LabelScale), font.LineSpacing * LabelScale);
        const float iconWidth = 12, padX = 10, gap = 8;
        float height = MathF.Round(font.LineSpacing * LabelScale) + 4;
        float width = padX + iconWidth + gap + textSize.X + padX;
        var bounds = new Rectangle((int)(viewport.Width - Margin - width), (int)Margin, (int)width, (int)height);
        _pauseButton = bounds;

        bool hovered = IsHovered;
        var accent = hovered ? HighlightColor : Color.White * 0.5f;
        Fill(bounds, ButtonColor * ((hovered ? 0.85f : 0.6f) * alpha));
        Fill(new Rectangle(bounds.X, bounds.Bottom - 2, bounds.Width, 2), accent * alpha);

        // the "II" icon
        int barHeight = (int)(height * 0.45f);
        int barTop = bounds.Y + (bounds.Height - barHeight) / 2;
        Fill(new Rectangle(bounds.X + (int)padX, barTop, 4, barHeight), Color.White * alpha);
        Fill(new Rectangle(bounds.X + (int)padX + 8, barTop, 4, barHeight), Color.White * alpha);

        var textPosition = new Vector2(MathF.Round(bounds.X + padX + iconWidth + gap),
            TextLayout.CenteredTop(font, "PAUSE", bounds.Center.Y, LabelScale));
        _keys.DrawLine(SpriteBatch, font, label, textPosition, LabelScale, Color.White * ((hovered ? 1f : 0.85f) * alpha));
    }

    private void Fill(Rectangle area, Color color) => SpriteBatch.Draw(Stack.BlankTexture, area, color);

    private KeyIcons _keys;
}
