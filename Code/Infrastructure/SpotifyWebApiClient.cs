using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SpotifyAndYTPRadio
{
    public sealed class SpotifyWebApiClient : IDisposable
    {
        public const string RedirectUri = "http://127.0.0.1:27915/callback";
        private const string ListenerPrefix = "http://127.0.0.1:27915/";
        private const string Scopes = "user-read-playback-state user-modify-playback-state user-read-currently-playing playlist-read-private playlist-read-collaborative";

        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        private readonly object _sync = new object();

        private string _clientId = string.Empty;
        private string _accessToken = string.Empty;
        private string _refreshToken = string.Empty;
        private DateTime _expiresUtc = DateTime.MinValue;
        private string _statusMessage = string.Empty;
        private bool _loginInProgress;

        public bool IsAuthenticated
        {
            get { lock (_sync) return !string.IsNullOrEmpty(_refreshToken) || (!string.IsNullOrEmpty(_accessToken) && DateTime.UtcNow < _expiresUtc); }
        }

        public bool IsLoginInProgress { get { lock (_sync) return _loginInProgress; } }
        public string StatusMessage { get { lock (_sync) return _statusMessage; } }

        public SpotifyWebApiClient()
        {
            LoadTokens();
        }

        public void SetClientId(string clientId)
        {
            lock (_sync)
            {
                _clientId = (clientId ?? string.Empty).Trim();
            }
        }

        public async Task<(bool Ok, string Message)> StartOAuthLoginAsync(string clientId)
        {
            var cid = (clientId ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cid))
            {
                return (false, "Spotify Client ID is empty. Configure it in Options -> Spotify & YTP Radio.");
            }

            lock (_sync)
            {
                if (_loginInProgress)
                    return (false, "Login already in progress.");
                _loginInProgress = true;
                _clientId = cid;
                _statusMessage = "Waiting for Spotify browser login...";
            }

            HttpListener listener = null;
            try
            {
                var verifier = RadioUrlHelper.GenerateCodeVerifier();
                var challenge = RadioUrlHelper.ComputeCodeChallenge(verifier);
                var state = Guid.NewGuid().ToString("N");

                listener = new HttpListener();
                listener.Prefixes.Add(ListenerPrefix);
                listener.Start();

                var authUrl =
                    "https://accounts.spotify.com/authorize" +
                    $"?response_type=code" +
                    $"&client_id={Uri.EscapeDataString(cid)}" +
                    $"&scope={Uri.EscapeDataString(Scopes)}" +
                    $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
                    $"&state={Uri.EscapeDataString(state)}" +
                    $"&code_challenge_method=S256" +
                    $"&code_challenge={Uri.EscapeDataString(challenge)}";

                Process.Start(new ProcessStartInfo { FileName = authUrl, UseShellExecute = true });

                var ctxTask = listener.GetContextAsync();
                var completed = await Task.WhenAny(ctxTask, Task.Delay(TimeSpan.FromMinutes(2))).ConfigureAwait(false);
                if (completed != ctxTask)
                {
                    SetStatus("Spotify login timed out.");
                    return (false, "Spotify login timed out.");
                }

                var ctx = await ctxTask.ConfigureAwait(false);
                var query = ctx.Request.Url?.Query ?? string.Empty;
                var code = ExtractQueryParam(query, "code");
                var error = ExtractQueryParam(query, "error");
                var returnedState = ExtractQueryParam(query, "state");

                var html = string.IsNullOrEmpty(error) && !string.IsNullOrEmpty(code)
                    ? "<html><body style='background:#121212;color:#1DB954;font-family:sans-serif;text-align:center;padding:48px'><h2>Spotify Connected!</h2><p>You can close this tab and return to Cities: Skylines II.</p></body></html>"
                    : $"<html><body style='background:#121212;color:#ff5555;font-family:sans-serif;text-align:center;padding:48px'><h2>Spotify Login Failed</h2><p>{WebUtility.HtmlEncode(error ?? "Missing code")}</p></body></html>";

                var htmlBytes = Encoding.UTF8.GetBytes(html);
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.ContentLength64 = htmlBytes.Length;
                await ctx.Response.OutputStream.WriteAsync(htmlBytes, 0, htmlBytes.Length).ConfigureAwait(false);
                ctx.Response.OutputStream.Close();

                if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code) || !string.Equals(returnedState, state, StringComparison.Ordinal))
                {
                    var msg = $"Spotify login cancelled or invalid ({error ?? "state mismatch"}).";
                    SetStatus(msg);
                    return (false, msg);
                }

                var tokenOk = await ExchangeCodeForTokenAsync(cid, code, verifier).ConfigureAwait(false);
                if (!tokenOk)
                {
                    SetStatus("Failed to exchange Spotify authorization code.");
                    return (false, "Failed to exchange Spotify authorization code.");
                }

                SetStatus("Spotify Web API connected!");
                return (true, "Spotify Web API connected!");
            }
            catch (Exception e)
            {
                var msg = $"Spotify login error: {e.Message}";
                SetStatus(msg);
                ModDiagnostics.Warn(msg);
                return (false, msg);
            }
            finally
            {
                try { listener?.Stop(); listener?.Close(); } catch { }
                lock (_sync) { _loginInProgress = false; }
            }
        }

        public void SignOut()
        {
            lock (_sync)
            {
                _accessToken = string.Empty;
                _refreshToken = string.Empty;
                _expiresUtc = DateTime.MinValue;
                _statusMessage = "Disconnected from Spotify Web API.";
            }
            try
            {
                if (File.Exists(RadioSettingsStorage.TokensFilePath))
                    File.Delete(RadioSettingsStorage.TokensFilePath);
            }
            catch
            {
            }
        }

        public async Task<NowPlayingState> GetPlaybackStateAsync()
        {
            if (!await EnsureAccessTokenAsync().ConfigureAwait(false))
                return null;

            try
            {
                using (var req = CreateAuthorizedRequest(HttpMethod.Get, "https://api.spotify.com/v1/me/player"))
                using (var resp = await _http.SendAsync(req).ConfigureAwait(false))
                {
                    if (resp.StatusCode == HttpStatusCode.NoContent)
                    {
                        return new NowPlayingState
                        {
                            Provider = StreamingProvider.Spotify,
                            SourceLabel = "Spotify Web API",
                            IsConnected = true,
                            IsPlaying = false
                        };
                    }
                    if (!resp.IsSuccessStatusCode)
                        return null;

                    var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return ParsePlaybackJson(json);
                }
            }
            catch
            {
                return null;
            }
        }

        public async Task<List<SpotifyPlaylistItem>> GetUserPlaylistsAsync(int limit = 30)
        {
            var result = new List<SpotifyPlaylistItem>();
            if (!await EnsureAccessTokenAsync().ConfigureAwait(false))
                return result;

            try
            {
                using (var req = CreateAuthorizedRequest(HttpMethod.Get, $"https://api.spotify.com/v1/me/playlists?limit={limit}"))
                using (var resp = await _http.SendAsync(req).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode)
                        return result;

                    var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return ParsePlaylistsJson(json);
                }
            }
            catch (Exception e)
            {
                ModDiagnostics.Warn($"GetUserPlaylistsAsync failed: {e.Message}");
                return result;
            }
        }

        public async Task<List<SpotifyDeviceItem>> GetDevicesAsync()
        {
            var result = new List<SpotifyDeviceItem>();
            if (!await EnsureAccessTokenAsync().ConfigureAwait(false))
                return result;

            try
            {
                using (var req = CreateAuthorizedRequest(HttpMethod.Get, "https://api.spotify.com/v1/me/player/devices"))
                using (var resp = await _http.SendAsync(req).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode)
                        return result;

                    var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return ParseDevicesJson(json);
                }
            }
            catch
            {
                return result;
            }
        }

        public async Task<bool> PlayAsync(string contextUri = null, string deviceId = null)
        {
            if (!await EnsureAccessTokenAsync().ConfigureAwait(false))
                return false;

            var url = "https://api.spotify.com/v1/me/player/play";
            if (!string.IsNullOrWhiteSpace(deviceId))
                url += $"?device_id={Uri.EscapeDataString(deviceId.Trim())}";

            var normalized = RadioUrlHelper.NormalizeSpotifyContextUri(contextUri);
            var bodyJson = !string.IsNullOrWhiteSpace(normalized)
                ? $"{{\"context_uri\":{SimpleJson.EscapeString(normalized)}}}"
                : "{}";

            return await SendPlayerCommandAsync(HttpMethod.Put, url, bodyJson).ConfigureAwait(false);
        }

        public async Task<bool> PauseAsync() =>
            await SendPlayerCommandAsync(HttpMethod.Put, "https://api.spotify.com/v1/me/player/pause", null).ConfigureAwait(false);

        public async Task<bool> NextTrackAsync() =>
            await SendPlayerCommandAsync(HttpMethod.Post, "https://api.spotify.com/v1/me/player/next", null).ConfigureAwait(false);

        public async Task<bool> PreviousTrackAsync() =>
            await SendPlayerCommandAsync(HttpMethod.Post, "https://api.spotify.com/v1/me/player/previous", null).ConfigureAwait(false);

        public async Task<bool> SetVolumeAsync(int percent)
        {
            var clamped = Math.Max(0, Math.Min(100, percent));
            return await SendPlayerCommandAsync(HttpMethod.Put, $"https://api.spotify.com/v1/me/player/volume?volume_percent={clamped}", null).ConfigureAwait(false);
        }

        private async Task<bool> SendPlayerCommandAsync(HttpMethod method, string url, string jsonBody)
        {
            if (!await EnsureAccessTokenAsync().ConfigureAwait(false))
                return false;

            try
            {
                using (var req = CreateAuthorizedRequest(method, url))
                {
                    if (jsonBody != null)
                        req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                    using (var resp = await _http.SendAsync(req).ConfigureAwait(false))
                    {
                        return resp.IsSuccessStatusCode;
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        private HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string url)
        {
            string token;
            lock (_sync) token = _accessToken;
            var req = new HttpRequestMessage(method, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return req;
        }

        private async Task<bool> ExchangeCodeForTokenAsync(string clientId, string code, string verifier)
        {
            var content = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("client_id", clientId),
                new KeyValuePair<string, string>("grant_type", "authorization_code"),
                new KeyValuePair<string, string>("code", code),
                new KeyValuePair<string, string>("redirect_uri", RedirectUri),
                new KeyValuePair<string, string>("code_verifier", verifier)
            });

            using (var resp = await _http.PostAsync("https://accounts.spotify.com/api/token", content).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode)
                    return false;

                var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                return ApplyTokenResponse(clientId, json);
            }
        }

        private async Task<bool> EnsureAccessTokenAsync()
        {
            string cid;
            string refresh;
            lock (_sync)
            {
                if (!string.IsNullOrEmpty(_accessToken) && DateTime.UtcNow.AddSeconds(30) < _expiresUtc)
                    return true;
                cid = _clientId;
                refresh = _refreshToken;
            }

            if (string.IsNullOrEmpty(cid) || string.IsNullOrEmpty(refresh))
                return false;

            try
            {
                var content = new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("client_id", cid),
                    new KeyValuePair<string, string>("grant_type", "refresh_token"),
                    new KeyValuePair<string, string>("refresh_token", refresh)
                });
                using (var resp = await _http.PostAsync("https://accounts.spotify.com/api/token", content).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode)
                        return false;
                    var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return ApplyTokenResponse(cid, json);
                }
            }
            catch
            {
                return false;
            }
        }

        private bool ApplyTokenResponse(string clientId, string json)
        {
            var root = SimpleJson.AsObject(SimpleJson.Parse(json));
            if (root == null) return false;
            var access = SimpleJson.GetString(root, "access_token");
            if (string.IsNullOrEmpty(access)) return false;
            var refresh = SimpleJson.GetString(root, "refresh_token");
            var expiresIn = SimpleJson.GetInt(root, "expires_in", 3600);

            lock (_sync)
            {
                _clientId = clientId;
                _accessToken = access;
                if (!string.IsNullOrEmpty(refresh))
                    _refreshToken = refresh;
                _expiresUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn));
            }
            SaveTokens();
            return true;
        }

        private void SaveTokens()
        {
            try
            {
                Directory.CreateDirectory(RadioSettingsStorage.DataDirectory);
                string json;
                lock (_sync)
                {
                    json = "{" +
                           $"\"client_id\":{SimpleJson.EscapeString(_clientId)}," +
                           $"\"access_token\":{SimpleJson.EscapeString(_accessToken)}," +
                           $"\"refresh_token\":{SimpleJson.EscapeString(_refreshToken)}," +
                           $"\"expires_ticks\":{_expiresUtc.Ticks}" +
                           "}";
                }
                File.WriteAllText(RadioSettingsStorage.TokensFilePath, json);
            }
            catch
            {
            }
        }

        private void LoadTokens()
        {
            try
            {
                if (!File.Exists(RadioSettingsStorage.TokensFilePath))
                    return;
                var json = File.ReadAllText(RadioSettingsStorage.TokensFilePath);
                var root = SimpleJson.AsObject(SimpleJson.Parse(json));
                if (root == null) return;
                lock (_sync)
                {
                    _clientId = SimpleJson.GetString(root, "client_id");
                    _accessToken = SimpleJson.GetString(root, "access_token");
                    _refreshToken = SimpleJson.GetString(root, "refresh_token");
                    var ticks = SimpleJson.GetLong(root, "expires_ticks");
                    _expiresUtc = ticks > 0 ? new DateTime(ticks, DateTimeKind.Utc) : DateTime.MinValue;
                }
            }
            catch
            {
            }
        }

        public static NowPlayingState ParsePlaybackJson(string json)
        {
            var root = SimpleJson.AsObject(SimpleJson.Parse(json));
            if (root == null) return null;

            var state = new NowPlayingState
            {
                Provider = StreamingProvider.Spotify,
                SourceLabel = "Spotify Web API",
                IsConnected = true,
                IsPlaying = SimpleJson.GetBool(root, "is_playing"),
                ProgressMs = SimpleJson.GetLong(root, "progress_ms")
            };

            var device = SimpleJson.GetObject(root, "device");
            if (device != null)
            {
                state.DeviceName = SimpleJson.GetString(device, "name");
                state.VolumePercent = SimpleJson.GetInt(device, "volume_percent", 80);
            }

            var item = SimpleJson.GetObject(root, "item");
            if (item != null)
            {
                state.Title = SimpleJson.GetString(item, "name");
                state.DurationMs = SimpleJson.GetLong(item, "duration_ms");

                var artists = SimpleJson.GetArray(item, "artists");
                if (artists != null && artists.Count > 0)
                {
                    var names = new List<string>();
                    for (var i = 0; i < artists.Count; i++)
                    {
                        var ao = SimpleJson.AsObject(artists[i]);
                        var nm = SimpleJson.GetString(ao, "name");
                        if (!string.IsNullOrEmpty(nm)) names.Add(nm);
                    }
                    state.Artist = string.Join(", ", names);
                }

                var album = SimpleJson.GetObject(item, "album");
                if (album != null)
                {
                    state.Album = SimpleJson.GetString(album, "name");
                    var images = SimpleJson.GetArray(album, "images");
                    if (images != null && images.Count > 0)
                    {
                        var imgObj = SimpleJson.AsObject(images[0]);
                        state.AlbumArtUrl = SimpleJson.GetString(imgObj, "url");
                    }
                }
            }

            return state;
        }

        public static List<SpotifyPlaylistItem> ParsePlaylistsJson(string json)
        {
            var list = new List<SpotifyPlaylistItem>();
            var root = SimpleJson.AsObject(SimpleJson.Parse(json));
            var items = SimpleJson.GetArray(root, "items");
            if (items == null) return list;

            for (var i = 0; i < items.Count; i++)
            {
                var obj = SimpleJson.AsObject(items[i]);
                if (obj == null) continue;
                var tracks = SimpleJson.GetObject(obj, "tracks");
                var owner = SimpleJson.GetObject(obj, "owner");
                var images = SimpleJson.GetArray(obj, "images");
                var imageUrl = images != null && images.Count > 0 ? SimpleJson.GetString(SimpleJson.AsObject(images[0]), "url") : string.Empty;

                list.Add(new SpotifyPlaylistItem
                {
                    Id = SimpleJson.GetString(obj, "id"),
                    Name = SimpleJson.GetString(obj, "name"),
                    Uri = SimpleJson.GetString(obj, "uri"),
                    TrackCount = SimpleJson.GetInt(tracks, "total"),
                    Owner = SimpleJson.GetString(owner, "display_name"),
                    ImageUrl = imageUrl
                });
            }
            return list;
        }

        public static List<SpotifyDeviceItem> ParseDevicesJson(string json)
        {
            var list = new List<SpotifyDeviceItem>();
            var root = SimpleJson.AsObject(SimpleJson.Parse(json));
            var devices = SimpleJson.GetArray(root, "devices");
            if (devices == null) return list;

            for (var i = 0; i < devices.Count; i++)
            {
                var obj = SimpleJson.AsObject(devices[i]);
                if (obj == null) continue;
                list.Add(new SpotifyDeviceItem
                {
                    Id = SimpleJson.GetString(obj, "id"),
                    Name = SimpleJson.GetString(obj, "name"),
                    Type = SimpleJson.GetString(obj, "type"),
                    IsActive = SimpleJson.GetBool(obj, "is_active"),
                    VolumePercent = SimpleJson.GetInt(obj, "volume_percent", 80)
                });
            }
            return list;
        }

        private void SetStatus(string msg)
        {
            lock (_sync) _statusMessage = msg ?? string.Empty;
        }

        private static string ExtractQueryParam(string query, string key)
        {
            if (string.IsNullOrEmpty(query)) return null;
            var q = query.TrimStart('?');
            var parts = q.Split('&');
            for (var i = 0; i < parts.Length; i++)
            {
                var kv = parts[i].Split('=');
                if (kv.Length == 2 && string.Equals(kv[0], key, StringComparison.OrdinalIgnoreCase))
                    return Uri.UnescapeDataString(kv[1]);
            }
            return null;
        }

        public void Dispose()
        {
            _http?.Dispose();
        }
    }
}
