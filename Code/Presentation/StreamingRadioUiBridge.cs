using System;
using System.Collections.Generic;
using System.Text;
using Colossal.UI.Binding;
using Game;
using Game.SceneFlow;
using UnityEngine;

namespace SpotifyAndYTPRadio
{
    public sealed class StreamingRadioUiBridge : MonoBehaviour
    {
        private const string Group = "syr";

        private StreamingRadioControllerSystem _controller;
        private readonly List<IBinding> _bindings = new List<IBinding>();
        private ValueBinding<bool> _visibleBinding;
        private ValueBinding<string> _payloadBinding;
        private ValueBinding<string> _artBinding;
        private bool _visible;
        private bool _bindingsRegistered;
        private string _lastPayload = "{}";
        private string _lastArtUrl = string.Empty;
        private DateTime _nextPayloadRefreshUtc = DateTime.MinValue;

        public void Initialize(StreamingRadioControllerSystem controller)
        {
            _controller = controller;
            RegisterBindings();
            PublishSnapshot(force: true);
        }

        private void Update()
        {
            if (_controller == null)
                _controller = StreamingRadioControllerSystem.Instance;

            if (!_bindingsRegistered)
                RegisterBindings();

            var inGameplay = GameManager.instance != null && GameManager.instance.gameMode == GameMode.Game;
            if (!inGameplay)
            {
                if (_visible) SetVisible(false);
                return;
            }

            if (DateTime.UtcNow >= _nextPayloadRefreshUtc)
            {
                PublishSnapshot(force: false);
                _nextPayloadRefreshUtc = DateTime.UtcNow.AddMilliseconds(750);
            }
        }

        private void RegisterBindings()
        {
            if (_bindingsRegistered) return;
            try
            {
                var store = GameManager.instance?.userInterface?.bindings;
                if (store == null) return;

                _visibleBinding = new ValueBinding<bool>(Group, "visible", false);
                _payloadBinding = new ValueBinding<string>(Group, "payload", "{}", ValueWriters.Nullable(new StringWriter()));
                _artBinding = new ValueBinding<string>(Group, "artUrl", string.Empty, ValueWriters.Nullable(new StringWriter()));

                Add(_visibleBinding);
                Add(_payloadBinding);
                Add(_artBinding);
                Add(new TriggerBinding(Group, "toggleVisible", () => SetVisible(!_visible)));
                Add(new TriggerBinding<string>(Group, "selectProvider", OnSelectProvider));
                Add(new TriggerBinding(Group, "playPause", () => { _controller?.TogglePlayPause(); PublishSnapshot(true); }));
                Add(new TriggerBinding(Group, "nextTrack", () => { _controller?.NextTrack(); PublishSnapshot(true); }));
                Add(new TriggerBinding(Group, "prevTrack", () => { _controller?.PreviousTrack(); PublishSnapshot(true); }));
                Add(new TriggerBinding(Group, "toggleMute", () => { _controller?.ToggleMute(); PublishSnapshot(true); }));
                Add(new TriggerBinding<float>(Group, "setVolume", v => { _controller?.SetVolume(v); PublishSnapshot(true); }));
                Add(new TriggerBinding(Group, "spotifyLogin", () => { _controller?.StartSpotifyLogin(); PublishSnapshot(true); }));
                Add(new TriggerBinding(Group, "spotifyLogout", () => { _controller?.LogoutSpotify(); PublishSnapshot(true); }));
                Add(new TriggerBinding(Group, "refreshPlaylists", () => { _controller?.RefreshSpotifyLibrary(); PublishSnapshot(true); }));
                Add(new TriggerBinding<string>(Group, "playSpotifyPlaylist", uri => { _controller?.PlaySpotifyPlaylist(uri); PublishSnapshot(true); }));
                Add(new TriggerBinding<string>(Group, "selectSpotifyDevice", id => { _controller?.SelectSpotifyDevice(id); PublishSnapshot(true); }));
                Add(new TriggerBinding<int>(Group, "openYouTubePreset", idx => { _controller?.OpenYouTubePreset(idx); PublishSnapshot(true); }));
                Add(new TriggerBinding<string>(Group, "openExternalUrl", url => { _controller?.OpenExternalUrl(url); }));

                _bindingsRegistered = true;
                _visibleBinding.Update(_visible);
                PublishSnapshot(force: true);
            }
            catch (Exception e)
            {
                ModDiagnostics.Warn($"UI binding registration failed: {e.Message}");
            }
        }

        private void Add(IBinding binding)
        {
            var store = GameManager.instance?.userInterface?.bindings;
            if (store == null) return;
            store.AddBinding(binding);
            _bindings.Add(binding);
        }

        private void SetVisible(bool next)
        {
            var inGameplay = GameManager.instance != null && GameManager.instance.gameMode == GameMode.Game;
            _visible = next && inGameplay;
            _visibleBinding?.Update(_visible);
            if (_visible) PublishSnapshot(force: true);
        }

        private void OnSelectProvider(string provider)
        {
            if (_controller == null) return;
            if (string.Equals(provider, "spotify", StringComparison.OrdinalIgnoreCase))
                _controller.SelectProvider(StreamingProvider.Spotify);
            else if (string.Equals(provider, "ytp", StringComparison.OrdinalIgnoreCase))
                _controller.SelectProvider(StreamingProvider.YouTubePremium);
            else
                _controller.SelectProvider(StreamingProvider.None);
            PublishSnapshot(true);
        }

        private void PublishSnapshot(bool force)
        {
            var ctrl = _controller ?? StreamingRadioControllerSystem.Instance;
            var artUrl = ctrl != null ? (ctrl.GetCurrentTrackSnapshot().AlbumArtUrl ?? string.Empty) : string.Empty;
            if (force || !string.Equals(artUrl, _lastArtUrl, StringComparison.Ordinal))
            {
                _lastArtUrl = artUrl;
                _artBinding?.Update(artUrl);
            }

            var payload = BuildJson();
            if (!force && string.Equals(payload, _lastPayload, StringComparison.Ordinal))
                return;
            _lastPayload = payload;
            _payloadBinding?.Update(payload);
        }

        private string BuildJson()
        {
            var sb = new StringBuilder(4096);
            var locale = LocalizationCatalog.NormalizeLocale(Mod.CurrentLocale);
            string L(string k, string f) => LocalizationCatalog.GetText(locale, k, f);

            var ctrl = _controller ?? StreamingRadioControllerSystem.Instance;
            var track = ctrl != null ? ctrl.GetCurrentTrackSnapshot() : new NowPlayingState();
            var settings = ctrl?.Settings;
            var playlists = ctrl != null ? ctrl.GetPlaylistsSnapshot() : new List<SpotifyPlaylistItem>();
            var devices = ctrl != null ? ctrl.GetDevicesSnapshot() : new List<SpotifyDeviceItem>();

            sb.Append('{');
            Prop(sb, "version", Mod.DisplayVersion); sb.Append(',');
            Prop(sb, "provider", (ctrl?.ActiveProvider ?? StreamingProvider.None).ToString().ToLowerInvariant()); sb.Append(',');
            Bool(sb, "extConnected", ctrl != null && ctrl.IsExtendedRadioConnected); sb.Append(',');
            Bool(sb, "muted", ctrl != null && ctrl.IsMuted); sb.Append(',');
            Prop(sb, "volume", (int)Math.Round((ctrl?.Volume ?? 0.8f) * 100f)); sb.Append(',');
            Prop(sb, "toast", ctrl?.ToastMessage ?? string.Empty); sb.Append(',');

            sb.Append("\"track\":{");
            Prop(sb, "source", track.SourceLabel); sb.Append(',');
            Bool(sb, "connected", track.IsConnected); sb.Append(',');
            Bool(sb, "playing", track.IsPlaying); sb.Append(',');
            Prop(sb, "title", track.Title); sb.Append(',');
            Prop(sb, "artist", track.Artist); sb.Append(',');
            Prop(sb, "album", track.Album); sb.Append(',');
            Prop(sb, "artUrl", string.Empty); sb.Append(',');
            Prop(sb, "progressMs", track.ProgressMs); sb.Append(',');
            Prop(sb, "durationMs", track.DurationMs); sb.Append(',');
            Prop(sb, "device", track.DeviceName);
            sb.Append("},");

            sb.Append("\"spotify\":{");
            Bool(sb, "authenticated", ctrl != null && ctrl.IsSpotifyApiAuthenticated); sb.Append(',');
            Bool(sb, "loggingIn", ctrl != null && ctrl.IsSpotifyLoginInProgress); sb.Append(',');
            Bool(sb, "hasClientId", !string.IsNullOrWhiteSpace(settings?.SpotifyClientId)); sb.Append(',');
            Bool(sb, "localActive", ctrl != null && ctrl.IsSpotifyLocalSessionActive); sb.Append(',');
            Prop(sb, "status", ctrl?.SpotifyStatusMessage ?? string.Empty); sb.Append(',');
            Prop(sb, "defaultUri", settings?.SpotifyPlaylistUri ?? "https://open.spotify.com/"); sb.Append(',');
            Prop(sb, "selectedDeviceId", ctrl?.SelectedDeviceId ?? string.Empty); sb.Append(',');
            sb.Append("\"playlists\":[");
            for (var i = 0; i < playlists.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var p = playlists[i];
                sb.Append('{');
                Prop(sb, "id", p.Id); sb.Append(',');
                Prop(sb, "name", p.Name); sb.Append(',');
                Prop(sb, "uri", p.Uri); sb.Append(',');
                Prop(sb, "count", p.TrackCount); sb.Append(',');
                Prop(sb, "imageUrl", p.ImageUrl);
                sb.Append('}');
            }
            sb.Append("],\"devices\":[");
            for (var i = 0; i < devices.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var d = devices[i];
                sb.Append('{');
                Prop(sb, "id", d.Id); sb.Append(',');
                Prop(sb, "name", d.Name); sb.Append(',');
                Prop(sb, "type", d.Type); sb.Append(',');
                Bool(sb, "active", d.IsActive);
                sb.Append('}');
            }
            sb.Append("]},");

            sb.Append("\"youtube\":{");
            Bool(sb, "active", ctrl != null && ctrl.IsYouTubeSessionActive); sb.Append(',');
            sb.Append("\"presets\":[");
            AppendPreset(sb, 1, settings?.YouTubePreset1Name ?? "YT Music Home", settings?.YouTubePreset1Url ?? "https://music.youtube.com/"); sb.Append(',');
            AppendPreset(sb, 2, settings?.YouTubePreset2Name ?? "Lo-Fi Beats", settings?.YouTubePreset2Url ?? "https://music.youtube.com/search?q=lofi+beats"); sb.Append(',');
            AppendPreset(sb, 3, settings?.YouTubePreset3Name ?? "City Pop", settings?.YouTubePreset3Url ?? "https://music.youtube.com/search?q=city+pop");
            sb.Append("]},");

            sb.Append("\"ui\":{");
            Prop(sb, "title", L("ui.title", "Spotify & YTP Radio")); sb.Append(',');
            Prop(sb, "close", L("ui.close", "Close")); sb.Append(',');
            Prop(sb, "tab_now", L("ui.tab_now", "Now Playing")); sb.Append(',');
            Prop(sb, "tab_spotify", L("ui.tab_spotify", "Spotify")); sb.Append(',');
            Prop(sb, "tab_ytp", L("ui.tab_ytp", "YT Premium")); sb.Append(',');
            Prop(sb, "ext_missing", L("ui.ext_missing", "ExtendedRadio (75862) not detected.")); sb.Append(',');
            Prop(sb, "ext_ready", L("ui.ext_ready", "ExtendedRadio connected")); sb.Append(',');
            Prop(sb, "provider_spotify", L("ui.provider_spotify", "Spotify")); sb.Append(',');
            Prop(sb, "provider_ytp", L("ui.provider_ytp", "YT Premium")); sb.Append(',');
            Prop(sb, "provider_off", L("ui.provider_off", "Off")); sb.Append(',');
            Prop(sb, "nothing_playing", L("ui.nothing_playing", "Nothing playing")); sb.Append(',');
            Prop(sb, "select_source_hint", L("ui.select_source_hint", "Pick Spotify or YouTube Premium.")); sb.Append(',');
            Prop(sb, "prev", L("ui.prev", "Prev")); sb.Append(',');
            Prop(sb, "play", L("ui.play", "Play")); sb.Append(',');
            Prop(sb, "pause", L("ui.pause", "Pause")); sb.Append(',');
            Prop(sb, "next", L("ui.next", "Next")); sb.Append(',');
            Prop(sb, "mute", L("ui.mute", "Mute")); sb.Append(',');
            Prop(sb, "unmute", L("ui.unmute", "Unmute")); sb.Append(',');
            Prop(sb, "volume", L("ui.volume", "Volume")); sb.Append(',');
            Prop(sb, "sp_login", L("ui.sp_login", "Connect Spotify Web API")); sb.Append(',');
            Prop(sb, "sp_logout", L("ui.sp_logout", "Disconnect")); sb.Append(',');
            Prop(sb, "sp_refresh", L("ui.sp_refresh", "Refresh Playlists")); sb.Append(',');
            Prop(sb, "sp_client_id_hint", L("ui.sp_client_id_hint", "Set Spotify Client ID in Options.")); sb.Append(',');
            Prop(sb, "sp_playlists", L("ui.sp_playlists", "Your Playlists")); sb.Append(',');
            Prop(sb, "sp_devices", L("ui.sp_devices", "Playback Devices")); sb.Append(',');
            Prop(sb, "sp_no_playlists", L("ui.sp_no_playlists", "No playlists loaded yet.")); sb.Append(',');
            Prop(sb, "sp_open_default", L("ui.sp_open_default", "Open Default Playlist")); sb.Append(',');
            Prop(sb, "yt_presets", L("ui.yt_presets", "YouTube Premium Presets")); sb.Append(',');
            Prop(sb, "yt_switch_open", L("ui.yt_switch_open", "Switch & Open")); sb.Append(',');
            Prop(sb, "yt_status_active", L("ui.yt_status_active", "Browser media detected")); sb.Append(',');
            Prop(sb, "yt_status_idle", L("ui.yt_status_idle", "No active browser session."));
            sb.Append("}}");
            return sb.ToString();
        }

        private static void AppendPreset(StringBuilder sb, int index, string name, string url)
        {
            sb.Append('{');
            Prop(sb, "index", index); sb.Append(',');
            Prop(sb, "name", name); sb.Append(',');
            Prop(sb, "url", url);
            sb.Append('}');
        }

        private static void Prop(StringBuilder sb, string key, string val)
        {
            sb.Append(SimpleJson.EscapeString(key)).Append(':').Append(SimpleJson.EscapeString(val ?? string.Empty));
        }

        private static void Prop(StringBuilder sb, string key, int val)
        {
            sb.Append(SimpleJson.EscapeString(key)).Append(':').Append(val);
        }

        private static void Prop(StringBuilder sb, string key, long val)
        {
            sb.Append(SimpleJson.EscapeString(key)).Append(':').Append(val);
        }

        private static void Bool(StringBuilder sb, string key, bool val)
        {
            sb.Append(SimpleJson.EscapeString(key)).Append(':').Append(val ? "true" : "false");
        }

        private void OnDestroy()
        {
            try
            {
                var store = GameManager.instance?.userInterface?.bindings;
                if (store != null)
                {
                    for (var i = 0; i < _bindings.Count; i++)
                        store.RemoveBinding(_bindings[i]);
                }
            }
            catch
            {
            }
            finally
            {
                _bindings.Clear();
                _bindingsRegistered = false;
            }
        }
    }
}
