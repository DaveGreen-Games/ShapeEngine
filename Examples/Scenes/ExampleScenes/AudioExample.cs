using System.Numerics;
using Raylib_cs;
using ShapeEngine.Audio;
using ShapeEngine.Content;
using ShapeEngine.Core;
using ShapeEngine.Core.GameDef;
using ShapeEngine.Core.Structs;
using ShapeEngine.Geometry.CircleDef;
using ShapeEngine.Geometry.RectDef;
using ShapeEngine.Input;
using ShapeEngine.StaticLib;
using ShapeEngine.UI;

namespace Examples.Scenes.ExampleScenes;

/// <summary>
/// Interactive showcase of the refactored AudioDevice API:
/// hierarchical buses, one-shot / spatial / looping SFX, direct music playback, playlists and CloseAll.
/// </summary>
public class AudioExample : ExampleScene
{
    private const string ClickSoundPath = "Resources/Audio/sfx_click.mp3";
    private const string SpatialSoundPath = "Resources/Audio/sfx_spatial.mp3";
    private const string LoopSoundPath = "Resources/Audio/sfx_loop.mp3";
    private const string DirectMusicPath = "Resources/Audio/music_direct.mp3";
    private const string PlaylistMusic1Path = "Resources/Audio/music_playlist_1.mp3";
    private const string PlaylistMusic2Path = "Resources/Audio/music_playlist_2.mp3";
    private const string PlaylistMusic3Path = "Resources/Audio/music_playlist_3.mp3";

    private const float LoopMinRange = 80f;
    private const float LoopMaxRange = 500f;
    private const float SpatialMinRange = 80f;
    private const float SpatialMaxRange = 700f;

    private readonly ControlNodeContainer buttonContainer;
    private readonly ControlNodeNavigator navigator;
    private readonly ControlNodeButton clickSfxButton;
    private readonly ControlNodeButton spatialSfxButton;
    private readonly ControlNodeButton loopSfxButton;
    private readonly ControlNodeButton directMusicButton;
    private readonly ControlNodeButton playlistButton;
    private readonly ControlNodeButton playlistNextButton;
    private readonly ControlNodeButton playlistRandomButton;
    private readonly ControlNodeButton playlistReverseButton;
    private readonly ControlNodeButton muteUiButton;
    private readonly ControlNodeButton cycleSfxVolumeButton;
    private readonly ControlNodeButton closeAllButton;

    private AudioDevice? audio;
    private AudioBus? sfxBus;
    private AudioBus? uiBus;
    private AudioBus? musicBus;

    private Sound clickSound;
    private Sound spatialSound;
    private Sound loopSound;
    private Music directMusic;
    private Music playlistMusic1;
    private Music playlistMusic2;
    private Music playlistMusic3;

    private bool audioInitialized;
    private bool resourcesLoaded;
    private bool playlistRandom;
    private bool playlistReverse;
    private int sfxVolumeStep;

    private SfxHandle? loopHandle;
    private MusicTrack? directTrack;
    private Playlist? playlist;

    private Rect buttonsPanelRect;
    private Rect infoPanelRect;
    private Vector2 loopPosition;
    private Vector2 lastSpatialPosition;
    private Vector2 mouseWorldPos;
    private float spatialMarkerTimer;
    private string statusMessage = "Ready.";

    public AudioExample()
    {
        Title = "Audio System Example";

        buttonContainer = new ControlNodeContainer
        {
            Anchor = new AnchorPoint(0.5f),
            Stretch = new Vector2(1f, 1f)
        };
        buttonContainer.Gap = new Vector2(0.03f, 0.04f);
        buttonContainer.DisplayIndex = 0;
        buttonContainer.NavigationStep = 1;
        buttonContainer.Grid = new Grid(2, 6, false, false, false);
        buttonContainer.MouseFilter = MouseFilter.Pass;

        clickSfxButton = AddButton("SFX: Play Click (UI Bus)", OnClickSfxPressed);
        spatialSfxButton = AddButton("SFX: Spatial At Mouse", OnSpatialSfxPressed);
        loopSfxButton = AddButton("SFX Loop: Play / Stop", OnLoopSfxPressed);
        directMusicButton = AddButton("Music: Direct Play / Pause", OnDirectMusicPressed);
        playlistButton = AddButton("Playlist: Play / Pause", OnPlaylistPressed);
        playlistNextButton = AddButton("Playlist: Next Track", OnPlaylistNextPressed);
        playlistRandomButton = AddButton("Playlist: Random Mode", OnPlaylistRandomPressed);
        playlistReverseButton = AddButton("Playlist: Reverse Mode", OnPlaylistReversePressed);
        muteUiButton = AddButton("Bus: Mute / Unmute UI", OnMuteUiPressed);
        cycleSfxVolumeButton = AddButton("Bus: Cycle SFX Volume", OnCycleSfxVolumePressed);
        closeAllButton = AddButton("Cleanup: CloseAll", OnCloseAllPressed);

        navigator = new ControlNodeNavigator();
        navigator.AddNode(buttonContainer);
    }

    private ControlNodeButton AddButton(string text, Action onPressed)
    {
        var button = new ControlNodeButton(text, new AnchorPoint(0.5f, 0.5f), new Vector2(0.98f, 0.94f));
        button.OnPressedReleased += _ => onPressed();
        buttonContainer.AddChild(button);
        return button;
    }

    #region Lifecycle

    protected override void OnActivate(Scene oldScene)
    {
        base.OnActivate(oldScene);
        EnsureAudioInitialized();
        playlistRandom = false;
        playlistReverse = false;
        ResetBuses();
        navigator.StartNavigation();
        statusMessage = "Press a button to test the new AudioDevice API. Playlist defaults to Sequential.";
    }

    protected override void OnDeactivate()
    {
        base.OnDeactivate();
        navigator.EndNavigation();
        DisposePlayback();
    }

    protected override void OnClose()
    {
        DisposePlayback();
        UnloadAudioResources();
        base.OnClose();
    }

    private void EnsureAudioInitialized()
    {
        if (audioInitialized) return;

        audio = Game.Instance.AudioDevice;

        sfxBus = audio.CreateBus("SFX", audio.Master, 0.8f);
        uiBus = audio.CreateBus("UI", sfxBus, 0.7f);
        musicBus = audio.CreateBus("Music", audio.Master, 0.5f);

        clickSound = ContentLoader.LoadSound(ClickSoundPath);
        spatialSound = ContentLoader.LoadSound(SpatialSoundPath);
        loopSound = ContentLoader.LoadSound(LoopSoundPath);

        directMusic = ContentLoader.LoadMusic(DirectMusicPath);
        playlistMusic1 = ContentLoader.LoadMusic(PlaylistMusic1Path);
        playlistMusic2 = ContentLoader.LoadMusic(PlaylistMusic2Path);
        playlistMusic3 = ContentLoader.LoadMusic(PlaylistMusic3Path);

        resourcesLoaded = true;
        audioInitialized = true;
    }

    private void ResetBuses()
    {
        if (audio == null || sfxBus == null || uiBus == null || musicBus == null) return;

        audio.Master.Volume = 1f;
        sfxBus.Volume = 0.8f;
        uiBus.Volume = 0.7f;
        uiBus.Muted = false;
        musicBus.Volume = 0.5f;
        sfxVolumeStep = 0;
    }

    private void DisposePlayback()
    {
        audio?.CloseAll();
        loopHandle = null;
        directTrack = null;
        playlist = null;
        spatialMarkerTimer = 0f;
    }

    private void UnloadAudioResources()
    {
        if (!resourcesLoaded) return;

        Raylib.UnloadSound(clickSound);
        Raylib.UnloadSound(spatialSound);
        Raylib.UnloadSound(loopSound);
        Raylib.UnloadMusicStream(directMusic);
        Raylib.UnloadMusicStream(playlistMusic1);
        Raylib.UnloadMusicStream(playlistMusic2);
        Raylib.UnloadMusicStream(playlistMusic3);

        resourcesLoaded = false;
    }

    #endregion

    #region Button Handlers

    private void OnClickSfxPressed()
    {
        if (audio == null) return;

        audio.PlaySfx(clickSound, volume: 0.9f, bus: uiBus);
        statusMessage = "PlaySfx(clickSound, bus: uiBus) - one-shot, UI -> SFX -> Master chain";
    }

    private void OnSpatialSfxPressed()
    {
        if (audio == null) return;

        bool played = audio.PlaySfx(spatialSound, mouseWorldPos, minRange: SpatialMinRange, maxRange: SpatialMaxRange, volume: 0.9f, bus: sfxBus);
        if (played)
        {
            lastSpatialPosition = mouseWorldPos;
            spatialMarkerTimer = 0.6f;
            statusMessage = $"PlaySfx(spatialSound, pos: {mouseWorldPos.X:0},{mouseWorldPos.Y:0}, range: {SpatialMinRange:0}-{SpatialMaxRange:0}, bus: sfxBus)";
        }
        else
        {
            statusMessage = "Spatial SFX was out of audible range and was not played.";
        }
    }

    private void OnLoopSfxPressed()
    {
        if (audio == null) return;

        if (loopHandle == null || loopHandle.IsDisposed)
        {
            loopHandle = audio.CreateSfx(loopSound, minRange: LoopMinRange, maxRange: LoopMaxRange, bus: sfxBus, volume: 0.8f, loop: true);
            loopHandle.Position = loopPosition;
            loopHandle.Play();
            statusMessage = "CreateSfx(loopSound, spatial, loop: true, bus: sfxBus).Play()";
        }
        else if (loopHandle.IsPlaying())
        {
            loopHandle.Stop();
            statusMessage = "loopHandle.Stop()";
        }
        else
        {
            loopHandle.Position = loopPosition;
            loopHandle.Play();
            statusMessage = "loopHandle.Play()";
        }
    }

    private void OnDirectMusicPressed()
    {
        if (audio == null) return;

        if (directTrack == null || directTrack.IsDisposed)
        {
            playlist?.Stop();

            directTrack = audio.PlayMusic(directMusic, musicBus, "Direct Melody", volume: 0.9f, loop: true);
            statusMessage = "PlayMusic(directMusic, musicBus, loop: true) - no playlist required";
        }
        else if (directTrack.Paused)
        {
            directTrack.Resume();
            statusMessage = "directTrack.Resume()";
        }
        else if (directTrack.IsPlaying())
        {
            directTrack.Pause();
            statusMessage = "directTrack.Pause()";
        }
        else
        {
            directTrack.Play();
            statusMessage = "directTrack.Play()";
        }
    }

    private void OnPlaylistPressed()
    {
        if (audio == null) return;

        if (playlist == null)
        {
            if (directTrack != null && !directTrack.IsDisposed) directTrack.Stop();

            playlist = audio.CreatePlaylist("Audio Example Playlist", musicBus, playlistMusic1, playlistMusic2, playlistMusic3);
            playlist.Random = playlistRandom;
            playlist.Reverse = playlistReverse;
            playlist.TrackStarted += OnPlaylistTrackStarted;
            playlist.Play();
            statusMessage = $"CreatePlaylist(3 tracks, musicBus, mode: {GetPlaylistModeName()}).Play() - auto-advance";
        }
        else if (playlist.Paused)
        {
            playlist.Resume();
            statusMessage = "playlist.Resume()";
        }
        else if (playlist.IsPlaying)
        {
            playlist.Pause();
            statusMessage = "playlist.Pause()";
        }
        else
        {
            playlist.Play();
            statusMessage = "playlist.Play()";
        }
    }

    private void OnPlaylistNextPressed()
    {
        if (playlist == null)
        {
            statusMessage = "Start the playlist first.";
            return;
        }

        playlist.Next();
        statusMessage = "playlist.Next()";
    }

    private void OnPlaylistRandomPressed()
    {
        playlistRandom = !playlistRandom;
        if (playlistRandom) playlistReverse = false;

        if (playlist != null)
        {
            playlist.Random = playlistRandom;
            playlist.Reverse = playlistReverse;
        }

        string mode = GetPlaylistModeName();
        statusMessage = playlist != null
            ? $"playlist.Random = {playlistRandom.ToString().ToLowerInvariant()} ({mode} order)"
            : $"Playlist mode set to {mode} (applies when playlist starts)";
    }

    private void OnPlaylistReversePressed()
    {
        playlistReverse = !playlistReverse;
        if (playlistReverse) playlistRandom = false;

        if (playlist != null)
        {
            playlist.Random = playlistRandom;
            playlist.Reverse = playlistReverse;
        }

        string mode = GetPlaylistModeName();
        statusMessage = playlist != null
            ? $"playlist.Reverse = {playlistReverse.ToString().ToLowerInvariant()} ({mode} order)"
            : $"Playlist mode set to {mode} (applies when playlist starts)";
    }

    private string GetPlaylistModeName()
    {
        if (playlistRandom) return "Random";
        return playlistReverse ? "Reverse" : "Sequential";
    }

    private void OnMuteUiPressed()
    {
        if (uiBus == null) return;

        uiBus.Muted = !uiBus.Muted;
        statusMessage = $"uiBus.Muted = {uiBus.Muted.ToString().ToLowerInvariant()} - UI is a child of SFX (Master -> SFX -> UI)";
    }

    private void OnCycleSfxVolumePressed()
    {
        if (sfxBus == null) return;

        float[] volumes = [0.8f, 0.4f, 0.0f];
        sfxVolumeStep = (sfxVolumeStep + 1) % volumes.Length;
        sfxBus.Volume = volumes[sfxVolumeStep];
        statusMessage = $"sfxBus.Volume = {sfxBus.Volume:0.00} - child UI effective volume: {uiBus?.EffectiveVolume ?? 0f:0.00}";
    }

    private void OnCloseAllPressed()
    {
        if (audio == null) return;

        audio.CloseAll();
        loopHandle = null;
        directTrack = null;
        playlist = null;
        spatialMarkerTimer = 0f;
        statusMessage = "audio.CloseAll() - all tracks, handles and one-shots disposed; buses stay open";
    }

    private void OnPlaylistTrackStarted(MusicTrack track, Playlist source)
    {
        int index = GetTrackIndex(source, track);
        statusMessage = $"Playlist TrackStarted: Track {index + 1}/{source.Tracks.Count} ({track.DisplayName})";
    }

    #endregion

    #region Update & Draw

    protected override void OnHandleInputExample(float dt, Vector2 mousePosGame, Vector2 mousePosGameUi, Vector2 mousePosUI)
    {
        mouseWorldPos = mousePosGame;
    }

    protected override void OnUpdateExample(GameTime time, ScreenInfo game, ScreenInfo gameUi, ScreenInfo ui)
    {
        loopPosition = game.Area.Center + new Vector2(0f, 160f);
        if (loopHandle != null && !loopHandle.IsDisposed)
        {
            loopHandle.Position = loopPosition;
        }

        if (spatialMarkerTimer > 0f)
        {
            spatialMarkerTimer -= time.Delta;
            if (spatialMarkerTimer < 0f) spatialMarkerTimer = 0f;
        }

        buttonsPanelRect = ui.Area.ApplyMargins(0.03f, 0.56f, 0.14f, 0.09f);
        infoPanelRect = ui.Area.ApplyMargins(0.58f, 0.03f, 0.14f, 0.09f);

        buttonContainer.UpdateRect(buttonsPanelRect);
        buttonContainer.Update(time.Delta, ui.MousePos);
        navigator.Update(time.Delta);
    }

    protected override void OnDrawGameExample(ScreenInfo game)
    {
        if (!audioInitialized) return;

        new Circle(game.Area.Center, 8f).Draw(Colors.Highlight);

        new Circle(loopPosition, LoopMaxRange).DrawLines(2f, Colors.Medium);
        new Circle(loopPosition, LoopMinRange).DrawLines(2f, Colors.Light);

        bool loopPlaying = loopHandle != null && !loopHandle.IsDisposed && loopHandle.IsPlaying();
        new Circle(loopPosition, 14f).Draw(loopPlaying ? Colors.Warm : Colors.Medium);

        if (spatialMarkerTimer > 0f)
        {
            float t = 1f - spatialMarkerTimer / 0.6f;
            float radius = 12f + 45f * t;
            new Circle(lastSpatialPosition, radius).DrawLines(3f, Colors.Special);
        }
    }

    protected override void OnDrawUIExample(ScreenInfo ui)
    {
        buttonsPanelRect.Draw(Colors.Dark);
        buttonsPanelRect.DrawLines(2f, Colors.Medium);
        buttonContainer.Draw();

        infoPanelRect.Draw(Colors.Dark);
        infoPanelRect.DrawLines(2f, Colors.Medium);

        string[] infoLines = BuildInfoLines();
        Rect infoContentRect = infoPanelRect.ApplyMarginsAbsolute(14f, 14f, 14f, 14f);
        var infoLineRects = infoContentRect.SplitV(infoLines.Length);
        textFont.FontSpacing = 1f;
        textFont.LineSpacing = 0f;
        for (int i = 0; i < infoLines.Length; i++)
        {
            string line = infoLines[i];
            if (line.Length == 0) continue;

            textFont.ColorRgba = i == 0 ? Colors.Highlight : Colors.Text;
            textFont.DrawTextWrapNone(line, infoLineRects[i], new AnchorPoint(0f, 0.5f));
        }

        var bottomRect = GameloopExamples.Instance.UIRects.GetRect("bottom center");
        textFont.FontSpacing = 1f;
        textFont.LineSpacing = 0f;
        textFont.ColorRgba = Colors.Medium;
        textFont.DrawTextWrapNone("Audio Example - use mouse or UI navigation (arrows + accept) to press buttons", bottomRect, new AnchorPoint(0.5f));
    }

    private string[] BuildInfoLines()
    {
        if (audio == null || sfxBus == null || uiBus == null || musicBus == null)
        {
            return ["Audio not initialized."];
        }

        string uiMuted = uiBus.Muted ? " [MUTED]" : "";
        string loopState = loopHandle == null || loopHandle.IsDisposed
            ? "Stopped"
            : loopHandle.IsPlaying() ? "Playing" : "Stopped";
        string directState = directTrack == null || directTrack.IsDisposed
            ? "Stopped"
            : directTrack.Paused ? "Paused" : directTrack.IsPlaying() ? "Playing" : "Stopped";

        string playlistState;
        if (playlist == null)
        {
            playlistState = "Stopped";
        }
        else if (playlist.Paused)
        {
            int index = GetTrackIndex(playlist, playlist.CurrentTrack);
            playlistState = $"Paused (Track {index + 1}/{playlist.Tracks.Count})";
        }
        else if (playlist.IsPlaying && playlist.CurrentTrack != null)
        {
            int index = GetTrackIndex(playlist, playlist.CurrentTrack);
            float percent = playlist.CurrentTrack.GetPercentage() * 100f;
            playlistState = $"Playing Track {index + 1}/{playlist.Tracks.Count} ({percent:0}%)";
        }
        else
        {
            playlistState = "Stopped";
        }

        return
        [
            "AudioDevice - refactored API",
            "",
            $"Master: {audio.Master.Volume:0.00}",
            $"SFX: {sfxBus.Volume:0.00} (eff {sfxBus.EffectiveVolume:0.00})",
            $"UI: {uiBus.Volume:0.00} (eff {uiBus.EffectiveVolume:0.00}){uiMuted}",
            $"Music: {musicBus.Volume:0.00} (eff {musicBus.EffectiveVolume:0.00})",
            "",
            $"SFX Loop: {loopState}",
            $"Direct Music: {directState}",
            $"Playlist ({GetPlaylistModeName()}): {playlistState}",
            "",
            "Bus chain: Master -> SFX -> UI",
            "Music bus: Master -> Music",
            "",
            "Last action:",
            statusMessage
        ];
    }

    private static int GetTrackIndex(Playlist source, MusicTrack? track)
    {
        if (track == null) return -1;
        for (int i = 0; i < source.Tracks.Count; i++)
        {
            if (ReferenceEquals(source.Tracks[i], track)) return i;
        }
        return -1;
    }

    #endregion
}
