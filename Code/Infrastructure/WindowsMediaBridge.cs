using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SpotifyAndYTPRadio
{
    public sealed class WindowsMediaBridge : IDisposable
    {
        private const string WorkerScript = @"
$ErrorActionPreference = 'SilentlyContinue'
$ProgressPreference = 'SilentlyContinue'
[Console]::InputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName System.Runtime.WindowsRuntime
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

public static class SyrWasapi {
    private const int DeviceStateActive = 1;
    private const int ClsCtxAll = 23;
    private static readonly string[] BrowserNames = new string[] {
        ""msedge"", ""chrome"", ""brave"", ""firefox"", ""opera"", ""vivaldi"", ""arc"", ""zen"", ""floorp"", ""waterfox""
    };

    private struct SavedState {
        public float Volume;
        public bool Muted;
    }

    private static readonly Dictionary<int, SavedState> Saved = new Dictionary<int, SavedState>();
    private static readonly object Sync = new object();

    public static int SetVolume(string kind, float level, bool muted) {
        if (string.IsNullOrEmpty(kind)) return 0;
        float clamped = Math.Max(0f, Math.Min(1f, level));
        int matched = 0;
        try {
            EnumerateSessions(delegate(int pid, string procName, ISimpleAudioVolume vol) {
                if (!Matches(procName, kind)) return;
                lock (Sync) {
                    if (!Saved.ContainsKey(pid)) {
                        float origVol;
                        bool origMute;
                        vol.GetMasterVolume(out origVol);
                        vol.GetMute(out origMute);
                        SavedState st;
                        st.Volume = Math.Max(0f, Math.Min(1f, origVol));
                        st.Muted = origMute;
                        Saved[pid] = st;
                    }
                }
                Guid g = Guid.Empty;
                vol.SetMasterVolume(clamped, ref g);
                vol.SetMute(muted, ref g);
                matched++;
            });
        } catch {
        }
        return matched;
    }

    public static void RestoreAll() {
        try {
            Dictionary<int, SavedState> copy;
            lock (Sync) {
                if (Saved.Count == 0) return;
                copy = new Dictionary<int, SavedState>(Saved);
                Saved.Clear();
            }
            EnumerateSessions(delegate(int pid, string procName, ISimpleAudioVolume vol) {
                SavedState st;
                if (!copy.TryGetValue(pid, out st)) return;
                Guid g = Guid.Empty;
                vol.SetMasterVolume(Math.Max(0f, Math.Min(1f, st.Volume)), ref g);
                vol.SetMute(st.Muted, ref g);
            });
        } catch {
        }
    }

    private static bool Matches(string procName, string kind) {
        if (string.IsNullOrEmpty(procName)) return false;
        if (kind == ""sp"") {
            return procName.IndexOf(""spotify"", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        if (kind == ""yt"") {
            for (int i = 0; i < BrowserNames.Length; i++) {
                if (procName.IndexOf(BrowserNames[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
        }
        return false;
    }

    private delegate void SessionCallback(int pid, string procName, ISimpleAudioVolume vol);

    private static void EnumerateSessions(SessionCallback callback) {
        IMMDeviceEnumerator enumerator = null;
        IMMDeviceCollection collection = null;
        try {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            enumerator.EnumAudioEndpoints(0, DeviceStateActive, out collection);
            if (collection != null) {
                int devCount;
                collection.GetCount(out devCount);
                for (int d = 0; d < devCount; d++) {
                    IMMDevice device = null;
                    try {
                        collection.Item(d, out device);
                        if (device != null) EnumerateDevice(device, callback);
                    } finally {
                        if (device != null) Marshal.ReleaseComObject(device);
                    }
                }
                return;
            }
            IMMDevice defDev = null;
            try {
                enumerator.GetDefaultAudioEndpoint(0, 1, out defDev);
                if (defDev != null) EnumerateDevice(defDev, callback);
            } finally {
                if (defDev != null) Marshal.ReleaseComObject(defDev);
            }
        } finally {
            if (collection != null) Marshal.ReleaseComObject(collection);
            if (enumerator != null) Marshal.ReleaseComObject(enumerator);
        }
    }

    private static void EnumerateDevice(IMMDevice device, SessionCallback callback) {
        IAudioSessionManager2 mgr = null;
        IAudioSessionEnumerator sessEnum = null;
        try {
            Guid iid = typeof(IAudioSessionManager2).GUID;
            object obj;
            device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out obj);
            mgr = obj as IAudioSessionManager2;
            if (mgr == null) return;
            mgr.GetSessionEnumerator(out sessEnum);
            if (sessEnum == null) return;
            int count;
            sessEnum.GetCount(out count);
            for (int i = 0; i < count; i++) {
                IAudioSessionControl ctl = null;
                try {
                    sessEnum.GetSession(i, out ctl);
                    IAudioSessionControl2 ctl2 = ctl as IAudioSessionControl2;
                    ISimpleAudioVolume vol = ctl as ISimpleAudioVolume;
                    if (ctl2 != null && vol != null) {
                        int pid;
                        if (ctl2.GetProcessId(out pid) == 0 && pid > 0) {
                            string pname;
                            try {
                                using (Process p = Process.GetProcessById(pid)) {
                                    pname = p.ProcessName;
                                }
                            } catch {
                                continue;
                            }
                            callback(pid, pname, vol);
                        }
                    }
                } finally {
                    if (ctl != null) Marshal.ReleaseComObject(ctl);
                }
            }
        } finally {
            if (sessEnum != null) Marshal.ReleaseComObject(sessEnum);
            if (mgr != null) Marshal.ReleaseComObject(mgr);
        }
    }

    [ComImport, Guid(""BCDE0395-E52F-467C-8E3D-C4579291692E"")]
    private class MMDeviceEnumerator { }

    [Guid(""A95664D2-9614-4F35-A746-DE8DB63617E6""), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
    }

    [Guid(""0BD7A1BE-7A1A-44DB-8397-CC5392387B5E""), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection {
        [PreserveSig] int GetCount(out int pcDevices);
        [PreserveSig] int Item(int nDevice, out IMMDevice ppDevice);
    }

    [Guid(""D666063F-1587-4E43-81F1-B948E807363F""), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice {
        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [Guid(""77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F""), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2 {
        int NotImpl1(); int NotImpl2();
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
    }

    [Guid(""E2F5BB11-0570-40CA-ACDD-3AA01277DEE8""), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator {
        [PreserveSig] int GetCount(out int SessionCount);
        [PreserveSig] int GetSession(int SessionCount, out IAudioSessionControl Session);
    }

    [Guid(""F4B1A599-7266-4319-A8CA-E70ACB11E8CD""), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl { }

    [Guid(""bfb7ff88-7239-4fc9-8fa2-07c950be9c6d""), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2 {
        int NotImpl1(); int NotImpl2(); int NotImpl3(); int NotImpl4(); int NotImpl5();
        int NotImpl6(); int NotImpl7(); int NotImpl8(); int NotImpl9();
        int NotImpl10(); int NotImpl11();
        [PreserveSig] int GetProcessId(out int pRetVal);
    }

    [Guid(""87CE5498-68D6-44E5-9215-6DA47EF883D8""), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume {
        [PreserveSig] int SetMasterVolume(float fLevel, ref Guid EventContext);
        [PreserveSig] int GetMasterVolume(out float pfLevel);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid EventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }
}
'@
$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Await-RT($op, $type) {
  $t = $asTaskGeneric.MakeGenericMethod($type).Invoke($null, @($op))
  $t.Wait(2000) | Out-Null
  if ($t.IsCompleted) { return $t.Result }
  return $null
}
function Await-Bool($op) {
  $t = $asTaskGeneric.MakeGenericMethod([bool]).Invoke($null, @($op))
  $t.Wait(2000) | Out-Null
  return $true
}
$null = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media.Control, ContentType=WindowsRuntime]
$null = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties, Windows.Media.Control, ContentType=WindowsRuntime]
$null = [Windows.Storage.Streams.IRandomAccessStreamWithContentType, Windows.Storage.Streams, ContentType=WindowsRuntime]
$null = [Windows.Storage.Streams.IInputStream, Windows.Storage.Streams, ContentType=WindowsRuntime]
$asStreamForRead = [System.IO.WindowsRuntimeStreamExtensions].GetMethod('AsStreamForRead', [type[]]@([Windows.Storage.Streams.IInputStream]))
$mgr = Await-RT ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]::RequestAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager])
$script:thumbKeySp = ''
$script:thumbDataSp = ''
$script:thumbKeyYt = ''
$script:thumbDataYt = ''
function Esc($s) {
  if ($null -eq $s) { return '' }
  $sb = New-Object System.Text.StringBuilder
  for ($i = 0; $i -lt $s.Length; $i++) {
    $c = [int][char]$s[$i]
    if ($c -eq 92) { [void]$sb.Append('\\') }
    elseif ($c -eq 34) { [void]$sb.Append('\""') }
    elseif ($c -lt 32) { [void]$sb.Append(' ') }
    elseif ($c -gt 126) { [void]$sb.AppendFormat('\u{0:x4}', $c) }
    else { [void]$sb.Append($s[$i]) }
  }
  return $sb.ToString()
}
function Get-ThumbDataUri($kind, $props, $sig) {
  if ($null -eq $props -or $null -eq $props.Thumbnail -or $null -eq $asStreamForRead) { return '' }
  if ($kind -eq 'sp' -and $sig -eq $script:thumbKeySp) { return $script:thumbDataSp }
  if ($kind -eq 'yt' -and $sig -eq $script:thumbKeyYt) { return $script:thumbDataYt }
  $dataUri = ''
  try {
    $rtStream = Await-RT ($props.Thumbnail.OpenReadAsync()) ([Windows.Storage.Streams.IRandomAccessStreamWithContentType])
    if ($null -ne $rtStream) {
      $netStream = $asStreamForRead.Invoke($null, @($rtStream))
      $ms = New-Object System.IO.MemoryStream
      $netStream.CopyTo($ms)
      if ($ms.Length -gt 0) {
        $ms.Position = 0
        $img = [System.Drawing.Image]::FromStream($ms)
        $w = $img.Width
        $h = $img.Height
        if ($w -gt 0 -and $h -gt 0) {
          $side = [Math]::Min($w, $h)
          $sx = [int](($w - $side) / 2)
          $sy = [int](($h - $side) / 2)
          $bmp = New-Object System.Drawing.Bitmap(160, 160)
          $g = [System.Drawing.Graphics]::FromImage($bmp)
          $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
          $srcRect = New-Object System.Drawing.Rectangle($sx, $sy, $side, $side)
          $dstRect = New-Object System.Drawing.Rectangle(0, 0, 160, 160)
          $g.DrawImage($img, $dstRect, $srcRect, [System.Drawing.GraphicsUnit]::Pixel)
          $outMs = New-Object System.IO.MemoryStream
          $bmp.Save($outMs, [System.Drawing.Imaging.ImageFormat]::Jpeg)
          $dataUri = 'data:image/jpeg;base64,' + [Convert]::ToBase64String($outMs.ToArray())
          $outMs.Dispose(); $g.Dispose(); $bmp.Dispose()
        }
        $img.Dispose()
      }
      $ms.Dispose(); $netStream.Dispose()
    }
  } catch { $dataUri = '' }
  if ($kind -eq 'sp') { $script:thumbKeySp = $sig; $script:thumbDataSp = $dataUri }
  else { $script:thumbKeyYt = $sig; $script:thumbDataYt = $dataUri }
  return $dataUri
}
function Is-Playing($s) {
  $pb = $s.GetPlaybackInfo()
  return ($pb -ne $null -and [string]$pb.PlaybackStatus -eq 'Playing')
}
function Get-Props($s) {
  return Await-RT ($s.TryGetMediaPropertiesAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties])
}
function Find-Session($kind) {
  if ($null -eq $mgr) { return $null }
  $sessions = @($mgr.GetSessions())
  if ($kind -eq 'sp') {
    $firstSp = $null
    foreach ($s in $sessions) {
      $id = [string]$s.SourceAppUserModelId
      if ($id -match 'Spotify') {
        if (Is-Playing $s) { return $s }
        if ($null -eq $firstSp) { $firstSp = $s }
      }
    }
    return $firstSp
  }
  if ($kind -eq 'yt') {
    $browserPattern = 'msedge|chrome|brave|firefox|opera|vivaldi|arc|zen|floorp|waterfox|youtube|music'
    $browserWithTitle = $null
    $otherPlayingWithTitle = $null
    $firstBrowser = $null
    foreach ($s in $sessions) {
      $id = [string]$s.SourceAppUserModelId
      if ($id -match 'Spotify') { continue }
      $isBrowser = ($id -match $browserPattern)
      $playing = Is-Playing $s
      if ($isBrowser -and $playing) { return $s }
      if ($isBrowser -and $null -eq $firstBrowser) { $firstBrowser = $s }
      $props = Get-Props $s
      $hasTitle = ($props -ne $null -and -not [string]::IsNullOrWhiteSpace($props.Title))
      if ($isBrowser -and $hasTitle -and $null -eq $browserWithTitle) { $browserWithTitle = $s }
      if (-not $isBrowser -and $playing -and $hasTitle -and $null -eq $otherPlayingWithTitle) { $otherPlayingWithTitle = $s }
    }
    if ($null -ne $browserWithTitle) { return $browserWithTitle }
    if ($null -ne $otherPlayingWithTitle) { return $otherPlayingWithTitle }
    return $firstBrowser
  }
  return $null
}
function Read-SessionJson($kind, $s) {
  if ($null -eq $s) { return '{""active"":false,""playing"":false,""title"":"""",""artist"":"""",""album"":"""",""appId"":"""",""art"":""""}' }
  $playing = Is-Playing $s
  $props = Get-Props $s
  $rawTitle = if ($props) { [string]$props.Title } else { '' }
  $rawArtist = if ($props) { [string]$props.Artist } else { '' }
  $rawAlbum = if ($props) { [string]$props.AlbumTitle } else { '' }
  $sig = $rawTitle + '|' + $rawArtist + '|' + $rawAlbum
  $art = Get-ThumbDataUri $kind $props $sig
  $title = Esc $rawTitle
  $artist = Esc $rawArtist
  $album = Esc $rawAlbum
  $app = Esc ([string]$s.SourceAppUserModelId)
  return '{""active"":true,""playing"":' + ($playing.ToString().ToLower()) + ',""title"":""' + $title + '"",""artist"":""' + $artist + '"",""album"":""' + $album + '"",""appId"":""' + $app + '"",""art"":""' + $art + '""}'
}
while ($true) {
  $line = [Console]::In.ReadLine()
  if ($null -eq $line -or $line -eq 'QUIT') { break }
  if ($line -eq 'POLL') {
    $sp = Read-SessionJson 'sp' (Find-Session 'sp')
    $yt = Read-SessionJson 'yt' (Find-Session 'yt')
    [Console]::Out.WriteLine('{""sp"":' + $sp + ',""yt"":' + $yt + '}')
    [Console]::Out.Flush()
  } elseif ($line.StartsWith('CMD|')) {
    $parts = $line.Split('|')
    if ($parts.Length -ge 3) {
      $s = Find-Session $parts[1]
      if ($null -ne $s) {
        switch ($parts[2]) {
          'play'  { Await-Bool ($s.TryPlayAsync()) | Out-Null }
          'pause' { Await-Bool ($s.TryPauseAsync()) | Out-Null }
          'next'  { Await-Bool ($s.TrySkipNextAsync()) | Out-Null }
          'prev'  { Await-Bool ($s.TrySkipPreviousAsync()) | Out-Null }
        }
      }
    }
    [Console]::Out.WriteLine('OK')
    [Console]::Out.Flush()
  } elseif ($line.StartsWith('VOL|')) {
    $parts = $line.Split('|')
    $n = 0
    if ($parts.Length -ge 4) {
      $kind = $parts[1]
      $lvl = [Math]::Max(0.0, [Math]::Min(1.0, ([double]$parts[2]) / 100.0))
      $mut = ($parts[3] -eq '1')
      $n = [SyrWasapi]::SetVolume($kind, [float]$lvl, $mut)
    }
    [Console]::Out.WriteLine('OK|' + $n)
    [Console]::Out.Flush()
  } elseif ($line -eq 'RESTORE') {
    [SyrWasapi]::RestoreAll()
    [Console]::Out.WriteLine('OK')
    [Console]::Out.Flush()
  }
}
[SyrWasapi]::RestoreAll()
";

        private readonly object _procSync = new object();
        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);
        private Process _process;
        private string _workerScriptPath;
        private bool _disposed;
        private bool _loggedYtDetected;
        private bool _loggedSpDetected;
        private bool _loggedVolApplied;
        private DateTime _nextWarnUtc = DateTime.MinValue;

        private readonly object _stateSync = new object();
        private NowPlayingState _spotifyLocal = new NowPlayingState { Provider = StreamingProvider.Spotify, SourceLabel = "Spotify App" };
        private NowPlayingState _ytLocal = new NowPlayingState { Provider = StreamingProvider.YouTubePremium, SourceLabel = "YouTube Premium" };

        public NowPlayingState GetSpotifyLocalState()
        {
            lock (_stateSync) return _spotifyLocal;
        }

        public NowPlayingState GetYouTubeLocalState()
        {
            lock (_stateSync) return _ytLocal;
        }

        public async Task PollAsync()
        {
            if (_disposed) return;
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                EnsureWorkerRunning();
                if (_process == null || _process.HasExited) return;

                await _process.StandardInput.WriteLineAsync("POLL").ConfigureAwait(false);
                await _process.StandardInput.FlushAsync().ConfigureAwait(false);
                var line = await _process.StandardOutput.ReadLineAsync().ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(line)) return;

                ParsePollJson(line);
            }
            catch (Exception e)
            {
                WarnRateLimited($"WindowsMediaBridge poll failed: {e.Message}");
                KillWorker();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        public async Task SendCommandAsync(StreamingProvider provider, string command)
        {
            if (_disposed || provider == StreamingProvider.None) return;
            var kind = provider == StreamingProvider.Spotify ? "sp" : "yt";

            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                EnsureWorkerRunning();
                if (_process == null || _process.HasExited) return;

                await _process.StandardInput.WriteLineAsync($"CMD|{kind}|{command}").ConfigureAwait(false);
                await _process.StandardInput.FlushAsync().ConfigureAwait(false);
                _ = await _process.StandardOutput.ReadLineAsync().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                WarnRateLimited($"WindowsMediaBridge command '{command}' failed: {e.Message}");
                KillWorker();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        public async Task<int> SetVolumeAsync(StreamingProvider provider, float volume, bool muted, bool restoreFirst = false)
        {
            if (_disposed || provider == StreamingProvider.None) return 0;
            var kind = provider == StreamingProvider.Spotify ? "sp" : "yt";
            var pct = Math.Max(0, Math.Min(100, (int)Math.Round(volume * 100f)));
            var muteFlag = muted ? 1 : 0;

            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                EnsureWorkerRunning();
                if (_process == null || _process.HasExited) return 0;

                if (restoreFirst)
                {
                    await _process.StandardInput.WriteLineAsync("RESTORE").ConfigureAwait(false);
                    await _process.StandardInput.FlushAsync().ConfigureAwait(false);
                    _ = await _process.StandardOutput.ReadLineAsync().ConfigureAwait(false);
                }

                await _process.StandardInput.WriteLineAsync($"VOL|{kind}|{pct}|{muteFlag}").ConfigureAwait(false);
                await _process.StandardInput.FlushAsync().ConfigureAwait(false);
                var reply = await _process.StandardOutput.ReadLineAsync().ConfigureAwait(false);
                var matched = 0;
                if (!string.IsNullOrEmpty(reply) && reply.StartsWith("OK|", StringComparison.Ordinal))
                {
                    int.TryParse(reply.Substring(3), NumberStyles.Integer, CultureInfo.InvariantCulture, out matched);
                }

                if (matched > 0 && !_loggedVolApplied)
                {
                    _loggedVolApplied = true;
                    ModDiagnostics.Info($"Out-of-process WASAPI applied volume={pct}% muted={muted} to {matched} session(s) for {provider}.");
                }
                return matched;
            }
            catch (Exception e)
            {
                WarnRateLimited($"WindowsMediaBridge SetVolumeAsync failed: {e.Message}");
                KillWorker();
                return 0;
            }
            finally
            {
                _ioLock.Release();
            }
        }

        public async Task RestoreVolumeAsync()
        {
            if (_disposed) return;
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_process == null || _process.HasExited) return;

                await _process.StandardInput.WriteLineAsync("RESTORE").ConfigureAwait(false);
                await _process.StandardInput.FlushAsync().ConfigureAwait(false);
                _ = await _process.StandardOutput.ReadLineAsync().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                WarnRateLimited($"WindowsMediaBridge RestoreVolumeAsync failed: {e.Message}");
                KillWorker();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private void ParsePollJson(string json)
        {
            var root = SimpleJson.AsObject(SimpleJson.Parse(json));
            if (root == null)
            {
                WarnRateLimited($"WindowsMediaBridge received invalid JSON payload (len={json?.Length ?? 0}).");
                return;
            }

            var sp = SimpleJson.GetObject(root, "sp");
            var yt = SimpleJson.GetObject(root, "yt");
            var spState = ToState(sp, StreamingProvider.Spotify, "Spotify App");
            var ytState = ToState(yt, StreamingProvider.YouTubePremium, "YouTube Premium");

            if (!_loggedSpDetected && spState.IsConnected)
            {
                _loggedSpDetected = true;
                ModDiagnostics.Info($"Detected Spotify GSMTC session: app='{spState.DeviceName}', playing={spState.IsPlaying}, title='{spState.Title}'");
            }
            if (!_loggedYtDetected && ytState.IsConnected)
            {
                _loggedYtDetected = true;
                ModDiagnostics.Info($"Detected YouTube GSMTC session: app='{ytState.DeviceName}', playing={ytState.IsPlaying}, title='{ytState.Title}'");
            }

            lock (_stateSync)
            {
                _spotifyLocal = spState;
                _ytLocal = ytState;
            }
        }

        private void WarnRateLimited(string message)
        {
            var now = DateTime.UtcNow;
            if (now < _nextWarnUtc) return;
            _nextWarnUtc = now.AddSeconds(30);
            ModDiagnostics.Warn(message);
        }

        private static NowPlayingState ToState(Dictionary<string, object> obj, StreamingProvider provider, string label)
        {
            if (obj == null)
            {
                return new NowPlayingState { Provider = provider, SourceLabel = label };
            }

            return new NowPlayingState
            {
                Provider = provider,
                SourceLabel = label,
                IsConnected = SimpleJson.GetBool(obj, "active"),
                IsPlaying = SimpleJson.GetBool(obj, "playing"),
                Title = SimpleJson.GetString(obj, "title"),
                Artist = SimpleJson.GetString(obj, "artist"),
                Album = SimpleJson.GetString(obj, "album"),
                AlbumArtUrl = SimpleJson.GetString(obj, "art"),
                DeviceName = SimpleJson.GetString(obj, "appId")
            };
        }

        private void EnsureWorkerRunning()
        {
            lock (_procSync)
            {
                if (_process != null && !_process.HasExited)
                    return;

                try
                {
                    var scriptPath = Path.Combine(Path.GetTempPath(), "syr_media_worker.ps1");
                    File.WriteAllText(scriptPath, WorkerScript, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                    _workerScriptPath = scriptPath;

                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                        UseShellExecute = false,
                        RedirectStandardInput = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true,
                        StandardOutputEncoding = Encoding.UTF8
                    };
                    _process = Process.Start(psi);
                    if (_process != null)
                    {
                        _process.ErrorDataReceived += (_, __) => { };
                        _process.BeginErrorReadLine();
                        ModDiagnostics.Info("WindowsMediaBridge worker started.");
                    }
                }
                catch (Exception e)
                {
                    ModDiagnostics.Warn($"Failed to start WindowsMediaBridge worker: {e.Message}");
                    _process = null;
                }
            }
        }

        private void KillWorker()
        {
            lock (_procSync)
            {
                try
                {
                    if (_process != null)
                    {
                        if (!_process.HasExited)
                        {
                            try { _process.StandardInput.WriteLine("QUIT"); } catch { }
                            if (!_process.WaitForExit(500))
                                _process.Kill();
                        }
                        _process.Dispose();
                    }
                }
                catch
                {
                }
                finally
                {
                    _process = null;
                }
            }
        }

        public void Dispose()
        {
            _disposed = true;
            KillWorker();
            _ioLock?.Dispose();
        }
    }
}
