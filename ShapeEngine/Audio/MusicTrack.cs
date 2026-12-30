using Raylib_cs;

namespace ShapeEngine.Audio;

/// <summary>
/// Represents a streamed music track managed by an <see cref="AudioDevice"/>.
/// Supports direct playback without requiring a playlist.
/// </summary>
public sealed class MusicTrack : AudioSource, IDisposable
{
    private readonly Action<MusicTrack>? onDispose;
    private bool active;

    internal MusicTrack(
        AudioBus bus,
        Music music,
        string displayName,
        float baseVolume,
        float basePitch,
        bool loop,
        Action<MusicTrack>? onDispose)
        : base(bus, baseVolume, basePitch)
    {
        Music = music;
        DisplayName = displayName;
        Loop = loop;
        this.onDispose = onDispose;
    }

    /// <summary>
    /// The underlying Raylib music resource.
    /// </summary>
    public Music Music { get; }

    /// <summary>
    /// The display name of this track.
    /// </summary>
    public string DisplayName { get; }

    /// <summary>
    /// Indicates whether playback restarts automatically when the track reaches its end.
    /// </summary>
    public bool Loop { get; set; }

    /// <inheritdoc/>
    public override bool IsPlaying() => !IsDisposed && Raylib.IsMusicStreamPlaying(Music);

    /// <inheritdoc/>
    public override void Play(float volume = 1f, float pitch = 1f)
    {
        ThrowIfDisposed();
        Volume = volume;
        Pitch = pitch;
        Paused = false;

        if (Raylib.IsMusicStreamPlaying(Music)) Raylib.StopMusicStream(Music);
        Raylib.SeekMusicStream(Music, 0f);
        ApplyVolume();
        ApplyPitch();
        Raylib.PlayMusicStream(Music);
        active = true;
    }

    /// <inheritdoc/>
    public override void Stop()
    {
        if (IsDisposed) return;
        if (Raylib.IsMusicStreamPlaying(Music) || Paused)
        {
            Raylib.StopMusicStream(Music);
            Raylib.SeekMusicStream(Music, 0f);
        }
        Paused = false;
        active = false;
    }

    /// <inheritdoc/>
    public override void Pause()
    {
        if (IsDisposed || Paused || !Raylib.IsMusicStreamPlaying(Music)) return;
        Raylib.PauseMusicStream(Music);
        Paused = true;
    }

    /// <inheritdoc/>
    public override void Resume()
    {
        if (IsDisposed || !Paused) return;
        Raylib.ResumeMusicStream(Music);
        Paused = false;
    }

    /// <summary>
    /// Stops playback and releases this track from the audio device. The underlying Raylib music resource is not unloaded.
    /// </summary>
    public void Dispose()
    {
        if (IsDisposed) return;

        Stop();
        UnsubscribeFromBus();
        MarkDisposed();
        onDispose?.Invoke(this);
    }

    /// <summary>
    /// Gets the playback progress of this track as a value between 0.0 and 1.0.
    /// </summary>
    public float GetPercentage()
    {
        float length = Raylib.GetMusicTimeLength(Music);
        if (length <= 0f) return 0f;
        float played = Raylib.GetMusicTimePlayed(Music);
        if (played <= 0f) return 0f;
        return Math.Clamp(played / length, 0f, 1f);
    }

    /// <inheritdoc/>
    protected override void ApplyVolume()
    {
        if (IsDisposed) return;
        Raylib.SetMusicVolume(Music, EffectiveVolume);
    }

    /// <inheritdoc/>
    protected override void ApplyPitch()
    {
        if (IsDisposed) return;
        Raylib.SetMusicPitch(Music, EffectivePitch);
    }

    internal bool IsNearEnd() => GetPercentage() > 0.95f;

    internal void UpdateStream()
    {
        if (IsDisposed || Paused || !active) return;

        if (!Raylib.IsMusicStreamPlaying(Music))
        {
            if (Loop)
            {
                Raylib.SeekMusicStream(Music, 0f);
                ApplyVolume();
                ApplyPitch();
                Raylib.PlayMusicStream(Music);
            }
            else
            {
                active = false;
            }
            return;
        }

        Raylib.UpdateMusicStream(Music);

        if (Loop && GetPercentage() >= 0.99f)
        {
            Raylib.SeekMusicStream(Music, 0f);
        }
    }
}
