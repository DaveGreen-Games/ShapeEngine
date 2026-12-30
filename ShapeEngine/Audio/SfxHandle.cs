using System.Numerics;
using Raylib_cs;
using ShapeEngine.StaticLib;

namespace ShapeEngine.Audio;

/// <summary>
/// Represents a controllable, non-streaming sound effect managed by an <see cref="AudioDevice"/>.
/// Supports looping and spatial attenuation.
/// </summary>
public sealed class SfxHandle : AudioSource, IDisposable
{
    private readonly Sound sourceSound;
    private readonly Sound voice;
    private readonly Action<SfxHandle>? onDispose;

    private bool active;
    private bool loop;
    private Vector2 listenerPosition;
    private float spatialFactor = 1f;

    internal SfxHandle(
        AudioBus bus,
        Sound sound,
        float baseVolume,
        float basePitch,
        bool loop,
        float minSpatialRange,
        float maxSpatialRange,
        bool isSpatial,
        Vector2 listenerPosition,
        Action<SfxHandle>? onDispose) : base(bus, baseVolume, basePitch)
    {
        sourceSound = sound;
        voice = Raylib.LoadSoundAlias(sound);
        this.loop = loop;
        this.listenerPosition = listenerPosition;
        this.onDispose = onDispose;

        IsSpatial = isSpatial;
        MinSpatialRange = minSpatialRange;
        MaxSpatialRange = maxSpatialRange;
    }

    /// <summary>
    /// The original Raylib sound resource this handle was created from.
    /// </summary>
    public Sound Sound => sourceSound;

    /// <summary>
    /// Indicates whether the sound restarts automatically after it finishes.
    /// </summary>
    public bool Loop
    {
        get => loop;
        set => loop = value;
    }

    /// <summary>
    /// Indicates whether this sound uses spatial attenuation based on <see cref="Position"/>.
    /// </summary>
    public bool IsSpatial { get; }

    /// <summary>
    /// The world position of this sound when spatial audio is enabled.
    /// </summary>
    public Vector2 Position { get; set; }

    /// <summary>
    /// The minimum distance at which the sound plays at full volume.
    /// </summary>
    public float MinSpatialRange { get; set; }

    /// <summary>
    /// The maximum distance at which the sound is audible.
    /// </summary>
    public float MaxSpatialRange { get; set; }

    /// <summary>
    /// The current spatial attenuation factor (0.0 to 1.0). Always 1 for non-spatial sounds.
    /// </summary>
    public float SpatialFactor => IsSpatial ? spatialFactor : 1f;

    /// <inheritdoc/>
    public override float EffectiveVolume => base.EffectiveVolume * SpatialFactor;

    /// <inheritdoc/>
    public override bool IsPlaying() => !IsDisposed && Raylib.IsSoundPlaying(voice);

    /// <inheritdoc/>
    public override void Play(float volume = 1f, float pitch = 1f)
    {
        ThrowIfDisposed();
        Volume = volume;
        Pitch = pitch;
        Paused = false;

        UpdateSpatialFactor();
        ApplyVolume();
        ApplyPitch();
        Raylib.PlaySound(voice);
        active = true;
    }

    /// <inheritdoc/>
    public override void Stop()
    {
        if (IsDisposed) return;
        if (Raylib.IsSoundPlaying(voice)) Raylib.StopSound(voice);
        Paused = false;
        active = false;
    }

    /// <inheritdoc/>
    public override void Pause()
    {
        if (IsDisposed) return;
        if (!Raylib.IsSoundPlaying(voice)) return;
        Raylib.PauseSound(voice);
        Paused = true;
    }

    /// <inheritdoc/>
    public override void Resume()
    {
        if (IsDisposed) return;
        if (!Paused) return;
        Raylib.ResumeSound(voice);
        Paused = false;
    }

    /// <summary>
    /// Stops the sound and releases its internal voice alias.
    /// </summary>
    public void Dispose()
    {
        if (IsDisposed) return;

        if (Raylib.IsSoundPlaying(voice)) Raylib.StopSound(voice);
        Paused = false;
        active = false;

        UnsubscribeFromBus();
        Raylib.UnloadSoundAlias(voice);
        MarkDisposed();
        onDispose?.Invoke(this);
    }

    /// <inheritdoc/>
    protected override void ApplyVolume()
    {
        if (IsDisposed) return;
        Raylib.SetSoundVolume(voice, EffectiveVolume);
    }

    /// <inheritdoc/>
    protected override void ApplyPitch()
    {
        if (IsDisposed) return;
        Raylib.SetSoundPitch(voice, EffectivePitch);
    }

    internal void Update(float dt, Vector2 listenerPosition)
    {
        if (IsDisposed || !active) return;

        this.listenerPosition = listenerPosition;
        if (Paused) return;

        if (UpdateSpatialFactor())
        {
            ApplyVolume();
        }

        if (IsPlaying()) return;

        if (loop)
        {
            ApplyVolume();
            ApplyPitch();
            Raylib.PlaySound(voice);
        }
        else
        {
            active = false;
        }
    }

    private bool UpdateSpatialFactor()
    {
        if (!IsSpatial) return false;

        float newFactor = CalculateSpatialFactor(listenerPosition, Position, MinSpatialRange, MaxSpatialRange);
        if (Math.Abs(newFactor - spatialFactor) < 0.0001f) return false;

        spatialFactor = newFactor;
        return true;
    }

    internal static float CalculateSpatialFactor(Vector2 listener, Vector2 position, float minRange, float maxRange)
    {
        if (minRange < 0f) minRange = 0f;
        if (maxRange <= minRange) maxRange = minRange + 1f;

        float disSq = (listener - position).LengthSquared();
        float minSquared = minRange * minRange;
        float maxSquared = maxRange * maxRange;

        if (disSq >= maxSquared) return 0f;
        if (disSq <= minSquared) return 1f;

        return 1f - ShapeMath.LerpInverseFloat(minSquared, maxSquared, disSq);
    }
}

/// <summary>
/// Internal one-shot sound instance used by <see cref="AudioDevice.PlaySfx(Raylib_cs.Sound, float, float, AudioBus?)"/>.
/// </summary>
internal sealed class OneShotSfx : AudioSource
{
    private readonly Sound voice;

    internal OneShotSfx(AudioBus bus, Sound sound, float baseVolume, float basePitch)
        : base(bus, baseVolume, basePitch)
    {
        voice = Raylib.LoadSoundAlias(sound);
    }

    public override bool IsPlaying() => !IsDisposed && Raylib.IsSoundPlaying(voice);

    public override void Play(float volume = 1f, float pitch = 1f)
    {
        if (IsDisposed) return;
        Volume = volume;
        Pitch = pitch;
        Paused = false;
        ApplyVolume();
        ApplyPitch();
        Raylib.PlaySound(voice);
    }

    public override void Stop()
    {
        if (IsDisposed) return;
        if (Raylib.IsSoundPlaying(voice)) Raylib.StopSound(voice);
        Paused = false;
    }

    public override void Pause()
    {
        if (IsDisposed) return;
        if (!Raylib.IsSoundPlaying(voice)) return;
        Raylib.PauseSound(voice);
        Paused = true;
    }

    public override void Resume()
    {
        if (IsDisposed) return;
        if (!Paused) return;
        Raylib.ResumeSound(voice);
        Paused = false;
    }

    protected override void ApplyVolume()
    {
        if (IsDisposed) return;
        Raylib.SetSoundVolume(voice, EffectiveVolume);
    }

    protected override void ApplyPitch()
    {
        if (IsDisposed) return;
        Raylib.SetSoundPitch(voice, EffectivePitch);
    }

    internal void Cleanup()
    {
        if (IsDisposed) return;

        if (Raylib.IsSoundPlaying(voice)) Raylib.StopSound(voice);
        Paused = false;
        UnsubscribeFromBus();
        Raylib.UnloadSoundAlias(voice);
        MarkDisposed();
    }
}
