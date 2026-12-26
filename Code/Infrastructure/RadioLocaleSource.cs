using System.Collections.Generic;
using Colossal;

namespace SpotifyAndYTPRadio
{
    public sealed class RadioLocaleSource : IDictionarySource
    {
        private readonly Dictionary<string, string> _entries = new Dictionary<string, string>();

        public RadioLocaleSource(RadioSettings settings)
        {
            var locale = LocalizationCatalog.NormalizeLocale(settings?.CurrentLocale);
            string T(string k, string f) => LocalizationCatalog.GetText(locale, k, f);

            _entries[settings.GetSettingsLocaleID()] = T("settings.title", "Spotify & YTP Radio");
            _entries[settings.GetOptionGroupLocaleID("General")] = T("group.general", "General");
            _entries[settings.GetOptionGroupLocaleID("Spotify")] = T("group.spotify", "Spotify");
            _entries[settings.GetOptionGroupLocaleID("YouTubePremium")] = T("group.youtube", "YouTube Premium");

            AddOption(settings, nameof(RadioSettings.CurrentLocale),
                T("option.language.label", "Language"),
                T("option.language.desc", "UI display language for Spotify & YTP Radio."));
            AddOption(settings, nameof(RadioSettings.AutoLaunchPresetOnSelect),
                T("option.auto_launch.label", "Auto-Launch Preset"),
                T("option.auto_launch.desc", "Automatically open the default playlist if no media session is active when switching stations."));
            AddOption(settings, nameof(RadioSettings.SyncRadioVolumeToApp),
                T("option.sync_volume.label", "Sync Radio Volume"),
                T("option.sync_volume.desc", "Tie the in-game Radio volume slider directly to Spotify or your browser via Windows Core Audio."));
            AddOption(settings, nameof(RadioSettings.PauseExternalWhenGamePaused),
                T("option.pause_on_game_pause.label", "Pause With Game"),
                T("option.pause_on_game_pause.desc", "Pause Spotify / YouTube Premium automatically while the game simulation is paused."));
            AddOption(settings, nameof(RadioSettings.SpotifyClientId),
                T("option.spotify_client_id.label", "Spotify Client ID"),
                T("option.spotify_client_id.desc", "Optional. Enter your Spotify Developer App Client ID (Redirect URI: http://127.0.0.1:27915/callback) for Web API login and playlists."));
            AddOption(settings, nameof(RadioSettings.SpotifyPlaylistUri),
                T("option.spotify_playlist_uri.label", "Default Spotify Playlist"),
                T("option.spotify_playlist_uri.desc", "Spotify playlist URL or URI opened when starting Spotify Radio."));
            AddOption(settings, nameof(RadioSettings.YouTubePreset1Name),
                T("option.yt1_name.label", "YT Preset 1 Name"),
                T("option.yt1_name.desc", "Label for YouTube Premium preset slot 1."));
            AddOption(settings, nameof(RadioSettings.YouTubePreset1Url),
                T("option.yt1_url.label", "YT Preset 1 URL"),
                T("option.yt1_url.desc", "YouTube Music / YouTube Premium playlist URL for slot 1."));
            AddOption(settings, nameof(RadioSettings.YouTubePreset2Name),
                T("option.yt2_name.label", "YT Preset 2 Name"),
                T("option.yt2_name.desc", "Label for YouTube Premium preset slot 2."));
            AddOption(settings, nameof(RadioSettings.YouTubePreset2Url),
                T("option.yt2_url.label", "YT Preset 2 URL"),
                T("option.yt2_url.desc", "YouTube Music / YouTube Premium playlist URL for slot 2."));
            AddOption(settings, nameof(RadioSettings.YouTubePreset3Name),
                T("option.yt3_name.label", "YT Preset 3 Name"),
                T("option.yt3_name.desc", "Label for YouTube Premium preset slot 3."));
            AddOption(settings, nameof(RadioSettings.YouTubePreset3Url),
                T("option.yt3_url.label", "YT Preset 3 URL"),
                T("option.yt3_url.desc", "YouTube Music / YouTube Premium playlist URL for slot 3."));
        }

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            return _entries;
        }

        public void Unload()
        {
        }

        private void AddOption(RadioSettings settings, string propertyName, string label, string desc)
        {
            _entries[settings.GetOptionLabelLocaleID(propertyName)] = label;
            _entries[settings.GetOptionDescLocaleID(propertyName)] = desc;
        }
    }
}
