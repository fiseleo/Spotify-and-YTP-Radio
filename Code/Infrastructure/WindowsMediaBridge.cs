using System;
using System.Collections.Generic;
using System.Diagnostics;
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
  }
}
";

        private readonly object _procSync = new object();
        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);
        private Process _process;
        private bool _disposed;
        private bool _loggedYtDetected;
        private bool _loggedSpDetected;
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
                    var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(WorkerScript));
                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand {encoded}",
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
