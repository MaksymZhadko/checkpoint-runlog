using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace CheckpointDesktop {
    public partial class ConsoleWindow {
        readonly ComboBox timingMethod = Choice();
        readonly TextBox timingRoute = Input(), timingCategory = Input();
        readonly CheckBox timingAutoSplits = Check("Use compatible adapter split events"), timingAutoFinish = Check("Finish automatically at the final split"),
            timingShowSplits = Check("Show the next split and PB delta in the in-game HUD");
        readonly Label timingClock = Note(), timingState = Note(), timingBest = Note(), timingNext = Note();
        readonly ListBox timingSplitList = List(), timingReportList = List();
        readonly Button timingStart = Button("Start"), timingPause = Button("Practice pause"), timingSplit = Button("Split"), timingUndo = Button("Undo split"),
            timingSkip = Button("Skip checkpoint"), timingFinish = Button("Finish"), timingReset = Button("Reset");
        readonly List<RunReport> timingReports = new List<RunReport>();
        readonly List<string> timingReportPaths = new List<string>();
        string timingRowsSignature = "";
        bool timingPageBuilt;

        void BuildSpeedrunPage() {
            var page = Page("Speedrun workbench");
            var live = Section("Current attempt", "clock");
            timingClock.Font = new Font("Consolas", 30, FontStyle.Bold); timingClock.ForeColor = Ink;
            live.Place(timingClock, 54); live.Place(timingState, 48); live.Place(timingNext);
            Primary(timingStart);
            timingStart.Click += (s,e) => BeginRun("Manual"); timingPause.Click += (s,e) => PauseRun();
            timingSplit.Click += (s,e) => AddSplit(); timingUndo.Click += (s,e) => UndoSplit();
            timingSkip.Click += (s,e) => SkipSplit(); timingFinish.Click += (s,e) => FinishRun("Manual", "Completed");
            timingReset.Click += (s,e) => ResetRun();
            Actions(live, timingStart, timingPause, timingSplit, timingUndo, timingSkip, timingFinish, timingReset);
            TextNote(live, "Real time includes manual pauses. Active time is practice timing. Game time needs CP|GameTime samples; Real time without loads needs CP|LoadState heartbeats at most three seconds apart. A final configured split marks the finish timestamp; Finish saves that result.");
            live.Place(timingSplitList, 185); page.Place(live);
            var setup = Section("Split setup", "flag");
            Field(setup, "Category / personal route name", timingCategory);
            timingMethod.Items.AddRange(SpeedrunSettings.Methods.Cast<object>().ToArray());
            Field(setup, "Displayed timing method", timingMethod);
            timingRoute.Multiline = true; timingRoute.ScrollBars = ScrollBars.Vertical;
            Field(setup, "Ordered checkpoints · one unique name per line", timingRoute, 145);
            setup.Place(timingAutoSplits, 28); setup.Place(timingAutoFinish, 28); setup.Place(timingShowSplits, 28);
            timingShowSplits.CheckedChanged += (s,e) => {
                if(selected==null)return;var settings=prefs.For(selected.Id).Timing??new SpeedrunSettings();
                if(settings.ShowSplitInHud==timingShowSplits.Checked)return;
                settings.ShowSplitInHud=timingShowSplits.Checked;prefs.For(selected.Id).Timing=settings;
                if(active)clock.Settings.ShowSplitInHud=timingShowSplits.Checked;
                Persist();UpdateHUD();
            };
            TextNote(setup, "Turn split focus off to keep your pinned achievement in the HUD. The split focus appears only during an active attempt with configured checkpoints.");
            TextNote(setup, "Automatic splits require CP|Split|checkpoint-name from your adapter and follow the next checkpoint exactly. Launch detection alone starts a session clock; it does not identify category start rules, game loading or completion.");
            var row = Actions(setup);
            Action(row, "Save split setup", (s,e) => SaveSpeedrunSetup());
            Action(row, "Use route areas", (s,e) => {
                if (active) { Message("Finish or reset the current attempt before editing checkpoints."); return; }
                if (pack == null || pack.Zones.Length == 0) { Message("This game has no bundled route areas. Enter your own checkpoint names."); return; }
                timingRoute.Lines = pack.Zones.Distinct(StringComparer.OrdinalIgnoreCase).Take(200).ToArray();
                Message("Route area names copied. Edit the checkpoints and save. Area changes do not automatically count as speedrun splits.");
            });
            Action(row, "Automatic start settings", (s,e) => Go(3));
            Action(row, "speedrun.com categories", (s,e) => Go(10));
            page.Place(setup);
            var best = Section("Personal comparisons", "trophy"); best.Place(timingBest);
            TextNote(best, "PB and sum of best compare completed, unpaused attempts with the same game, category, split order, timing method, start source and saved speedrun.com category settings. Skipped, incomplete and practice runs remain in history without setting these comparisons.");
            page.Place(best);
            var exports = Section("Run history & exports", "report"); exports.Place(timingReportList, 160);
            TextNote(exports, "Select a saved attempt to export its detailed JSON report or a LiveSplit .lss file. JSON retains every timing method and its coverage. LiveSplit preserves RTA and observed game time; load-removed totals are separate metadata. Exports do not submit or verify a run.");
            var actions = Actions(exports);
            Action(actions, "Export JSON report", (s,e) => ExportTimingReport(false));
            Action(actions, "Export LiveSplit splits", (s,e) => ExportTimingReport(true));
            Action(actions, "Refresh history", (s,e) => ReloadHistory());
            Action(actions, "Open reports folder", (s,e) => OpenFolder(Disk.Reports));
            page.Place(exports);
            foreach (var label in new[] { timingBest, timingNext }) label.TextChanged += (s,e) => LayoutPage(tabs.SelectedTab);
            timingPageBuilt = true;
        }

        void RefreshSpeedrunPage() {
            if (!timingPageBuilt || selected == null) return;
            var settings = prefs.For(selected.Id).Timing ?? new SpeedrunSettings();
            if (!SpeedrunSettings.Methods.Contains(settings.Method)) settings.Method = "Real time";
            if (settings.Splits == null) settings.Splits = new List<string>();
            prefs.For(selected.Id).Timing = settings;
            timingCategory.Text = prefs.For(selected.Id).Category;
            timingMethod.SelectedItem = settings.Method;
            timingRoute.Lines = (settings.Splits ?? new List<string>()).ToArray();
            timingAutoSplits.Checked = settings.AutoSplits; timingAutoFinish.Checked = settings.FinishOnLastSplit;
            timingShowSplits.Checked = settings.ShowSplitInHud;
            timingRowsSignature = ""; RefreshTimingHistory(); RefreshTimingComparison(); UpdateSpeedrunLive();
        }
        void SaveSpeedrunSetup() {
            if (selected == null) return;
            if (active) { Message("Finish or reset this attempt before changing its split setup."); return; }
            try {
                var setup = new SpeedrunSettings { Method = Convert.ToString(timingMethod.SelectedItem),
                    Splits = timingRoute.Lines.Select(s => s.Trim()).Where(s => s.Length > 0).ToList(),
                    AutoSplits = timingAutoSplits.Checked, FinishOnLastSplit = timingAutoFinish.Checked, ShowSplitInHud = timingShowSplits.Checked };
                setup.Validate();
                string categoryName = timingCategory.Text.Trim();
                if (categoryName.Length == 0 || categoryName.Length > 160 || categoryName.Any(Char.IsControl)) throw new InvalidDataException("Enter a category name of 1–160 characters.");
                prefs.For(selected.Id).Timing = setup; prefs.For(selected.Id).Category = categoryName; category.Text = categoryName;
                Persist(); RefreshSpeedrunPage(); UpdateHUD(); Message("Split setup saved for " + selected.Name + ".");
            } catch (Exception e) { Message("Could not save split setup: " + e.Message); }
        }
        static string TimingCommunityKey(SpeedrunComSelection selection) {
            if (selection == null || String.IsNullOrEmpty(selection.GameId) || String.IsNullOrEmpty(selection.CategoryId)) return "";
            return Disk.Json.Serialize(new object[] { selection.GameId, selection.CategoryId, selection.CategoryType, selection.LevelId, selection.TimingMethod,
                (selection.Variables ?? new Dictionary<string,string>()).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new[] { p.Key, p.Value }).ToArray() });
        }
        string ConfiguredStartSource() {
            if (active || clock.HasFinished) return startSource;
            var mode = prefs.For(selected.Id).StartMode;
            return mode == "Game launch" ? "Game launch detected" : mode == "Start event" ? "Adapter start" : "Manual";
        }
        void RefreshTimingComparison() {
            if (selected == null) return;
            bool captured = active || clock.HasFinished;
            var settings = captured ? clock.Settings : prefs.For(selected.Id).Timing ?? new SpeedrunSettings();
            timingComparison = SpeedrunComparison.Build(timingReports, selected.Id, captured ? runCategory : prefs.For(selected.Id).Category, settings,
                ConfiguredStartSource(), captured ? runContextKey : TimingCommunityKey(prefs.For(selected.Id).SpeedrunCom));
            timingRowsSignature = "";
            timingBest.Text = (timingComparison.PersonalBest == null ? "Personal best: no matching attempt" : "Personal best: " + Disk.Time(timingComparison.PersonalBest.timing.TimedMs.Value)) +
                "   ·   Sum of best: " + (timingComparison.SumOfBestMs.HasValue ? Disk.Time(timingComparison.SumOfBestMs.Value) : "not available") +
                "   ·   " + timingComparison.MatchingRuns + " comparable runs in the most recent 1,000 saved reports.";
        }
        void RefreshTimingHistory() {
            if (!timingPageBuilt || selected == null) return;
            var keep = timingReportList.SelectedIndex >= 0 && timingReportList.SelectedIndex < timingReports.Count ? timingReports[timingReportList.SelectedIndex].id : "";
            timingReports.Clear(); timingReportPaths.Clear(); timingReportList.Items.Clear();
            try {
                foreach (var path in Directory.GetFiles(Disk.Reports, "*.json").OrderByDescending(p => p, StringComparer.Ordinal).Take(1000)) {
                    var report = Disk.Load<RunReport>(path);
                    if (report == null || report.appId != selected.Id || report.timing == null) continue;
                    timingReports.Add(report); timingReportPaths.Add(path);
                    string when = report.finishedUtc ?? "";
                    DateTimeOffset date;
                    if (DateTimeOffset.TryParse(when, out date)) when = date.UtcDateTime.ToString("yyyy-MM-dd HH:mm") + " UTC";
                    timingReportList.Items.Add(when + " · " + report.category + " · " + Disk.Time(report.durationMs) + " · " + report.timing.Method +
                        (report.timing.UsesRealTimeFallback ? " (RTA fallback)" : "") + " · " + report.outcome + (report.timing.Practice ? " / practice" : ""));
                }
                if (timingReports.Count > 0) timingReportList.SelectedIndex = Math.Max(0, timingReports.FindIndex(r => r.id == keep));
            } catch (Exception e) { Message("Speedrun history unavailable: " + e.Message); }
        }
        static string SignedTime(long value) { return (value < 0 ? "−" : "+") + Disk.Time(Math.Abs(value)); }
        void UpdateSpeedrunLive() {
            if (!timingPageBuilt || selected == null) return;
            string method = active || clock.HasFinished ? clock.Settings.Method : (prefs.For(selected.Id).Timing ?? new SpeedrunSettings()).Method;
            bool unavailable = (active || clock.HasFinished) && !clock.TimedMilliseconds.HasValue;
            timingClock.Text = unavailable ? (method == "Game time" ? "Waiting for game time" : "Load time unavailable") : Disk.Time(clock.ElapsedMilliseconds);
            timingState.Text = (active ? (clock.IsRunning ? "Running" : "Practice pause · RTA continues") : finishedLabel) + " · " + method +
                " · RTA " + Disk.Time(clock.RealTimeMilliseconds) + " · " + (method=="Real time without loads" ?
                    (clock.LoadRemovedMilliseconds.HasValue?"Load coverage current":clock.LoadCoverageLost?"Coverage gap: restart the attempt":"Waiting for LoadState heartbeat") :
                    (clock.GameTimeMilliseconds.HasValue ? "Game time " + Disk.Time(clock.GameTimeMilliseconds.Value) + (clock.GameTimeFresh ? "" : " (stale)") : "No game-time signal"));
            var plan = active || clock.HasFinished ? clock.Settings.Splits : (prefs.For(selected.Id).Timing ?? new SpeedrunSettings()).Splits ?? new List<string>();
            timingNext.Text = plan.Count == 0 ? "Free timing · add a checkpoint route for split comparisons." : clock.Splits.Count < plan.Count ?
                "Next: " + plan[clock.Splits.Count] + " · " + clock.Splits.Count + " / " + plan.Count + " checkpoints" : "Route reached · Finish saves the result.";
            timingStart.Enabled = !active; timingPause.Enabled = active; timingPause.Text = active && !clock.IsRunning ? "Resume" : "Practice pause";
            timingSplit.Enabled = active && clock.IsRunning && (clock.Settings.Splits.Count == 0 || clock.Splits.Count < clock.Settings.Splits.Count);
            timingUndo.Enabled = active && clock.Splits.Count > 0; timingSkip.Enabled = active && clock.NextSplit.Length > 0; timingFinish.Enabled = active;
            timingMethod.Enabled = timingRoute.Enabled = timingCategory.Enabled = timingAutoSplits.Enabled = timingAutoFinish.Enabled = !active;
            string signature = String.Join("|", clock.Splits.Select(s => s.Label + ":" + s.ElapsedMs + ":" + s.Skipped)) + "/" + String.Join("|", plan);
            if (signature == timingRowsSignature) return;
            timingRowsSignature = signature; timingSplitList.BeginUpdate();
            try {
                timingSplitList.Items.Clear(); int count = Math.Max(plan.Count, clock.Splits.Count);
                for (int i = 0; i < count; i++) {
                    if (i >= clock.Splits.Count) { timingSplitList.Items.Add((i + 1) + ". " + plan[i] + " · pending"); continue; }
                    var split = clock.Splits[i]; var delta = timingComparison.SplitDelta(i, split.ElapsedMs);
                    timingSplitList.Items.Add((i + 1) + ". " + split.Label + " · " + (split.Skipped ? "skipped" : split.ElapsedMs.HasValue ? Disk.Time(split.ElapsedMs.Value) : "adapter timing unavailable") +
                        (split.SegmentMs.HasValue ? " · segment " + Disk.Time(split.SegmentMs.Value) : "") + (delta.HasValue ? " · vs PB " + SignedTime(delta.Value) : "") + " · " + split.Source);
                }
            } finally { timingSplitList.EndUpdate(); }
        }
        void ExportTimingReport(bool liveSplit) {
            int index = timingReportList.SelectedIndex;
            if (index < 0 || index >= timingReports.Count) { Message("Select a saved attempt first."); return; }
            var report = timingReports[index];
            using (var save = new SaveFileDialog { Filter = liveSplit ? "LiveSplit splits (*.lss)|*.lss" : "Checkpoint report (*.json)|*.json",
                FileName = "Checkpoint-" + report.appId + "-" + report.id + (liveSplit ? ".lss" : ".json") }) {
                if (save.ShowDialog(this) != DialogResult.OK) return;
                try {
                    if (liveSplit) File.WriteAllText(save.FileName, LiveSplitExport.Create(report), new UTF8Encoding(false));
                    else Disk.Write(save.FileName, report);
                    Message(liveSplit ? "LiveSplit file exported. Its times are local observations; review community rules before submitting." : "Detailed run report exported.");
                } catch (Exception e) { Message("Could not export the attempt: " + e.Message); }
            }
        }
    }
}
