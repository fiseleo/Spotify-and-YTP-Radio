using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SpotifyAndYTPRadio
{
    public enum StreamingProvider
    {
        None = 0,
        Spotify = 1,
        YouTubePremium = 2
    }

    public sealed class NowPlayingState
    {
        public StreamingProvider Provider { get; set; } = StreamingProvider.None;
        public string SourceLabel { get; set; } = string.Empty;
        public bool IsConnected { get; set; }
        public bool IsPlaying { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Artist { get; set; } = string.Empty;
        public string Album { get; set; } = string.Empty;
        public string AlbumArtUrl { get; set; } = string.Empty;
        public long ProgressMs { get; set; }
        public long DurationMs { get; set; }
        public string DeviceName { get; set; } = string.Empty;
        public int VolumePercent { get; set; } = 80;
    }

    public sealed class SpotifyPlaylistItem
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Uri { get; set; } = string.Empty;
        public int TrackCount { get; set; }
        public string ImageUrl { get; set; } = string.Empty;
        public string Owner { get; set; } = string.Empty;
    }

    public sealed class SpotifyDeviceItem
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public int VolumePercent { get; set; } = 80;
    }

    public static class RadioUrlHelper
    {
        public static string NormalizeSpotifyContextUri(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return string.Empty;

            var trimmed = input.Trim();
            if (trimmed.StartsWith("spotify:", StringComparison.OrdinalIgnoreCase))
                return trimmed;

            if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
                uri.Host.IndexOf("open.spotify.com", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var segments = uri.AbsolutePath.Trim('/').Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                // Strip optional locale prefix like /intl-zh/playlist/...
                var idx = 0;
                if (segments.Length >= 3 && segments[0].StartsWith("intl-", StringComparison.OrdinalIgnoreCase))
                {
                    idx = 1;
                }
                if (segments.Length >= idx + 2)
                {
                    var kind = segments[idx].ToLowerInvariant();
                    var id = segments[idx + 1];
                    if ((kind == "playlist" || kind == "album" || kind == "artist" || kind == "show") &&
                        !string.IsNullOrWhiteSpace(id))
                    {
                        return $"spotify:{kind}:{id}";
                    }
                }
            }

            return string.Empty;
        }

        public static string ToSpotifyWebUrl(string uriOrUrl)
        {
            if (string.IsNullOrWhiteSpace(uriOrUrl))
                return "https://open.spotify.com/";

            var trimmed = uriOrUrl.Trim();
            if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                return trimmed;

            if (trimmed.StartsWith("spotify:", StringComparison.OrdinalIgnoreCase))
            {
                var parts = trimmed.Split(':');
                if (parts.Length >= 3)
                {
                    return $"https://open.spotify.com/{parts[1]}/{parts[2]}";
                }
            }

            return "https://open.spotify.com/";
        }

        public static bool IsSafeHttpUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return false;

            return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
                   (string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase));
        }

        public static string GenerateCodeVerifier(int byteLength = 48)
        {
            var bytes = new byte[Math.Max(32, byteLength)];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            return Base64UrlEncode(bytes);
        }

        public static string ComputeCodeChallenge(string verifier)
        {
            if (string.IsNullOrEmpty(verifier))
                return string.Empty;

            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.ASCII.GetBytes(verifier));
                return Base64UrlEncode(hash);
            }
        }

        private static string Base64UrlEncode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }
    }

    public static class SimpleJson
    {
        public static object Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            var index = 0;
            SkipWhitespace(json, ref index);
            return ParseValue(json, ref index);
        }

        public static Dictionary<string, object> AsObject(object value)
        {
            return value as Dictionary<string, object>;
        }

        public static List<object> AsArray(object value)
        {
            return value as List<object>;
        }

        public static string GetString(Dictionary<string, object> obj, string key, string fallback = "")
        {
            if (obj == null || !obj.TryGetValue(key, out var val) || val == null)
                return fallback;
            return val as string ?? Convert.ToString(val, CultureInfo.InvariantCulture) ?? fallback;
        }

        public static bool GetBool(Dictionary<string, object> obj, string key, bool fallback = false)
        {
            if (obj == null || !obj.TryGetValue(key, out var val) || val == null)
                return fallback;
            if (val is bool b) return b;
            return bool.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), out var parsed) ? parsed : fallback;
        }

        public static long GetLong(Dictionary<string, object> obj, string key, long fallback = 0)
        {
            if (obj == null || !obj.TryGetValue(key, out var val) || val == null)
                return fallback;
            if (val is double d) return (long)d;
            if (val is long l) return l;
            if (val is int i) return i;
            return long.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : fallback;
        }

        public static int GetInt(Dictionary<string, object> obj, string key, int fallback = 0)
        {
            return (int)GetLong(obj, key, fallback);
        }

        public static Dictionary<string, object> GetObject(Dictionary<string, object> obj, string key)
        {
            if (obj == null || !obj.TryGetValue(key, out var val))
                return null;
            return val as Dictionary<string, object>;
        }

        public static List<object> GetArray(Dictionary<string, object> obj, string key)
        {
            if (obj == null || !obj.TryGetValue(key, out var val))
                return null;
            return val as List<object>;
        }

        public static string EscapeString(string value)
        {
            var sb = new StringBuilder();
            sb.Append('"');
            if (!string.IsNullOrEmpty(value))
            {
                for (var i = 0; i < value.Length; i++)
                {
                    var c = value[i];
                    switch (c)
                    {
                        case '\\': sb.Append("\\\\"); break;
                        case '"': sb.Append("\\\""); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 32)
                                sb.Append("\\u").Append(((int)c).ToString("x4"));
                            else
                                sb.Append(c);
                            break;
                    }
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static object ParseValue(string s, ref int i)
        {
            SkipWhitespace(s, ref i);
            if (i >= s.Length) return null;

            var c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            if (c == 't' && Match(s, i, "true")) { i += 4; return true; }
            if (c == 'f' && Match(s, i, "false")) { i += 5; return false; }
            if (c == 'n' && Match(s, i, "null")) { i += 4; return null; }
            return ParseNumber(s, ref i);
        }

        private static Dictionary<string, object> ParseObject(string s, ref int i)
        {
            var dict = new Dictionary<string, object>(StringComparer.Ordinal);
            i++; // skip '{'
            SkipWhitespace(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return dict; }

            while (i < s.Length)
            {
                SkipWhitespace(s, ref i);
                if (i >= s.Length || s[i] != '"') break;
                var key = ParseString(s, ref i);
                SkipWhitespace(s, ref i);
                if (i < s.Length && s[i] == ':') i++;
                var val = ParseValue(s, ref i);
                dict[key] = val;
                SkipWhitespace(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; break; }
                break;
            }
            return dict;
        }

        private static List<object> ParseArray(string s, ref int i)
        {
            var list = new List<object>();
            i++; // skip '['
            SkipWhitespace(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return list; }

            while (i < s.Length)
            {
                var val = ParseValue(s, ref i);
                list.Add(val);
                SkipWhitespace(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; break; }
                break;
            }
            return list;
        }

        private static string ParseString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++; // skip '"'
            while (i < s.Length)
            {
                var c = s[i++];
                if (c == '"') break;
                if (c == '\\' && i < s.Length)
                {
                    var esc = s[i++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 <= s.Length &&
                                int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        default:
                            sb.Append(esc);
                            break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static object ParseNumber(string s, ref int i)
        {
            var start = i;
            if (i < s.Length && s[i] == '-') i++;
            while (i < s.Length && char.IsDigit(s[i])) i++;
            if (i < s.Length && s[i] == '.')
            {
                i++;
                while (i < s.Length && char.IsDigit(s[i])) i++;
            }
            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                i++;
                if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                while (i < s.Length && char.IsDigit(s[i])) i++;
            }
            var raw = s.Substring(start, i - start);
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var num))
                return num;
            return 0d;
        }

        private static void SkipWhitespace(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static bool Match(string s, int i, string literal)
        {
            if (i + literal.Length > s.Length) return false;
            return string.CompareOrdinal(s, i, literal, 0, literal.Length) == 0;
        }
    }
}
