using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CheckpointDesktop
{
    public sealed class RouteFlag
    {
        public string Code { get; set; }
        public string Zone { get; set; }
        public string Title { get; set; }
        public string Hint { get; set; }
        public string Achievement { get; set; }
        public string[] Requires { get; set; }
        public string Source { get; set; }
        public double[] Position { get; set; }
        public double Radius { get; set; }
    }

    public sealed class SignalRule
    {
        public string Match { get; set; }
        public string Kind { get; set; }
        public string Value { get; set; }
    }

    public sealed class RouteEvent
    {
        public string Kind { get; set; }
        public string Value { get; set; }
        // Persisted state observed on the first save poll may update a checklist,
        // but it is not evidence that the runner completed a task this attempt.
        public bool Baseline { get; set; }
    }

    public sealed class RoutePack
    {
        public string Game { get; set; }
        public string[] AppIds { get; set; }
        public string[] Zones { get; set; }
        public RouteFlag[] Flags { get; set; }
        public SignalRule[] Rules { get; set; }

        public static RoutePack Load(string jsonPath)
        {
            using (var input = new FileStream(jsonPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (input.Length > 1024 * 1024) throw new InvalidDataException("Route pack exceeds 1 MiB.");
                using (var reader = new StreamReader(input, Encoding.UTF8, true))
                {
                    var pack = new JavaScriptSerializer().Deserialize<RoutePack>(reader.ReadToEnd());
                    if (pack == null) throw new InvalidDataException("Empty route pack.");
                    pack.Validate();
                    return pack;
                }
            }
        }

        private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;

        private void Validate()
        {
            if (String.IsNullOrWhiteSpace(Game) || AppIds == null || !AppIds.Any() ||
                AppIds.Any(a => a == null || !Regex.IsMatch(a, @"^[0-9]{1,10}$")))
                throw new InvalidDataException("A route needs a game title and Steam app IDs.");
            if (Zones == null || Zones.Length == 0 || Zones.Any(String.IsNullOrWhiteSpace) ||
                Zones.Distinct(IgnoreCase).Count() != Zones.Length || Zones.Any(z => z.Trim() != z || z.Contains("|")))
                throw new InvalidDataException("Use unique, nonempty zone names without a pipe.");
            if (Flags == null) Flags = new RouteFlag[0];
            if (Rules == null) Rules = new SignalRule[0];
            var known = new HashSet<string>(IgnoreCase);
            foreach (var flag in Flags)
            {
                if (flag == null || flag.Code == null || !Regex.IsMatch(flag.Code, @"^[A-Za-z]{1,4}[0-9]{1,4}$") ||
                    !known.Add(flag.Code) || !Zones.Contains(flag.Zone, IgnoreCase) ||
                    String.IsNullOrWhiteSpace(flag.Title) || String.IsNullOrWhiteSpace(flag.Hint) ||
                    String.IsNullOrWhiteSpace(flag.Achievement))
                    throw new InvalidDataException("Invalid route flag, zone, achievement or duplicate flag code.");
                if (flag.Position != null && (flag.Position.Length != 3 || !flag.Position.All(Coordinates.Finite) ||
                    !Coordinates.Finite(flag.Radius) || flag.Radius <= 0))
                    throw new InvalidDataException("A positioned flag needs three finite coordinates and a positive finite radius.");
                if (flag.Position == null && flag.Radius != 0)
                    throw new InvalidDataException("A flag radius requires a three-dimensional position.");
                if (flag.Requires == null) flag.Requires = new string[0];
            }
            // A topological pass also rejects self-dependencies and unknown prerequisites.
            var available = new HashSet<string>(IgnoreCase);
            while (available.Count < Flags.Length)
            {
                var count = available.Count;
                foreach (var flag in Flags)
                    if (flag.Requires.All(available.Contains)) available.Add(flag.Code);
                if (count == available.Count) throw new InvalidDataException("Unresolved flag prerequisites.");
            }
            var patterns = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in Rules)
                if (rule == null || String.IsNullOrWhiteSpace(rule.Match) || rule.Match.Contains("\n") ||
                    rule.Match.Contains("\r") || !patterns.Add(rule.Match) || !ValidEvent(rule.Kind, rule.Value))
                    throw new InvalidDataException("Invalid or duplicate literal log mapping.");
        }

        internal bool ValidEvent(string kind, string value)
        {
            if (kind == "RunStart" || kind == "RunFinish") return String.IsNullOrEmpty(value);
            if (TimingEvents.Valid(kind, value)) return true;
            if (kind == "Zone") return Zones.Contains(value, IgnoreCase);
            if (kind == "Position") return Coordinates.Parse(value) != null;
            return kind == "FlagComplete" && Flags.Any(f => IgnoreCase.Equals(f.Code, value));
        }
    }

    internal static class Coordinates
    {
        public static bool Finite(double value) { return !Double.IsInfinity(value) && !Double.IsNaN(value); }

        public static double[] Parse(string csv)
        {
            if (String.IsNullOrEmpty(csv)) return null;
            var fields = csv.Split(',');
            if (fields.Length != 3) return null;
            var result = new double[3];
            for (int i = 0; i < fields.Length; ++i)
                if (!Double.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out result[i]) ||
                    !Finite(result[i])) return null;
            return result;
        }
    }

    public sealed class RouteProgress
    {
        private readonly RoutePack pack;
        private readonly Stopwatch sampleAge = new Stopwatch();
        private double[] position;
        public string Zone { get; private set; }
        public HashSet<string> Done { get; private set; }

        public RouteProgress(RoutePack pack)
        {
            this.pack = pack;
            Done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Zone = "";
        }

        public bool SetZone(string zone)
        {
            if (pack == null) return false;
            string canonical = pack.Zones.FirstOrDefault(z => String.Equals(z, zone, StringComparison.OrdinalIgnoreCase));
            if (canonical == null) return false;
            if (canonical != Zone) { position = null; sampleAge.Reset(); }
            Zone = canonical;
            return true;
        }

        public bool SetPosition(string csv)
        {
            var next = Coordinates.Parse(csv);
            if (next == null || String.IsNullOrEmpty(Zone)) return false;
            position = next;
            sampleAge.Restart();
            return true;
        }

        public double? Distance(RouteFlag flag)
        {
            if (position == null || sampleAge.ElapsedMilliseconds >= 3000 || flag == null || flag.Position == null ||
                !String.Equals(flag.Zone, Zone, StringComparison.OrdinalIgnoreCase)) return null;
            var target = flag.Position;
            double x = Math.Abs(position[0] - target[0]), y = Math.Abs(position[1] - target[1]),
                z = Math.Abs(position[2] - target[2]);
            var scale = Math.Max(x, Math.Max(y, z));
            if (scale == 0 || Double.IsInfinity(scale)) return scale;
            x /= scale; y /= scale; z /= scale;
            return scale * Math.Sqrt(x * x + y * y + z * z);
        }

        public List<RouteFlag> Visible()
        {
            if (pack == null) return new List<RouteFlag>();
            return pack.Flags.Where(f => String.Equals(f.Zone, Zone, StringComparison.OrdinalIgnoreCase) &&
                !Done.Contains(f.Code) && f.Requires.All(Done.Contains) &&
                (f.Position == null || Distance(f) <= f.Radius)).ToList();
        }

        public bool Complete(string code)
        {
            if (pack == null) return false;
            var flag = pack.Flags.FirstOrDefault(f => String.Equals(f.Code, code, StringComparison.OrdinalIgnoreCase));
            return flag != null && flag.Requires.All(Done.Contains) && Done.Add(flag.Code);
        }

        public void Reset() { Zone = ""; Done.Clear(); position = null; sampleAge.Reset(); }
    }

    // Newline-delimited UTF-8. Existing file contents are history and do not start a run.
    public sealed class SignalReader
    {
        private const int Block = 32 * 1024;
        private const int MaxLine = 4096;
        private readonly string path;
        private readonly RoutePack pack;
        private long offset;
        private byte[] anchor = new byte[0];
        private readonly List<byte> partial = new List<byte>();
        private bool discardLine;
        private bool waitingForFirstOpen;
        public string Status { get; private set; }

        public SignalReader(string path, RoutePack pack)
        {
            this.path = path; this.pack = pack;
            waitingForFirstOpen = true;
            if (String.IsNullOrWhiteSpace(path)) { Status = "No event file selected."; return; }
            try
            {
                using (var stream = Open()) { AtEnd(stream); }
                Status = "Watching new event lines.";
                waitingForFirstOpen = false;
            }
            catch (FileNotFoundException) { Waiting(); }
            catch (DirectoryNotFoundException) { Waiting(); }
            catch (Exception ex) { Status = "Cannot open event file: " + ex.Message; }
        }

        private FileStream Open()
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        private void Waiting()
        {
            offset = 0; partial.Clear(); anchor = new byte[0]; discardLine = false;
            waitingForFirstOpen = false; Status = "Waiting for event file.";
        }

        private void AtEnd(FileStream stream)
        {
            offset = stream.Length; partial.Clear(); anchor = Boundary(stream);
            discardLine = anchor.Length > 0 && anchor[anchor.Length - 1] != 10;
        }

        private byte[] Boundary(FileStream stream)
        {
            var length = (int)Math.Min(32L, offset);
            stream.Position = offset - length;
            var result = new byte[length];
            var read = 0;
            while (read < length)
            {
                int n = stream.Read(result, read, length - read);
                if (n == 0) break;
                read += n;
            }
            return read == length ? result : result.Take(read).ToArray();
        }

        public List<RouteEvent> Poll()
        {
            var result = new List<RouteEvent>();
            if (String.IsNullOrWhiteSpace(path)) return result;
            try
            {
                using (var stream = Open())
                {
                    if (waitingForFirstOpen || offset > stream.Length || !anchor.SequenceEqual(Boundary(stream)))
                    {
                        AtEnd(stream);
                        waitingForFirstOpen = false;
                        Status = "Event file reopened or replaced. Watching subsequent lines.";
                        return result;
                    }
                    if (stream.Length - offset > 1024 * 1024)
                    {
                        AtEnd(stream);
                        Status = "Skipped more than 1 MiB of event backlog. Verify the last checkpoint.";
                        return result;
                    }
                    stream.Position = offset;
                    byte[] bytes = new byte[Block];
                    int read = stream.Read(bytes, 0, Block);
                    bool oversized = false;
                    for (int i = 0; i < read; ++i)
                    {
                        ++offset;
                        if (bytes[i] == 10)
                        {
                            if (!discardLine)
                            {
                                var item = Parse(Encoding.UTF8.GetString(partial.ToArray()).TrimEnd('\r').TrimStart('\uFEFF'));
                                if (item != null) result.Add(item);
                            }
                            discardLine = false; partial.Clear();
                            if (result.Count >= 128) break;
                        }
                        else if (!discardLine)
                        {
                            if (partial.Count == MaxLine) { partial.Clear(); discardLine = true; oversized = true; }
                            else partial.Add(bytes[i]);
                        }
                    }
                    anchor = Boundary(stream);
                    if (read > 0) Status = oversized ? "Ignored a line exceeding 4096 bytes." : "Watching new event lines.";
                }
            }
            catch (FileNotFoundException) { Waiting(); }
            catch (DirectoryNotFoundException) { Waiting(); }
            catch (Exception ex) { Status = "Event file unavailable: " + ex.Message; }
            return result;
        }

        private RouteEvent Parse(string line)
        {
            if (line.StartsWith("CP|", StringComparison.Ordinal))
            {
                var fields = line.Split('|');
                if (fields.Length >= 2 && pack != null && pack.AppIds.Contains("504230")) {
                    if (fields[1] == "NearbyClear" && fields.Length == 2) return new RouteEvent {Kind="NearbyClear",Value=""};
                    if ((fields[1]=="Nearby" && fields.Length==5 || fields[1]=="Pickup" && fields.Length==4) &&
                        Regex.IsMatch(fields[2], @"^S[0-9]{1,20}$") && fields[3]=="Strawberry") {
                        double distance;
                        if (fields.Length == 4 || (Double.TryParse(fields[4],NumberStyles.Float,CultureInfo.InvariantCulture,out distance)
                            && Coordinates.Finite(distance) && distance>=0 && distance<=99999))
                            return new RouteEvent {Kind=fields[1],Value=String.Join("|",fields.Skip(2))};
                    }
                }
                if (fields.Length < 2 || fields.Length > 3) return null;
                string kind = fields[1];
                bool signal = kind == "RunStart" || kind == "RunFinish" || kind == "LoadStart" || kind == "LoadEnd";
                if (signal && fields.Length == 2) return new RouteEvent { Kind = kind, Value = "" };
                if (signal || fields.Length != 3 || !(TimingEvents.Valid(kind, fields[2]) || pack != null && pack.ValidEvent(kind, fields[2]))) return null;
                return new RouteEvent { Kind = kind, Value = fields[2] };
            }
            if (pack != null && pack.Rules != null)
            {
                var rule = pack.Rules.FirstOrDefault(r => String.Equals(r.Match, line, StringComparison.Ordinal));
                if (rule != null) return new RouteEvent { Kind = rule.Kind, Value = rule.Value ?? "" };
            }
            return null;
        }
    }

    // Compare metadata for files inside the chosen save folder. Opening game saves is unnecessary.
    public sealed class SaveAudit
    {
        private const int EntryLimit = 8192;
        private const int DepthLimit = 16;
        private sealed class Entry { public long Bytes; public long Ticks; }
        private sealed class Snapshot
        {
            public Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            public List<string> Notes = new List<string>();
            public bool Complete = true;
            public bool Accessible = true;
            public void Warn(string message)
            {
                Complete = false;
                if (Notes.Count < 5 && !Notes.Contains(message)) Notes.Add(message);
            }
        }

        private readonly string folder;
        private readonly Snapshot before;
        public SaveAudit(string folder)
        {
            this.folder = folder;
            before = Capture(folder);
        }

        private static Snapshot Capture(string folder)
        {
            var data = new Snapshot();
            try
            {
                if (String.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                { data.Accessible = false; data.Warn("The selected folder is unavailable."); return data; }
                var root = new DirectoryInfo(folder);
                if (root.Parent == null || (root.Attributes & FileAttributes.ReparsePoint) != 0)
                { data.Accessible = false; data.Warn("Choose a concrete game save directory below the drive root."); return data; }
                var pending = new Stack<KeyValuePair<DirectoryInfo, int>>();
                pending.Push(new KeyValuePair<DirectoryInfo, int>(root, 0));
                int seen = 0;
                while (pending.Count > 0)
                {
                    var next = pending.Pop();
                    try
                    {
                        foreach (var entry in next.Key.EnumerateFileSystemInfos())
                        {
                            if (++seen > EntryLimit)
                            { data.Warn("Entry limit reached (" + EntryLimit + ")."); return data; }
                            try
                            {
                                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                                { data.Warn("Linked files or folders were skipped."); continue; }
                                var sub = entry as DirectoryInfo;
                                if (sub != null)
                                {
                                    if (next.Value >= DepthLimit) data.Warn("Directory depth limit reached.");
                                    else pending.Push(new KeyValuePair<DirectoryInfo, int>(sub, next.Value + 1));
                                    continue;
                                }
                                var file = (FileInfo)entry;
                                string name = file.FullName.Substring(root.FullName.TrimEnd(Path.DirectorySeparatorChar,
                                    Path.AltDirectorySeparatorChar).Length + 1);
                                data.Entries[name] = new Entry { Bytes = file.Length, Ticks = file.LastWriteTimeUtc.Ticks };
                            }
                            catch (IOException) { data.Warn("Some file metadata was unavailable."); }
                            catch (UnauthorizedAccessException) { data.Warn("Some entries could not be accessed."); }
                        }
                    }
                    catch (UnauthorizedAccessException) { data.Warn("Some directories could not be accessed."); }
                    catch (IOException) { data.Warn("Some directories could not be enumerated."); }
                }
            }
            catch (Exception ex)
            { data.Accessible = false; data.Warn("Unable to read the selected folder: " + ex.Message); }
            return data;
        }

        public string Finish()
        {
            var after = Capture(folder);
            if (!before.Accessible || !after.Accessible)
                return "Save-file comparison unavailable. " + String.Join(" ", before.Notes.Concat(after.Notes).Distinct());
            var details = new List<string>();
            int added = 0, changed = 0, removed = 0;
            bool full = before.Complete && after.Complete;
            foreach (var name in before.Entries.Keys.Union(after.Entries.Keys, StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                Entry old, now;
                bool had = before.Entries.TryGetValue(name, out old), has = after.Entries.TryGetValue(name, out now);
                if (!had && has) { ++added; details.Add((full ? "Added: " : "Seen only at finish: ") + name + " (" + now.Bytes + " B)"); }
                else if (had && !has) { ++removed; details.Add((full ? "Removed: " : "Seen only at start: ") + name); }
                else if (old.Bytes != now.Bytes || old.Ticks != now.Ticks)
                { ++changed; details.Add("Changed: " + name + " (" + old.Bytes + " -> " + now.Bytes + " B)"); }
            }
            var report = new StringBuilder();
            report.AppendLine("Save-folder metadata comparison");
            report.AppendLine("Start: " + before.Entries.Count + " files; finish: " + after.Entries.Count + " files.");
            report.AppendLine((full ? "Added: " : "Only observed at finish: ") + added +
                " | Changed: " + changed + (full ? " | Removed: " : " | Only observed at start: ") + removed);
            if (!full) report.AppendLine("Partial scan. " + String.Join(" ", before.Notes.Concat(after.Notes).Distinct()));
            foreach (var item in details) report.AppendLine(item);
            return report.ToString().TrimEnd();
        }
    }
}
