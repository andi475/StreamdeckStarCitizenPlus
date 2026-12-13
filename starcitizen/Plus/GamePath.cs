using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using BarRaider.SdTools;
using TheUser = p4ktest.SC.TheUser;

namespace starcitizen.Plus
{
    /// <summary>
    /// Finds the Star Citizen game folder (the LIVE or PTU folder that contains Data.p4k).
    ///
    /// Order: folder the user chose in the panel, the RSI Launcher registry entry (upstream method),
    /// the RSI Launcher log, then the usual install folders on every fixed drive.
    /// The result is cached until <see cref="Reset"/> is called.
    /// </summary>
    public static class GamePath
    {
        private static readonly object Sync = new object();
        private static bool _resolved;
        private static string _cached = "";

        /// <summary>How the folder was found: saved, registry, launcher log, drive scan, or empty.</summary>
        public static string Source { get; private set; } = "";

        public static string Channel => TheUser.UsePTU ? "PTU" : "LIVE";

        private static string StoreFile => Path.Combine(BindingGenerator.DataDir, TheUser.UsePTU ? "gamepath_ptu.txt" : "gamepath.txt");

        /// <param name="registryClientPath">upstream registry lookup, returns the LIVE/PTU folder or ""</param>
        public static string Find(Func<string> registryClientPath)
        {
            lock (Sync)
            {
                if (_resolved) return _cached;
                _cached = FindUncached(registryClientPath) ?? "";
                _resolved = true;
                Logger.Instance.LogMessage(_cached.Length > 0 ? TracingLevel.INFO : TracingLevel.ERROR,
                    _cached.Length > 0 ? $"Star Citizen found ({Source}): {_cached}" : "Star Citizen not found - choose the game folder in the button settings");
                return _cached;
            }
        }

        public static void Reset()
        {
            lock (Sync) { _resolved = false; _cached = ""; Source = ""; }
        }

        private static string FindUncached(Func<string> registryClientPath)
        {
            string r;
            if ((r = Resolve(ReadSaved())) != null) { Source = "saved"; return r; }
            try { if ((r = Resolve(registryClientPath?.Invoke())) != null) { Source = "registry"; return r; } }
            catch (Exception ex) { Logger.Instance.LogMessage(TracingLevel.WARN, $"GamePath registry: {ex.Message}"); }
            if ((r = FromLauncherLog()) != null) { Source = "launcher log"; return r; }
            if ((r = ScanDrives()) != null) { Source = "drive scan"; return r; }
            return null;
        }

        /// <summary>
        /// Accepts Data.p4k itself, the LIVE/PTU folder, the StarCitizen folder or the folder above it
        /// (e.g. "Roberts Space Industries"). Returns the folder that contains Data.p4k, or null.
        /// </summary>
        public static string Resolve(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            try
            {
                var p = Environment.ExpandEnvironmentVariables(input.Trim().Trim('"').Trim());
                if (p.Length > 3) p = p.TrimEnd('\\', '/');
                if (p.Length == 2 && p[1] == ':') p += "\\";
                if (File.Exists(p) && string.Equals(Path.GetFileName(p), "Data.p4k", StringComparison.OrdinalIgnoreCase))
                    p = Path.GetDirectoryName(p);
                if (!Directory.Exists(p)) return null;

                foreach (var c in new[]
                         {
                             p,
                             Path.Combine(p, Channel),
                             Path.Combine(p, "StarCitizen", Channel),
                             Path.Combine(p, "Roberts Space Industries", "StarCitizen", Channel),
                         })
                {
                    if (File.Exists(Path.Combine(c, "Data.p4k"))) return Path.GetFullPath(c);
                }
            }
            catch
            {
                // invalid characters, access denied: not a game folder
            }
            return null;
        }

        /// <summary>Checks and saves the folder the user chose. Returns the LIVE/PTU folder, or null if no Data.p4k was found.</summary>
        public static string Save(string input)
        {
            var r = Resolve(input);
            if (r == null) return null;
            File.WriteAllText(StoreFile, r);
            Reset();
            return r;
        }

        private static string ReadSaved()
        {
            try { return File.Exists(StoreFile) ? File.ReadAllText(StoreFile).Trim() : null; }
            catch { return null; }
        }

        // ------------------------------------------------------------------ RSI Launcher log

        // e.g. "E:\\Games\\StarCitizen\\LIVE" (JSON-escaped) or E:\Games\StarCitizen\LIVE
        private static readonly Regex LogPath = new Regex(@"([A-Za-z]:(?:\\\\|\\|/)[^""'(),:;\r\n<>|*?]*?StarCitizen)(?:\\\\|\\|/)(?:LIVE|PTU|EPTU|TECH-PREVIEW)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        internal static string FromLauncherLog()
        {
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "rsilauncher", "logs");
                if (!Directory.Exists(dir)) return null;
                foreach (var file in new DirectoryInfo(dir).GetFiles("*.log").OrderByDescending(f => f.LastWriteTimeUtc).Take(5))
                {
                    var text = ReadTail(file.FullName, 8 * 1024 * 1024);
                    var found = LogPath.Matches(text).Cast<Match>()
                        .Select(m => m.Groups[1].Value.Replace("\\\\", "\\").Replace('/', '\\'))
                        .Reverse() // newest first
                        .Distinct(StringComparer.OrdinalIgnoreCase);
                    foreach (var p in found)
                    {
                        var r = Resolve(p);
                        if (r != null) return r;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Instance.LogMessage(TracingLevel.WARN, $"GamePath launcher log: {ex.Message}");
            }
            return null;
        }

        private static string ReadTail(string path, int maxBytes)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (fs.Length > maxBytes) fs.Seek(-maxBytes, SeekOrigin.End);
                using (var sr = new StreamReader(fs)) return sr.ReadToEnd();
            }
        }

        // ------------------------------------------------------------------ drive scan

        internal static string ScanDrives()
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                    var root = drive.RootDirectory.FullName;

                    var bases = new List<string> { root };
                    foreach (var d in new[] { "Program Files", "Program Files (x86)", "Games", "Spiele" })
                        bases.Add(Path.Combine(root, d));
                    try { bases.AddRange(Directory.GetDirectories(root)); } catch { /* access denied */ }

                    foreach (var b in bases.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        // Resolve(b) also checks b\StarCitizen\LIVE and b\Roberts Space Industries\StarCitizen\LIVE
                        var r = Resolve(b) ?? Resolve(Path.Combine(b, "RSI")) ?? Resolve(Path.Combine(b, "Star Citizen"));
                        if (r != null) return r;
                    }
                }
                catch
                {
                    // drive not readable
                }
            }
            return null;
        }

        // ------------------------------------------------------------------ file dialog

        /// <summary>Shows a Windows "open file" dialog for Data.p4k on top of all windows. Returns the chosen file or null.</summary>
        public static string Browse()
        {
            string result = null;
            var t = new Thread(() =>
            {
                try
                {
                    using (var owner = new Form { TopMost = true, ShowInTaskbar = false, Width = 0, Height = 0, StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.None, Opacity = 0 })
                    using (var dlg = new OpenFileDialog
                           {
                               Title = "Select Data.p4k in your Star Citizen " + Channel + " folder",
                               Filter = "Star Citizen game data (Data.p4k)|Data.p4k|All files (*.*)|*.*",
                               CheckFileExists = true,
                               InitialDirectory = Directory.Exists(@"C:\Program Files\Roberts Space Industries") ? @"C:\Program Files\Roberts Space Industries" : "",
                           })
                    {
                        owner.Show();
                        owner.Activate();
                        if (dlg.ShowDialog(owner) == DialogResult.OK) result = dlg.FileName;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Instance.LogMessage(TracingLevel.ERROR, $"GamePath browse: {ex}");
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            return result;
        }
    }
}
