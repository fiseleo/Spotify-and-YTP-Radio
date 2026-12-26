using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SpotifyAndYTPRadio
{
    public static class RadioSettingsStorage
    {
        public static string DataDirectory => Path.Combine(Application.persistentDataPath, "ModsData", "SpotifyAndYTPRadio");
        public static string SettingsFilePath => Path.Combine(DataDirectory, "settings.cfg");
        public static string TokensFilePath => Path.Combine(DataDirectory, "spotify_tokens.json");

        public static void Load(RadioSettings settings)
        {
            if (settings == null || !File.Exists(SettingsFilePath))
                return;

            try
            {
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var lines = File.ReadAllLines(SettingsFilePath);
                for (var i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#", StringComparison.Ordinal))
                        continue;
                    var sep = line.IndexOf('=');
                    if (sep <= 0) continue;
                    map[line.Substring(0, sep).Trim()] = Uri.UnescapeDataString(line.Substring(sep + 1));
                }

                if (map.TryGetValue(nameof(RadioSettings.CurrentLocale), out var loc)) settings.CurrentLocale = LocalizationCatalog.NormalizeLocale(loc);
                if (map.TryGetValue(nameof(RadioSettings.AutoLaunchPresetOnSelect), out var al) && bool.TryParse(al, out var alb)) settings.AutoLaunchPresetOnSelect = alb;
                if (map.TryGetValue(nameof(RadioSettings.SyncRadioVolumeToApp), out var sv) && bool.TryParse(sv, out var svb)) settings.SyncRadioVolumeToApp = svb;
                if (map.TryGetValue(nameof(RadioSettings.PauseExternalWhenGamePaused), out var pe) && bool.TryParse(pe, out var peb)) settings.PauseExternalWhenGamePaused = peb;
                if (map.TryGetValue(nameof(RadioSettings.SpotifyClientId), out var cid)) settings.SpotifyClientId = cid ?? string.Empty;
                if (map.TryGetValue(nameof(RadioSettings.SpotifyPlaylistUri), out var spu)) settings.SpotifyPlaylistUri = spu ?? string.Empty;
                if (map.TryGetValue(nameof(RadioSettings.YouTubePreset1Name), out var y1n)) settings.YouTubePreset1Name = y1n;
                if (map.TryGetValue(nameof(RadioSettings.YouTubePreset1Url), out var y1u)) settings.YouTubePreset1Url = y1u;
                if (map.TryGetValue(nameof(RadioSettings.YouTubePreset2Name), out var y2n)) settings.YouTubePreset2Name = y2n;
                if (map.TryGetValue(nameof(RadioSettings.YouTubePreset2Url), out var y2u)) settings.YouTubePreset2Url = y2u;
                if (map.TryGetValue(nameof(RadioSettings.YouTubePreset3Name), out var y3n)) settings.YouTubePreset3Name = y3n;
                if (map.TryGetValue(nameof(RadioSettings.YouTubePreset3Url), out var y3u)) settings.YouTubePreset3Url = y3u;
            }
            catch (Exception e)
            {
                ModDiagnostics.Warn($"Failed to load settings: {e.Message}");
            }
        }

        public static void Save(RadioSettings settings)
        {
            if (settings == null)
                return;

            try
            {
                Directory.CreateDirectory(DataDirectory);
                string E(string v) => Uri.EscapeDataString(v ?? string.Empty);
                var lines = new[]
                {
                    $"# Spotify & YTP Radio settings ({DateTime.UtcNow:O})",
                    $"{nameof(RadioSettings.CurrentLocale)}={E(settings.CurrentLocale)}",
                    $"{nameof(RadioSettings.AutoLaunchPresetOnSelect)}={E(settings.AutoLaunchPresetOnSelect.ToString())}",
                    $"{nameof(RadioSettings.SyncRadioVolumeToApp)}={E(settings.SyncRadioVolumeToApp.ToString())}",
                    $"{nameof(RadioSettings.PauseExternalWhenGamePaused)}={E(settings.PauseExternalWhenGamePaused.ToString())}",
                    $"{nameof(RadioSettings.SpotifyClientId)}={E(settings.SpotifyClientId)}",
                    $"{nameof(RadioSettings.SpotifyPlaylistUri)}={E(settings.SpotifyPlaylistUri)}",
                    $"{nameof(RadioSettings.YouTubePreset1Name)}={E(settings.YouTubePreset1Name)}",
                    $"{nameof(RadioSettings.YouTubePreset1Url)}={E(settings.YouTubePreset1Url)}",
                    $"{nameof(RadioSettings.YouTubePreset2Name)}={E(settings.YouTubePreset2Name)}",
                    $"{nameof(RadioSettings.YouTubePreset2Url)}={E(settings.YouTubePreset2Url)}",
                    $"{nameof(RadioSettings.YouTubePreset3Name)}={E(settings.YouTubePreset3Name)}",
                    $"{nameof(RadioSettings.YouTubePreset3Url)}={E(settings.YouTubePreset3Url)}"
                };
                File.WriteAllLines(SettingsFilePath, lines);
            }
            catch (Exception e)
            {
                ModDiagnostics.Warn($"Failed to save settings: {e.Message}");
            }
        }
    }
}
