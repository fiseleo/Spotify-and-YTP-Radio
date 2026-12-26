using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Game;
using Game.Audio;
using Game.SceneFlow;
using Game.Simulation;

namespace SpotifyAndYTPRadio
{
    public sealed partial class StreamingRadioControllerSystem : GameSystemBase
    {
        public static StreamingRadioControllerSystem Instance { get; private set; }

        private RadioSettings _settings;
        private ExtendedRadioBridge _extBridge;
        private SpotifyWebApiClient _spotifyApi;
        private WindowsMediaBridge _mediaBridge;
        private WindowsAudioVolumeController _volumeController;
        private SimulationSystem _simSystem;
        private string _customRadiosDir;

        private readonly object _sync = new object();
        private StreamingProvider _activeProvider = StreamingProvider.None;
        private NowPlayingState _currentTrack = new NowPlayingState();
        private List<SpotifyPlaylistItem> _playlists = new List<SpotifyPlaylistItem>();
        private List<SpotifyDeviceItem> _devices = new List<SpotifyDeviceItem>();
        private string _selectedDeviceId = string.Empty;
        private string _lastTickerSignature = string.Empty;
        private string _lastObservedStation = string.Empty;
        private string _toastMessage = string.Empty;
        private DateTime _toastUntilUtc = DateTime.MinValue;
        private bool _muted;
        private float _volume = 0.8f;
        private float _lastNativeRadioVolume = -1f;
        private bool _lastNativeRadioMuted;
        private bool _nativeAudioStateInitialized;
        private bool _wasGamePaused;
        private bool _pollInFlight;
        private bool _eventsAttached;
        private bool _clipHooked;
        private bool _suppressNativeVolumeCallback;
        private bool _suppressNativeStationCallback;
        private DateTime _nextAttachRetryUtc = DateTime.MinValue;
        private DateTime _nextPollUtc = DateTime.MinValue;

        public StreamingProvider ActiveProvider { get { lock (_sync) return _activeProvider; } }
        public bool IsExtendedRadioConnected => _extBridge != null && _extBridge.IsAvailable && _extBridge.IsEventsHooked;
        public bool IsSpotifyApiAuthenticated => _spotifyApi != null && _spotifyApi.IsAuthenticated;
        public bool IsSpotifyLoginInProgress => _spotifyApi != null && _spotifyApi.IsLoginInProgress;
        public string SpotifyStatusMessage => _spotifyApi?.StatusMessage ?? string.Empty;
        public bool IsMuted { get { lock (_sync) return _muted; } }
        public float Volume { get { lock (_sync) return _volume; } }
        public string SelectedDeviceId { get { lock (_sync) return _selectedDeviceId; } }
        public string ToastMessage { get { lock (_sync) return DateTime.UtcNow < _toastUntilUtc ? _toastMessage : string.Empty; } }

        public bool IsYouTubeSessionActive => _mediaBridge != null && _mediaBridge.GetYouTubeLocalState().IsConnected;
        public bool IsSpotifyLocalSessionActive => _mediaBridge != null && _mediaBridge.GetSpotifyLocalState().IsConnected;

        public NowPlayingState GetCurrentTrackSnapshot()
        {
            lock (_sync)
            {
                return new NowPlayingState
                {
                    Provider = _currentTrack.Provider,
                    SourceLabel = _currentTrack.SourceLabel,
                    IsConnected = _currentTrack.IsConnected,
                    IsPlaying = _currentTrack.IsPlaying,
                    Title = _currentTrack.Title,
                    Artist = _currentTrack.Artist,
                    Album = _currentTrack.Album,
                    AlbumArtUrl = _currentTrack.AlbumArtUrl,
                    ProgressMs = _currentTrack.ProgressMs,
                    DurationMs = _currentTrack.DurationMs,
                    DeviceName = _currentTrack.DeviceName,
                    VolumePercent = _currentTrack.VolumePercent
                };
            }
        }

        public List<SpotifyPlaylistItem> GetPlaylistsSnapshot()
        {
            lock (_sync) return new List<SpotifyPlaylistItem>(_playlists);
        }

        public List<SpotifyDeviceItem> GetDevicesSnapshot()
        {
            lock (_sync) return new List<SpotifyDeviceItem>(_devices);
        }

        public RadioSettings Settings => _settings;

        public void Initialize(RadioSettings settings, string customRadiosDir, string modRoot = null)
        {
            _settings = settings;
            if (!string.IsNullOrWhiteSpace(customRadiosDir))
            {
                _customRadiosDir = customRadiosDir;
            }
            if (!string.IsNullOrWhiteSpace(modRoot))
            {
                _mediaBridge?.SetModRoot(modRoot);
            }
            _spotifyApi?.SetClientId(settings?.SpotifyClientId);
            _extBridge?.TryAttach(_customRadiosDir);
            AttachBridgeCallbacks();
            if (_spotifyApi != null && _spotifyApi.IsAuthenticated)
            {
                _ = RefreshSpotifyLibraryAsync();
            }
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            Instance = this;
            _extBridge = new ExtendedRadioBridge();
            _spotifyApi = new SpotifyWebApiClient();
            _mediaBridge = new WindowsMediaBridge();
            _volumeController = new WindowsAudioVolumeController(_mediaBridge);
            _simSystem = World.GetExistingSystemManaged<SimulationSystem>();
        }

        protected override void OnUpdate()
        {
            if (_extBridge != null && !_extBridge.IsEventsHooked && DateTime.UtcNow >= _nextAttachRetryUtc)
            {
                _nextAttachRetryUtc = DateTime.UtcNow.AddSeconds(3);
                if (_extBridge.TryAttach(_customRadiosDir))
                {
                    AttachBridgeCallbacks();
                }
            }

            if (GameManager.instance == null || GameManager.instance.gameMode != GameMode.Game)
                return;

            if (!_clipHooked && _extBridge != null && AudioManager.instance?.radio != null)
            {
                _clipHooked = _extBridge.HookClipChanged(OnNativeClipChanged);
            }

            // Detect station changes even if ExtendedRadio hook fired before we attached
            var stationName = ExtendedRadioBridge.GetCurrentStationName();
            if (!string.IsNullOrEmpty(stationName) && !string.Equals(stationName, _lastObservedStation, StringComparison.Ordinal))
            {
                _lastObservedStation = stationName;
                var detected = ResolveProviderFromStation(stationName);
                StreamingProvider current;
                lock (_sync) current = _activeProvider;
                if (detected != current)
                {
                    SwitchProviderInternal(detected, selectInGameStation: false, openPresetIfIdle: false);
                }
            }

            // Bidirectional sync with CS2 native Radio volume slider & mute button
            if (ActiveProvider != StreamingProvider.None)
            {
                var nativeVol = ExtendedRadioBridge.GetCurrentRadioVolume();
                var nativeMuted = ExtendedRadioBridge.GetCurrentRadioMuted();
                if (!_nativeAudioStateInitialized)
                {
                    _nativeAudioStateInitialized = true;
                    _lastNativeRadioVolume = nativeVol;
                    _lastNativeRadioMuted = nativeMuted;
                    lock (_sync)
                    {
                        _volume = nativeVol;
                        _muted = nativeMuted;
                    }
                }
                else
                {
                    if (Math.Abs(nativeVol - _lastNativeRadioVolume) > 0.005f)
                    {
                        _lastNativeRadioVolume = nativeVol;
                        SetVolume(nativeVol, syncToNativeRadio: false);
                    }
                    if (nativeMuted != _lastNativeRadioMuted)
                    {
                        _lastNativeRadioMuted = nativeMuted;
                        SetMuted(nativeMuted, syncToNativeRadio: false);
                    }
                }
            }

            // Optional Pause With Game
            if (_settings != null && _settings.PauseExternalWhenGamePaused && ActiveProvider != StreamingProvider.None)
            {
                if (_simSystem == null) _simSystem = World.GetExistingSystemManaged<SimulationSystem>();
                var paused = _simSystem != null && _simSystem.selectedSpeed <= 0.001f;
                if (paused != _wasGamePaused)
                {
                    _wasGamePaused = paused;
                    _ = SetPlaybackAsync(ActiveProvider, !paused);
                }
            }

            // Async background polling every 1.4s
            if (!_pollInFlight && DateTime.UtcNow >= _nextPollUtc)
            {
                _pollInFlight = true;
                _nextPollUtc = DateTime.UtcNow.AddMilliseconds(1400);
                _ = PollNowPlayingAsync();
            }

            // Keep live metadata synced to CS2 native RadioUISystem ticker
            SyncNativeTicker();
        }

        private void AttachBridgeCallbacks()
        {
            if (_extBridge == null || _eventsAttached) return;
            _eventsAttached = true;
            _extBridge.RadioStationChanged += OnRadioStationChanged;
            _extBridge.RadioPaused += OnRadioPaused;
            _extBridge.RadioUnPaused += OnRadioUnPaused;
            _extBridge.RadioNextSong += OnRadioNextSong;
            _extBridge.RadioPreviousSong += OnRadioPreviousSong;
            _extBridge.RadioVolumeChanged += OnRadioVolumeChanged;
        }

        private void OnRadioStationChanged(string stationName)
        {
            if (_suppressNativeStationCallback) return;
            if (GameManager.instance == null || GameManager.instance.gameMode != GameMode.Game) return;
            _lastObservedStation = stationName ?? string.Empty;
            var next = ResolveProviderFromStation(stationName);
            if (next == ActiveProvider) return;
            SwitchProviderInternal(next, selectInGameStation: false, openPresetIfIdle: true);
        }

        private void OnRadioPaused()
        {
            if (GameManager.instance == null || GameManager.instance.gameMode != GameMode.Game) return;
            var active = ActiveProvider;
            if (active != StreamingProvider.None)
                _ = SetPlaybackAsync(active, play: false);
        }

        private void OnRadioUnPaused()
        {
            if (GameManager.instance == null || GameManager.instance.gameMode != GameMode.Game) return;
            var active = ActiveProvider;
            if (active != StreamingProvider.None)
                _ = SetPlaybackAsync(active, play: true);
        }

        private void OnRadioNextSong()
        {
            if (GameManager.instance == null || GameManager.instance.gameMode != GameMode.Game) return;
            NextTrack();
        }

        private void OnRadioPreviousSong()
        {
            if (GameManager.instance == null || GameManager.instance.gameMode != GameMode.Game) return;
            PreviousTrack();
        }

        private void OnRadioVolumeChanged(float vol)
        {
            if (_suppressNativeVolumeCallback) return;
            var clamped = Math.Max(0f, Math.Min(1f, vol));
            _lastNativeRadioVolume = clamped;
            SetVolume(clamped, syncToNativeRadio: false);
        }

        public void SelectProvider(StreamingProvider provider)
        {
            SwitchProviderInternal(provider, selectInGameStation: provider != StreamingProvider.None, openPresetIfIdle: true);
        }

        private void SwitchProviderInternal(StreamingProvider next, bool selectInGameStation, bool openPresetIfIdle)
        {
            StreamingProvider prev;
            lock (_sync)
            {
                prev = _activeProvider;
                _activeProvider = next;
                _lastTickerSignature = string.Empty;
            }
            ModDiagnostics.Info($"Streaming radio provider changed: {prev} -> {next} (station='{ExtendedRadioBridge.GetCurrentStationName()}')");

            if (selectInGameStation)
            {
                var station = next == StreamingProvider.Spotify
                    ? ExtendedRadioBridge.SpotifyChannelName
                    : ExtendedRadioBridge.YouTubeChannelName;
                var prevSuppress = _suppressNativeStationCallback;
                _suppressNativeStationCallback = true;
                try
                {
                    ExtendedRadioBridge.TrySelectInGameStation(station);
                }
                finally
                {
                    _suppressNativeStationCallback = prevSuppress;
                }
            }

            if (next == StreamingProvider.None)
            {
                if (prev != StreamingProvider.None)
                {
                    _ = SetPlaybackAsync(prev, play: false);
                    _volumeController?.RestoreAll();
                }
                SetToast("External radio turned off.");
                return;
            }

            // Pause the other provider cleanly
            var other = next == StreamingProvider.Spotify ? StreamingProvider.YouTubePremium : StreamingProvider.Spotify;
            _ = SetPlaybackAsync(other, play: false);

            // Sync volume & mute if enabled (restoring previous app strictly before setting new app)
            var restorePrevious = prev != StreamingProvider.None && prev != next;
            if (_settings == null || _settings.SyncRadioVolumeToApp)
            {
                var nativeVol = ExtendedRadioBridge.GetCurrentRadioVolume();
                var nativeMuted = ExtendedRadioBridge.GetCurrentRadioMuted();
                _lastNativeRadioVolume = nativeVol;
                _lastNativeRadioMuted = nativeMuted;
                _nativeAudioStateInitialized = true;
                lock (_sync)
                {
                    _volume = nativeVol;
                    _muted = nativeMuted;
                }
                _volumeController?.SetProviderVolume(next, nativeVol, nativeMuted, restorePreviousFirst: restorePrevious);
            }
            else if (restorePrevious)
            {
                _volumeController?.RestoreAll();
            }

            _ = ActivateProviderAsync(next, openPresetIfIdle);
            SetToast(next == StreamingProvider.Spotify ? "Switched to Spotify Radio" : "Switched to YouTube Premium Radio");
        }

        private async Task ActivateProviderAsync(StreamingProvider provider, bool openPresetIfIdle)
        {
            if (provider == StreamingProvider.Spotify)
            {
                if (_spotifyApi != null && _spotifyApi.IsAuthenticated)
                {
                    var ok = await _spotifyApi.PlayAsync(null, _selectedDeviceId).ConfigureAwait(false);
                    if (ok) return;
                }

                await _mediaBridge.PollAsync().ConfigureAwait(false);
                var spLocal = _mediaBridge.GetSpotifyLocalState();
                if (spLocal.IsConnected)
                {
                    await _mediaBridge.SendCommandAsync(StreamingProvider.Spotify, "play").ConfigureAwait(false);
                    return;
                }

                if (openPresetIfIdle && _settings != null && _settings.AutoLaunchPresetOnSelect)
                {
                    OpenExternalUrl(RadioUrlHelper.ToSpotifyWebUrl(_settings.SpotifyPlaylistUri));
                }
            }
            else if (provider == StreamingProvider.YouTubePremium)
            {
                await _mediaBridge.PollAsync().ConfigureAwait(false);
                var ytLocal = _mediaBridge.GetYouTubeLocalState();
                if (ytLocal.IsConnected)
                {
                    await _mediaBridge.SendCommandAsync(StreamingProvider.YouTubePremium, "play").ConfigureAwait(false);
                    return;
                }

                if (openPresetIfIdle && _settings != null && _settings.AutoLaunchPresetOnSelect)
                {
                    OpenExternalUrl(_settings.YouTubePreset1Url);
                }
            }
        }

        public void TogglePlayPause()
        {
            var active = ActiveProvider;
            if (active == StreamingProvider.None) return;
            bool currentlyPlaying;
            lock (_sync) currentlyPlaying = _currentTrack.IsPlaying;
            _ = SetPlaybackAsync(active, !currentlyPlaying);
        }

        public void NextTrack()
        {
            var active = ActiveProvider;
            if (active == StreamingProvider.None) return;
            _ = SkipAsync(active, forward: true);
        }

        public void PreviousTrack()
        {
            var active = ActiveProvider;
            if (active == StreamingProvider.None) return;
            _ = SkipAsync(active, forward: false);
        }

        public void ToggleMute()
        {
            bool nextMuted;
            lock (_sync)
            {
                nextMuted = !_muted;
            }
            SetMuted(nextMuted, syncToNativeRadio: true);
        }

        public void SetMuted(bool muted, bool syncToNativeRadio = true)
        {
            float vol;
            StreamingProvider active;
            lock (_sync)
            {
                _muted = muted;
                vol = _volume;
                active = _activeProvider;
            }

            if (syncToNativeRadio)
            {
                _lastNativeRadioMuted = muted;
                ExtendedRadioBridge.SetNativeRadioMuted(muted);
            }

            if ((_settings == null || _settings.SyncRadioVolumeToApp) && active != StreamingProvider.None)
            {
                _volumeController?.SetProviderVolume(active, vol, muted);
            }
            if (active == StreamingProvider.Spotify && _spotifyApi != null && _spotifyApi.IsAuthenticated)
            {
                _ = _spotifyApi.SetVolumeAsync(muted ? 0 : (int)Math.Round(vol * 100f));
            }
        }

        public void SetVolume(float volume)
        {
            SetVolume(volume, syncToNativeRadio: true);
        }

        public void SetVolume(float volume, bool syncToNativeRadio)
        {
            var clamped = Math.Max(0f, Math.Min(1f, volume));
            bool muted;
            StreamingProvider active;
            lock (_sync)
            {
                _volume = clamped;
                muted = _muted;
                active = _activeProvider;
            }

            if (syncToNativeRadio)
            {
                _lastNativeRadioVolume = clamped;
                var prevSuppress = _suppressNativeVolumeCallback;
                _suppressNativeVolumeCallback = true;
                try
                {
                    ExtendedRadioBridge.SetNativeRadioVolume(clamped);
                }
                finally
                {
                    _suppressNativeVolumeCallback = prevSuppress;
                }
            }

            if ((_settings == null || _settings.SyncRadioVolumeToApp) && active != StreamingProvider.None)
            {
                _volumeController?.SetProviderVolume(active, clamped, muted);
            }
            if (active == StreamingProvider.Spotify && _spotifyApi != null && _spotifyApi.IsAuthenticated)
            {
                _ = _spotifyApi.SetVolumeAsync(muted ? 0 : (int)Math.Round(clamped * 100f));
            }
        }

        public void StartSpotifyLogin()
        {
            if (_spotifyApi == null) return;
            var cid = _settings?.SpotifyClientId ?? string.Empty;
            _ = LoginSpotifyInternalAsync(cid);
        }

        private async Task LoginSpotifyInternalAsync(string clientId)
        {
            var res = await _spotifyApi.StartOAuthLoginAsync(clientId).ConfigureAwait(false);
            SetToast(res.Message);
            if (res.Ok)
            {
                await RefreshSpotifyLibraryAsync().ConfigureAwait(false);
            }
        }

        public void LogoutSpotify()
        {
            _spotifyApi?.SignOut();
            lock (_sync)
            {
                _playlists.Clear();
                _devices.Clear();
                _selectedDeviceId = string.Empty;
            }
            SetToast("Disconnected from Spotify Web API.");
        }

        public void RefreshSpotifyLibrary()
        {
            _ = RefreshSpotifyLibraryAsync();
        }

        private async Task RefreshSpotifyLibraryAsync()
        {
            if (_spotifyApi == null || !_spotifyApi.IsAuthenticated) return;
            var playlists = await _spotifyApi.GetUserPlaylistsAsync(35).ConfigureAwait(false);
            var devices = await _spotifyApi.GetDevicesAsync().ConfigureAwait(false);
            lock (_sync)
            {
                _playlists = playlists;
                _devices = devices;
                if (string.IsNullOrEmpty(_selectedDeviceId))
                {
                    var active = devices.Find(d => d.IsActive) ?? (devices.Count > 0 ? devices[0] : null);
                    _selectedDeviceId = active?.Id ?? string.Empty;
                }
            }
            SetToast($"Loaded {playlists.Count} Spotify playlists.");
        }

        public void PlaySpotifyPlaylist(string uri)
        {
            SelectProvider(StreamingProvider.Spotify);
            _ = PlaySpotifyPlaylistInternalAsync(uri);
        }

        private async Task PlaySpotifyPlaylistInternalAsync(string uri)
        {
            if (_spotifyApi != null && _spotifyApi.IsAuthenticated)
            {
                var ok = await _spotifyApi.PlayAsync(uri, _selectedDeviceId).ConfigureAwait(false);
                if (ok)
                {
                    SetToast("Playing Spotify playlist.");
                    return;
                }
            }
            OpenExternalUrl(RadioUrlHelper.ToSpotifyWebUrl(uri));
            SetToast("Opened Spotify playlist in browser/app.");
        }

        public void SelectSpotifyDevice(string deviceId)
        {
            lock (_sync) _selectedDeviceId = deviceId ?? string.Empty;
            SetToast("Selected Spotify playback device.");
        }

        public void OpenYouTubePreset(int index)
        {
            if (_settings == null) return;
            var url = index == 2 ? _settings.YouTubePreset2Url
                : index == 3 ? _settings.YouTubePreset3Url
                : _settings.YouTubePreset1Url;
            var name = index == 2 ? _settings.YouTubePreset2Name
                : index == 3 ? _settings.YouTubePreset3Name
                : _settings.YouTubePreset1Name;

            SwitchProviderInternal(StreamingProvider.YouTubePremium, selectInGameStation: true, openPresetIfIdle: false);
            OpenExternalUrl(url);
            SetToast($"Opened YT preset: {name}");
        }

        public void OpenExternalUrl(string url)
        {
            if (!RadioUrlHelper.IsSafeHttpUrl(url))
            {
                SetToast("Invalid URL (must start with http/https).");
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url.Trim(), UseShellExecute = true });
            }
            catch (Exception e)
            {
                ModDiagnostics.Warn($"OpenExternalUrl failed: {e.Message}");
            }
        }

        private async Task SetPlaybackAsync(StreamingProvider provider, bool play)
        {
            if (provider == StreamingProvider.Spotify)
            {
                if (_spotifyApi != null && _spotifyApi.IsAuthenticated)
                {
                    var ok = play
                        ? await _spotifyApi.PlayAsync(null, _selectedDeviceId).ConfigureAwait(false)
                        : await _spotifyApi.PauseAsync().ConfigureAwait(false);
                    if (ok) return;
                }
                await _mediaBridge.SendCommandAsync(StreamingProvider.Spotify, play ? "play" : "pause").ConfigureAwait(false);
            }
            else if (provider == StreamingProvider.YouTubePremium)
            {
                await _mediaBridge.SendCommandAsync(StreamingProvider.YouTubePremium, play ? "play" : "pause").ConfigureAwait(false);
            }
        }

        private async Task SkipAsync(StreamingProvider provider, bool forward)
        {
            if (provider == StreamingProvider.Spotify)
            {
                if (_spotifyApi != null && _spotifyApi.IsAuthenticated)
                {
                    var ok = forward
                        ? await _spotifyApi.NextTrackAsync().ConfigureAwait(false)
                        : await _spotifyApi.PreviousTrackAsync().ConfigureAwait(false);
                    if (ok) return;
                }
                await _mediaBridge.SendCommandAsync(StreamingProvider.Spotify, forward ? "next" : "prev").ConfigureAwait(false);
            }
            else if (provider == StreamingProvider.YouTubePremium)
            {
                await _mediaBridge.SendCommandAsync(StreamingProvider.YouTubePremium, forward ? "next" : "prev").ConfigureAwait(false);
            }
        }

        private async Task PollNowPlayingAsync()
        {
            try
            {
                await _mediaBridge.PollAsync().ConfigureAwait(false);
                var active = ActiveProvider;
                NowPlayingState resolved = null;

                if (active == StreamingProvider.Spotify)
                {
                    var spLocal = _mediaBridge.GetSpotifyLocalState();
                    if (_spotifyApi != null && _spotifyApi.IsAuthenticated)
                    {
                        resolved = await _spotifyApi.GetPlaybackStateAsync().ConfigureAwait(false);
                    }
                    if (resolved == null || (string.IsNullOrEmpty(resolved.Title) && spLocal.IsConnected))
                    {
                        resolved = spLocal;
                    }
                    else if (!string.IsNullOrWhiteSpace(spLocal.AlbumArtUrl))
                    {
                        var sameTrack = !string.IsNullOrWhiteSpace(spLocal.Title) &&
                                        string.Equals(spLocal.Title, resolved.Title, StringComparison.OrdinalIgnoreCase);
                        if (string.IsNullOrWhiteSpace(resolved.AlbumArtUrl) ||
                            (sameTrack && spLocal.AlbumArtUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)))
                        {
                            resolved.AlbumArtUrl = spLocal.AlbumArtUrl;
                        }
                    }
                }
                else if (active == StreamingProvider.YouTubePremium)
                {
                    resolved = _mediaBridge.GetYouTubeLocalState();
                }
                else
                {
                    var sp = _mediaBridge.GetSpotifyLocalState();
                    var yt = _mediaBridge.GetYouTubeLocalState();
                    resolved = sp.IsPlaying ? sp : (yt.IsPlaying ? yt : (sp.IsConnected ? sp : yt));
                }

                if (resolved != null)
                {
                    lock (_sync) _currentTrack = resolved;
                }
            }
            catch
            {
            }
            finally
            {
                _pollInFlight = false;
            }
        }

        private void OnNativeClipChanged()
        {
            lock (_sync)
            {
                _lastTickerSignature = string.Empty;
            }
            SyncNativeTicker();
        }

        private void SyncNativeTicker()
        {
            var active = ActiveProvider;
            if (active == StreamingProvider.None) return;

            var snap = GetCurrentTrackSnapshot();
            var title = !string.IsNullOrWhiteSpace(snap.Title)
                ? snap.Title
                : (active == StreamingProvider.Spotify ? "Spotify Radio" : "YouTube Premium Radio");
            var info = !string.IsNullOrWhiteSpace(snap.Title)
                ? (!string.IsNullOrWhiteSpace(snap.Artist) ? $"{snap.Artist} • {snap.SourceLabel}" : snap.SourceLabel)
                : (active == StreamingProvider.Spotify ? "Open Spotify or press F9 (SYR)" : "Open YouTube / YT Music in browser (F9)");

            var sig = title + "|" + info;
            bool trackChanged;
            lock (_sync)
            {
                trackChanged = !string.Equals(sig, _lastTickerSignature, StringComparison.Ordinal);
                _lastTickerSignature = sig;
            }

            ExtendedRadioBridge.SyncNativeRadioTicker(title, info, triggerSegmentChanged: trackChanged);
        }

        private static StreamingProvider ResolveProviderFromStation(string stationName)
        {
            if (string.IsNullOrWhiteSpace(stationName)) return StreamingProvider.None;
            if (string.Equals(stationName, ExtendedRadioBridge.SpotifyChannelName, StringComparison.OrdinalIgnoreCase) ||
                stationName.IndexOf(ExtendedRadioBridge.SpotifyChannelName, StringComparison.OrdinalIgnoreCase) >= 0)
                return StreamingProvider.Spotify;
            if (string.Equals(stationName, ExtendedRadioBridge.YouTubeChannelName, StringComparison.OrdinalIgnoreCase) ||
                stationName.IndexOf(ExtendedRadioBridge.YouTubeChannelName, StringComparison.OrdinalIgnoreCase) >= 0)
                return StreamingProvider.YouTubePremium;
            return StreamingProvider.None;
        }

        private void SetToast(string msg)
        {
            lock (_sync)
            {
                _toastMessage = msg ?? string.Empty;
                _toastUntilUtc = DateTime.UtcNow.AddSeconds(4);
            }
        }

        protected override void OnDestroy()
        {
            if (Instance == this) Instance = null;
            _volumeController?.Dispose();
            _mediaBridge?.Dispose();
            _spotifyApi?.Dispose();
            _extBridge?.Dispose();
            base.OnDestroy();
        }
    }
}
