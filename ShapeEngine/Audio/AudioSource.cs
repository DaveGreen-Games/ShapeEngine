namespace ShapeEngine.Audio;

/// <summary>
/// Base class for all audio sources managed by an <see cref="AudioDevice"/>.
/// Handles bus routing, volume/pitch calculations, and bus notifications.
/// </summary>
public abstract class AudioSource
{
    private AudioBus bus;
    private float baseVolume;
    private float volume = 1f;
    private float basePitch = 1f;
    private float pitch = 1f;

    protected AudioSource(AudioBus bus, float baseVolume, float basePitch)
    {
        this.bus = bus;
        this.baseVolume = baseVolume;
        this.basePitch = basePitch;

        bus.EffectiveVolumeChanged += OnBusEffectiveVolumeChanged;
        bus.Stopped += OnBusStopped;
    }

    /// <summary>
    /// Indicates whether this audio source has been disposed.
    /// </summary>
    public bool IsDisposed { get; private set; }

    /// <summary>
    /// The bus this audio source is routed through.
    /// </summary>
    public AudioBus Bus
    {
        get => bus;
        set
        {
            ThrowIfDisposed();
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(bus, value)) return;

            bus.EffectiveVolumeChanged -= OnBusEffectiveVolumeChanged;
            bus.Stopped -= OnBusStopped;
            bus = value;
            bus.EffectiveVolumeChanged += OnBusEffectiveVolumeChanged;
            bus.Stopped += OnBusStopped;

            ApplyVolume();
        }
    }

    /// <summary>
    /// The base volume configured for this audio source.
    /// </summary>
    public float BaseVolume
    {
        get => baseVolume;
        set
        {
            ThrowIfDisposed();
            if (baseVolume == value) return;
            baseVolume = value;
            ApplyVolume();
        }
    }

    /// <summary>
    /// The playback volume multiplier of this audio source.
    /// </summary>
    public float Volume
    {
        get => volume;
        set
        {
            ThrowIfDisposed();
            if (volume == value) return;
            volume = value;
            ApplyVolume();
        }
    }

    /// <summary>
    /// The base pitch configured for this audio source.
    /// </summary>
    public float BasePitch
    {
        get => basePitch;
        set
        {
            ThrowIfDisposed();
            if (basePitch == value) return;
            basePitch = value;
            ApplyPitch();
        }
    }

    /// <summary>
    /// The playback pitch multiplier of this audio source.
    /// </summary>
    public float Pitch
    {
        get => pitch;
        set
        {
            ThrowIfDisposed();
            if (pitch == value) return;
            pitch = value;
            ApplyPitch();
        }
    }

    /// <summary>
    /// Indicates whether playback is currently paused.
    /// </summary>
    public bool Paused { get; protected set; }

    /// <summary>
    /// The final volume applied to the underlying audio resource:
    /// base volume * volume multiplier * effective bus volume.
    /// </summary>
    public virtual float EffectiveVolume => Math.Max(0f, BaseVolume * Volume * Bus.EffectiveVolume);

    /// <summary>
    /// The final pitch applied to the underlying audio resource:
    /// base pitch * pitch multiplier.
    /// </summary>
    public float EffectivePitch => BasePitch * Pitch;

    /// <summary>
    /// Returns whether the audio source is currently playing.
    /// </summary>
    public abstract bool IsPlaying();

    /// <summary>
    /// Plays the audio source with the specified volume and pitch multipliers.
    /// </summary>
    public abstract void Play(float volume = 1f, float pitch = 1f);

    /// <summary>
    /// Stops playback.
    /// </summary>
    public abstract void Stop();

    /// <summary>
    /// Pauses playback.
    /// </summary>
    public abstract void Pause();

    /// <summary>
    /// Resumes playback if paused.
    /// </summary>
    public abstract void Resume();

    /// <summary>
    /// Applies the current <see cref="EffectiveVolume"/> to the underlying audio resource.
    /// </summary>
    protected abstract void ApplyVolume();

    /// <summary>
    /// Applies the current <see cref="EffectivePitch"/> to the underlying audio resource.
    /// </summary>
    protected virtual void ApplyPitch() { }

    /// <summary>
    /// Called when the effective volume of the routed bus (or one of its parents) changes.
    /// </summary>
    protected virtual void OnBusEffectiveVolumeChanged(float newBusEffectiveVolume) => ApplyVolume();

    /// <summary>
    /// Called when <see cref="AudioBus.StopAll"/> is invoked on the routed bus.
    /// </summary>
    protected virtual void OnBusStopped() => Stop();

    /// <summary>
    /// Unsubscribes this source from its current bus events.
    /// </summary>
    protected void UnsubscribeFromBus()
    {
        bus.EffectiveVolumeChanged -= OnBusEffectiveVolumeChanged;
        bus.Stopped -= OnBusStopped;
    }

    /// <summary>
    /// Marks this source as disposed.
    /// </summary>
    protected void MarkDisposed()
    {
        IsDisposed = true;
    }

    /// <summary>
    /// Throws an <see cref="ObjectDisposedException"/> if this source has been disposed.
    /// </summary>
    protected void ThrowIfDisposed()
    {
        if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
    }
}
