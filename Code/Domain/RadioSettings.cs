using Colossal.IO.AssetDatabase;
using Game.Modding;
using Game.Settings;
using Game.UI.Widgets;

namespace SpotifyAndYTPRadio
{
    [FileLocation("SpotifyAndYTPRadio")]
    public sealed class RadioSettings : ModSetting
    {
        [SettingsUISection("General")]
        [SettingsUIDropdown(typeof(RadioSettings), nameof(GetLanguageOptions))]
        [SettingsUISetter(typeof(RadioSettings), nameof(OnCurrentLocaleSet))]
        public string CurrentLocale { get; set; }

        [SettingsUISection("General")]
        public bool AutoLaunchPresetOnSelect { get; set; }

        [SettingsUISection("General")]
        public bool SyncRadioVolumeToApp { get; set; }

        [SettingsUISection("General")]
        public bool PauseExternalWhenGamePaused { get; set; }

        [SettingsUISection("Spotify")]
        [SettingsUITextInput]
        public string SpotifyClientId { get; set; }

        [SettingsUISection("Spotify")]
        [SettingsUITextInput]
        public string SpotifyPlaylistUri { get; set; }

        [SettingsUISection("YouTubePremium")]
        [SettingsUITextInput]
        public string YouTubePreset1Name { get; set; }

        [SettingsUISection("YouTubePremium")]
        [SettingsUITextInput]
        public string YouTubePreset1Url { get; set; }

        [SettingsUISection("YouTubePremium")]
        [SettingsUITextInput]
        public string YouTubePreset2Name { get; set; }

        [SettingsUISection("YouTubePremium")]
        [SettingsUITextInput]
        public string YouTubePreset2Url { get; set; }

        [SettingsUISection("YouTubePremium")]
        [SettingsUITextInput]
        public string YouTubePreset3Name { get; set; }

        [SettingsUISection("YouTubePremium")]
        [SettingsUITextInput]
        public string YouTubePreset3Url { get; set; }

        public RadioSettings(IMod mod) : base(mod)
        {
            SetDefaults();
        }

        public override void SetDefaults()
        {
            CurrentLocale = "zh-HANT";
            AutoLaunchPresetOnSelect = true;
            SyncRadioVolumeToApp = true;
            PauseExternalWhenGamePaused = false;
            SpotifyClientId = string.Empty;
            SpotifyPlaylistUri = "https://open.spotify.com/";
            YouTubePreset1Name = "YT Music Home";
            YouTubePreset1Url = "https://music.youtube.com/";
            YouTubePreset2Name = "Lo-Fi Beats";
            YouTubePreset2Url = "https://music.youtube.com/search?q=lofi+beats";
            YouTubePreset3Name = "City Pop";
            YouTubePreset3Url = "https://music.youtube.com/search?q=city+pop";
        }

        public DropdownItem<string>[] GetLanguageOptions()
        {
            return new[]
            {
                new DropdownItem<string> { value = "zh-HANT", displayName = "繁體中文" },
                new DropdownItem<string> { value = "en-US", displayName = "English" }
            };
        }

        public void OnCurrentLocaleSet(string value)
        {
            CurrentLocale = LocalizationCatalog.NormalizeLocale(value);
            Mod.SetCurrentLocale(CurrentLocale);
        }
    }
}
