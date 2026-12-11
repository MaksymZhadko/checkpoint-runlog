using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CheckpointDesktop {
    public partial class ConsoleWindow {
        readonly SpeedrunTimer clock=new SpeedrunTimer();
        bool active,boundToProcess;
        string attemptId="",startSource="",finishedLabel="Ready",runCategory="",auditFolder="";
        DateTime started;
        List<RunSplit> runSplits=new List<RunSplit>();
        SpeedrunComSelection runSpeedrunCom;
        string runContextKey="";
        bool IsChallengeTimingRun {get{return active&&runContextKey.StartsWith("challenge:",StringComparison.Ordinal);}}
        bool? pendingLoadState;
        string pendingLoadGame="";
        readonly Stopwatch pendingLoadAge=new Stopwatch();
        SpeedrunComparison timingComparison=new SpeedrunComparison();
        Task<SaveAudit> audit;
        HashSet<string> startingFlags=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,RunReport> pendingReports=new Dictionary<string,RunReport>();
        List<string> reportFiles=new List<string>();
        void BeginRun(string source){
            if(active||selected==null)return;
            SpeedrunSettings settings;
            try{settings=(prefs.For(selected.Id).Timing??new SpeedrunSettings()).Copy();}
            catch(Exception e){Message("Fix the speedrun split setup first: "+e.Message);return;}
            runSpeedrunCom=(prefs.For(selected.Id).SpeedrunCom??new SpeedrunComSelection()).Copy();
            runCategory=prefs.For(selected.Id).Category;runContextKey=TimingCommunityKey(runSpeedrunCom);
            var challengeDefinition=ChallengeRunDefinition();
            if(challengeDefinition!=null){
                runCategory=challengeDefinition.title;runSpeedrunCom=new SpeedrunComSelection();runContextKey=ChallengeRunContextKey();
                var checkpoints=challengeDefinition.goals.Where(g=>g.kind=="checkpoint").Select(g=>g.target).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if(checkpoints.Any(label=>!TimingEvents.SplitLabel(label))){Message("Challenge checkpoint names must be 1–120 characters, without pipes or control characters. Edit the challenge goals before starting.");return;}
                settings.Splits=checkpoints;settings.FinishOnLastSplit=false;
            }
            bool? initialLoad=pendingLoadGame==selected.Id&&pendingLoadAge.IsRunning&&pendingLoadAge.ElapsedMilliseconds<=3000?pendingLoadState:null;
            long loadAge=initialLoad.HasValue?pendingLoadAge.ElapsedMilliseconds:0;
            active=true;attemptId=Guid.NewGuid().ToString("D");startSource=source;started=DateTime.UtcNow;clock.Begin(settings,initialLoad,loadAge);ClearPendingLoadState();
            boundToProcess=source=="Game launch detected"||runningGame==selected.Id;
            runSplits=new List<RunSplit>();unlockedBaseline=null;vanished=0;
            auditFolder=saveDir.Text.Trim();
            string folder=auditFolder;audit=String.IsNullOrWhiteSpace(folder)?null:Task.Run(()=>new SaveAudit(folder));
            startingFlags=new HashSet<string>(route.Done,StringComparer.OrdinalIgnoreCase);
            RefreshTimingComparison();ChallengeRunStarted(attemptId);
            nextSync=DateTime.MinValue;games.Enabled=false;Log("Run started · "+source);UpdateHUD();
        }
        void PauseRun(){if(!active)return;if(clock.IsRunning){clock.Stop();Log("Practice pause. Real time continues.");}else{clock.Start();Log("Timer resumed.");}UpdateHUD();}
        void AddSplit(){
            RecordTimingSplit(null,"Manual");
        }
        void RecordTimingSplit(string label,string source){
            if(!active)return;
            var split=clock.Split(label,source);if(split==null)return;
            ChallengeCheckpointRecorded(split.Label,source=="Adapter");
            SyncRunSplits();Log(split.Label+"  "+(split.ElapsedMs.HasValue?Disk.Time(split.ElapsedMs.Value):"Adapter timing unavailable"));
            if(clock.Settings.FinishOnLastSplit&&clock.RouteComplete){FinishRun("Final split","Completed");return;}
            UpdateHUD();
        }
        void SyncRunSplits(){
            runSplits=clock.LegacySplits();
        }
        void UndoSplit(){
            if(!active||clock.Splits.Count==0)return;string label=clock.Splits[clock.Splits.Count-1].Label;
            if(!clock.Undo())return;ChallengeUndoCheckpoint(label);SyncRunSplits();Log("Last split undone. Use Split to record it again.");UpdateHUD();
        }
        void SkipSplit(){if(!active||!clock.Skip())return;SyncRunSplits();Log("Checkpoint skipped; this attempt is excluded from complete-route comparisons.");UpdateHUD();}
        void ResetRun(){
            if(active){
                if(MessageBox.Show(this,"Reset this attempt? Its interruption report will be kept.","Reset attempt",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                FinishRun("Manual reset","Reset");
            }
            clock.Reset();runSplits.Clear();finishedLabel="Ready";RefreshTimingComparison();UpdateHUD();
        }
        bool ProcessTimingEvent(RouteEvent ev){
            if(ev==null)return false;
            switch(ev.Kind){
                case "Split":if(active)RecordTimingSplit(ev.Value,"Adapter");return true;
                case "GameTime":long value;if(active&&Int64.TryParse(ev.Value,out value))clock.ObserveGameTime(value);return true;
                case "LoadState":
                    if(ev.Value!="0"&&ev.Value!="1")return true;
                    if(active)clock.ObserveLoadState(ev.Value=="1");
                    else if(selected!=null){pendingLoadState=ev.Value=="1";pendingLoadGame=selected.Id;pendingLoadAge.Restart();}
                    return true;
                case "LoadStart":if(active)clock.ObserveLoad(true);return true;
                case "LoadEnd":if(active)clock.ObserveLoad(false);return true;
                default:return false;
            }
        }
        void ClearPendingLoadState(){pendingLoadState=null;pendingLoadGame="";pendingLoadAge.Reset();}
        void FinishRun(string reason,string outcome){
            if(!active)return;
            int priorSplits=clock.Splits.Count;clock.Finish(outcome=="Completed");
            if(clock.Splits.Count>priorSplits)ChallengeCheckpointRecorded(clock.Splits[clock.Splits.Count-1].Label,false);
            SyncRunSplits();active=false;finishedLabel=outcome;games.Enabled=true;
            string id=attemptId;attemptId="";
            var evidence=clock.Snapshot(startSource);evidence.CommunityKey=runContextKey;
            var report=new RunReport{id=id,appId=selected.Id,game=selected.Name,category=runCategory,startedUtc=started.ToString("o"),finishedUtc=DateTime.UtcNow.ToString("o"),
                durationMs=clock.ReportMilliseconds,startSource=startSource,endSource=reason,outcome=outcome,zone=route.Zone,timing=evidence,speedrunCom=runSpeedrunCom,
                splits=runSplits.ToList(),flags=route.Done.OrderBy(x=>x).ToList(),
                steamUnlocked=!personalCheckedUtc.HasValue?null:steamRows.Where(x=>!x.Unknown&&x.Unlocked).Select(x=>String.IsNullOrEmpty(x.Name)?x.ApiName:x.Name).Distinct().ToList()};
            report.flagsThisAttempt=route.Done.Where(x=>!startingFlags.Contains(x)).OrderBy(x=>x).ToList();
            report.remainingRouteFlags=pack.Flags.Where(f=>!route.Done.Contains(f.Code)).Select(f=>
                f.Code+" · "+f.Zone+" · "+f.Title+(f.Requires.Any(r=>!route.Done.Contains(r))?" · needs "+String.Join(", ",f.Requires.Where(r=>!route.Done.Contains(r))):"")).ToList();
            report.remainingRouteFlags.AddRange(catalogGoals.Where(g=>!g.Earned&&!route.Done.Contains(g.Flag.Code)).Select(g=>g.Flag.Code+" · Steam goal · "+g.Flag.Title));
            report.lockedAchievements=!personalCheckedUtc.HasValue?null:steamRows.Where(s=>!s.Unknown&&!s.Unlocked).Select(s=>String.IsNullOrEmpty(s.Name)?s.ApiName:s.Name).ToList();
            report.steamCheckedUtc=personalCheckedUtc.HasValue?personalCheckedUtc.Value.ToUniversalTime().ToString("o"):null;
            string path=Path.Combine(Disk.Reports,started.ToString("yyyyMMdd-HHmmss")+"-"+id+".json");
            try{report.fileAnalysis=audit==null?"No save folder selected.":audit.GetAwaiter().GetResult().Finish();}
            catch(Exception e){report.fileAnalysis="Save comparison unavailable: "+e.Message;}
            ChallengeRunFinished(report);
            var challengeAttempt=ChallengeEngine.Current(ChallengeState());
            if(challengeAttempt!=null&&challengeAttempt.runId==report.id)
                report.challenge=Disk.Json.Deserialize<ChallengeAttempt>(Disk.Json.Serialize(challengeAttempt));
            pendingReports[path]=report;FlushReports();unlockedBaseline=null;
            Log(outcome+" · "+reason+" · "+Disk.Time(report.durationMs));ReloadHistory();
            if(pendingReports.Count>0)Message("Could not save a report. Open Reports and press Refresh to retry.");
            UpdateHUD();
        }
        void FlushReports(){
            foreach(var pair in pendingReports.ToArray()){
                try{Disk.Write(pair.Key,pair.Value);pendingReports.Remove(pair.Key);}catch(Exception e){Message("Could not save report: "+e.Message);}
            }
        }
        void ReloadHistory(){
            FlushReports();try{
                reportFiles=Directory.GetFiles(Disk.Reports,"*.json").OrderByDescending(x=>x,StringComparer.OrdinalIgnoreCase).Take(100).ToList();
                history.BeginUpdate();history.Items.Clear();
                try{foreach(string p in reportFiles){
                    var item=Disk.Load<RunReport>(p);DateTimeOffset when;
                    string line=item!=null && DateTimeOffset.TryParse(item.finishedUtc,out when) && item.durationMs>=0 && item.durationMs<=TimeSpan.MaxValue.TotalMilliseconds
                        ?item.game+"  ·  "+Disk.Time(item.durationMs)+"  ·  "+item.outcome+"  ·  "+when.UtcDateTime.ToString("yyyy-MM-dd HH:mm")+" UTC"
                        :"Unreadable report · "+Path.GetFileName(p);
                    history.Items.Add(line);
                }}finally{history.EndUpdate();}if(history.Items.Count>0)history.SelectedIndex=0;
                RefreshTimingHistory();RefreshTimingComparison();
            }catch(Exception e){Message("Report list unavailable: "+e.Message);}
        }
        void ShowReport(){
            int index=history.SelectedIndex;if(index<0||index>=reportFiles.Count)return;
            var data=Disk.Load<RunReport>(reportFiles[index]);if(data==null){Message("Could not read this report.");return;}
            string details=data.game+"  ·  "+data.category+Environment.NewLine+data.outcome+"   "+Disk.Time(data.durationMs)+Environment.NewLine+
            (data.timing==null?"Legacy report: detailed timing evidence unavailable.":
                data.timing.Method+(data.timing.UsesRealTimeFallback?" · RTA fallback":"")+" · RTA "+Disk.Time(data.timing.RealTimeMs)+
                " · Active "+Disk.Time(data.timing.ActiveTimeMs)+" · Game time "+(data.timing.GameTimeMs.HasValue?Disk.Time(data.timing.GameTimeMs.Value):"unavailable")+
                " · Without loads "+(data.timing.LoadRemovedMs.HasValue?Disk.Time(data.timing.LoadRemovedMs.Value):"unavailable")+Environment.NewLine+
                String.Join(Environment.NewLine,data.timing.Notes??new string[0]))+Environment.NewLine+
            "Start: "+data.startSource+Environment.NewLine+"Finish: "+data.endSource+Environment.NewLine+"Finished (UTC): "+data.finishedUtc+Environment.NewLine+Environment.NewLine+
            "SPLITS"+Environment.NewLine+String.Join(Environment.NewLine,(data.splits??new List<RunSplit>()).Select(x=>x.label+"  "+Disk.Time(x.elapsed)))+Environment.NewLine+Environment.NewLine+
            "ROUTE FLAGS"+Environment.NewLine+String.Join(", ",data.flags??new List<string>())+Environment.NewLine+Environment.NewLine+
            "FLAGS ADDED THIS RUN"+Environment.NewLine+String.Join(", ",data.flagsThisAttempt??new List<string>())+Environment.NewLine+Environment.NewLine+
            "REMAINING ROUTE STEPS"+Environment.NewLine+String.Join(Environment.NewLine,data.remainingRouteFlags??new List<string>())+Environment.NewLine+Environment.NewLine+
            "SAVE FILE COMPARISON"+Environment.NewLine+data.fileAnalysis+Environment.NewLine+Environment.NewLine+
            "STEAM SNAPSHOT  "+data.steamCheckedUtc+Environment.NewLine+(data.steamUnlocked==null?"Unavailable":String.Join(", ",data.steamUnlocked))+Environment.NewLine+Environment.NewLine+"LOCKED ON STEAM"+Environment.NewLine+String.Join(", ",data.lockedAchievements??new List<string>());
            using(var dlg=new Form{Text="Checkpoint · Run report",Size=new Size(660,540),StartPosition=FormStartPosition.CenterParent}){
                var t=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,BackColor=Bg,ForeColor=Ink,Text=details,Font=Font};dlg.Controls.Add(t);dlg.ShowDialog(this);}
        }
        bool BerryLive(){return !UsingCatalog&&selected!=null&&selected.Id=="504230" && berryCode!="" && DateTime.UtcNow-berryAt<TimeSpan.FromSeconds(3) && (goals.SelectedIndex<=0 || Convert.ToString(goals.SelectedItem)=="Nearby strawberries");}
        void UpdateHUD(){
            if(selected==null)return;
            string status=active?(clock.IsRunning?"Running":"Practice pause"):finishedLabel;var f=CurrentFlag();
            bool unavailable=(active||clock.HasFinished)&&!clock.TimedMilliseconds.HasValue;
            if(unavailable)status=clock.Settings.Method=="Game time"?"Waiting IGT · RTA":clock.LoadCoverageLost?"Load gap · RTA":"Waiting load state · RTA";
            string placeholder=UsingCatalog?(catalogGoals.Count==0?"Steam achievement catalog unavailable or empty":"No matching Steam goals"):Convert.ToString(goals.SelectedItem)=="Nearby strawberries"?"Waiting for a nearby strawberry":pack.Flags.Length==0?"No route pack for this game":String.IsNullOrEmpty(route.Zone)?"Select an area in Route flags":"No eligible flags in this area";
            double? distance=f==null?null:route.Distance(f);
            var d=new HudData{game=selected.Name,state=status,elapsed=unavailable?clock.RealTimeMilliseconds:clock.ElapsedMilliseconds,
                running=active&&(unavailable||clock.Settings.Method=="Real time"||clock.Settings.Method=="Active time"&&clock.IsRunning||clock.Settings.Method=="Real time without loads"&&!clock.IsLoading),zone=UsingCatalog?"Steam goal":route.Zone,
                code=f==null?"":f.Code,title=f==null?placeholder:f.Title,hint=f==null?"":(distance.HasValue?distance.Value.ToString("0.0")+" units · ":"")+f.Hint};
            bool berryLive=BerryLive();
            if(berryLive){d.code=berryCode;d.title="Strawberry";d.hint=berryPixels+" px away in this room · collect it before leaving.";}
            gameLine.Text=selected.Name+"   ·   "+(active||clock.HasFinished?runCategory:prefs.For(selected.Id).Category);
            timeLabel.Text=unavailable?(clock.Settings.Method=="Game time"?"Waiting for IGT":"Load time unavailable"):Disk.Time(d.elapsed);
            runState.Text=status+"    ·    "+(active?clock.Settings.Method+" / "+startSource:prefs.For(selected.Id).StartMode)+"    ·    "+runSplits.Count+" splits";
            focusFlag.Text=berryLive?d.code+"  "+d.title+"  ·  "+d.hint:f==null?placeholder:f.Code+"  "+f.Title+"  ·  "+(UsingCatalog?GoalLabel(goalsByCode[f.Code]):f.Achievement)+Environment.NewLine+d.hint;
            var splitFocus=TimingHudSummary.Build(clock,timingComparison);
            if(splitFocus!=null){d.code=splitFocus.Code;d.title=splitFocus.Title;d.hint=splitFocus.Hint;d.zone=runCategory;}
            if(unavailable)d.hint="Showing RTA while adapter timing is unavailable. "+d.hint;
            startButton.Enabled=!active;pauseButton.Enabled=active;pauseButton.Text=active&&!clock.IsRunning?"Resume":"Pause";splitButton.Enabled=clock.IsRunning;endButton.Enabled=active;
            UpdateSpeedrunLive();PresentOverlay(d);
        }
        [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mod,uint vk);
        [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        readonly List<int> registered=new List<int>();
        void RegisterKeys(){
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT){hotkeys.Text="Global hotkeys are available on Windows.";return;}
            var labels=new[]{"F6 overlay","F7 split","F8 collect flag","F9 pause / resume","F5 start","F10 undo split","F11 skip","F12 finish","R reset"};
            var keys=new[]{Keys.F6,Keys.F7,Keys.F8,Keys.F9,Keys.F5,Keys.F10,Keys.F11,Keys.F12,Keys.R};var hints=new List<string>();
            for(int i=0;i<keys.Length;i++)if(RegisterHotKey(Handle,501+i,0x4003,(uint)keys[i])){registered.Add(501+i);hints.Add(labels[i]);}
            hotkeys.Text=hints.Count==0?"Global hotkeys are unavailable. Use the buttons above.":"Global shortcuts: Ctrl + Alt + "+String.Join("   ·   ",hints)+".";
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x0312){switch(m.WParam.ToInt32()){
                case 501:showHud.Checked=!showHud.Checked;break;case 502:AddSplit();break;case 503:CompleteFlag(true);break;case 504:PauseRun();break;
                case 505:BeginRun("Manual");break;case 506:UndoSplit();break;case 507:SkipSplit();break;case 508:FinishRun("Manual","Completed");break;case 509:ResetRun();break;
            }}base.WndProc(ref m);
        }
        void OnClosingWindow(object sender,FormClosingEventArgs e){
            bool hadActiveRun=active;
            if(active && e.CloseReason==CloseReason.UserClosing && MessageBox.Show(this,"Close Checkpoint and save this attempt as interrupted?","Active run",MessageBoxButtons.YesNo)!=DialogResult.Yes){e.Cancel=true;return;}
            shuttingDown=true;beat.Stop();if(active)FinishRun("Companion closed","Interrupted");FlushReports();
            if(pendingReports.Count>0 && e.CloseReason==CloseReason.UserClosing && MessageBox.Show(this,"A report could not be saved. Close anyway?","Report pending",MessageBoxButtons.YesNo)!=DialogResult.Yes){e.Cancel=true;shuttingDown=false;beat.Start();return;}
            CloseUpdates(e,hadActiveRun);
            if(indexCancellation!=null)indexCancellation.Cancel();
            foreach(int key in registered)UnregisterHotKey(Handle,key);overlay.Close();overlay.Dispose();
            if(opportunityPopup!=null)opportunityPopup.Dispose();feed.Dispose();
        }
    }
}

