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
        private readonly object _procSync = new object();
        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);
        private Process _process;
        private string _modRoot;
        private bool _disposed;
        private bool _loggedYtDetected;
        private bool _loggedSpDetected;
        private bool _loggedVolApplied;
        private DateTime _nextWarnUtc = DateTime.MinValue;

        private readonly object _stateSync = new object();
        private NowPlayingState _spotifyLocal = new NowPlayingState { Provider = StreamingProvider.Spotify, SourceLabel = "Spotify App" };
        private NowPlayingState _ytLocal = new NowPlayingState { Provider = StreamingProvider.YouTubePremium, SourceLabel = "YouTube Premium" };

        public WindowsMediaBridge(string modRoot = null)
        {
            _modRoot = modRoot;
        }

        public void SetModRoot(string modRoot)
        {
            if (!string.IsNullOrWhiteSpace(modRoot))
            {
                _modRoot = modRoot;
            }
        }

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

        private string ResolveWorkerScriptPath()
        {
            if (!string.IsNullOrWhiteSpace(_modRoot))
            {
                var p = Path.Combine(_modRoot, "Scripts", "syr_media_worker.ps1");
                if (File.Exists(p)) return p;
            }

            try
            {
                var asmDir = Path.GetDirectoryName(typeof(WindowsMediaBridge).Assembly.Location);
                if (!string.IsNullOrWhiteSpace(asmDir))
                {
                    var p = Path.Combine(asmDir, "Scripts", "syr_media_worker.ps1");
                    if (File.Exists(p)) return p;
                }
            }
            catch
            {
            }

            return null;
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
                    var scriptPath = ResolveWorkerScriptPath();
                    if (string.IsNullOrWhiteSpace(scriptPath))
                    {
                        WarnRateLimited("WindowsMediaBridge worker script Scripts/syr_media_worker.ps1 not found.");
                        return;
                    }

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
                        ModDiagnostics.Info($"WindowsMediaBridge worker started: {scriptPath}");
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
