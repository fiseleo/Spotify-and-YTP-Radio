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
        private Radio.OnClipChanged _onNativeClipChanged;
        private Action _nativeClipChangedHandler;

        private static readonly object TickerSync = new object();
        private static bool _tickerMetaResolved;
        private static bool _loggedTickerError;
        private static FieldInfo _currentSegmentBindingField;
        private static FieldInfo _segmentChangedBindingField;
        private static Type _clipInfoType;
        private static FieldInfo _clipTitleField;
        private static FieldInfo _clipInfoField;
        private static PropertyInfo _segmentValueProp;
        private static MethodInfo _segmentUpdateMethod;
        private static MethodInfo _segmentChangedTriggerMethod;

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

        public static bool GetCurrentRadioMuted()
        {
            try
            {
                return AudioManager.instance?.radio?.muted ?? false;
            }
            catch
            {
                return false;
            }
        }

        public static void SetNativeRadioVolume(float volume)
        {
            try
            {
                if (AudioManager.instance != null)
                {
                    AudioManager.instance.radioVolume = Math.Max(0f, Math.Min(1f, volume));
                }
            }
            catch
            {
            }
        }

        public static void SetNativeRadioMuted(bool muted)
        {
            try
            {
                var radio = AudioManager.instance?.radio;
                if (radio != null)
                {
                    radio.muted = muted;
                }
            }
            catch
            {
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

        public bool HookClipChanged(Action handler)
        {
            try
            {
                var radio = AudioManager.instance?.radio;
                if (radio == null)
                    return false;

                UnhookClipChanged();
                _nativeClipChangedHandler = handler;
                _onNativeClipChanged = HandleNativeClipChanged;
                radio.ClipChanged += _onNativeClipChanged;
                ModDiagnostics.Info("Hooked native Radio.ClipChanged callback.");
                return true;
            }
            catch (Exception e)
            {
                ModDiagnostics.Warn($"HookClipChanged failed: {e.Message}");
                return false;
            }
        }

        public void UnhookClipChanged()
        {
            if (_onNativeClipChanged == null) return;
            try
            {
                var radio = AudioManager.instance?.radio;
                if (radio != null)
                {
                    radio.ClipChanged -= _onNativeClipChanged;
                }
            }
            catch
            {
            }
            finally
            {
                _onNativeClipChanged = null;
                _nativeClipChangedHandler = null;
            }
        }

        private void HandleNativeClipChanged(Radio radio, Colossal.IO.AssetDatabase.AudioAsset asset)
        {
            _nativeClipChangedHandler?.Invoke();
        }

        public static void UpdateNativeRadioTicker(string title, string info)
        {
            SyncNativeRadioTicker(title, info, triggerSegmentChanged: false);
        }

        public static bool SyncNativeRadioTicker(string title, string info, bool triggerSegmentChanged)
        {
            try
            {
                var world = World.DefaultGameObjectInjectionWorld;
                var radioUi = world?.GetExistingSystemManaged<RadioUISystem>();
                if (radioUi == null)
                    return false;

                EnsureTickerReflection(radioUi);
                if (_currentSegmentBindingField == null || _clipInfoType == null || _segmentUpdateMethod == null)
                    return false;

                var binding = _currentSegmentBindingField.GetValue(radioUi);
                if (binding == null)
                    return false;

                var safeTitle = title ?? string.Empty;
                var safeInfo = info ?? string.Empty;

                if (_segmentValueProp != null)
                {
                    var currentClip = _segmentValueProp.GetValue(binding, null);
                    if (currentClip != null)
                    {
                        var curTitle = _clipTitleField?.GetValue(currentClip) as string ?? string.Empty;
                        var curInfo = _clipInfoField?.GetValue(currentClip) as string ?? string.Empty;
                        if (string.Equals(curTitle, safeTitle, StringComparison.Ordinal) &&
                            string.Equals(curInfo, safeInfo, StringComparison.Ordinal))
                        {
                            return false;
                        }
                    }
                }

                var clipInfo = Activator.CreateInstance(_clipInfoType);
                _clipTitleField?.SetValue(clipInfo, safeTitle);
                _clipInfoField?.SetValue(clipInfo, safeInfo);

                _segmentUpdateMethod.Invoke(binding, new[] { clipInfo });

                if (triggerSegmentChanged && _segmentChangedBindingField != null && _segmentChangedTriggerMethod != null)
                {
                    var eventBinding = _segmentChangedBindingField.GetValue(radioUi);
                    if (eventBinding != null)
                    {
                        _segmentChangedTriggerMethod.Invoke(eventBinding, null);
                    }
                }
                return true;
            }
            catch (Exception e)
            {
                if (!_loggedTickerError)
                {
                    _loggedTickerError = true;
                    ModDiagnostics.Warn($"SyncNativeRadioTicker failed: {e.Message}");
                }
                return false;
            }
        }

        private static void EnsureTickerReflection(RadioUISystem radioUi)
        {
            if (_tickerMetaResolved) return;
            lock (TickerSync)
            {
                if (_tickerMetaResolved) return;
                _currentSegmentBindingField = typeof(RadioUISystem).GetField("m_CurrentSegmentBinding", BindingFlags.Instance | BindingFlags.NonPublic);
                _segmentChangedBindingField = typeof(RadioUISystem).GetField("m_SegmentChangedBinding", BindingFlags.Instance | BindingFlags.NonPublic);
                _clipInfoType = typeof(RadioUISystem).GetNestedType("ClipInfo", BindingFlags.Public | BindingFlags.NonPublic);
                if (_clipInfoType != null)
                {
                    _clipTitleField = _clipInfoType.GetField("title", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    _clipInfoField = _clipInfoType.GetField("info", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                }

                var segBinding = _currentSegmentBindingField?.GetValue(radioUi);
                if (segBinding != null && _clipInfoType != null)
                {
                    _segmentValueProp = segBinding.GetType().GetProperty("value", BindingFlags.Public | BindingFlags.Instance);
                    _segmentUpdateMethod = segBinding.GetType().GetMethod("Update", new[] { _clipInfoType });
                }

                var evBinding = _segmentChangedBindingField?.GetValue(radioUi);
                if (evBinding != null)
                {
                    _segmentChangedTriggerMethod = evBinding.GetType().GetMethod("Trigger", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                }

                if (segBinding != null && _clipInfoType != null && _segmentUpdateMethod != null)
                {
                    _tickerMetaResolved = true;
                }
            }
        }

        public void Dispose()
        {
            UnhookClipChanged();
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
