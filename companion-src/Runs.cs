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
        readonly Stopwatch clock=new Stopwatch();
        bool active,boundToProcess;
        string attemptId="",startSource="",finishedLabel="Ready",runCategory="",auditFolder="";
        DateTime started;
        List<RunSplit> runSplits=new List<RunSplit>();
        Task<SaveAudit> audit;
        HashSet<string> startingFlags=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,RunReport> pendingReports=new Dictionary<string,RunReport>();
        List<string> reportFiles=new List<string>();
        void BeginRun(string source){
            if(active||selected==null)return;
            active=true;attemptId=Guid.NewGuid().ToString("D");startSource=source;started=DateTime.UtcNow;clock.Restart();
            boundToProcess=source=="Game launch detected"||runningGame==selected.Id;
            runCategory=prefs.For(selected.Id).Category;runSplits=new List<RunSplit>();unlockedBaseline=null;vanished=0;
            auditFolder=saveDir.Text.Trim();
            string folder=auditFolder;audit=String.IsNullOrWhiteSpace(folder)?null:Task.Run(()=>new SaveAudit(folder));
            startingFlags=new HashSet<string>(route.Done,StringComparer.OrdinalIgnoreCase);
            nextSync=DateTime.MinValue;games.Enabled=false;Log("Run started · "+source);UpdateHUD();
        }
        void PauseRun(){if(!active)return;if(clock.IsRunning){clock.Stop();Log("Timer paused.");}else{clock.Start();Log("Timer resumed.");}UpdateHUD();}
        void AddSplit(){
            if(!active||!clock.IsRunning)return;
            long t=clock.ElapsedMilliseconds,prev=runSplits.Count==0?0:runSplits[runSplits.Count-1].elapsed;
            string label="Split "+(runSplits.Count+1);
            if(!String.IsNullOrWhiteSpace(route.Zone))label+=" · "+route.Zone;
            runSplits.Add(new RunSplit{label=label,elapsed=t,segment=t-prev});Log(label+"  "+Disk.Time(t));UpdateHUD();
        }
        void FinishRun(string reason,string outcome){
            if(!active)return;
            clock.Stop();active=false;finishedLabel=outcome;games.Enabled=true;
            string id=attemptId;attemptId="";
            var report=new RunReport{id=id,appId=selected.Id,game=selected.Name,category=runCategory,startedUtc=started.ToString("o"),finishedUtc=DateTime.UtcNow.ToString("o"),
                durationMs=clock.ElapsedMilliseconds,startSource=startSource,endSource=reason,outcome=outcome,zone=route.Zone,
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
            }catch(Exception e){Message("Report list unavailable: "+e.Message);}
        }
        void ShowReport(){
            int index=history.SelectedIndex;if(index<0||index>=reportFiles.Count)return;
            var data=Disk.Load<RunReport>(reportFiles[index]);if(data==null){Message("Could not read this report.");return;}
            string details=data.game+"  ·  "+data.category+Environment.NewLine+data.outcome+"   "+Disk.Time(data.durationMs)+Environment.NewLine+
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
            string status=active?(clock.IsRunning?"Running":"Paused"):finishedLabel;var f=CurrentFlag();
            string placeholder=UsingCatalog?(catalogGoals.Count==0?"Steam achievement catalog unavailable or empty":"No matching Steam goals"):Convert.ToString(goals.SelectedItem)=="Nearby strawberries"?"Waiting for a nearby strawberry":pack.Flags.Length==0?"No route pack for this game":String.IsNullOrEmpty(route.Zone)?"Select an area in Route flags":"No eligible flags in this area";
            double? distance=f==null?null:route.Distance(f);
            var d=new HudData{game=selected.Name,state=status,elapsed=clock.ElapsedMilliseconds,running=clock.IsRunning,zone=UsingCatalog?"Steam goal":route.Zone,
                code=f==null?"":f.Code,title=f==null?placeholder:f.Title,hint=f==null?"":(distance.HasValue?distance.Value.ToString("0.0")+" units · ":"")+f.Hint};
            bool berryLive=BerryLive();
            if(berryLive){d.code=berryCode;d.title="Strawberry";d.hint=berryPixels+" px away in this room · collect it before leaving.";}
            gameLine.Text=selected.Name+"   ·   "+prefs.For(selected.Id).Category;
            timeLabel.Text=Disk.Time(d.elapsed);runState.Text=status+"    ·    "+(active?startSource:prefs.For(selected.Id).StartMode)+"    ·    "+runSplits.Count+" splits";
            focusFlag.Text=berryLive?d.code+"  "+d.title+"  ·  "+d.hint:f==null?placeholder:f.Code+"  "+f.Title+"  ·  "+(UsingCatalog?GoalLabel(goalsByCode[f.Code]):f.Achievement)+Environment.NewLine+d.hint;
            startButton.Enabled=!active;pauseButton.Enabled=active;pauseButton.Text=active&&!clock.IsRunning?"Resume":"Pause";splitButton.Enabled=clock.IsRunning;endButton.Enabled=active;
            PresentOverlay(d);
        }
        [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mod,uint vk);
        [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        readonly List<int> registered=new List<int>();
        void RegisterKeys(){
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT){hotkeys.Text="Global hotkeys are available on Windows.";return;}
            var labels=new[]{"F6 overlay","F7 split","F8 collect flag","F9 pause / resume"};var hints=new List<string>();
            for(int i=0;i<4;i++)if(RegisterHotKey(Handle,501+i,0x4003,(uint)Keys.F6+(uint)i)){registered.Add(501+i);hints.Add(labels[i]);}
            hotkeys.Text=hints.Count==0?"Global hotkeys are unavailable. Use the buttons above.":"Global shortcuts: Ctrl + Alt + "+String.Join("   ·   ",hints)+".";
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x0312){switch(m.WParam.ToInt32()){case 501:showHud.Checked=!showHud.Checked;break;case 502:AddSplit();break;case 503:CompleteFlag(true);break;case 504:PauseRun();break;}}base.WndProc(ref m);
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

