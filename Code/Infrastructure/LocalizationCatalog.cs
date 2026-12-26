using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SpotifyAndYTPRadio
{
    public static class LocalizationCatalog
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, Dictionary<string, string>> Cache = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private static string _modRoot;

        public static void SetModRoot(string modRootDir)
        {
            lock (Sync)
            {
                _modRoot = modRootDir;
                Cache.Clear();
            }
        }

        public static void Invalidate()
        {
            lock (Sync)
            {
                Cache.Clear();
            }
        }

        public static string NormalizeLocale(string locale)
        {
            if (string.IsNullOrWhiteSpace(locale))
                return "zh-HANT";
            if (locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                return "zh-HANT";
            return "en-US";
        }

        public static string GetText(string locale, string key, string fallback)
        {
            var normalized = NormalizeLocale(locale);
            var dict = LoadLocale(normalized);
            if (dict.TryGetValue(key, out var val) && !string.IsNullOrEmpty(val))
                return val;

            if (!string.Equals(normalized, "en-US", StringComparison.OrdinalIgnoreCase))
            {
                var en = LoadLocale("en-US");
                if (en.TryGetValue(key, out var enVal) && !string.IsNullOrEmpty(enVal))
                    return enVal;
            }

            return fallback;
        }

        private static Dictionary<string, string> LoadLocale(string locale)
        {
            lock (Sync)
            {
                if (Cache.TryGetValue(locale, out var cached))
                    return cached;

                var dict = new Dictionary<string, string>(StringComparer.Ordinal);
                try
                {
                    var filePath = ResolveLocalePath(locale);
                    if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
                    {
                        var json = File.ReadAllText(filePath);
                        var root = SimpleJson.AsObject(SimpleJson.Parse(json));
                        var entries = SimpleJson.GetArray(root, "entries");
                        if (entries != null)
                        {
                            for (var i = 0; i < entries.Count; i++)
                            {
                                var item = SimpleJson.AsObject(entries[i]);
                                if (item == null) continue;
                                var k = SimpleJson.GetString(item, "key");
                                var v = SimpleJson.GetString(item, "value");
                                if (!string.IsNullOrEmpty(k))
                                    dict[k] = v;
                            }
                        }
                    }
                    else
                    {
                        ModDiagnostics.Write($"Locale file not found for {locale} (modRoot={_modRoot ?? "<null>"})");
                    }
                }
                catch (Exception e)
                {
                    ModDiagnostics.Warn($"Locale load failed ({locale}): {e.Message}");
                }

                Cache[locale] = dict;
                return dict;
            }
        }

        private static string ResolveLocalePath(string locale)
        {
            var fileName = $"{locale}.json";
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(_modRoot))
            {
                candidates.Add(Path.Combine(_modRoot, "Localization", fileName));
                candidates.Add(Path.Combine(_modRoot, fileName));
            }
            candidates.Add(Path.Combine(Application.persistentDataPath, "Mods", "SpotifyAndYTPRadio", "Localization", fileName));

            for (var i = 0; i < candidates.Count; i++)
            {
                if (File.Exists(candidates[i]))
                    return candidates[i];
            }
            return candidates.Count > 0 ? candidates[0] : null;
        }
    }
}
