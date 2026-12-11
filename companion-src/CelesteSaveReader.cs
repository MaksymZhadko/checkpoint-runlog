using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;

namespace CheckpointDesktop
{
    // Standard desktop slot files. Save writes describe persisted chapter state; input and room transitions
    // may precede them. The initial snapshot establishes a baseline without ending an active run.
    public sealed class CelesteSaveReader
    {
        private static readonly string[] Zones = { "Prologue", "Forsaken City", "Old Site", "Celestial Resort",
            "Golden Ridge", "Mirror Temple", "Reflection", "The Summit" };
        private readonly string path;
        private readonly HashSet<string> recorded = new HashSet<string>(StringComparer.Ordinal);
        private long lastWrite = -1, lastSize = -1;
        private bool initialized;
        private string zone;
        public string Status { get; private set; }
        public DateTime? ObservedUtc { get; private set; }
        public string ObservedMode { get; private set; }

        public CelesteSaveReader(string slotPath)
        {
            path = slotPath;
            Status = "Waiting for a numbered Celeste save slot.";
        }

        public List<RouteEvent> Poll()
        {
            var events = new List<RouteEvent>();
            if (String.IsNullOrEmpty(path) || !Regex.IsMatch(Path.GetFileName(path), @"^\d+\.celeste$", RegexOptions.IgnoreCase))
            { Status = "Choose a numbered .celeste save slot."; return events; }
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists) { Status = "Waiting for the selected Celeste save slot."; return events; }
                if (file.Length > 8 * 1024 * 1024) { Status = "Celeste slot exceeds the 8 MiB reader limit."; return events; }
                var stamp = file.LastWriteTimeUtc.Ticks;
                var size = file.Length;
                if (stamp == lastWrite && size == lastSize) return events;

                var xml = new XmlDocument { XmlResolver = null };
                var options = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                    MaxCharactersInDocument = 8 * 1024 * 1024, IgnoreComments = true };
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = XmlReader.Create(stream, options)) { xml.Load(reader); }

                var areas = xml.SelectNodes("/SaveData/Areas/AreaStats");
                if (areas == null || areas.Count == 0) { Status = "Waiting for complete Celeste chapter data."; return events; }
                var present = new HashSet<string>(StringComparer.Ordinal);
                var ids = new HashSet<int>();
                foreach (XmlElement area in areas)
                {
                    int id;
                    if (!Int32.TryParse(area.GetAttribute("ID"), out id) || id < 0 || id >= Zones.Length || !Vanilla(area)) continue;
                    if (!ids.Add(id)) throw new InvalidDataException("Duplicate chapter data.");
                    var firstMode = area.SelectSingleNode("Modes/AreaModeStats[1]") as XmlElement;
                    bool complete;
                    if (firstMode == null || !Boolean.TryParse(firstMode.GetAttribute("Completed"), out complete))
                        throw new InvalidDataException("Incomplete chapter modes.");
                    if (id > 0 && complete) present.Add("C" + id.ToString("00", System.Globalization.CultureInfo.InvariantCulture));
                    if (id == 1 && String.Equals(area.GetAttribute("Cassette"), "true", StringComparison.OrdinalIgnoreCase))
                        present.Add("T01");
                }
                if (!ids.Contains(0)) { Status = "Unrecognized Celeste chapter table."; return events; }

                // The saved session is preferred; LastArea is the last selected chapter when no session is present.
                var location = xml.SelectSingleNode("/SaveData/CurrentSession/Area") as XmlElement ??
                    xml.SelectSingleNode("/SaveData/LastArea") as XmlElement;
                string nextZone = "Other area";
                int chapter;
                if (location != null && Vanilla(location) && location.GetAttribute("Mode") == "Normal" &&
                    Int32.TryParse(location.GetAttribute("ID"), out chapter) && chapter >= 0 && chapter < Zones.Length)
                    nextZone = Zones[chapter];
                // A newly written save is evidence even when its chapter did not change.
                // The timestamp below stays at the file's write time when Poll returns no changes.
                events.Add(new RouteEvent { Kind = "Zone", Value = nextZone });
                var added = present.Where(code => !recorded.Contains(code)).OrderBy(code => code).ToArray();
                foreach (var code in added) events.Add(new RouteEvent { Kind = "FlagComplete", Value = code, Baseline = !initialized });
                // This is a first-clear signal, observed on disk. Keep a high-water mark if an older slot reappears.
                if (initialized && added.Contains("C07")) events.Add(new RouteEvent { Kind = "RunFinish", Value = "" });

                recorded.UnionWith(present);
                zone = nextZone; initialized = true; lastWrite = stamp; lastSize = size;
                ObservedUtc = file.LastWriteTimeUtc;
                ObservedMode = nextZone == "Other area" ? "" : "A-Side";
                Status = "Celeste save " + Path.GetFileName(path) + " | Last saved area: " + zone +
                    (present.Contains("C07") ? " | Summit A-Side cleared." : " | Watching first Summit A-Side clear.");
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is XmlException || ex is InvalidDataException || ex is UnauthorizedAccessException)) throw;
                Status = "Waiting for a readable Celeste slot: " + ex.Message;
            }
            return events;
        }

        private static bool Vanilla(XmlElement area)
        {
            var sid = area.GetAttribute("SID");
            return String.IsNullOrEmpty(sid) || sid.StartsWith("Celeste/", StringComparison.Ordinal);
        }
    }
}
