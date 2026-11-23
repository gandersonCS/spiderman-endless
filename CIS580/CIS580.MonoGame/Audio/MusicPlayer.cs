using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Audio;

namespace CIS580.Audio;

/// <summary>
/// Plays background music: one looping track at a time, cross-fading from one track to the next.
/// </summary>
/// <remarks>
/// <para>
/// Tracks are ordinary <see cref="SoundEffect"/>s (see the content builder), played as looping
/// instances, so two can play at once while one fades out and the next fades in. MonoGame's
/// Song and MediaPlayer can only play one track at a time, so they can't cross-fade.
/// </para>
/// <para>
/// A <see cref="LoopingTrack"/> can be played instead, for a track whose intro plays once before
/// it loops.
/// </para>
/// <para>
/// The music can also be "ducked": turned down while something else needs attention, such as
/// the pause menu, then brought back up.
/// </para>
/// <para>
/// Or the current track can be put on hold (<see cref="Hold"/>) while another one plays, e.g.
/// the pause menu's own music, then picked back up right where it left off (<see cref="Release"/>).
/// </para>
/// </remarks>
public sealed class MusicPlayer
{
    /// <summary>
    /// How long cross-fades take, unless told otherwise
    /// </summary>
    public static readonly TimeSpan DefaultFade = TimeSpan.FromSeconds(1.5);

    // A track that is playing, and how far it has faded in
    private sealed class Track
    {
        public object Key;                // The SoundEffect or LoopingTrack being played
        public SoundEffectInstance Instance;
        public Fader Fade;
    }

    private readonly List<Track> _fadingOut = new();
    private Track _current;
    private Track _held;                  // put on hold by Hold(): faded out and paused, not thrown away
    private Fader _duck = new(1f);

    internal MusicPlayer(AudioBus bus)
    {
        Bus = bus;
    }

    /// <summary>
    /// The bus the music plays on
    /// </summary>
    public AudioBus Bus { get; }

    /// <summary>
    /// The track playing (or fading in), or null if there is none
    /// </summary>
    public SoundEffect Current => _current?.Key as SoundEffect;

    /// <summary>
    /// The looping track playing (or fading in), or null if there is none (or a plain
    /// <see cref="SoundEffect"/> is playing)
    /// </summary>
    public LoopingTrack CurrentLoopingTrack => _current?.Key as LoopingTrack;

    /// <summary>
    /// Whether a track is on hold (see <see cref="Hold"/>)
    /// </summary>
    public bool IsHolding => _held != null;

    /// <summary>
    /// Whether the music is ducked
    /// </summary>
    public bool IsDucked => _duck.Target < 1f;

    /// <summary>
    /// The level the music is playing at before the bus volume is applied: the current track's
    /// fade multiplied by the duck level (0 to 1)
    /// </summary>
    public float Level => (_current?.Fade.Level ?? 0f) * _duck.Level;

    /// <summary>
    /// Plays a track, cross-fading from whatever is playing. Asking for the track that is already
    /// playing does nothing, so states can simply ask for their music whenever they start.
    /// </summary>
    /// <param name="track">The track to play</param>
    /// <param name="fade">How long the cross-fade takes (null for <see cref="DefaultFade"/>)</param>
    /// <param name="loop">Whether it loops (false plays it once, e.g. an intro sting)</param>
    public void Play(SoundEffect track, TimeSpan? fade = null, bool loop = true)
    {
        ArgumentNullException.ThrowIfNull(track);
        Play(track, () =>
        {
            var instance = track.CreateInstance();
            instance.IsLooped = loop;
            return instance;
        }, fade);
    }

    /// <summary>
    /// Plays a track with an intro: the intro plays once, then the loop repeats. Cross-fades from
    /// whatever is playing; asking for the track that is already playing does nothing.
    /// </summary>
    /// <param name="track">The track to play</param>
    /// <param name="fade">How long the cross-fade takes (null for <see cref="DefaultFade"/>)</param>
    public void Play(LoopingTrack track, TimeSpan? fade = null)
    {
        ArgumentNullException.ThrowIfNull(track);
        Play(track, track.CreateInstance, fade);
    }

    private void Play(object key, Func<SoundEffectInstance> createInstance, TimeSpan? fade)
    {
        if (_current?.Key == key)
        {
            _current.Fade.FadeTo(1f, fade ?? DefaultFade);   // In case it was fading out
            return;
        }

        FadeOutCurrent(fade ?? DefaultFade);

        var instance = createInstance();
        instance.Volume = 0f;
        _current = new Track { Key = key, Instance = instance, Fade = new Fader(0f) };
        _current.Fade.FadeTo(1f, fade ?? DefaultFade);
        instance.Play();
        ResetPitch(instance);
    }

    /// <summary>
    /// Music always plays at its normal pitch. On DesktopGL, OpenAL reuses the sound channels of
    /// finished sounds, and a reused channel can keep the pitch of the last sound that used it
    /// (the essence pickups climb in pitch), because a pitch of 0 is never sent to it. That made
    /// music started mid-game play sped up by a random amount. Setting it away from 0 and back
    /// forces the channel back to normal. Doing it once when a track starts wasn't always enough
    /// (streamed tracks, like the stage songs, still came out sped up), so <see cref="Update"/>
    /// does it every frame for every track that's playing: a stray pitch can't last past a frame
    /// </summary>
    private static void ResetPitch(SoundEffectInstance instance)
    {
        instance.Pitch = 0.01f;
        instance.Pitch = 0f;
    }

    /// <summary>
    /// Fades out the music
    /// </summary>
    /// <param name="fade">How long the fade takes (null for <see cref="DefaultFade"/>; zero stops at once)</param>
    public void Stop(TimeSpan? fade = null) => FadeOutCurrent(fade ?? DefaultFade);

    /// <summary>
    /// Puts the current track on hold and plays another one in its place. The held track fades
    /// out and pauses (it isn't thrown away), so <see cref="Release"/> can carry on from the same
    /// spot. Handy for menu music over the game's music, e.g. while paused.
    /// </summary>
    /// <param name="track">The track to play while the current one is held (it loops)</param>
    /// <param name="fade">How long the cross-fade takes (null for <see cref="DefaultFade"/>)</param>
    public void Hold(SoundEffect track, TimeSpan? fade = null)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (_held == null && _current != null && _current.Key != track)
        {
            _held = _current;
            _held.Fade.FadeTo(0f, fade ?? DefaultFade);
            _current = null;
        }
        Play(track, fade);
    }

    /// <summary>
    /// Fades out whatever is playing and brings back the track put on hold by <see cref="Hold"/>,
    /// from where it was paused. Does nothing if no track is on hold.
    /// </summary>
    /// <param name="fade">How long the cross-fade takes (null for <see cref="DefaultFade"/>)</param>
    public void Release(TimeSpan? fade = null)
    {
        if (_held == null)
            return;

        FadeOutCurrent(fade ?? DefaultFade);
        _current = _held;
        _held = null;
        _current.Fade.FadeTo(1f, fade ?? DefaultFade);   // Update() resumes it if it was paused
    }

    /// <summary>
    /// Turns the music down, e.g. while the game is paused
    /// </summary>
    /// <param name="level">How loud the ducked music is (0 to 1)</param>
    /// <param name="fade">How long turning down takes</param>
    public void Duck(float level = 0.3f, TimeSpan? fade = null)
        => _duck.FadeTo(level, fade ?? TimeSpan.FromSeconds(0.3));

    /// <summary>
    /// Brings ducked music back up
    /// </summary>
    /// <param name="fade">How long turning up takes</param>
    public void Unduck(TimeSpan? fade = null)
        => _duck.FadeTo(1f, fade ?? TimeSpan.FromSeconds(0.5));

    /// <summary>
    /// Advances the fades, and stops tracks that have faded out
    /// </summary>
    internal void Update(TimeSpan elapsed)
    {
        _duck.Update(elapsed);
        float volume = Bus.EffectiveVolume * _duck.Level;
        bool paused = Bus.IsPaused;

        if (_current != null)
            UpdateTrack(_current, elapsed, volume, paused);

        if (_held != null)
        {
            // fade it out like any other track, but pause it once it's silent instead of stopping it
            if (!paused)
                _held.Fade.Update(elapsed);
            _held.Instance.Volume = Math.Clamp(_held.Fade.Level * volume, 0f, 1f);
            if ((paused || _held.Fade.Level <= 0f) && _held.Instance.State == SoundState.Playing)
                _held.Instance.Pause();
        }

        for (int i = _fadingOut.Count - 1; i >= 0; i--)
        {
            var track = _fadingOut[i];
            UpdateTrack(track, elapsed, volume, paused);
            if (track.Fade.Level <= 0f)
            {
                track.Instance.Dispose();
                _fadingOut.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// Stops all music at once
    /// </summary>
    internal void StopAll()
    {
        FadeOutCurrent(TimeSpan.Zero);
        _held?.Instance.Dispose();
        _held = null;
        foreach (var track in _fadingOut)
            track.Instance.Dispose();
        _fadingOut.Clear();
    }

    private static void UpdateTrack(Track track, TimeSpan elapsed, float volume, bool paused)
    {
        if (!paused)
            track.Fade.Update(elapsed);
        track.Instance.Volume = Math.Clamp(track.Fade.Level * volume, 0f, 1f);
        if (track.Instance.State == SoundState.Playing)
            ResetPitch(track.Instance);

        if (paused && track.Instance.State == SoundState.Playing)
            track.Instance.Pause();
        else if (!paused && track.Instance.State == SoundState.Paused)
            track.Instance.Resume();
    }

    private void FadeOutCurrent(TimeSpan fade)
    {
        if (_current == null)
            return;

        _current.Fade.FadeTo(0f, fade);
        if (_current.Fade.Level <= 0f)
            _current.Instance.Dispose();
        else
            _fadingOut.Add(_current);
        _current = null;
    }
}
