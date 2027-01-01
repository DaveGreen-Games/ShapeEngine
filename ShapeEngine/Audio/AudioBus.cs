namespace ShapeEngine.Audio;

/// <summary>
/// Represents a hierarchical audio bus for grouping and controlling the volume of audio sources.
/// Bus volumes are applied along the chain: a source's effective bus volume is the product of its bus
/// and all parent buses up to the master bus.
/// </summary>
public sealed class AudioBus
{
    private readonly List<AudioBus> children = [];
    private float volume;
    private bool muted;

    /// <summary>
    /// The display name of this bus.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// The parent bus, or null for the master bus.
    /// </summary>
    public AudioBus? Parent { get; }

    /// <summary>
    /// Indicates whether this bus is the root master bus.
    /// </summary>
    public bool IsMaster { get; }

    /// <summary>
    /// The child buses routed through this bus.
    /// </summary>
    public IReadOnlyList<AudioBus> Children => children;

    /// <summary>
    /// The local volume of this bus (0.0 to 1.0).
    /// </summary>
    public float Volume
    {
        get => volume;
        set
        {
            if (float.IsNaN(value)) value = 0f;
            float clamped = Math.Clamp(value, 0f, 1f);
            if (volume == clamped) return;
            volume = clamped;
            NotifyEffectiveVolumeChanged();
        }
    }

    /// <summary>
    /// Mutes this bus and all buses and audio sources routed through it without changing <see cref="Volume"/>.
    /// </summary>
    public bool Muted
    {
        get => muted;
        set
        {
            if (muted == value) return;
            muted = value;
            NotifyEffectiveVolumeChanged();
        }
    }

    /// <summary>
    /// The combined volume of this bus and all of its parent buses.
    /// Returns 0 when this bus or any parent bus is muted.
    /// </summary>
    public float EffectiveVolume
    {
        get
        {
            if (muted) return 0f;
            float parentVolume = Parent?.EffectiveVolume ?? 1f;
            return parentVolume * volume;
        }
    }

    /// <summary>
    /// Occurs when the effective volume of this bus (or one of its parents) changes.
    /// </summary>
    public event Action<float>? EffectiveVolumeChanged;

    /// <summary>
    /// Occurs when <see cref="StopAll"/> is called on this bus.
    /// </summary>
    public event Action? Stopped;

    internal AudioBus(string name, AudioBus? parent, float volume, bool isMaster = false)
    {
        Name = name;
        Parent = parent;
        IsMaster = isMaster;
        this.volume = float.IsNaN(volume) ? 0f : Math.Clamp(volume, 0f, 1f);
        parent?.children.Add(this);
    }

    /// <summary>
    /// Stops all audio routed through this bus and all of its child buses.
    /// </summary>
    public void StopAll()
    {
        Stopped?.Invoke();
        for (int i = children.Count - 1; i >= 0; i--)
        {
            children[i].StopAll();
        }
    }

    private void NotifyEffectiveVolumeChanged()
    {
        EffectiveVolumeChanged?.Invoke(EffectiveVolume);
        for (int i = 0; i < children.Count; i++)
        {
            children[i].NotifyEffectiveVolumeChanged();
        }
    }
}
