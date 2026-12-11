using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CheckpointDesktop {
    public partial class ConsoleWindow {
        const int UpdatesPageIndex=7;
        readonly CheckBox automaticUpdateChecks=Check("Check for updates automatically"),automaticUpdateDownloads=Check("Download updates automatically"),automaticUpdateInstall=Check("Install downloaded updates when I close Checkpoint");
        readonly Label updateStatus=Note(),updateSchedule=Note(),updateInstallation=Note();
        readonly Button checkUpdatesButton=Button("Check now"),downloadUpdateButton=Button("Download update"),installUpdateButton=Button("Restart to update"),updateNotesButton=Button("Release notes");
        readonly ProgressBar updateProgress=new ProgressBar{Minimum=0,Maximum=100,Height=15,AccessibleName="Update download progress"};
        readonly System.Windows.Forms.Timer updateTimer=new System.Windows.Forms.Timer{Interval=60000};
        CancellationTokenSource updateCancellation;
        UpdateRelease availableUpdate;
        PendingUpdate pendingUpdate;
        bool updateBusy,updateInitializing=true,restartForUpdate,updateNoticeShown,updateInstalledCopy;
        bool updateSawActive;
        string updateSawGame="";

        void BuildUpdatePage() {
            var page=Page("Updates");
            var info=Section("Keep Checkpoint up to date","settings");
            TextNote(info,"Installed version · "+UpdateInstaller.CurrentVersion.ToString(3));
            TextNote(info,"Updates come from published stable Checkpoint Runlog releases on GitHub. No GitHub account or sign-in is required.");
            updateInstalledCopy=UpdateInstaller.IsInstalledCopy(AppDomain.CurrentDomain.BaseDirectory);
            updateInstallation.Text=updateInstalledCopy?"Installed copy · automatic installation is available.":"Portable or development copy · use the full installer once to enable automatic installation.";
            info.Place(updateInstallation,43);
            automaticUpdateChecks.Checked=prefs.CheckForUpdates;automaticUpdateDownloads.Checked=prefs.DownloadUpdates;automaticUpdateInstall.Checked=prefs.InstallUpdatesOnExit;
            info.Place(automaticUpdateChecks,28);info.Place(automaticUpdateDownloads,28);info.Place(automaticUpdateInstall,28);
            TextNote(info,"Checks run about every six hours while Checkpoint is open. Downloaded updates wait for a normal app close, after your run and game have stopped. Settings and run reports stay in your user profile.");
            info.Place(updateSchedule,38);page.Place(info);
            var state=Section("Update status","report");updateStatus.Text="Preparing update status…";state.Place(updateStatus,72);state.Place(updateProgress,17);
            Primary(installUpdateButton);Actions(state,checkUpdatesButton,downloadUpdateButton,installUpdateButton,updateNotesButton);
            Action(Actions(state),"Open release downloads",(s,e)=>OpenReleasePage());
            page.Place(state);
            automaticUpdateChecks.CheckedChanged+=(s,e)=>{prefs.CheckForUpdates=automaticUpdateChecks.Checked;Persist();RefreshUpdateControls();if(prefs.CheckForUpdates&&!updateInitializing)_=CheckUpdatesAsync(false);};
            automaticUpdateDownloads.CheckedChanged+=(s,e)=>{prefs.DownloadUpdates=automaticUpdateDownloads.Checked;Persist();RefreshUpdateControls();if(prefs.DownloadUpdates&&availableUpdate!=null&&updateInstalledCopy&&!updateBusy)_=DownloadUpdateAsync();};
            automaticUpdateInstall.CheckedChanged+=(s,e)=>{prefs.InstallUpdatesOnExit=automaticUpdateInstall.Checked;Persist();RefreshUpdateControls();};
            checkUpdatesButton.Click+=async(s,e)=>await CheckUpdatesAsync(true);
            downloadUpdateButton.Click+=async(s,e)=>await DownloadUpdateAsync();
            installUpdateButton.Click+=(s,e)=>{
                if(pendingUpdate==null||updateBusy||active||!String.IsNullOrEmpty(runningGame)){Message("Finish your run and close the game before restarting to update.");return;}
                restartForUpdate=true;Close();if(!shuttingDown)restartForUpdate=false;
            };
            updateNotesButton.Click+=(s,e)=>{
                if(availableUpdate!=null)MessageBox.Show(this,String.IsNullOrWhiteSpace(availableUpdate.Notes)?"No release notes were provided.":availableUpdate.Notes,"Checkpoint "+availableUpdate.Version.ToString(3),MessageBoxButtons.OK,MessageBoxIcon.Information);
                else OpenReleasePage();
            };
            updateTimer.Tick+=async(s,e)=>{RefreshUpdateControls();await CheckUpdatesAsync(false);};
            RefreshUpdateControls();
        }
        static DateTime UpdateTime(string value) {DateTime parsed;return DateTime.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out parsed)?parsed:DateTime.MinValue;}
        async Task InitializeUpdates() {
            string message=null;
            try {
                pendingUpdate=await Task.Run(()=>{
                    UpdateInstaller.CleanSuccessfulStage();
                    var result=UpdateInstaller.LastOutcome();var pending=UpdateInstaller.LoadPending();
                    if(result!=null&&!result.Success&&pending!=null&&result.StageId==pending.StageId){UpdateInstaller.ForgetPending();return null;}
                    return pending;
                });
                var previous=UpdateInstaller.LastOutcome();if(previous!=null)message=previous.Message;
            }catch(Exception error){message="A previous download could not be used. "+error.Message;try{UpdateInstaller.ForgetPending();}catch{}}
            if(shuttingDown||IsDisposed)return;
            updateInitializing=false;
            updateStatus.Text=pendingUpdate!=null?ReadyUpdateMessage():message??"Ready to check for updates.";
            RefreshUpdateControls();updateTimer.Start();await CheckUpdatesAsync(false);
        }
        string ReadyUpdateMessage() {
            if(pendingUpdate==null)return "Ready to check for updates.";
            string text="Version "+pendingUpdate.Version+" is downloaded and verified.";
            if(active||!String.IsNullOrEmpty(runningGame))return text+" Finish your run and close the game before installing.";
            return text+(prefs.InstallUpdatesOnExit?" It will install when you close Checkpoint, or choose Restart to update.":" Choose Restart to update when you are ready.");
        }
        void RefreshUpdateControls() {
            if(IsDisposed)return;
            bool idle=!updateBusy&&!updateInitializing;
            automaticUpdateDownloads.Enabled=updateInstalledCopy;
            automaticUpdateInstall.Enabled=updateInstalledCopy;
            checkUpdatesButton.Enabled=idle;
            downloadUpdateButton.Enabled=idle&&updateInstalledCopy&&availableUpdate!=null&&(pendingUpdate==null||pendingUpdate.Version!=availableUpdate.Version.ToString(3));
            installUpdateButton.Enabled=idle&&updateInstalledCopy&&pendingUpdate!=null&&!active&&String.IsNullOrEmpty(runningGame);
            updateNotesButton.Enabled=!updateInitializing;
            DateTime last=UpdateTime(prefs.UpdateCheckedUtc),retry=UpdateTime(prefs.UpdateRetryUtc);
            updateSchedule.Text=retry>DateTime.UtcNow?"Next check after "+retry.ToLocalTime().ToString("g")+".":last==DateTime.MinValue?"No update check yet.":"Last checked · "+last.ToLocalTime().ToString("g");
            if(!updateBusy&&pendingUpdate!=null)updateStatus.Text=ReadyUpdateMessage();
        }
        void RefreshUpdatePlayState(){if(updateSawActive!=active||updateSawGame!=runningGame){updateSawActive=active;updateSawGame=runningGame;RefreshUpdateControls();}}
        async Task CheckUpdatesAsync(bool manual) {
            if(updateBusy||updateInitializing||shuttingDown)return;
            DateTime now=DateTime.UtcNow,retry=UpdateTime(prefs.UpdateRetryUtc),last=UpdateTime(prefs.UpdateCheckedUtc);
            if(retry>now){if(manual)Message("GitHub asked Checkpoint to wait before checking again. See Updates for the next check time.");return;}
            if(!manual&&(!prefs.CheckForUpdates||!UpdatePolicy.IsCheckDue(last,now,retry)))return;
            if(manual&&last>now.AddSeconds(-15)){Message("Please wait a few seconds before checking again.");return;}
            updateBusy=true;updateCancellation=new CancellationTokenSource();updateStatus.Text="Checking published releases…";updateProgress.Value=0;
            prefs.UpdateCheckedUtc=now.ToString("o",CultureInfo.InvariantCulture);Persist();RefreshUpdateControls();
            bool download=false;
            try {
                var result=await new UpdateClient().CheckAsync(UpdateInstaller.CurrentVersion,updateCancellation.Token);
                if(shuttingDown||IsDisposed)return;
                if(pendingUpdate!=null&&!UpdateInstaller.KeepPending(pendingUpdate,result)) {
                    UpdateInstaller.ForgetPending();pendingUpdate=null;
                }
                prefs.UpdateRetryUtc=result.RetryUtc.HasValue?result.RetryUtc.Value.ToString("o",CultureInfo.InvariantCulture):"";
                Persist();availableUpdate=result.Release;updateStatus.Text=result.Message;
                if(result.Status==UpdateCheckStatus.Available&&availableUpdate!=null) {
                    updateStatus.Text="Version "+availableUpdate.Version.ToString(3)+" is available."+(updateInstalledCopy?"":" Open release downloads to install it.");
                    download=updateInstalledCopy&&prefs.DownloadUpdates&&(pendingUpdate==null||pendingUpdate.Version!=availableUpdate.Version.ToString(3));
                    if(!updateNoticeShown){Message("Checkpoint update available · "+availableUpdate.Version.ToString(3)+". Open Tools → Updates.");updateNoticeShown=true;}
                }
            }catch(OperationCanceledException){if(!shuttingDown)updateStatus.Text="Update check cancelled.";}
            catch(Exception error){if(!shuttingDown)updateStatus.Text="Could not check for updates. "+error.Message;}
            finally{updateBusy=false;if(updateCancellation!=null){updateCancellation.Dispose();updateCancellation=null;}if(!shuttingDown&&!IsDisposed)RefreshUpdateControls();}
            if(download&&!shuttingDown)await DownloadUpdateAsync();
        }
        async Task DownloadUpdateAsync() {
            if(updateBusy||availableUpdate==null||shuttingDown||!updateInstalledCopy)return;
            var release=availableUpdate;updateBusy=true;updateCancellation=new CancellationTokenSource();updateProgress.Value=0;updateStatus.Text="Downloading Checkpoint "+release.Version.ToString(3)+"…";RefreshUpdateControls();
            var progress=new Progress<UpdateProgress>(p=>{if(shuttingDown||IsDisposed)return;updateProgress.Value=Math.Max(0,Math.Min(100,p.Percent));updateStatus.Text="Downloading Checkpoint "+release.Version.ToString(3)+" · "+(p.DownloadedBytes/1048576d).ToString("0.0")+" MB"+(p.Percent>=0?" ("+p.Percent+"%)":"");});
            try {
                var ready=await new UpdateClient().DownloadAsync(release,UpdateInstaller.UpdateRoot,progress,updateCancellation.Token);
                if(shuttingDown||IsDisposed)return;
                pendingUpdate=await Task.Run(()=>UpdateInstaller.SavePending(ready));
                if(shuttingDown||IsDisposed)return;
                updateProgress.Value=100;updateStatus.Text=ReadyUpdateMessage();Message("Update downloaded and verified. It is ready in Tools → Updates.");
            }catch(OperationCanceledException){if(!shuttingDown)updateStatus.Text="Download cancelled. You can try again later.";}
            catch(Exception error){if(!shuttingDown)updateStatus.Text="The update could not be prepared. "+error.Message;}
            finally{updateBusy=false;if(updateCancellation!=null){updateCancellation.Dispose();updateCancellation=null;}if(!shuttingDown&&!IsDisposed)RefreshUpdateControls();}
        }
        void CloseUpdates(FormClosingEventArgs closing,bool hadActiveRun) {
            updateTimer.Stop();updateTimer.Dispose();if(updateCancellation!=null)updateCancellation.Cancel();
            if(closing.CloseReason!=CloseReason.UserClosing||pendingUpdate==null||!updateInstalledCopy||hadActiveRun||!String.IsNullOrEmpty(runningGame)||
               (!prefs.InstallUpdatesOnExit&&!restartForUpdate))return;
            try{UpdateInstaller.StartWorker(pendingUpdate,restartForUpdate);}
            catch(Exception error){MessageBox.Show(this,"The update remains downloaded. "+error.Message,"Update could not start",MessageBoxButtons.OK,MessageBoxIcon.Information);}
        }
        void OpenReleasePage(){try{Process.Start(new ProcessStartInfo("https://github.com/MaksymZhadko/checkpoint-runlog/releases/latest"){UseShellExecute=true});}catch(Exception error){Message(error.Message);}}
    }
}
