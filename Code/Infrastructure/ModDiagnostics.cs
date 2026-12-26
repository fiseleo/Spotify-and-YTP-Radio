using System;
using System.IO;
using Colossal.Logging;
using UnityEngine;

namespace SpotifyAndYTPRadio
{
    public static class ModDiagnostics
    {
        private static readonly object Sync = new object();
        private static readonly ILog Log = LogManager.GetLogger("SpotifyAndYTPRadio").SetShowsErrorsInUI(false);

        public static string LogFilePath => Path.Combine(Application.persistentDataPath, "Logs", "SpotifyAndYTPRadio.log");

        public static void ResetForNewSession()
        {
            try
            {
                var dir = Path.GetDirectoryName(LogFilePath);
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(LogFilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] Session started.{Environment.NewLine}");
            }
            catch
            {
            }
        }

        public static void Info(string message)
        {
            Log.Info(message);
            Write($"[INFO] {message}");
        }

        public static void Warn(string message)
        {
            Log.Warn(message);
            Write($"[WARN] {message}");
        }

        public static void Write(string message)
        {
            try
            {
                lock (Sync)
                {
                    var dir = Path.GetDirectoryName(LogFilePath);
                    if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                    File.AppendAllText(LogFilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}");
                }
            }
            catch
            {
            }
        }
    }
}
