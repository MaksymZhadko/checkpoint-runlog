using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.RegularExpressions;
using System.Xml;

namespace CheckpointDesktop
{
    public sealed class SteamGame
    {
        public string Id, Name, InstallPath;
        public override string ToString() { return Name; }
    }

    public sealed class SteamAchievement
    {
        public string ApiName, Name, Description, Icon, LocalIcon;
        public double? GlobalPercent;
        // Legacy profile caches contain verified states and omit Unknown, whose default is false.
        public bool Unlocked, Unknown, Hidden;
    }

    public static class SteamTools
    {
        private const string SteamKey = @"HKEY_CURRENT_USER\Software\Valve\Steam";
        private static readonly Regex VdfPair = new Regex(
            @"""(?<key>(?:\\.|[^""\\])*)""\s*""(?<value>(?:\\.|[^""\\])*)""",
            RegexOptions.CultureInvariant);
        private static readonly Regex Digits = new Regex(@"^[0-9]+$", RegexOptions.CultureInvariant);

        // Steam escapes quotes and backslashes in its Valve KeyValues files.
        private static string DecodeVdf(string input)
        {
            return Regex.Replace(input, @"\\([\\""])", "$1");
        }

        private static string RegistryText(string path, string value)
        {
            try { return Convert.ToString(Registry.GetValue(path, value, null), CultureInfo.InvariantCulture); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (SecurityException) { return null; }
        }

        public static string LocalAccountId()
        {
            string account = RegistryText(SteamKey + @"\ActiveProcess", "ActiveUser");
            int signed;
            uint number;
            if (!UInt32.TryParse(account, out number))
            {
                if (!Int32.TryParse(account, out signed)) return "";
                number = unchecked((uint)signed);
            }
            return number == 0 ? "" : (76561197960265728UL + number).ToString(CultureInfo.InvariantCulture);
        }

        private static void AddRoot(HashSet<string> roots, string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return;
            try
            {
                string path = Path.GetFullPath(value.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (Path.GetFileName(path).Equals("steamapps", StringComparison.OrdinalIgnoreCase))
                    path = Path.GetDirectoryName(path);
                if (!String.IsNullOrEmpty(path) && Directory.Exists(Path.Combine(path, "steamapps"))) roots.Add(path);
            }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            catch (IOException) { }
            catch (SecurityException) { }
        }

        private static string ReadSmallFile(string path, int limit)
        {
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length > limit) return null;
                    using (StreamReader reader = new StreamReader(stream)) return reader.ReadToEnd();
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static void ReadLibraries(HashSet<string> roots, string file)
        {
            string text = ReadSmallFile(file, 4 * 1024 * 1024);
            if (text == null) return;
            foreach (Match m in VdfPair.Matches(text))
            {
                string key = m.Groups["key"].Value;
                string path = DecodeVdf(m.Groups["value"].Value);
                // Older Steam clients stored paths in numbered fields, newer clients use "path".
                if (key.Equals("path", StringComparison.OrdinalIgnoreCase) ||
                    (Digits.IsMatch(key) && Path.IsPathRooted(path)))
                    AddRoot(roots, path);
            }
        }

        private static SteamGame ReadGame(string manifest)
        {
            string raw = ReadSmallFile(manifest, 4 * 1024 * 1024);
            if (raw == null) return null;
            string id = null, name = null, install = null;
            foreach (Match m in VdfPair.Matches(raw))
            {
                string key = m.Groups["key"].Value.ToLowerInvariant();
                string value = DecodeVdf(m.Groups["value"].Value);
                if (key == "appid" && id == null) id = value;
                if (key == "name" && name == null) name = value;
                if (key == "installdir" && install == null) install = value;
            }
            uint number;
            if (!UInt32.TryParse(id, out number) || number == 0 || number == 228980 ||
                String.IsNullOrWhiteSpace(install) || String.IsNullOrWhiteSpace(name) ||
                !String.Equals(Path.GetFileName(manifest), "appmanifest_" + id + ".acf", StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                string common = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest), "common")) + Path.DirectorySeparatorChar;
                string path = Path.GetFullPath(Path.Combine(common, install));
                if (!path.StartsWith(common, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(path)) return null;
                return new SteamGame { Id = id, Name = name, InstallPath = path };
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (IOException) { return null; }
        }

        public static List<SteamGame> Discover(string extraSteamRoot)
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddRoot(roots, extraSteamRoot);
            AddRoot(roots, RegistryText(SteamKey, "SteamPath"));
            AddRoot(roots, RegistryText(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath"));
            AddRoot(roots, RegistryText(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"));
            AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
            foreach (string root in new List<string>(roots))
                ReadLibraries(roots, Path.Combine(root, "steamapps", "libraryfolders.vdf"));
            var games = new List<SteamGame>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (string root in roots)
            {
                string[] files;
                try { files = Directory.GetFiles(Path.Combine(root, "steamapps"), "appmanifest_*.acf"); }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                foreach (string file in files)
                {
                    SteamGame game = ReadGame(file);
                    if (game != null && ids.Add(game.Id)) games.Add(game);
                }
            }
            games.Sort(delegate(SteamGame a, SteamGame b) { return StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name); });
            return games;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint pid);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, System.Text.StringBuilder path, ref uint size);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

        private static readonly object runningLock = new object();
        private static readonly Dictionary<string,uint> knownPids = new Dictionary<string,uint>(StringComparer.Ordinal);
        private static readonly HashSet<string> observedViaSteam = new HashSet<string>(StringComparer.Ordinal);
        private static string recentGame;
        private static DateTime nextRegistryScan;

        // Query executable metadata only. A null result with a positive "gone" means Windows
        // reported that the PID no longer exists. Access-denied and transient errors stay unknown.
        private static string ImagePath(uint pid, out bool gone)
        {
            gone = false;
            if (pid == 0 || Environment.OSVersion.Platform != PlatformID.Win32NT) return null;
            IntPtr handle = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (handle == IntPtr.Zero)
            {
                gone = Marshal.GetLastWin32Error() == 87; // ERROR_INVALID_PARAMETER: nonexistent process ID
                return null;
            }
            try
            {
                uint size = 32768;
                var path = new System.Text.StringBuilder((int)size);
                return QueryFullProcessImageName(handle, 0, path, ref size) ? path.ToString() : null;
            }
            finally { CloseHandle(handle); }
        }

        private static string RunningFlag(string appId)
        {
            return RegistryText(SteamKey + @"\Apps\" + appId, "Running");
        }

        private static bool OwnedBy(SteamGame game, string path)
        {
            return game != null && !String.IsNullOrWhiteSpace(game.InstallPath) && !String.IsNullOrEmpty(path) &&
                path.StartsWith(game.InstallPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static SteamGame Remember(SteamGame game, uint pid, bool steam)
        {
            lock (runningLock)
            {
                recentGame = game.Id;
                if (pid != 0) knownPids[game.Id] = pid;
                if (steam) observedViaSteam.Add(game.Id);
            }
            return game;
        }

        // An absent Steam key, another foreground window, and access-denied are all inconclusive.
        // A process launched outside Steam can also legitimately coexist with a stale Running=0.
        internal static bool? RunningDecision(bool steamSaysRunning, string perGameFlag, bool seenViaSteam,
            bool ownedProcess, bool hadPid, bool pidGoneOrReused)
        {
            if (steamSaysRunning || perGameFlag == "1" || ownedProcess) return true;
            if (perGameFlag != "0" || !seenViaSteam || (hadPid && !pidGoneOrReused)) return null;
            return false;
        }

        public static bool? IsGameRunning(SteamGame game)
        {
            if (game == null || String.IsNullOrEmpty(game.Id)) return null;
            string flag = RunningFlag(game.Id);
            bool steamSaysRunning = RegistryText(SteamKey, "RunningAppID") == game.Id;
            uint pid;
            bool seenViaSteam;
            lock (runningLock)
            {
                if (steamSaysRunning || flag == "1") observedViaSteam.Add(game.Id);
                seenViaSteam = observedViaSteam.Contains(game.Id);
                knownPids.TryGetValue(game.Id, out pid);
            }
            bool gone;
            string path = ImagePath(pid, out gone);
            bool owned = OwnedBy(game, path);
            return RunningDecision(steamSaysRunning, flag, seenViaSteam, owned, pid != 0, gone || (path != null && !owned));
        }

        public static SteamGame Detect(List<SteamGame> games)
        {
            if (games == null || games.Count == 0) return null;
            string id = RegistryText(SteamKey, "RunningAppID");
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                uint pid;
                bool gone;
                GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                string path = ImagePath(pid, out gone);
                foreach (SteamGame game in games)
                    if (OwnedBy(game, path))
                        return Remember(game, pid, game.Id == id || RunningFlag(game.Id) == "1");
            }
            foreach (SteamGame game in games)
                if (game.Id == id) return Remember(game, 0, true);

            string lastId;
            lock (runningLock) lastId = recentGame;
            foreach (SteamGame game in games)
                if (game.Id == lastId && IsGameRunning(game) == true) return game;

            // On clients without the top-level RunningAppID, individual AppID flags can still
            // identify a game launched in the background. Throttle the full library scan.
            lock (runningLock)
            {
                if (DateTime.UtcNow < nextRegistryScan) return null;
                nextRegistryScan = DateTime.UtcNow.AddSeconds(4);
            }
            foreach (SteamGame game in games)
                if (RunningFlag(game.Id) == "1") return Remember(game, 0, true);
            return null;
        }

        private static string NodeText(XmlNode parent, string xpath)
        {
            XmlNode node = parent.SelectSingleNode(xpath);
            return node == null ? "" : node.InnerText.Trim();
        }

        internal static List<SteamAchievement> ParseAchievements(XmlDocument xml, bool keyed, string steamId,
            string appId, out string message)
        {
            XmlNode root = xml.SelectSingleNode("/playerstats") ?? xml.SelectSingleNode("/response/playerstats");
            message = "Steam did not return visible achievement data. Check the SteamID, Game details privacy, and game support.";
            if (root == null || root.Name != "playerstats" || root.SelectSingleNode("achievements") == null)
                return null;
            if (keyed)
            {
                string success = NodeText(root, "success");
                if (success != "1" && !success.Equals("true", StringComparison.OrdinalIgnoreCase)) return null;
                if (NodeText(root, "steamID") != steamId) return null;
            }
            else
            {
                if (!NodeText(root, "privacyState").Equals("public", StringComparison.OrdinalIgnoreCase) ||
                    NodeText(root, "player/steamID64") != steamId) return null;
                Uri uri;
                if (!Uri.TryCreate(NodeText(root, "game/gameLink"), UriKind.Absolute, out uri) ||
                    uri.AbsolutePath.TrimEnd('/') != "/app/" + appId) return null;
            }
            var entries = new List<SteamAchievement>();
            var unique = new Dictionary<string, SteamAchievement>(StringComparer.OrdinalIgnoreCase);
            foreach (XmlNode node in root.SelectNodes("achievements/*"))
            {
                string achieved = keyed ? NodeText(node, "achieved") :
                    (node.Attributes["closed"] == null ? "" : node.Attributes["closed"].Value);
                if (achieved != "1" && achieved != "0") continue;
                string name = NodeText(node, "name"), api = NodeText(node, "apiname");
                if (name.Length == 0 && api.Length == 0) continue;
                string stableId = api.Length > 0 ? api : name;
                SteamAchievement row;
                if (!unique.TryGetValue(stableId, out row))
                {
                    row = new SteamAchievement { ApiName = api, Name = name.Length == 0 ? api : name, Description = NodeText(node, "description") };
                    unique.Add(stableId, row);
                    entries.Add(row);
                }
                row.Unlocked |= achieved == "1";
            }
            if (entries.Count == 0) return null;
            int count = entries.FindAll(delegate(SteamAchievement a) { return a.Unlocked; }).Count;
            // A blank public stats record is also returned for unavailable private game details.
            double hours;
            if (!keyed && count == 0 && (!Double.TryParse(NodeText(root, "stats/hoursPlayed"), NumberStyles.Number, CultureInfo.InvariantCulture, out hours) || hours <= 0))
            {
                message = "Steam's public feed has no personal playtime or earned achievements for this game. Confirm your SteamID or use a Steam Web API key.";
                return null;
            }
            message = String.Format(CultureInfo.InvariantCulture, "Steam reports {0} unlocked of {1} listed.", count, entries.Count);
            return entries;
        }

        // Null means a snapshot was unavailable. Keep the previous successful snapshot on failure.
        public static List<SteamAchievement> FetchAchievements(string numericSteamId, string appId, string optionalSteamWebApiKey,
            out string syncMessage)
        {
            ulong steamNumber;
            uint appNumber;
            numericSteamId = (numericSteamId ?? "").Trim();
            if (numericSteamId.Length != 17 || !Digits.IsMatch(numericSteamId) || !UInt64.TryParse(numericSteamId, out steamNumber) ||
                String.IsNullOrEmpty(appId) || !Digits.IsMatch(appId) || !UInt32.TryParse(appId, out appNumber) || appNumber == 0)
            {
                syncMessage = "Enter your 17-digit SteamID64 and select an installed Steam game.";
                return null;
            }
            string key = (optionalSteamWebApiKey ?? "").Trim();
            bool keyed = key.Length > 0;
            if (keyed && !Regex.IsMatch(key, @"\A[0-9a-fA-F]{32}\z"))
            {
                syncMessage = "Check the format of your Steam Web API key.";
                return null;
            }
            string url = keyed ?
                "https://api.steampowered.com/ISteamUserStats/GetPlayerAchievements/v1/?steamid=" + numericSteamId +
                    "&appid=" + appId + "&l=english&format=xml" :
                "https://steamcommunity.com/profiles/" + numericSteamId + "/stats/" + appId + "/?xml=1&l=english";
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Timeout = 10000;
                request.ReadWriteTimeout = 10000;
                request.UserAgent = "CheckpointDesktop/1.0";
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                request.AllowAutoRedirect = !keyed;
                if (keyed) request.Headers["x-webapi-key"] = key;
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore,
                    XmlResolver = null, MaxCharactersInDocument = 16 * 1024 * 1024 };
                using (var response = request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (XmlReader reader = XmlReader.Create(stream, settings))
                {
                    var document = new XmlDocument { XmlResolver = null };
                    document.Load(reader);
                    return ParseAchievements(document, keyed, numericSteamId, appId, out syncMessage);
                }
            }
            catch (WebException e)
            {
                var http = e.Response as HttpWebResponse;
                if (http != null)
                {
                    int status = (int)http.StatusCode;
                    http.Close();
                    syncMessage = status == 429 ? "Steam rate limit reached. Try again later." :
                        "Steam returned HTTP " + status + ". Check profile access, game ownership, or your optional API key.";
                }
                else syncMessage = "Steam could not be reached. Check your connection and retry.";
                return null;
            }
            catch (XmlException) { syncMessage = "Steam did not return achievement data. Check Game details visibility or use a Steam Web API key."; return null; }
            catch (IOException) { syncMessage = "Steam disconnected before the achievement list was received."; return null; }
        }

        public static HashSet<string> FetchUnlocked(string numericSteamId, string appId, string optionalSteamWebApiKey,
            out string syncMessage)
        {
            List<SteamAchievement> rows = FetchAchievements(numericSteamId, appId, optionalSteamWebApiKey, out syncMessage);
            if (rows == null) return null;
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SteamAchievement row in rows)
            {
                if (!row.Unlocked) continue;
                if (!String.IsNullOrEmpty(row.Name)) result.Add(row.Name);
                if (!String.IsNullOrEmpty(row.ApiName)) result.Add(row.ApiName);
            }
            return result;
        }
    }
}
