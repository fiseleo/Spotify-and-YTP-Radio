using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SpotifyAndYTPRadio
{
    public sealed class WindowsAudioVolumeController : IDisposable
    {
        private const int DeviceStateActive = 1;
        private const int ClsCtxAll = 23;

        private static readonly string[] BrowserProcessNames =
        {
            "msedge", "chrome", "brave", "firefox", "opera", "vivaldi", "arc", "zen", "floorp", "waterfox"
        };

        private struct SavedAudioState
        {
            public float Volume;
            public bool Muted;
        }

        private readonly Dictionary<int, SavedAudioState> _savedStates = new Dictionary<int, SavedAudioState>();
        private readonly object _sync = new object();
        private bool _loggedApplied;
        private DateTime _nextWarnUtc = DateTime.MinValue;

        public void SetProviderVolume(StreamingProvider provider, float volume, bool muted)
        {
            if (provider == StreamingProvider.None)
                return;

            var clampedVolume = Math.Max(0f, Math.Min(1f, volume));
            var matchedCount = 0;

            try
            {
                EnumerateSessions((pid, procName, simpleVol) =>
                {
                    if (!MatchesProvider(procName, provider))
                        return;

                    lock (_sync)
                    {
                        if (!_savedStates.ContainsKey(pid))
                        {
                            simpleVol.GetMasterVolume(out var originalVol);
                            simpleVol.GetMute(out var originalMute);
                            _savedStates[pid] = new SavedAudioState
                            {
                                Volume = Math.Max(0f, Math.Min(1f, originalVol)),
                                Muted = originalMute
                            };
                        }
                    }

                    var emptyGuid = Guid.Empty;
                    simpleVol.SetMasterVolume(clampedVolume, ref emptyGuid);
                    simpleVol.SetMute(muted, ref emptyGuid);
                    matchedCount++;
                });

                if (matchedCount > 0 && !_loggedApplied)
                {
                    _loggedApplied = true;
                    ModDiagnostics.Info($"WASAPI applied volume={Math.Round(clampedVolume * 100f)}% muted={muted} to {matchedCount} session(s) for {provider}.");
                }
            }
            catch (Exception e)
            {
                WarnRateLimited($"WASAPI SetProviderVolume failed: {e.Message}");
            }
        }

        public void RestoreAll()
        {
            try
            {
                Dictionary<int, SavedAudioState> copy;
                lock (_sync)
                {
                    if (_savedStates.Count == 0)
                        return;
                    copy = new Dictionary<int, SavedAudioState>(_savedStates);
                    _savedStates.Clear();
                }

                EnumerateSessions((pid, _, simpleVol) =>
                {
                    if (!copy.TryGetValue(pid, out var original))
                        return;

                    var emptyGuid = Guid.Empty;
                    simpleVol.SetMasterVolume(Math.Max(0f, Math.Min(1f, original.Volume)), ref emptyGuid);
                    simpleVol.SetMute(original.Muted, ref emptyGuid);
                });
            }
            catch (Exception e)
            {
                WarnRateLimited($"WASAPI RestoreAll failed: {e.Message}");
            }
        }

        private void WarnRateLimited(string message)
        {
            var now = DateTime.UtcNow;
            if (now < _nextWarnUtc) return;
            _nextWarnUtc = now.AddSeconds(30);
            ModDiagnostics.Warn(message);
        }

        private static bool MatchesProvider(string procName, StreamingProvider provider)
        {
            if (string.IsNullOrWhiteSpace(procName))
                return false;

            if (provider == StreamingProvider.Spotify)
                return procName.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0;

            if (provider == StreamingProvider.YouTubePremium)
            {
                for (var i = 0; i < BrowserProcessNames.Length; i++)
                {
                    if (procName.IndexOf(BrowserProcessNames[i], StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }

            return false;
        }

        private static void EnumerateSessions(Action<int, string, ISimpleAudioVolume> callback)
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection collection = null;

            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                enumerator.EnumAudioEndpoints(EDataFlow.eRender, DeviceStateActive, out collection);

                if (collection != null)
                {
                    collection.GetCount(out var devCount);
                    for (var d = 0; d < devCount; d++)
                    {
                        IMMDevice device = null;
                        try
                        {
                            collection.Item(d, out device);
                            if (device != null)
                            {
                                EnumerateDeviceSessions(device, callback);
                            }
                        }
                        finally
                        {
                            if (device != null) Marshal.ReleaseComObject(device);
                        }
                    }
                    return;
                }

                IMMDevice defaultDevice = null;
                try
                {
                    enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out defaultDevice);
                    if (defaultDevice != null)
                    {
                        EnumerateDeviceSessions(defaultDevice, callback);
                    }
                }
                finally
                {
                    if (defaultDevice != null) Marshal.ReleaseComObject(defaultDevice);
                }
            }
            finally
            {
                if (collection != null) Marshal.ReleaseComObject(collection);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
        }

        private static void EnumerateDeviceSessions(IMMDevice device, Action<int, string, ISimpleAudioVolume> callback)
        {
            IAudioSessionManager2 sessionManager = null;
            IAudioSessionEnumerator sessionEnumerator = null;

            try
            {
                var iid = typeof(IAudioSessionManager2).GUID;
                device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out var obj);
                sessionManager = obj as IAudioSessionManager2;
                if (sessionManager == null) return;

                sessionManager.GetSessionEnumerator(out sessionEnumerator);
                if (sessionEnumerator == null) return;

                sessionEnumerator.GetCount(out var count);
                for (var i = 0; i < count; i++)
                {
                    IAudioSessionControl ctl = null;
                    try
                    {
                        sessionEnumerator.GetSession(i, out ctl);
                        if (ctl is IAudioSessionControl2 ctl2 && ctl is ISimpleAudioVolume vol)
                        {
                            var hr = ctl2.GetProcessId(out var pid);
                            if (hr != 0 || pid <= 0) continue;

                            string procName;
                            try
                            {
                                using (var p = Process.GetProcessById(pid))
                                {
                                    procName = p.ProcessName;
                                }
                            }
                            catch
                            {
                                continue;
                            }
                            callback(pid, procName, vol);
                        }
                    }
                    finally
                    {
                        if (ctl != null) Marshal.ReleaseComObject(ctl);
                    }
                }
            }
            finally
            {
                if (sessionEnumerator != null) Marshal.ReleaseComObject(sessionEnumerator);
                if (sessionManager != null) Marshal.ReleaseComObject(sessionManager);
            }
        }

        public void Dispose()
        {
            RestoreAll();
        }

        private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
        private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(EDataFlow dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
            [PreserveSig]
            int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppDevice);
        }

        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig]
            int GetCount(out int pcDevices);
            [PreserveSig]
            int Item(int nDevice, out IMMDevice ppDevice);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            int NotImpl1();
            int NotImpl2();
            [PreserveSig]
            int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
        }

        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig]
            int GetCount(out int SessionCount);
            [PreserveSig]
            int GetSession(int SessionCount, out IAudioSessionControl Session);
        }

        [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl { }

        [Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            int NotImpl1(); int NotImpl2(); int NotImpl3(); int NotImpl4(); int NotImpl5();
            int NotImpl6(); int NotImpl7(); int NotImpl8(); int NotImpl9();
            int NotImpl10(); int NotImpl11();
            [PreserveSig]
            int GetProcessId(out int pRetVal);
        }

        [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig]
            int SetMasterVolume(float fLevel, ref Guid EventContext);
            [PreserveSig]
            int GetMasterVolume(out float pfLevel);
            [PreserveSig]
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid EventContext);
            [PreserveSig]
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }
    }
}
