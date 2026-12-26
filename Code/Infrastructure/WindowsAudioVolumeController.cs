using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SpotifyAndYTPRadio
{
    public sealed class WindowsAudioVolumeController : IDisposable
    {
        private static readonly string[] BrowserProcessNames =
        {
            "msedge", "chrome", "brave", "firefox", "opera", "vivaldi"
        };

        private readonly Dictionary<int, float> _savedVolumes = new Dictionary<int, float>();
        private readonly object _sync = new object();

        public void SetProviderVolume(StreamingProvider provider, float volume, bool muted)
        {
            if (provider == StreamingProvider.None)
                return;

            var targetVolume = muted ? 0f : Math.Max(0f, Math.Min(1f, volume));
            try
            {
                EnumerateSessions((pid, procName, simpleVol) =>
                {
                    if (!MatchesProvider(procName, provider))
                        return;

                    lock (_sync)
                    {
                        if (!_savedVolumes.ContainsKey(pid))
                        {
                            simpleVol.GetMasterVolume(out var original);
                            _savedVolumes[pid] = original;
                        }
                    }

                    var emptyGuid = Guid.Empty;
                    simpleVol.SetMasterVolume(targetVolume, ref emptyGuid);
                });
            }
            catch
            {
            }
        }

        public void RestoreAll()
        {
            try
            {
                Dictionary<int, float> copy;
                lock (_sync)
                {
                    if (_savedVolumes.Count == 0)
                        return;
                    copy = new Dictionary<int, float>(_savedVolumes);
                    _savedVolumes.Clear();
                }

                EnumerateSessions((pid, _, simpleVol) =>
                {
                    if (!copy.TryGetValue(pid, out var original))
                        return;

                    var emptyGuid = Guid.Empty;
                    simpleVol.SetMasterVolume(Math.Max(0f, Math.Min(1f, original)), ref emptyGuid);
                });
            }
            catch
            {
            }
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
            IMMDevice device = null;
            IAudioSessionManager2 sessionManager = null;
            IAudioSessionEnumerator sessionEnumerator = null;

            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out device);
                if (device == null) return;

                var iid = typeof(IAudioSessionManager2).GUID;
                device.Activate(ref iid, 0, IntPtr.Zero, out var obj);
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
                            ctl2.GetProcessId(out var pid);
                            if (pid <= 0) continue;
                            string procName = string.Empty;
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
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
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
            int NotImpl1();
            [PreserveSig]
            int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppDevice);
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
            int NotImpl6(); int NotImpl7(); int NotImpl8(); int NotImpl9(); int NotImpl10();
            int NotImpl11(); int NotImpl12();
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
        }
    }
}
