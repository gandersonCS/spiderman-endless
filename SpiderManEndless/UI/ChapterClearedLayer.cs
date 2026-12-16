using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using CIS580.Input;
using CIS580.UI;
using SpiderManEndless.Settings;
using SpiderManEndless.Simulation;
using SpiderManEndless.Views;

namespace SpiderManEndless.UI;

/// <summary>
/// "CHAPTER 3 COMPLETE!" over the stopped run once a chapter's boss is beaten: who went down, the
/// suit that's yours now, the essence banked, and what's unlocked (the next chapter, and after
/// the first one, endless runs). Continue goes back to the book (open on the next chapter); R plays
/// the chapter again.
/// </summary>
public sealed class ChapterClearedLayer : Layer
{
    private static readonly Color Panel = new(13, 19, 32);
    private static readonly Color Red = new(226, 40, 44);
    private static readonly Color Gold = new(255, 214, 90);
    private static readonly Color Tech = new(90, 220, 255);

    private readonly CampaignChapter _chapter;
    private readonly bool _firstTime;
    private readonly int _essence;
    private readonly Action _onContinue;
    private readonly Action _onReplay;
    private SpriteFont _caps;
    private SpiderManEndless.Views.KeyIcons _keys;
    private SpriteFont _text;
    private Texture2D _suitPortrait;
    private Costume _suit;
    private float _time;
    private bool _done;
    private Rectangle _continueButton, _replayButton;

    /// <param name="chapter">The chapter that was won</param>
    /// <param name="firstTime">True the first time it's won (the next chapter just unlocked)</param>
    /// <param name="essence">Spider-Essence collected in the chapter</param>
    /// <param name="onContinue">Back to the book</param>
    /// <param name="onReplay">Play the chapter again</param>
    public ChapterClearedLayer(CampaignChapter chapter, bool firstTime, int essence, Action onContinue, Action onReplay)
    {
        _chapter = chapter;
        _firstTime = firstTime;
        _essence = essence;
        _onContinue = onContinue;
        _onReplay = onReplay;
        IsPopup = true;
        Transition.OnDuration = TimeSpan.FromSeconds(0.5);
    }

    protected override void Load()
    {
        base.Load();
        _caps = Game.Content.Load<SpriteFont>("Fonts/buttonfont");
        _text = Theme.TextFont;
        _suit = Costumes.RewardFor(_chapter.Boss);
        if (_suit != null)
            _suitPortrait = Game.Content.Load<Texture2D>(_suit.Portrait);
    }

    public override void Update(GameTime gameTime) => _time += (float)gameTime.ElapsedGameTime.TotalSeconds;

    public override void HandleInput(GameTime gameTime)
    {
        // a moment before it takes input, so a mashed attack doesn't skip it
        if (_done || _time < 1.0f)
            return;
        if (Ui.WasPressed(UiControl.Confirm) || Ui.WasPressed(UiControl.Cancel))
        {
            Finish(_onContinue);
            return;
        }
        // R, or Y on a gamepad (it used to be keyboard only, so a gamepad player couldn't replay)
        if (Input.WasKeyPressed(SpiderManEndless.Input.InputGlyphs.RetryKey) || RetryButtonPressed())
        {
            Finish(_onReplay);
            return;
        }
        if (!Game.IsActive)
            return;
        var mouse = Input.MousePosition;
        if (_continueButton.Contains(mouse) || _replayButton.Contains(mouse))
        {
            Stack.RequestHandCursor();
            if (Input.WasLeftClicked)
                Finish(_continueButton.Contains(mouse) ? _onContinue : _onReplay);
        }
    }

    private bool RetryButtonPressed()
    {
        for (int i = 0; i < CIS580.Input.InputState.MaxGamePads; i++)
        {
            if (Input.WasButtonPressed(SpiderManEndless.Input.InputGlyphs.RetryButton, i))
                return true;
        }
        return false;
    }

    private void Finish(Action then)
    {
        _done = true;
        Theme.Sounds.Play(UiSound.Confirm);
        then?.Invoke();
    }

    public override void Draw(GameTime gameTime)
    {
        var screen = Stack.Screen;
        float alpha = Transition.Alpha;
        SpriteBatch.Begin(samplerState: SamplerState.LinearClamp);

        Fill(new Rectangle(0, 0, screen.Width, screen.Height), Color.Black * (0.55f * alpha));

        // the panel slams in from the top
        float drop = (1 - Smooth(_time / 0.45f)) * -60;
        var panel = new Rectangle(120, (int)(70 + drop), 560, 330);
        Fill(new Rectangle(panel.X + 8, panel.Y + 8, panel.Width, panel.Height), Color.Black * (0.5f * alpha));
        Fill(panel, Panel * (0.95f * alpha));
        Fill(new Rectangle(panel.X, panel.Y, panel.Width, 4), Red * alpha);
        Fill(new Rectangle(panel.X, panel.Bottom - 4, panel.Width, 4), Tech * (0.6f * alpha));

        float y = panel.Y + 18;
        string title = $"CHAPTER {_chapter.Number} COMPLETE!";
        Caps(title, new Vector2(panel.Center.X, y), TextLayout.FitScale(_caps, title, panel.Width - 40, 0.9f), Gold * alpha, true);
        y += 44;
        // (the final boss isn't a mystery any more: it was him all along)
        string who = _chapter.Boss == BossId.FinalBoss ? "THE DARK SPIDER" : WorldView.BossShortName(_chapter.Boss);
        Caps($"{who} DEFEATED", new Vector2(panel.Center.X, y), 0.6f, Color.White * alpha, true);
        y += 34;

        // the suit on the left, the rest on the right
        var portraitBox = new Rectangle(panel.X + 24, (int)y, 170, 150);
        Fill(portraitBox, new Color(30, 40, 70) * alpha);
        if (_suitPortrait != null)
        {
            float scale = MathF.Min(portraitBox.Width / (float)_suitPortrait.Width, portraitBox.Height / (float)_suitPortrait.Height);
            var size = new Vector2(_suitPortrait.Width, _suitPortrait.Height) * scale;
            SpriteBatch.Draw(_suitPortrait, new Vector2(portraitBox.Center.X - size.X / 2, portraitBox.Center.Y - size.Y / 2), null,
                Color.White * alpha, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        }

        float x = portraitBox.Right + 22;
        float lineY = y + 4;
        if (_suit != null)
        {
            Text(_firstTime ? "New suit unlocked:" : "Suit:", new Vector2(x, lineY), 0.62f, Tech * alpha);
            lineY += 30;
            string name = _suit.Name.ToUpperInvariant();
            Caps(name, new Vector2(x, lineY), TextLayout.FitScale(_caps, name, panel.Right - 24 - x, 0.5f), Color.White * alpha, false);
            lineY += 36;
        }
        Text($"+{_essence} Spider-Essence banked", new Vector2(x, lineY), 0.62f, Gold * alpha);
        lineY += 30;
        if (_firstTime && _chapter.Number < Campaign.Count)
        {
            var next = Campaign.Chapter(_chapter.Number + 1);
            Text($"Chapter {next.Number} unlocked:", new Vector2(x, lineY), 0.62f, Tech * alpha);
            lineY += 22;
            Text(next.Title, new Vector2(x, lineY), 0.62f, Color.White * alpha);
            lineY += 26;
        }
        if (_firstTime && _chapter.Number == 1)
            Text("Endless RUN is unlocked on the main menu!", new Vector2(x, lineY), 0.62f, Gold * alpha);
        if (_chapter.Number == Campaign.Count)
            Text("The story's over... for now. Thanks for playing!", new Vector2(x, lineY), 0.62f, Gold * alpha);

        // the two buttons
        var mouse = Input.MousePosition;
        _continueButton = new Rectangle(panel.Center.X + 10, panel.Bottom - 62, 200, 42);
        _replayButton = new Rectangle(panel.Center.X - 210, panel.Bottom - 62, 200, 42);
        bool ready = _time >= 1.0f;
        Button(_continueButton, "CONTINUE  {CONFIRM}", ready && _continueButton.Contains(mouse), alpha * (ready ? 1 : 0.5f));
        Button(_replayButton, "PLAY AGAIN  {RETRY}", ready && _replayButton.Contains(mouse), alpha * (ready ? 1 : 0.5f));

        SpriteBatch.End();
    }

    private void Button(Rectangle area, string label, bool hovered, float alpha)
    {
        Fill(area, (hovered ? Red * 0.55f : Color.Black * 0.5f) * alpha);
        var edge = (hovered ? Red : Tech * 0.7f) * alpha;
        Fill(new Rectangle(area.X, area.Y, area.Width, 2), edge);
        Fill(new Rectangle(area.X, area.Bottom - 2, area.Width, 2), edge);
        Fill(new Rectangle(area.X, area.Y, 2, area.Height), edge);
        Fill(new Rectangle(area.Right - 2, area.Y, 2, area.Height), edge);
        // (with its button as a picture: the player's key, or their gamepad's button)
        _keys ??= new SpiderManEndless.Views.KeyIcons(Game.Content);
        float width = _keys.Measure(_caps, label, 0.5f);
        _keys.DrawLine(SpriteBatch, _caps, label, new Vector2(MathF.Round(area.Center.X - width / 2),
            TextLayout.CenteredTop(_caps, "CONTINUE", area.Center.Y, 0.5f)), 0.5f, Color.White * alpha);
    }

    private void Caps(string text, Vector2 at, float scale, Color color, bool centered)
    {
        var size = _caps.MeasureString(text) * scale;
        var position = new Vector2(MathF.Round(centered ? at.X - size.X / 2 : at.X), MathF.Round(at.Y));
        SpriteBatch.DrawString(_caps, text, position + new Vector2(2, 2), Color.Black * (color.A / 255f), 0, Vector2.Zero, scale,
            SpriteEffects.None, 0);
        SpriteBatch.DrawString(_caps, text, position, color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    private void Text(string text, Vector2 at, float scale, Color color)
        => SpriteBatch.DrawString(_text, text, new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), color, 0, Vector2.Zero,
            scale, SpriteEffects.None, 0);

    private void Fill(Rectangle area, Color color) => SpriteBatch.Draw(Stack.BlankTexture, area, color);

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3 - 2 * t);
    }
}
