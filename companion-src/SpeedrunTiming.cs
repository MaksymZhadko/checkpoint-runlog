using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace CheckpointDesktop {
    public sealed class SpeedrunSettings {
        public string Method = "Real time";
        public List<string> Splits = new List<string>();
        public bool AutoSplits = true, FinishOnLastSplit = false, ShowSplitInHud = true;
        public static readonly string[] Methods = { "Real time", "Real time without loads", "Game time", "Active time" };
        public SpeedrunSettings Copy() {
            var copy = new SpeedrunSettings { Method = Method, AutoSplits = AutoSplits, FinishOnLastSplit = FinishOnLastSplit, ShowSplitInHud = ShowSplitInHud,
                Splits = (Splits ?? new List<string>()).ToList() };
            copy.Validate(); return copy;
        }
        public void Validate() {
            if (!Methods.Contains(Method)) throw new InvalidDataException("Choose Real time, Real time without loads, Game time, or Active time.");
            if (Splits == null || Splits.Count > 200 || Splits.Any(s => !TimingEvents.SplitLabel(s)) ||
                Splits.Distinct(StringComparer.OrdinalIgnoreCase).Count() != Splits.Count)
                throw new InvalidDataException("Use up to 200 unique split names, one per line (1–120 characters, no pipes or control characters).");
        }
    }

    public static class TimingEvents {
        public const long MaxDurationMs = 366L * 24 * 60 * 60 * 1000;
        public static bool SplitLabel(string value) {
            return !String.IsNullOrWhiteSpace(value) && value.Length <= 120 && value.Trim() == value &&
                !value.Contains("|") && !value.Any(Char.IsControl);
        }
        public static bool Valid(string kind, string value) {
            if (kind == "LoadStart" || kind == "LoadEnd") return String.IsNullOrEmpty(value);
            if (kind == "LoadState") return value == "0" || value == "1";
            if (kind == "Split") return SplitLabel(value);
            if (kind == "Death") return value != null && Regex.IsMatch(value, @"\A[A-Za-z0-9_-]{1,64}\z");
            long ms;
            return kind == "GameTime" && value != null && Regex.IsMatch(value, @"\A(0|[1-9][0-9]{0,10})\z") &&
                Int64.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ms) && ms <= MaxDurationMs;
        }
    }

    public sealed class TimingSplit {
        public string Label, Source;
        public long RealTimeMs, ActiveTimeMs;
        public long? GameTimeMs, LoadRemovedMs, ElapsedMs, SegmentMs;
        public bool Skipped;
        public TimingSplit Copy() { return (TimingSplit)MemberwiseClone(); }
    }

    public sealed class SpeedrunEvidence {
        public string Format = "checkpoint.timing/1", Method, DurationMethod, StartSource, CommunityKey = "";
        public string[] SplitPlan;
        public List<TimingSplit> Splits;
        public long RealTimeMs, ActiveTimeMs, ManualPauseMs, ObservedLoadMs;
        public long? GameTimeMs, LoadRemovedMs, TimedMs;
        public long InitialLoadSampleDelayMs;
        public int ManualPauses;
        public bool GameTimeFresh, LoadStateFresh, LoadCoverageComplete, LoadCoverageLost, TimingAvailable, CompleteRoute, Practice, SawLoadSignals, UsesRealTimeFallback;
        public string[] Notes;
    }

    // RTA is monotonic and includes every manual pause. Game time is a sampled adapter
    // value; process detection and a stopped practice clock never invent it.
    public sealed class SpeedrunTimer {
        readonly Func<long> source;
        readonly HashSet<string> consumedSignals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<TimingSplit> splits = new List<TimingSplit>();
        long lastNow, startedAt, finishedAt, pauseAt, pauseTotal, loadAt, loadTotal, gameTimeAt;
        long loadHeartbeatAt, coveredLoadAt, coveredLoadTotal, initialLoadDelay;
        long? gameTime;
        long? finishedLoadRemoved;
        bool active, paused, finished, loading, sawLoads;
        bool loadStateSeen, coveredLoading, loadCoverageLost, finishedLoadFresh;
        int pauses;
        public SpeedrunSettings Settings { get; private set; }
        public IList<TimingSplit> Splits { get { return splits.AsReadOnly(); } }
        public SpeedrunTimer() : this(MonotonicSource()) { }
        public SpeedrunTimer(Func<long> milliseconds) {
            if (milliseconds == null) throw new ArgumentNullException("milliseconds");
            source = milliseconds; Settings = new SpeedrunSettings();
        }
        static Func<long> MonotonicSource() { var watch = Stopwatch.StartNew(); return () => watch.ElapsedMilliseconds; }
        long Now() { lastNow = Math.Max(lastNow, Math.Max(0, source())); return lastNow; }
        long Endpoint { get { return finished ? finishedAt : active ? Now() : 0; } }
        static long Bounded(long value) { return Math.Max(0, Math.Min(TimingEvents.MaxDurationMs, value)); }
        public bool IsRunning { get { return active && !paused; } }
        public bool IsActive { get { return active; } }
        public bool HasFinished { get { return finished; } }
        public long RealTimeMilliseconds { get { return active || finished ? Bounded(Endpoint - startedAt) : 0; } }
        public long PausedMilliseconds { get { return Bounded(pauseTotal + (paused ? Endpoint - pauseAt : 0)); } }
        public long ActiveTimeMilliseconds { get { return Math.Max(0, RealTimeMilliseconds - PausedMilliseconds); } }
        public bool GameTimeFresh { get { return gameTime.HasValue && Endpoint - gameTimeAt <= 3000; } }
        public long? GameTimeMilliseconds { get { return gameTime; } }
        public bool IsLoading { get { return coveredLoading; } }
        public bool LoadStateFresh { get { return finished ? finishedLoadFresh : loadStateSeen && Endpoint - loadHeartbeatAt <= 3000; } }
        public bool LoadCoverageLost { get { CheckLoadCoverage(Endpoint); return loadCoverageLost; } }
        bool CheckLoadCoverage(long endpoint) {
            if (active && loadStateSeen && endpoint - loadHeartbeatAt > 3000) loadCoverageLost = true;
            return loadStateSeen && !loadCoverageLost && endpoint - loadHeartbeatAt <= 3000;
        }
        public long? LoadRemovedMilliseconds {
            get {
                if (finished) return finishedLoadRemoved;
                return LoadRemovedAt(Endpoint);
            }
        }
        long? LoadRemovedAt(long end) {
            if (!active || !CheckLoadCoverage(end)) return null;
            long load = coveredLoadTotal + (coveredLoading ? Math.Max(0, end - coveredLoadAt) : 0);
            return Math.Max(0, Bounded(end - startedAt) - Bounded(load));
        }
        public long ElapsedMilliseconds { get { return TimedMilliseconds ?? 0; } }
        public long? TimedMilliseconds {
            get { return Settings.Method == "Real time without loads" ? LoadRemovedMilliseconds : Settings.Method == "Game time" ? (GameTimeFresh ? gameTime : null) :
                (long?)(Settings.Method == "Active time" ? ActiveTimeMilliseconds : RealTimeMilliseconds); }
        }
        public bool UsesRealTimeFallback { get { return Settings.Method == "Game time" && (!GameTimeFresh || splits.Any(s => !s.GameTimeMs.HasValue)) ||
            Settings.Method == "Real time without loads" && (!LoadRemovedMilliseconds.HasValue || splits.Any(s => !s.LoadRemovedMs.HasValue)); } }
        public long ReportMilliseconds { get { return UsesRealTimeFallback ? RealTimeMilliseconds : ElapsedMilliseconds; } }
        public List<RunSplit> LegacySplits() {
            bool fallback = UsesRealTimeFallback; long previous = 0; var result = new List<RunSplit>();
            foreach (var item in splits) {
                long value = fallback || Settings.Method == "Real time" ? item.RealTimeMs : Settings.Method == "Active time" ? item.ActiveTimeMs :
                    Settings.Method == "Real time without loads" ? item.LoadRemovedMs.Value : item.GameTimeMs.Value;
                result.Add(new RunSplit { label = item.Label + (item.Skipped ? " [skipped]" : ""), elapsed = value, segment = value - previous });
                previous = value;
            }
            return result;
        }
        public string NextSplit { get { return splits.Count < Settings.Splits.Count ? Settings.Splits[splits.Count] : ""; } }
        public bool RouteComplete { get { return Settings.Splits.Count > 0 && splits.Count == Settings.Splits.Count && splits.All(s => !s.Skipped); } }
        public void Begin(SpeedrunSettings settings, bool? initialLoadState = null, long initialLoadStateAgeMs = 0) {
            Settings = (settings ?? new SpeedrunSettings()).Copy(); Reset(); startedAt = Now(); active = true;
            if (initialLoadState.HasValue && initialLoadStateAgeMs >= 0 && initialLoadStateAgeMs <= 3000) {
                loadStateSeen = sawLoads = true; coveredLoading = loading = initialLoadState.Value;
                loadHeartbeatAt = startedAt - initialLoadStateAgeMs; coveredLoadAt = loadAt = startedAt;
            }
        }
        public void Restart() { Begin(Settings); }
        public void Start() {
            if (!active) { if (!finished) Begin(Settings); return; }
            if (!paused) return;
            pauseTotal += Math.Max(0, Now() - pauseAt); paused = false;
        }
        public void Stop() { if (!active || paused) return; pauseAt = Now(); paused = true; pauses++; }
        public void Reset() {
            active = paused = finished = loading = sawLoads = false;
            loadStateSeen = coveredLoading = loadCoverageLost = finishedLoadFresh = false;
            startedAt = finishedAt = pauseAt = pauseTotal = loadAt = loadTotal = gameTimeAt = 0;
            loadHeartbeatAt = coveredLoadAt = coveredLoadTotal = initialLoadDelay = 0; finishedLoadRemoved = null;
            gameTime = null; pauses = 0; splits.Clear(); consumedSignals.Clear();
        }
        public bool ObserveGameTime(long milliseconds) {
            if (!active || milliseconds < 0 || milliseconds > TimingEvents.MaxDurationMs || (gameTime.HasValue && milliseconds < gameTime.Value)) return false;
            gameTime = milliseconds; gameTimeAt = Now(); return true;
        }
        public bool ObserveLoad(bool isLoading) {
            if (!active) return false;
            sawLoads = true;
            if (loading == isLoading) return false;
            long now = Now();
            if (isLoading) loadAt = now; else loadTotal += Math.Max(0, now - loadAt);
            loading = isLoading; return true;
        }
        public bool ObserveLoadState(bool isLoading) {
            if (!active) return false;
            long now = Now();
            if (!loadStateSeen) {
                loadStateSeen = true; initialLoadDelay = Math.Max(0, now - startedAt);
                // The first post-start sample has a three-second startup grace. Its
                // unobserved arrival delay stays in RTA and is never removed as loading.
                if (initialLoadDelay > 3000) loadCoverageLost = true;
                coveredLoadAt = now; coveredLoading = isLoading;
            } else {
                CheckLoadCoverage(now);
                if (coveredLoading != isLoading) {
                    if (coveredLoading) coveredLoadTotal += Math.Max(0, now - coveredLoadAt);
                    else coveredLoadAt = now;
                    coveredLoading = isLoading;
                }
            }
            loadHeartbeatAt = now; ObserveLoad(isLoading); return !loadCoverageLost;
        }
        public TimingSplit Split(string label = null, string evidence = "Manual") {
            if (!IsRunning || splits.Count >= 200 || (Settings.Splits.Count > 0 && splits.Count >= Settings.Splits.Count)) return null;
            bool adapter = evidence == "Adapter";
            string expected = NextSplit;
            if (adapter && (!Settings.AutoSplits || !TimingEvents.SplitLabel(label) ||
                consumedSignals.Contains(label) || (expected.Length > 0 && !String.Equals(expected, label, StringComparison.OrdinalIgnoreCase)))) return null;
            if (expected.Length > 0) label = expected;
            else if (String.IsNullOrWhiteSpace(label)) label = "Split " + (splits.Count + 1);
            if (!TimingEvents.SplitLabel(label)) return null;
            var item = CaptureSplit(label, evidence, false);
            if (adapter) consumedSignals.Add(label);
            splits.Add(item); return item;
        }
        TimingSplit CaptureSplit(string label, string evidence, bool skipped) {
            long end = Endpoint, real = Bounded(end - startedAt);
            long activeTime = Math.Max(0, real - Bounded(pauseTotal + (paused ? end - pauseAt : 0)));
            long? game = gameTime.HasValue && end - gameTimeAt <= 3000 ? gameTime : null;
            long? loadRemoved = LoadRemovedAt(end);
            long? total = skipped ? null : Settings.Method == "Game time" ? game : Settings.Method == "Real time without loads" ? loadRemoved :
                (long?)(Settings.Method == "Active time" ? activeTime : real);
            var previous = splits.LastOrDefault();
            long? segment = total.HasValue && (previous == null || (!previous.Skipped && previous.ElapsedMs.HasValue))
                ? (long?)(total.Value - (previous == null ? 0 : previous.ElapsedMs.Value)) : null;
            return new TimingSplit { Label = label, Source = evidence, Skipped = skipped, RealTimeMs = real,
                ActiveTimeMs = activeTime, GameTimeMs = game, LoadRemovedMs = loadRemoved,
                ElapsedMs = total, SegmentMs = segment.HasValue && segment.Value >= 0 ? segment : null };
        }
        public bool Undo() { if (!active || splits.Count == 0) return false; splits.RemoveAt(splits.Count - 1); return true; }
        public bool Skip() {
            if (!active || Settings.Splits.Count == 0 || splits.Count >= Settings.Splits.Count) return false;
            splits.Add(CaptureSplit(NextSplit, "Manual skip", true)); return true;
        }
        public void Finish(bool recordLastSplit = true) {
            if (!active) return;
            if (recordLastSplit && IsRunning && Settings.Splits.Count - splits.Count == 1) Split(null, "Finish");
            finishedAt = Now();
            finishedLoadRemoved = LoadRemovedAt(finishedAt); finishedLoadFresh = loadStateSeen && finishedAt - loadHeartbeatAt <= 3000;
            // A configured final checkpoint is the finish timestamp. Saving later does not
            // add time. Interrupted/reset attempts retain the actual interruption timestamp.
            if (recordLastSplit && RouteComplete && splits.Count > 0) {
                var last = splits[splits.Count - 1];
                finishedAt = startedAt + last.RealTimeMs;
                pauseTotal = Math.Max(0, last.RealTimeMs - last.ActiveTimeMs);
                gameTime = last.GameTimeMs; gameTimeAt = finishedAt;
                finishedLoadRemoved = last.LoadRemovedMs; finishedLoadFresh = last.LoadRemovedMs.HasValue;
                loadCoverageLost = !last.LoadRemovedMs.HasValue && loadStateSeen;
                paused = false;
            }
            if (paused) { pauseTotal += Math.Max(0, finishedAt - pauseAt); paused = false; }
            if (loading) { loadTotal += Math.Max(0, finishedAt - loadAt); loading = false; }
            active = false; finished = true;
        }
        public SpeedrunEvidence Snapshot(string sourceName) {
            var notes = new List<string>();
            if (Settings.Method == "Active time") notes.Add("Active time excludes manual pauses and is practice timing.");
            if (pauses > 0) notes.Add("Manual pauses occurred. RTA continued during those pauses.");
            if (UsesRealTimeFallback) notes.Add("Some adapter timing evidence is unavailable or stale; durationMs and legacy splits contain consistent RTA fallback values.");
            if (Settings.Method == "Real time without loads") {
                notes.Add("Load removal uses CP|LoadState heartbeats. Every heartbeat gap must be at most three seconds; a gap invalidates this attempt's load-removed timing.");
                if (initialLoadDelay > 0) notes.Add("The first " + initialLoadDelay.ToString(CultureInfo.InvariantCulture) + " ms before the initial load-state sample stayed in RTA; no unobserved startup time was removed.");
                if (!LoadRemovedMilliseconds.HasValue) notes.Add(loadCoverageLost ? "Load-state coverage was incomplete. Restart the attempt after fixing the adapter." : "No fresh load-state coverage was established.");
            }
            if (Settings.Splits.Count > 0 && !RouteComplete) notes.Add("The configured split route is incomplete or contains skipped splits.");
            notes.Add("Local timing evidence is not speedrun.com verification. Review the selected community rules and recording.");
            return new SpeedrunEvidence { Method = Settings.Method, DurationMethod = UsesRealTimeFallback ? "Real time" : Settings.Method, UsesRealTimeFallback = UsesRealTimeFallback, StartSource = sourceName ?? "", SplitPlan = Settings.Splits.ToArray(),
                Splits = splits.Select(s => s.Copy()).ToList(), RealTimeMs = RealTimeMilliseconds, ActiveTimeMs = ActiveTimeMilliseconds,
                ManualPauseMs = PausedMilliseconds, ManualPauses = pauses, GameTimeMs = gameTime,
                LoadRemovedMs = LoadRemovedMilliseconds, LoadStateFresh = LoadStateFresh, LoadCoverageComplete = LoadRemovedMilliseconds.HasValue && splits.All(s => s.LoadRemovedMs.HasValue),
                LoadCoverageLost = LoadCoverageLost, InitialLoadSampleDelayMs = initialLoadDelay,
                GameTimeFresh = GameTimeFresh, TimedMs = TimedMilliseconds, TimingAvailable = TimedMilliseconds.HasValue && !UsesRealTimeFallback,
                CompleteRoute = Settings.Splits.Count == 0 || RouteComplete, Practice = Settings.Method == "Active time" || pauses > 0 || splits.Any(s => s.Skipped),
                SawLoadSignals = sawLoads, ObservedLoadMs = Math.Min(RealTimeMilliseconds, Bounded(loadTotal + (loading ? Endpoint - loadAt : 0))), Notes = notes.ToArray() };
        }
    }

    public sealed class SpeedrunComparison {
        public RunReport PersonalBest;
        public long? SumOfBestMs;
        public List<long?> BestSegments = new List<long?>();
        public int MatchingRuns;
        static bool Sequence(IEnumerable<string> left, IEnumerable<string> right) {
            return left != null && right != null && left.SequenceEqual(right, StringComparer.Ordinal);
        }
        public static SpeedrunComparison Build(IEnumerable<RunReport> reports, string appId, string category, SpeedrunSettings settings, string startSource, string communityKey = "") {
            var result = new SpeedrunComparison();
            if (settings == null) return result;
            try { settings.Validate(); } catch (InvalidDataException) { return result; }
            var matches = (reports ?? Enumerable.Empty<RunReport>()).Where(r => r != null && r.appId == appId && r.category == category &&
                r.outcome == "Completed" && r.timing != null && r.timing.Format == "checkpoint.timing/1" && r.timing.Method == settings.Method &&
                r.timing.StartSource == startSource && (r.timing.CommunityKey ?? "") == (communityKey ?? "") && r.timing.TimingAvailable && r.timing.TimedMs.HasValue && r.timing.TimedMs.Value >= 0 &&
                r.timing.TimedMs.Value <= TimingEvents.MaxDurationMs && r.timing.CompleteRoute && !r.timing.Practice && !r.timing.UsesRealTimeFallback &&
                (r.timing.Method != "Real time without loads" || r.timing.LoadCoverageComplete && r.timing.LoadStateFresh && !r.timing.LoadCoverageLost && r.timing.LoadRemovedMs == r.timing.TimedMs) &&
                Sequence(r.timing.SplitPlan, settings.Splits) && ValidSplits(r.timing)).ToList();
            result.MatchingRuns = matches.Count;
            result.PersonalBest = matches.OrderBy(r => r.timing.TimedMs.Value).FirstOrDefault();
            for (int i = 0; i < settings.Splits.Count; i++) {
                int index = i;
                var values = matches.Select(r => r.timing.Splits[index].SegmentMs).Where(v => v.HasValue).Select(v => v.Value).ToList();
                result.BestSegments.Add(values.Count == 0 ? (long?)null : values.Min());
            }
            if (result.BestSegments.Count > 0 && result.BestSegments.All(v => v.HasValue)) result.SumOfBestMs = result.BestSegments.Sum(v => v.Value);
            return result;
        }
        static bool ValidSplits(SpeedrunEvidence evidence) {
            if (evidence.Splits == null || evidence.SplitPlan == null || evidence.Splits.Count > 200 ||
                (evidence.SplitPlan.Length > 0 && evidence.Splits.Count != evidence.SplitPlan.Length)) return false;
            long previous = 0;
            for (int i = 0; i < evidence.Splits.Count; i++) {
                var split = evidence.Splits[i];
                if (split == null || split.Skipped || !split.ElapsedMs.HasValue || !split.SegmentMs.HasValue ||
                    split.ElapsedMs.Value < previous || split.ElapsedMs.Value > evidence.TimedMs.Value || split.SegmentMs.Value != split.ElapsedMs.Value - previous ||
                    (evidence.SplitPlan.Length > 0 && split.Label != evidence.SplitPlan[i])) return false;
                if (evidence.Method == "Real time without loads" && (!split.LoadRemovedMs.HasValue || split.LoadRemovedMs != split.ElapsedMs ||
                    split.LoadRemovedMs.Value < 0 || split.LoadRemovedMs.Value > split.RealTimeMs)) return false;
                previous = split.ElapsedMs.Value;
            }
            return true;
        }
        public long? SplitDelta(int index, long? time) {
            if (!time.HasValue || PersonalBest == null || index < 0 || index >= PersonalBest.timing.Splits.Count) return null;
            var target = PersonalBest.timing.Splits[index].ElapsedMs;
            return target.HasValue ? (long?)(time.Value - target.Value) : null;
        }
    }

    public sealed class TimingHudSummary {
        public string Code, Title, Hint;
        public static TimingHudSummary Build(SpeedrunTimer timer, SpeedrunComparison comparison) {
            if (timer == null || !timer.IsActive || !timer.Settings.ShowSplitInHud || timer.Settings.Splits.Count == 0) return null;
            int count = timer.Splits.Count, total = timer.Settings.Splits.Count;
            var last = count > 0 ? timer.Splits[count - 1] : null;
            long? delta = last == null || last.Skipped || comparison == null ? null : comparison.SplitDelta(count - 1, last.ElapsedMs);
            string detail = last == null ? "First checkpoint pending" : last.Skipped ? "Last checkpoint skipped" :
                last.ElapsedMs.HasValue ? "Last " + Disk.Time(last.ElapsedMs.Value) : "Last checkpoint timing unavailable";
            if (delta.HasValue) detail += " · PB " + (delta.Value < 0 ? "−" : "+") + Disk.Time(Math.Abs(delta.Value));
            return new TimingHudSummary { Code = "S" + Math.Min(count + 1, total) + "/" + total,
                Title = timer.NextSplit.Length > 0 ? "Next: " + timer.NextSplit : "Route reached · save with Finish",
                Hint = count + "/" + total + " splits · " + detail + " · " + timer.Settings.Method };
        }
    }

    public static class LiveSplitExport {
        // Schema: https://github.com/LiveSplit/LiveSplit/blob/master/src/LiveSplit.Core/Model/RunSavers/XMLRunSaver.cs
        static string Time(long ms) {
            if (ms < 0 || ms > TimingEvents.MaxDurationMs) throw new InvalidDataException("Run duration is outside the export limit.");
            return TimeSpan.FromMilliseconds(ms).ToString("c", CultureInfo.InvariantCulture);
        }
        static void Times(XmlWriter writer, long? real, long? game) {
            if (real.HasValue) writer.WriteElementString("RealTime", Time(real.Value));
            if (game.HasValue) writer.WriteElementString("GameTime", Time(game.Value));
        }
        public static string Create(RunReport report) {
            if (report == null || report.timing == null || report.timing.Splits == null) throw new InvalidDataException("This report predates detailed timing evidence.");
            var evidence = report.timing;
            var source = evidence.Splits;
            if (source.Count > 200 || source.Any(s => s == null || !TimingEvents.SplitLabel(s.Label))) throw new InvalidDataException("Invalid split evidence.");
            string[] plan = evidence.SplitPlan != null && evidence.SplitPlan.Length > 0 ? evidence.SplitPlan : source.Select(s => s.Label).ToArray();
            if (plan.Length == 0) plan = new[] { "Finish" };
            if (plan.Length > 200 || plan.Any(s => !TimingEvents.SplitLabel(s))) throw new InvalidDataException("Invalid split route.");
            var output = new StringBuilder();
            var options = new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true, CheckCharacters = true };
            using (var writer = XmlWriter.Create(output, options)) {
                writer.WriteStartElement("Run"); writer.WriteAttributeString("version", "1.7.0");
                writer.WriteComment("Checkpoint local attempt. RealTime is RTA; GameTime exists only for fresh adapter samples. Review community rules before submitting.");
                writer.WriteElementString("GameIcon", ""); writer.WriteElementString("GameName", report.game ?? ""); writer.WriteElementString("CategoryName", report.category ?? "");
                writer.WriteElementString("LayoutPath", ""); writer.WriteStartElement("Metadata");
                writer.WriteStartElement("Run"); writer.WriteAttributeString("id", ""); writer.WriteEndElement();
                writer.WriteStartElement("Platform"); writer.WriteAttributeString("usesEmulator", "False"); writer.WriteEndElement();
                writer.WriteElementString("Region", ""); writer.WriteElementString("Variables", "");
                writer.WriteStartElement("CustomVariables"); writer.WriteStartElement("Variable"); writer.WriteAttributeString("name", "Checkpoint timing method");
                writer.WriteString(evidence.Method ?? "Real time"); writer.WriteEndElement();
                if (evidence.LoadRemovedMs.HasValue) { writer.WriteStartElement("Variable"); writer.WriteAttributeString("name", "Checkpoint load-removed time"); writer.WriteString(Time(evidence.LoadRemovedMs.Value)); writer.WriteEndElement(); }
                writer.WriteEndElement(); writer.WriteEndElement();
                writer.WriteElementString("Offset", "00:00:00"); writer.WriteElementString("AttemptCount", "1");
                writer.WriteStartElement("AttemptHistory"); writer.WriteStartElement("Attempt"); writer.WriteAttributeString("id", "1");
                bool complete = report.outcome == "Completed" && evidence.CompleteRoute;
                if (complete) Times(writer, evidence.RealTimeMs, evidence.GameTimeFresh ? evidence.GameTimeMs : null);
                writer.WriteEndElement(); writer.WriteEndElement(); writer.WriteStartElement("Segments");
                long priorReal = 0; long? priorGame = 0;
                for (int i = 0; i < plan.Length; i++) {
                    var split = i < source.Count ? source[i] : null;
                    long? real = split == null ? (plan.Length == 1 && source.Count == 0 && complete ? (long?)evidence.RealTimeMs : null) :
                        (split.Skipped ? null : (long?)split.RealTimeMs);
                    long? game = split == null ? (plan.Length == 1 && source.Count == 0 && complete && evidence.GameTimeFresh ? evidence.GameTimeMs : null) :
                        (split.Skipped ? null : split.GameTimeMs);
                    long? realSegment = real.HasValue ? (long?)(real.Value - priorReal) : null;
                    long? gameSegment = game.HasValue && priorGame.HasValue ? (long?)(game.Value - priorGame.Value) : null;
                    writer.WriteStartElement("Segment"); writer.WriteElementString("Name", plan[i]); writer.WriteElementString("Icon", "");
                    writer.WriteStartElement("SplitTimes"); writer.WriteStartElement("SplitTime"); writer.WriteAttributeString("name", "Personal Best");
                    if (complete) Times(writer, real, game); writer.WriteEndElement(); writer.WriteEndElement();
                    writer.WriteStartElement("BestSegmentTime");
                    if (complete && !evidence.Practice) Times(writer, realSegment, gameSegment);
                    writer.WriteEndElement(); writer.WriteStartElement("SegmentHistory");
                    if (real.HasValue || game.HasValue) { writer.WriteStartElement("Time"); writer.WriteAttributeString("id", "1"); Times(writer, realSegment, gameSegment); writer.WriteEndElement(); }
                    writer.WriteEndElement(); writer.WriteEndElement();
                    if (real.HasValue) priorReal = real.Value;
                    priorGame = game;
                }
                writer.WriteEndElement(); writer.WriteElementString("AutoSplitterSettings", ""); writer.WriteEndElement();
            }
            return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + output;
        }
    }
}
