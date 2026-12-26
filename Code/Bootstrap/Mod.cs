using System;
using System.IO;
using Game;
using Game.Modding;
using Game.SceneFlow;
using Game.Settings;
using Unity.Entities;
using UnityEngine;

namespace SpotifyAndYTPRadio
{
    public sealed class Mod : IMod
    {
        public static string DisplayVersion { get; private set; } = "1.0.1";
        public static string CurrentLocale { get; private set; } = "zh-HANT";

        public static void SetCurrentLocale(string locale)
        {
            CurrentLocale = LocalizationCatalog.NormalizeLocale(locale);
        }

        private RadioSettings _settings;
        private RadioLocaleSource _localeSource;
        private string[] _registeredLocales;
        private StreamingRadioUiBridge _uiBridge;

        public void OnLoad(UpdateSystem updateSystem)
        {
            ModDiagnostics.ResetForNewSession();
            ModDiagnostics.Info("Spotify & YTP Radio OnLoad start.");

            string modRoot = null;
            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
            {
                modRoot = Path.GetDirectoryName(asset.path);
                if (!string.IsNullOrWhiteSpace(modRoot))
                {
                    LocalizationCatalog.SetModRoot(modRoot);
                }
                ModDiagnostics.Info($"Asset path: {asset.path}");
            }

            _settings = new RadioSettings(this);
            RadioSettingsStorage.Load(_settings);
            _settings.CurrentLocale = LocalizationCatalog.NormalizeLocale(_settings.CurrentLocale);
            SetCurrentLocale(_settings.CurrentLocale);
            RefreshLocalizationSource();
            _settings.RegisterInOptionsUI();
            RadioSettingsStorage.Save(_settings);
            _settings.onSettingsApplied += OnSettingsApplied;

            var customRadiosDir = !string.IsNullOrWhiteSpace(modRoot)
                ? Path.Combine(modRoot, "CustomRadios")
                : Path.Combine(Application.persistentDataPath, "Mods", "SpotifyAndYTPRadio", "CustomRadios");

            updateSystem.UpdateAt<StreamingRadioControllerSystem>(SystemUpdatePhase.MainLoop);
            var world = World.DefaultGameObjectInjectionWorld;
            var controller = world?.GetOrCreateSystemManaged<StreamingRadioControllerSystem>();
            controller?.Initialize(_settings, customRadiosDir);

            var go = new GameObject("SpotifyAndYTPRadio_UIBridge");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _uiBridge = go.AddComponent<StreamingRadioUiBridge>();
            _uiBridge.Initialize(controller);

            ModDiagnostics.Info("Spotify & YTP Radio OnLoad complete.");
        }

        public void OnDispose()
        {
            if (_settings != null)
            {
                _settings.onSettingsApplied -= OnSettingsApplied;
                _settings.UnregisterInOptionsUI();
            }

            if (_uiBridge != null)
            {
                UnityEngine.Object.Destroy(_uiBridge.gameObject);
                _uiBridge = null;
            }

            UnregisterLocalizationSource();
            _localeSource = null;
            _settings = null;
            ModDiagnostics.Info("Spotify & YTP Radio disposed.");
        }

        private void OnSettingsApplied(Setting _)
        {
            if (_settings == null) return;
            _settings.CurrentLocale = LocalizationCatalog.NormalizeLocale(_settings.CurrentLocale);
            SetCurrentLocale(_settings.CurrentLocale);
            RefreshLocalizationSource();
            RadioSettingsStorage.Save(_settings);

            var world = World.DefaultGameObjectInjectionWorld;
            var controller = world?.GetExistingSystemManaged<StreamingRadioControllerSystem>();
            controller?.Initialize(_settings, null);
        }

        private void RefreshLocalizationSource()
        {
            UnregisterLocalizationSource();
            LocalizationCatalog.Invalidate();
            _localeSource = new RadioLocaleSource(_settings);
            try
            {
                var mgr = typeof(GameManager).GetProperty("localizationManager")?.GetValue(GameManager.instance);
                if (mgr == null) return;
                var getLoc = mgr.GetType().GetMethod("GetSupportedLocales", Type.EmptyTypes);
                var addSrc = mgr.GetType().GetMethod("AddSource", new[] { typeof(string), typeof(Colossal.IDictionarySource) });
                if (getLoc == null || addSrc == null) return;

                _registeredLocales = getLoc.Invoke(mgr, null) as string[] ?? new[] { "en-US" };
                for (var i = 0; i < _registeredLocales.Length; i++)
                {
                    addSrc.Invoke(mgr, new object[] { _registeredLocales[i], _localeSource });
                }
            }
            catch (Exception e)
            {
                ModDiagnostics.Warn($"Localization register failed: {e.Message}");
            }
        }

        private void UnregisterLocalizationSource()
        {
            if (_localeSource == null || _registeredLocales == null) return;
            try
            {
                var mgr = typeof(GameManager).GetProperty("localizationManager")?.GetValue(GameManager.instance);
                var remSrc = mgr?.GetType().GetMethod("RemoveSource", new[] { typeof(string), typeof(Colossal.IDictionarySource) });
                if (remSrc == null) return;
                for (var i = 0; i < _registeredLocales.Length; i++)
                {
                    remSrc.Invoke(mgr, new object[] { _registeredLocales[i], _localeSource });
                }
            }
            catch
            {
            }
            finally
            {
                _registeredLocales = null;
            }
        }
    }
}
