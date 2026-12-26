using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Game.Audio;
using Game.Audio.Radio;
using Game.UI.InGame;
using Unity.Entities;

namespace SpotifyAndYTPRadio
{
    public sealed class ExtendedRadioBridge : IDisposable
    {
        public const string NetworkName = "Spotify & YT Premium";
        public const string SpotifyChannelName = "Spotify Radio";
        public const string YouTubeChannelName = "YouTube Premium Radio";

        public event Action RadioLoaded;
        public event Action RadioPaused;
        public event Action RadioUnPaused;
        public event Action RadioNextSong;
        public event Action RadioPreviousSong;
        public event Action<float> RadioVolumeChanged;
        public event Action<string> RadioStationChanged;

        private Type _extendedRadioType;
        private Type _customRadiosType;
        private string _registeredDir;
        private bool _eventsHooked;
        private bool _dirRegistered;

        private Delegate _onLoadedDel;
        private Delegate _onPausedDel;
        private Delegate _onUnPausedDel;
        private Delegate _onNextDel;
        private Delegate _onPrevDel;
        private Delegate _onVolumeDel;
        private Delegate _onStationDel;

        public bool IsAvailable => _extendedRadioType != null;
        public bool IsEventsHooked => _eventsHooked;

        public bool TryAttach(string customRadiosDir)
        {
            if (_extendedRadioType == null)
            {
                ResolveExtendedRadioTypes();
            }

            if (_extendedRadioType == null)
                return false;

            if (!_dirRegistered && !string.IsNullOrWhiteSpace(customRadiosDir) && Directory.Exists(customRadiosDir))
            {
                try
                {
                    var registerMethod = _customRadiosType?.GetMethod("RegisterCustomRadioDirectory", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                    if (registerMethod != null)
                    {
                        registerMethod.Invoke(null, new object[] { customRadiosDir });
                        _registeredDir = customRadiosDir;
                        _dirRegistered = true;
                        ModDiagnostics.Info($"Registered CustomRadios directory with ExtendedRadio: {customRadiosDir}");
                    }
                }
                catch (Exception e)
                {
                    ModDiagnostics.Warn($"RegisterCustomRadioDirectory failed: {e.Message}");
                }
            }

            if (!_eventsHooked)
            {
                HookEvents();
            }

            return _eventsHooked;
        }

        private void ResolveExtendedRadioTypes()
        {
            try
            {
                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (var i = 0; i < assemblies.Length; i++)
                {
                    var asm = assemblies[i];
                    if (asm == null) continue;
                    if (asm.GetName().Name.IndexOf("ExtendedRadio", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;

                    var erType = asm.GetType("ExtendedRadio.ExtendedRadio");
                    var crType = asm.GetType("ExtendedRadio.CustomRadios");
                    if (erType != null)
                    {
                        _extendedRadioType = erType;
                        _customRadiosType = crType;
                        ModDiagnostics.Info($"Found ExtendedRadio assembly: {asm.FullName}");
                        return;
                    }
                }
            }
            catch (Exception e)
            {
                ModDiagnostics.Warn($"ExtendedRadio discovery failed: {e.Message}");
            }
        }

        private void HookEvents()
        {
            try
            {
                _onLoadedDel = AttachEvent("OnRadioLoaded", nameof(HandleLoaded));
                _onPausedDel = AttachEvent("OnRadioPaused", nameof(HandlePaused));
                _onUnPausedDel = AttachEvent("OnRadioUnPaused", nameof(HandleUnPaused));
                _onNextDel = AttachEvent("OnRadioNextSong", nameof(HandleNext));
                _onPrevDel = AttachEvent("OnRadioPreviousSong", nameof(HandlePrev));
                _onVolumeDel = AttachEvent("OnRadioVolumeChanged", nameof(HandleVolume));
                _onStationDel = AttachEvent("OnRadioStationChanged", nameof(HandleStation));
                _eventsHooked = true;
                ModDiagnostics.Info("Hooked ExtendedRadio static events.");
            }
            catch (Exception e)
            {
                ModDiagnostics.Warn($"Failed to hook ExtendedRadio events: {e.Message}");
            }
        }

        private Delegate AttachEvent(string eventName, string handlerMethodName)
        {
            var ev = _extendedRadioType?.GetEvent(eventName, BindingFlags.Public | BindingFlags.Static);
            if (ev == null) return null;
            var method = GetType().GetMethod(handlerMethodName, BindingFlags.Instance | BindingFlags.NonPublic);
            var del = Delegate.CreateDelegate(ev.EventHandlerType, this, method);
            ev.AddEventHandler(null, del);
            return del;
        }

        private void DetachEvent(string eventName, Delegate del)
        {
            if (del == null || _extendedRadioType == null) return;
            try
            {
                var ev = _extendedRadioType.GetEvent(eventName, BindingFlags.Public | BindingFlags.Static);
                ev?.RemoveEventHandler(null, del);
            }
            catch
            {
            }
        }

        private void HandleLoaded() => RadioLoaded?.Invoke();
        private void HandlePaused() => RadioPaused?.Invoke();
        private void HandleUnPaused() => RadioUnPaused?.Invoke();
        private void HandleNext() => RadioNextSong?.Invoke();
        private void HandlePrev() => RadioPreviousSong?.Invoke();
        private void HandleVolume(float volume) => RadioVolumeChanged?.Invoke(volume);
        private void HandleStation(string name) => RadioStationChanged?.Invoke(name);

        public static string GetCurrentStationName()
        {
            try
            {
                return AudioManager.instance?.radio?.currentChannel?.name ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static float GetCurrentRadioVolume()
        {
            try
            {
                return AudioManager.instance != null ? AudioManager.instance.radioVolume : 0.8f;
            }
            catch
            {
                return 0.8f;
            }
        }

        public static bool TrySelectInGameStation(string stationName)
        {
            try
            {
                var world = World.DefaultGameObjectInjectionWorld;
                var radioUi = world?.GetExistingSystemManaged<RadioUISystem>();
                if (radioUi == null)
                    return false;

                var selectMethod = typeof(RadioUISystem).GetMethod("SelectStation", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(string) }, null);
                if (selectMethod != null)
                {
                    selectMethod.Invoke(radioUi, new object[] { stationName });
                    return true;
                }

                var radio = AudioManager.instance?.radio;
                if (radio != null)
                {
                    var channel = radio.GetRadioChannel(stationName);
                    if (channel != null)
                    {
                        radio.currentChannel = channel;
                        return true;
                    }
                }
            }
            catch (Exception e)
            {
                ModDiagnostics.Warn($"TrySelectInGameStation('{stationName}') failed: {e.Message}");
            }
            return false;
        }

        public static void UpdateNativeRadioTicker(string title, string info)
        {
            try
            {
                var world = World.DefaultGameObjectInjectionWorld;
                var radioUi = world?.GetExistingSystemManaged<RadioUISystem>();
                if (radioUi == null)
                    return;

                var bindingField = typeof(RadioUISystem).GetField("m_CurrentSegmentBinding", BindingFlags.Instance | BindingFlags.NonPublic);
                var binding = bindingField?.GetValue(radioUi);
                if (binding == null)
                    return;

                var clipInfoType = typeof(RadioUISystem).GetNestedType("ClipInfo", BindingFlags.Public | BindingFlags.NonPublic);
                if (clipInfoType == null)
                    return;

                var clipInfo = Activator.CreateInstance(clipInfoType);
                var titleField = clipInfoType.GetField("title", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                var infoField = clipInfoType.GetField("info", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                titleField?.SetValue(clipInfo, title ?? string.Empty);
                infoField?.SetValue(clipInfo, info ?? string.Empty);

                var updateMethod = binding.GetType().GetMethod("Update", new[] { clipInfoType });
                updateMethod?.Invoke(binding, new[] { clipInfo });
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            DetachEvent("OnRadioLoaded", _onLoadedDel);
            DetachEvent("OnRadioPaused", _onPausedDel);
            DetachEvent("OnRadioUnPaused", _onUnPausedDel);
            DetachEvent("OnRadioNextSong", _onNextDel);
            DetachEvent("OnRadioPreviousSong", _onPrevDel);
            DetachEvent("OnRadioVolumeChanged", _onVolumeDel);
            DetachEvent("OnRadioStationChanged", _onStationDel);
            _eventsHooked = false;

            if (_dirRegistered && !string.IsNullOrWhiteSpace(_registeredDir))
            {
                try
                {
                    var unreg = _customRadiosType?.GetMethod("UnRegisterCustomRadioDirectory", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                    unreg?.Invoke(null, new object[] { _registeredDir });
                }
                catch
                {
                }
                _dirRegistered = false;
            }
        }
    }
}
