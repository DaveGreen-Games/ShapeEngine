using System.Numerics;
using Raylib_cs;
using ShapeEngine.Core;
using ShapeEngine.Geometry.RectDef;
using ShapeEngine.Screen;

namespace ShapeEngine.Audio;

/// <summary>
/// Central manager for all audio operations in the engine, including playback, spatial audio,
/// hierarchical bus routing, playlists, and resource cleanup.
/// </summary>
public class AudioDevice : IDisposable
{
    private static bool initialized;

    private readonly HashSet<AudioBus> ownedBuses = new();
    private readonly List<SfxHandle> sfxHandles = new();
    private readonly List<MusicTrack> musicTracks = new();
    private readonly List<Playlist> playlists = new();
    private readonly List<OneShotSfx> oneShots = new();

    private Rect cameraRect;
    private Vector2 listenerPosition;

    /// <summary>
    /// The root bus that all other buses are usually parented to. Its volume affects every routed source.
    /// </summary>
    public AudioBus Master { get; }

    /// <summary>
    /// Optional override for the spatial audio listener position. If set, spatial sounds are centered on this object's position.
    /// </summary>
    public GameObject? SpatialTargetOverride { get; set; }

    /// <summary>
    /// Indicates whether this device has been closed.
    /// </summary>
    public bool IsClosed { get; private set; }

    /// <summary>
    /// Initializes a new <see cref="AudioDevice"/>, initializing the audio system if needed and creating the master bus.
    /// </summary>
    public AudioDevice()
    {
        if (!initialized)
        {
            Raylib.InitAudioDevice();
            initialized = true;
        }

        Master = new AudioBus("Master", null, 1f, true);
        ownedBuses.Add(Master);
    }

    /// <summary>
    /// Updates the audio device, including music streams, playlists, spatial sounds, and one-shot cleanup.
    /// Should be called once per frame.
    /// </summary>
    /// <param name="dt">Elapsed time in seconds since the last update.</param>
    /// <param name="camera">The current camera, used for spatial audio listener calculations.</param>
    public void Update(float dt, ShapeCamera camera)
    {
        if (IsClosed) return;

        cameraRect = camera.Area;
        if (SpatialTargetOverride != null && SpatialTargetOverride.IsDead) SpatialTargetOverride = null;

        listenerPosition = SpatialTargetOverride == null
            ? cameraRect.Center
            : SpatialTargetOverride.Transform.Position;

        for (int i = 0; i < musicTracks.Count; i++)
        {
            musicTracks[i].UpdateStream();
        }

        for (int i = 0; i < playlists.Count; i++)
        {
            playlists[i].Update();
        }

        for (int i = 0; i < sfxHandles.Count; i++)
        {
            sfxHandles[i].Update(dt, listenerPosition);
        }

        for (int i = oneShots.Count - 1; i >= 0; i--)
        {
            if (oneShots[i].IsPlaying()) continue;
            oneShots[i].Cleanup();
            oneShots.RemoveAt(i);
        }
    }

    /// <summary>
    /// Stops and disposes all playlists, music tracks, sound handles, and one-shot sounds managed by this device.
    /// The audio device and its buses remain open and can be reused.
    /// </summary>
    public void CloseAll()
    {
        if (IsClosed) return;

        Master.StopAll();

        while (playlists.Count > 0)
        {
            playlists[^1].Dispose();
        }

        while (musicTracks.Count > 0)
        {
            musicTracks[^1].Dispose();
        }

        while (sfxHandles.Count > 0)
        {
            sfxHandles[^1].Dispose();
        }

        for (int i = 0; i < oneShots.Count; i++)
        {
            oneShots[i].Cleanup();
        }
        oneShots.Clear();
    }

    /// <summary>
    /// Stops playback, disposes all managed sources and playlists, and closes the underlying audio system.
    /// </summary>
    public void Close()
    {
        if (IsClosed) return;

        CloseAll();
        ownedBuses.Clear();

        Raylib.CloseAudioDevice();
        initialized = false;
        IsClosed = true;
    }

    /// <inheritdoc/>
    public void Dispose() => Close();

    #region Bus

    /// <summary>
    /// Creates a new bus parented to the specified parent bus (or <see cref="Master"/> by default).
    /// </summary>
    /// <param name="name">The display name of the bus.</param>
    /// <param name="parent">The parent bus. Defaults to <see cref="Master"/>.</param>
    /// <param name="volume">The initial local volume of the bus (0.0 to 1.0).</param>
    /// <returns>The created <see cref="AudioBus"/>.</returns>
    public AudioBus CreateBus(string name, AudioBus? parent = null, float volume = 1f)
    {
        ThrowIfClosed();
        parent ??= Master;
        if (!ownedBuses.Contains(parent))
        {
            throw new ArgumentException("The parent bus does not belong to this AudioDevice.", nameof(parent));
        }

        var bus = new AudioBus(name, parent, volume);
        ownedBuses.Add(bus);
        return bus;
    }

    #endregion

    #region Sound

    /// <summary>
    /// Plays a one-shot sound effect immediately without requiring registration or an ID.
    /// The sound is routed through the specified bus (or <see cref="Master"/> by default).
    /// </summary>
    public bool PlaySfx(Sound sound, float volume = 1f, float pitch = 1f, AudioBus? bus = null)
    {
        ThrowIfClosed();
        AudioBus target = ResolveBus(bus);
        var oneShot = new OneShotSfx(target, sound, volume, pitch);
        oneShot.Play();
        oneShots.Add(oneShot);
        return true;
    }

    /// <summary>
    /// Plays a one-shot spatial sound effect at a world position with distance attenuation.
    /// Returns false without playing if the position is outside the maximum audible range.
    /// </summary>
    public bool PlaySfx(Sound sound, Vector2 position, float minRange, float maxRange, float volume = 1f, float pitch = 1f, AudioBus? bus = null)
    {
        ThrowIfClosed();
        float spatialFactor = SfxHandle.CalculateSpatialFactor(listenerPosition, position, minRange, maxRange);
        if (spatialFactor <= 0f) return false;

        AudioBus target = ResolveBus(bus);
        var oneShot = new OneShotSfx(target, sound, volume * spatialFactor, pitch);
        oneShot.Play();
        oneShots.Add(oneShot);
        return true;
    }

    /// <summary>
    /// Creates a controllable sound effect handle. Set <see cref="SfxHandle.Loop"/> to true for looping sounds.
    /// </summary>
    public SfxHandle CreateSfx(Sound sound, AudioBus? bus = null, float volume = 1f, float pitch = 1f, bool loop = false)
    {
        ThrowIfClosed();
        AudioBus target = ResolveBus(bus);
        var handle = new SfxHandle(target, sound, volume, pitch, loop, 0f, 0f, false, listenerPosition, UnregisterSfx);
        sfxHandles.Add(handle);
        return handle;
    }

    /// <summary>
    /// Creates a controllable spatial sound effect handle with distance attenuation.
    /// </summary>
    public SfxHandle CreateSfx(Sound sound, float minRange, float maxRange, AudioBus? bus = null, float volume = 1f, float pitch = 1f, bool loop = false)
    {
        ThrowIfClosed();
        AudioBus target = ResolveBus(bus);
        var handle = new SfxHandle(target, sound, volume, pitch, loop, minRange, maxRange, true, listenerPosition, UnregisterSfx);
        sfxHandles.Add(handle);
        return handle;
    }

    #endregion

    #region Music

    /// <summary>
    /// Creates a music track managed by this device without starting playback.
    /// </summary>
    public MusicTrack CreateMusic(Music music, AudioBus? bus = null, string displayName = "", float volume = 1f, float pitch = 1f, bool loop = false)
    {
        ThrowIfClosed();
        AudioBus target = ResolveBus(bus);
        return CreateMusicInternal(music, target, displayName, volume, pitch, loop);
    }

    /// <summary>
    /// Creates a music track and starts playing it immediately. No playlist is required.
    /// </summary>
    public MusicTrack PlayMusic(Music music, AudioBus? bus = null, string displayName = "", float volume = 1f, float pitch = 1f, bool loop = false)
    {
        ThrowIfClosed();
        MusicTrack track = CreateMusic(music, bus, displayName, volume, pitch, loop);
        track.Play();
        return track;
    }

    internal MusicTrack CreateMusicInternal(Music music, AudioBus bus, string displayName, float volume, float pitch, bool loop)
    {
        var track = new MusicTrack(bus, music, displayName, volume, pitch, loop, UnregisterMusic);
        musicTracks.Add(track);
        return track;
    }

    #endregion

    #region Playlist

    /// <summary>
    /// Creates a new playlist routed through <see cref="Master"/>.
    /// </summary>
    public Playlist CreatePlaylist(string name, params Music[] songs)
    {
        ThrowIfClosed();
        return CreatePlaylist(name, null, songs);
    }

    /// <summary>
    /// Creates a new playlist routed through the specified bus.
    /// </summary>
    public Playlist CreatePlaylist(string name, AudioBus? bus, params Music[] songs)
    {
        ThrowIfClosed();
        AudioBus target = ResolveBus(bus);
        var playlist = new Playlist(this, name, target, songs);
        playlists.Add(playlist);
        return playlist;
    }

    #endregion

    #region Internal

    internal void UnregisterSfx(SfxHandle handle) => sfxHandles.Remove(handle);

    internal void UnregisterMusic(MusicTrack track) => musicTracks.Remove(track);

    internal void UnregisterPlaylist(Playlist playlist) => playlists.Remove(playlist);

    private AudioBus ResolveBus(AudioBus? bus)
    {
        if (bus == null) return Master;
        if (!ownedBuses.Contains(bus))
        {
            throw new ArgumentException("The bus does not belong to this AudioDevice.", nameof(bus));
        }
        return bus;
    }

    private void ThrowIfClosed()
    {
        if (IsClosed) throw new ObjectDisposedException(nameof(AudioDevice));
    }

    #endregion
}
