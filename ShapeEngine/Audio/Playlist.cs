using Raylib_cs;
using ShapeEngine.Random;

namespace ShapeEngine.Audio;

/// <summary>
/// Represents a playlist of music tracks, supporting random non-repeating playback and automatic track advancement.
/// </summary>
public sealed class Playlist : IDisposable
{
    private readonly AudioDevice device;
    private readonly List<MusicTrack> tracks = new();
    private readonly List<MusicTrack> queue = new();
    private MusicTrack? lastPlayedTrack;
    private bool random;
    private bool reverse;
    private bool paused;
    private bool disposed;

    /// <summary>
    /// The display name of this playlist.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// The bus that all tracks in this playlist are routed through.
    /// </summary>
    public AudioBus Bus { get; }

    /// <summary>
    /// The tracks that belong to this playlist.
    /// </summary>
    public IReadOnlyList<MusicTrack> Tracks => tracks;

    /// <summary>
    /// The currently active track, or null when the playlist is stopped.
    /// </summary>
    public MusicTrack? CurrentTrack { get; private set; }

    /// <summary>
    /// Gets or sets whether tracks are played in random order. Defaults to false (sequential order).
    /// When false, tracks are played in the order they were added (or reverse order when <see cref="Reverse"/> is true).
    /// </summary>
    public bool Random
    {
        get => random;
        set
        {
            if (random == value) return;
            random = value;
            queue.Clear();

            if (random)
            {
                RefillQueue();
                lastPlayedTrack = CurrentTrack;
            }
            else
            {
                lastPlayedTrack = null;
            }
        }
    }

    /// <summary>
    /// Gets or sets whether sequential playback runs through the track list in reverse order.
    /// Has no effect while <see cref="Random"/> is true.
    /// </summary>
    public bool Reverse
    {
        get => reverse;
        set => reverse = value;
    }

    /// <summary>
    /// Indicates whether the playlist is paused.
    /// </summary>
    public bool Paused => paused;

    /// <summary>
    /// Indicates whether the playlist currently has an active, non-paused track.
    /// </summary>
    public bool IsPlaying => CurrentTrack != null && !paused;

    /// <summary>
    /// Occurs when a new track starts playing in this playlist.
    /// </summary>
    public event Action<MusicTrack, Playlist>? TrackStarted;

    /// <summary>
    /// Occurs when playback is started with <see cref="Play"/>.
    /// </summary>
    public event Action<Playlist>? Started;

    /// <summary>
    /// Occurs when playback is stopped with <see cref="Stop"/>.
    /// </summary>
    public event Action<Playlist>? Stopped;

    internal Playlist(AudioDevice device, string name, AudioBus bus, IEnumerable<Music> songs)
    {
        this.device = device;
        Name = name;
        Bus = bus;

        foreach (var song in songs)
        {
            Add(song);
        }
    }

    /// <summary>
    /// Adds a music resource to the playlist and returns its track handle.
    /// </summary>
    /// <param name="music">The Raylib music resource to add.</param>
    /// <returns>The created <see cref="MusicTrack"/>.</returns>
    public MusicTrack Add(Music music)
    {
        ThrowIfDisposed();
        var track = device.CreateMusicInternal(music, Bus, "", 1f, 1f, false);
        tracks.Add(track);
        if (random) queue.Add(track);
        return track;
    }

    /// <summary>
    /// Removes and disposes a track from the playlist.
    /// </summary>
    public bool Remove(MusicTrack track)
    {
        ThrowIfDisposed();
        if (!tracks.Remove(track)) return false;

        queue.Remove(track);
        if (ReferenceEquals(lastPlayedTrack, track)) lastPlayedTrack = null;
        if (ReferenceEquals(CurrentTrack, track))
        {
            CurrentTrack.Stop();
            CurrentTrack = null;
            paused = false;
        }
        track.Dispose();
        return true;
    }

    /// <summary>
    /// Removes and disposes all tracks from the playlist.
    /// </summary>
    public void Clear()
    {
        ThrowIfDisposed();
        if (CurrentTrack != null)
        {
            CurrentTrack.Stop();
            CurrentTrack = null;
        }
        paused = false;
        foreach (var track in tracks)
        {
            track.Dispose();
        }
        tracks.Clear();
        queue.Clear();
        lastPlayedTrack = null;
    }

    /// <summary>
    /// Starts playback of the playlist. Resumes the current track if paused, or picks the next track if stopped.
    /// </summary>
    public void Play()
    {
        ThrowIfDisposed();
        if (CurrentTrack != null)
        {
            if (paused) Resume();
            else if (!CurrentTrack.IsPlaying()) CurrentTrack.Play();
            return;
        }

        if (tracks.Count == 0) return;

        PlayNext();
        Started?.Invoke(this);
    }

    /// <summary>
    /// Stops playback and clears the current track.
    /// </summary>
    public void Stop()
    {
        if (disposed || CurrentTrack == null) return;

        CurrentTrack.Stop();
        CurrentTrack = null;
        paused = false;
        Stopped?.Invoke(this);
    }

    /// <summary>
    /// Pauses playback of the current track.
    /// </summary>
    public void Pause()
    {
        if (disposed || CurrentTrack == null || paused) return;
        paused = true;
        CurrentTrack.Pause();
    }

    /// <summary>
    /// Resumes playback of the current track if paused.
    /// </summary>
    public void Resume()
    {
        if (disposed || CurrentTrack == null || !paused) return;
        paused = false;
        CurrentTrack.Resume();
    }

    /// <summary>
    /// Stops the current track and immediately starts the next track.
    /// </summary>
    public void Next()
    {
        ThrowIfDisposed();
        if (CurrentTrack != null) CurrentTrack.Stop();
        paused = false;
        if (tracks.Count == 0)
        {
            CurrentTrack = null;
            return;
        }
        PlayNext();
    }

    /// <summary>
    /// Stops playback, disposes all tracks, and removes the playlist from its audio device.
    /// </summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        if (CurrentTrack != null)
        {
            CurrentTrack.Stop();
            CurrentTrack = null;
        }
        paused = false;

        foreach (var track in tracks)
        {
            track.Dispose();
        }
        tracks.Clear();
        queue.Clear();
        lastPlayedTrack = null;
        device.UnregisterPlaylist(this);
    }

    internal void Update()
    {
        if (disposed || paused || CurrentTrack == null) return;
        if (CurrentTrack.IsDisposed)
        {
            CurrentTrack = null;
            return;
        }

        if (CurrentTrack.IsNearEnd())
        {
            CurrentTrack.Stop();
            PlayNext();
        }
    }

    private void PlayNext()
    {
        if (tracks.Count == 0)
        {
            CurrentTrack = null;
            return;
        }

        MusicTrack next;
        if (random)
        {
            if (queue.Count == 0) RefillQueue();

            // Prevent the same track from playing twice in a row across a queue refill.
            MusicTrack? deferred = null;
            if (queue.Count > 1 && lastPlayedTrack != null)
            {
                int lastIndex = queue.IndexOf(lastPlayedTrack);
                if (lastIndex >= 0)
                {
                    deferred = lastPlayedTrack;
                    queue.RemoveAt(lastIndex);
                }
            }

            int index = Rng.Instance.RandI(0, queue.Count);
            next = queue[index];
            queue.RemoveAt(index);

            if (deferred != null) queue.Add(deferred);
        }
        else
        {
            int nextIndex;
            if (CurrentTrack == null)
            {
                nextIndex = reverse ? tracks.Count - 1 : 0;
            }
            else
            {
                int currentIndex = tracks.IndexOf(CurrentTrack);
                if (currentIndex < 0)
                {
                    nextIndex = reverse ? tracks.Count - 1 : 0;
                }
                else if (reverse)
                {
                    nextIndex = (currentIndex - 1 + tracks.Count) % tracks.Count;
                }
                else
                {
                    nextIndex = (currentIndex + 1) % tracks.Count;
                }
            }
            next = tracks[nextIndex];
        }

        lastPlayedTrack = next;
        CurrentTrack = next;
        paused = false;
        CurrentTrack.Play();
        TrackStarted?.Invoke(CurrentTrack, this);
    }

    private void RefillQueue()
    {
        queue.Clear();
        queue.AddRange(tracks);
    }

    private void ThrowIfDisposed()
    {
        if (disposed) throw new ObjectDisposedException(nameof(Playlist));
    }
}
