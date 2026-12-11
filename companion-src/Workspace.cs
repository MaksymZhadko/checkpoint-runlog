using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CheckpointDesktop {
    public partial class ConsoleWindow {
        string berryCode="",berryPixels="";
        DateTime berryAt=DateTime.MinValue,lastCelesteLive=DateTime.MinValue;
        static SteamGame Builtin(string id,string name){return new SteamGame{Id=id,Name=name,InstallPath=""};}
        async Task ScanGames() {
            string root=prefs.SteamRoot;
            try{
                var items=await Task.Run(()=>SteamTools.Discover(root));if(shuttingDown)return;
                installed=items;PopulateGames(items);Message(items.Count+" Steam installations found.");
            }catch(Exception ex){Message("Steam scan unavailable: "+ex.Message);}
        }
        void LoadPacks(){
            packs.Clear();var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"routes");if(!Directory.Exists(dir))return;
            foreach(var path in Directory.GetFiles(dir,"*.json"))try{packs.Add(RoutePack.Load(path));}catch(Exception ex){Log("Skipped "+Path.GetFileName(path)+": "+ex.Message);}
        }
        void PopulateGames(List<SteamGame> items){
            var merged=items.Concat(importedGames.Concat(indexedCatalogs).Select(g=>Builtin(g.appId,g.name)))
                .GroupBy(g=>g.Id,StringComparer.Ordinal).Select(group=>group.First()).ToList();
            LocalTracker.SetLibrary(KnownLibrary());
            foreach(var g in new[]{Builtin("412020","Metro Exodus"),Builtin("1449560","Metro Exodus Enhanced Edition"),Builtin("504230","Celeste"),Builtin("367520","Hollow Knight")})
                if(!merged.Any(x=>x.Id==g.Id))merged.Add(g);
            LocalTracker.SetGames(merged);
            var sorted=merged.OrderBy(g=>g.Name,StringComparer.OrdinalIgnoreCase).Select(g=>new GameChoice{Game=g}).ToList();
            rendering=true;games.Items.Clear();games.Items.AddRange(sorted.Cast<object>().ToArray());
            var choice=sorted.FirstOrDefault(x=>x.Game.Id==(selected!=null?selected.Id:prefs.Selected))??sorted[0];
            games.SelectedItem=choice;rendering=false;
            if(selected==null||selected.Id!=choice.Game.Id)SelectGame(choice.Game);
            else if(selected.InstallPath!=choice.Game.InstallPath){selected=choice.Game;RefreshPaths();ConfigureReaders();}
        }
        void PickAutomatically(SteamGame g){
            if(selected!=null && selected.Id==g.Id)return;
            var item=games.Items.Cast<GameChoice>().FirstOrDefault(x=>x.Game.Id==g.Id);
            if(item!=null)games.SelectedItem=item;
        }
        void SelectGame(SteamGame game){
            if(active)return;
            selected=game;berryCode="";lastCelesteLive=DateTime.MinValue;var p=prefs.For(game.Id);prefs.Selected=game.Id;
            pack=packs.FirstOrDefault(x=>x.AppIds.Contains(game.Id))??new RoutePack{Game=game.Name,AppIds=new[]{game.Id},Zones=new string[0],Flags=new RouteFlag[0],Rules=new SignalRule[0]};
            catalogGoals.Clear();goalsByCode.Clear();visibleFlags.Clear();
            route=new RouteProgress(pack);foreach(string id in p.Done??new List<string>())if(CatalogGoal.IsCode(id)||pack.Flags.Any(f=>f.Code==id)||game.Id=="504230" && System.Text.RegularExpressions.Regex.IsMatch(id,@"^S[0-9]{1,20}$"))route.Done.Add(id);
            route.SetZone(p.Zone);
            rendering=true;
            routeSearch.Clear();routeStatus.SelectedIndex=0;
            routeView.SelectedItem=p.RouteView==SteamGoals||p.RouteView==AreaRoutes?p.RouteView:pack.Flags.Length>0?AreaRoutes:SteamGoals;
            zones.Items.Clear();zones.Items.AddRange(pack.Zones);zones.SelectedItem=route.Zone;
            goals.Items.Clear();goals.Items.Add("All achievements");if(game.Id=="504230")goals.Items.Add("Nearby strawberries");goals.Items.AddRange(pack.Flags.Select(x=>x.Achievement).Distinct().ToArray());goals.SelectedIndex=Math.Max(0,goals.Items.IndexOf(p.RouteFocus??""));
            startMode.SelectedItem=p.StartMode;if(startMode.SelectedIndex<0)startMode.SelectedIndex=0;
            category.Text=p.Category;eventFile.Text=!String.IsNullOrEmpty(p.EventFile)?p.EventFile:game.Id=="504230"?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Checkpoint","celeste-events.log"):"";steamEnd.Checked=p.AutoEnd;
            if(!p.CustomEndings && (game.Id=="412020"||game.Id=="1449560"))p.Endings="Eternal Voyage\nYour Destination";
            endings.Text=(p.Endings??"").Replace("\r","").Replace("\n",Environment.NewLine);
            RefreshPaths();rendering=false;
            ConfigureReaders();DrawFlags();clock.Reset();runSplits.Clear();finishedLabel="Ready";LoadSteamCache();ConfigureOpportunityContext();
            RefreshSpeedrunPage();RefreshChallengeView();ConfigureSpeedrunCom();
            nextSync=DateTime.MinValue;Persist();UpdateHUD();
        }
        void RefreshPaths(){
            var p=prefs.For(selected.Id);
            string defaultSave="";
            if(selected.Id=="412020"||selected.Id=="1449560")defaultSave=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Saved Games","metro exodus");
            if(selected.Id=="504230" && !String.IsNullOrWhiteSpace(selected.InstallPath))defaultSave=Path.Combine(selected.InstallPath,"Saves");
            saveDir.Text=String.IsNullOrEmpty(p.SaveFolder)?defaultSave:p.SaveFolder;
            slotFile.Text=!String.IsNullOrEmpty(p.CelesteFile)?p.CelesteFile:selected.Id=="504230"&&defaultSave!=""?Path.Combine(defaultSave,"0.celeste"):"";
            slotFile.Enabled=selected.Id=="504230";
        }
        void ConfigureReaders(){
            ClearPendingLoadState();
            reader=new SignalReader(eventFile.Text.Trim(),pack);
            celeste=selected.Id=="504230" && slotFile.Text.Trim()!=""?new CelesteSaveReader(slotFile.Text.Trim()):null;
            signalStatus.Text=GetSignalStatus();
        }
        string GetSignalStatus(){return (reader==null?"":reader.Status)+(celeste==null?"":Environment.NewLine+celeste.Status);}
        DateTime nextAccountCheck=DateTime.MinValue;
        void ConfigureSteamAccount(){
            string activeId=SteamTools.LocalAccountId();
            bool automatic=prefs.DetectSteamAccount??(String.IsNullOrWhiteSpace(prefs.SteamId)||prefs.SteamId==activeId);
            prefs.DetectSteamAccount=automatic;
            if(automatic)prefs.SteamId=activeId;
            useActiveAccount.Checked=automatic;
            steamId.Text=prefs.SteamId;steamId.ReadOnly=automatic;
            useActiveAccount.CheckedChanged+=(s,e)=>{
                steamId.ReadOnly=useActiveAccount.Checked;
                if(useActiveAccount.Checked)steamId.Text=SteamTools.LocalAccountId();
            };
        }
        void FollowSteamAccount(){
            if(prefs.DetectSteamAccount!=true || !useActiveAccount.Checked)return;
            string account=SteamTools.LocalAccountId();
            if(account==prefs.SteamId)return;
            prefs.SteamId=account;steamId.Text=account;unlockedBaseline=null;
            LoadSteamCache();nextSync=DateTime.MinValue;Persist();
        }
        void ApplySettings(){
            if(active){MessageBox.Show(this,"Finish this attempt before changing its timing or data sources.");return;}
            string id=useActiveAccount.Checked?SteamTools.LocalAccountId():steamId.Text.Trim();if(id!=""&&(id.Length!=17||!id.All(c=>c>='0'&&c<='9'))){MessageBox.Show(this,"Enter the 17-digit SteamID64 or leave it empty.");return;}
            string oldId=prefs.SteamId,oldRoot=prefs.SteamRoot;prefs.DetectSteamAccount=useActiveAccount.Checked;steamId.Text=id;prefs.SteamId=id;prefs.SteamRoot=steamRoot.Text.Trim();
            var p=prefs.For(selected.Id);p.StartMode=Convert.ToString(startMode.SelectedItem);p.Category=String.IsNullOrWhiteSpace(category.Text)?"Any%":category.Text.Trim();category.Text=p.Category;
            p.AutoEnd=steamEnd.Checked;p.Endings=endings.Text.Replace("\r","").Trim();p.CustomEndings=true;p.SaveFolder=saveDir.Text.Trim();p.CelesteFile=slotFile.Text.Trim();p.EventFile=eventFile.Text.Trim();
            Persist();ConfigureReaders();if(oldId!=id)LoadSteamCache();nextSync=DateTime.MinValue;if(oldRoot!=prefs.SteamRoot)_=ScanGames();Log("Settings applied to "+selected.Name+".");
        }
        void RememberRoute(){var p=prefs.For(selected.Id);p.Zone=route.Zone;p.Done=route.Done.ToList();Persist();PublishPlayContext();}
        List<RouteFlag> visibleFlags=new List<RouteFlag>();
        void DrawFlags(){
            if(route==null)return;
            var preference=prefs.For(selected.Id);
            zones.Enabled=!UsingCatalog&&pack.Zones.Length>0;goals.Enabled=!UsingCatalog;routeStatus.Enabled=UsingCatalog;
            string query=routeSearch.Text.Trim();
            var source=UsingCatalog?FilterGoals().Select(goal=>goal.Flag):route.Visible().Where(f=>goals.SelectedIndex<=0||f.Achievement==Convert.ToString(goals.SelectedItem));
            visibleFlags=source.Where(f=>query.Length==0||String.Join(" ",f.Code,f.Title,f.Achievement,f.Hint).IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
            drawingFlags=true;flagList.BeginUpdate();
            try{
                flagList.Items.Clear();
                foreach(var f in visibleFlags){
                    string detail=UsingCatalog?GoalLabel(goalsByCode[f.Code]):f.Achievement;
                    flagList.Items.Add(f.Code+"   "+f.Title+"   ·   "+detail);
                }
                int index=visibleFlags.FindIndex(f=>f.Code==preference.PinnedFlag);
                if(flagList.Items.Count>0)flagList.SelectedIndex=Math.Max(0,index);
            }finally{flagList.EndUpdate();drawingFlags=false;}
        }
        RouteFlag CurrentFlag(){return flagList.SelectedIndex>=0 && flagList.SelectedIndex<visibleFlags.Count?visibleFlags[flagList.SelectedIndex]:null;}
        void CompleteFlag(bool fromKey){
            if(fromKey&&BerryLive()){Message("Celeste records this berry automatically when collected.");return;}
            var f=CurrentFlag();if(f==null){Message("No available flag in this area.");return;}
            if(UsingCatalog){
                if(route.Done.Add(f.Code)){ChallengeCheckpointRecorded(f.Code,false);RememberRoute();DrawFlags();UpdateHUD();Message("Goal checked locally · "+f.Title);}
                else Message("This goal is already checked locally.");
                return;
            }
            if(route.Complete(f.Code)){ChallengeCheckpointRecorded(f.Code,false);Log("Collected "+f.Code+" · "+f.Title);RememberRoute();DrawFlags();}
        }
        void ResetRoute(){
            if(MessageBox.Show(this,"Clear the route flags for "+selected.Name+"?","Reset checklist",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            route.Reset();var settings=prefs.For(selected.Id);settings.PinnedFlag="";settings.OpportunityChapter="";zones.SelectedIndex=-1;
            contextChapter.Text="";opportunityFromAdapter=false;playContext=new PlayContext{appId=selected.Id};
            RememberRoute();DrawFlags();RefreshOpportunityView(true);
        }
        void ProcessEvent(RouteEvent ev,bool native){
            if(!native && selected.Id=="504230" && (ev.Kind=="Position"||ev.Kind=="Nearby"||ev.Kind=="RunStart"))lastCelesteLive=DateTime.UtcNow;
            if(native && (ev.Kind=="Zone"||ev.Kind=="RunFinish") && DateTime.UtcNow-lastCelesteLive<TimeSpan.FromSeconds(10))return;
            if(ProcessTimingEvent(ev))return;
            ChallengeSignal(ev,native);
            if(ev.Kind=="NearbyClear"){berryCode="";return;}
            if(ev.Kind=="Nearby"){var parts=ev.Value.Split('|');berryCode=parts[0];berryPixels=parts[2];berryAt=DateTime.UtcNow;return;}
            if(ev.Kind=="Pickup"){string id=ev.Value.Split('|')[0];if(berryCode==id)berryCode="";if(route.Done.Add(id)){RememberRoute();Log("Strawberry recorded: "+id);}return;}
            if(ev.Kind=="Position"){route.SetPosition(ev.Value);if(!native)RefreshOpportunitySignalTimestamp();return;}
            if(ev.Kind=="Zone"){
                if(ev.Value!=route.Zone&&route.SetZone(ev.Value)){
                    rendering=true;zones.SelectedItem=route.Zone;rendering=false;RememberRoute();DrawFlags();
                }
                ObserveOpportunityContext(native,ev.Value);return;
            }
            if(ev.Kind=="RunStart"){if(!active&&prefs.For(selected.Id).StartMode=="Start event")BeginRun("Adapter start");}
            else if(ev.Kind=="RunFinish"){if(active&&!IsChallengeTimingRun)FinishRun(native?"Celeste Summit save":"Adapter finish","Completed");else if(IsChallengeTimingRun)Message("Campaign finish signal observed. Finish this personal challenge when its full scope is complete.");}
            else if(ev.Kind=="FlagComplete"&&route.Complete(ev.Value)){Log("Flag recorded: "+ev.Value);RememberRoute();DrawFlags();}
        }
        DateTime nextSignals=DateTime.MinValue;
        void Tick(){
            if(shuttingDown||selected==null)return;
            var now=DateTime.UtcNow;
            if(now>=nextAccountCheck){nextAccountCheck=now.AddSeconds(5);FollowSteamAccount();}
            if(now>=nextSignals){
                nextSignals=now.AddMilliseconds(650);
                try{if(reader!=null)foreach(var ev in reader.Poll())ProcessEvent(ev,false);
                    if(celeste!=null)foreach(var ev in celeste.Poll())ProcessEvent(ev,true);
                    if(pack.Flags.Any(f=>f.Position!=null))DrawFlags();
                    signalStatus.Text=GetSignalStatus();
                }catch(Exception e){signalStatus.Text="Data source unavailable: "+e.Message;}
            }
            if(now>=nextDetect && !detectBusy){nextDetect=now.AddSeconds(1.5);_=DetectGame();}
            if(now>=nextSync && !steamBusy){nextSync=now.AddSeconds(60);_=SyncSteam();}
            if(now>=nextOpportunityRefresh){nextOpportunityRefresh=now.AddSeconds(2);RefreshOpportunityView();}
            RefreshUpdatePlayState();
            UpdateHUD();
        }
        async Task DetectGame(){
            detectBusy=true;
            try{
                if(installed.Count==0)return;
                var scan=new List<SteamGame>(installed);
                var pinned=active&&boundToProcess?selected:null;
                bool? remains=null;
                var found=await Task.Run(()=>{
                    var detected=SteamTools.Detect(scan);
                    if(pinned!=null && (detected==null||detected.Id!=pinned.Id))remains=SteamTools.IsGameRunning(pinned);
                    return detected;
                });if(shuttingDown)return;
                string id=found==null?"":found.Id;
                if(active&&boundToProcess && pinned==selected && remains==false && id!=selected.Id){
                    if(++vanished>=4){FinishRun("Game process no longer detected","Interrupted");vanished=0;}
                }else vanished=0;
                bool transition=seenDetection && id!="" && id!=runningGame;
                if(found!=null && !active && prefs.Detect)PickAutomatically(found);
                if(found!=null && !active && id==selected.Id && transition && prefs.For(id).StartMode=="Game launch")BeginRun("Game launch detected");
                if(!seenDetection && found!=null)Log("Game already open. Use Start to time from now.");
                runningGame=id;seenDetection=true;
            }catch(Exception e){Message("Game detection unavailable: "+e.Message);}
            finally{detectBusy=false;}
        }
        DateTime? personalCheckedUtc;
        void LoadSteamCache(){
            LocalTracker.SelectSteamAccount(prefs.SteamId);
            ShowSnapshot(AchievementStore.Load(selected.Id,prefs.SteamId));
        }
        void ShowSnapshot(AchievementSnapshot snapshot){
            steamRows=snapshot.Rows??new List<SteamAchievement>();
            personalCheckedUtc=snapshot.PersonalCheckedUtc;
            syncStatus.Text=snapshot.Message;
            DrawAchievements();RefreshCatalogPreview();UpdateCatalogGoals();
        }
        void DrawAchievements(){
            if(achList==null||achSummary==null||steamRows==null)return;
            string query=(achSearch.Text??"").Trim();
            string filter=Convert.ToString(achFilter.SelectedItem);
            string categoryId=SelectedCategory(achievementCategory);
            var definition=OpportunityEngine.Game(opportunityRules,selected==null?null:selected.Id);
            int unlocked=steamRows.Count(x=>!x.Unknown&&x.Unlocked);
            int unknown=steamRows.Count(x=>x.Unknown);
            var matches=steamRows.Where(a=>{
                string status=a.Unknown?"Unknown":a.Unlocked?"Unlocked":"Locked";
                var rule=OpportunityEngine.Rule(definition,a);bool inferred;
                if(!prefs.ShowAchievementSpoilers&&(a.Hidden||(rule!=null&&rule.hidden))&&(a.Unknown||!a.Unlocked))return false;
                if(categoryId!="all"&&!OpportunityEngine.Classify(a,rule,out inferred).Contains(categoryId))return false;
                return (String.IsNullOrEmpty(filter)||filter=="All"||filter==status) &&
                    (String.IsNullOrEmpty(query)||String.Join(" ",a.Name,a.ApiName,a.Description).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0);
            }).OrderBy(a=>a.Unknown?1:a.Unlocked?2:0).ThenBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
            achSummary.Text=steamRows.Count+" achievements   ·   "+unlocked+" unlocked   ·   "+
                (steamRows.Count-unlocked-unknown)+" locked   ·   "+unknown+" unknown"+
                (matches.Count!=steamRows.Count?"   ·   "+matches.Count+" shown":"");
            int scroll=achList.Items.Count==0?0:Math.Max(0,achList.TopIndex);
            achList.BeginUpdate();
            try {
                achList.Items.Clear();
                foreach(var a in matches){
                    string art=String.IsNullOrEmpty(a.LocalIcon)?null:Path.Combine(AppDomain.CurrentDomain.BaseDirectory,a.LocalIcon);
                    bool inferred;var categories=OpportunityEngine.Classify(a,OpportunityEngine.Rule(definition,a),out inferred);
                    string detail=(a.Description??"")+" · "+String.Join(" / ",categories.Select(OpportunityEngine.CategoryLabel))+(inferred?" (suggested)":"");
                    achList.Items.Add(new AchievementDisplay(String.IsNullOrEmpty(a.Name)?a.ApiName:a.Name,detail,
                        a.Unknown?"Unknown":a.Unlocked?"Unlocked":"Locked",art));
                }
                if(achList.Items.Count>0)achList.TopIndex=Math.Min(scroll,achList.Items.Count-1);
            }finally{achList.EndUpdate();}
        }
        void ExportSteamCatalog(){
            if(selected==null||steamRows.Count==0){Message("Load the achievement catalog before exporting.");return;}
            using(var save=new SaveFileDialog{Filter="Checkpoint snapshot (*.json)|*.json",FileName="Checkpoint-"+selected.Id+"-achievements.json"}){
                if(save.ShowDialog(this)!=DialogResult.OK)return;
                try{
                    Disk.Write(save.FileName,CatalogExport.Create(selected.Id,selected.Name,steamRows,personalCheckedUtc,prefs.SteamId));
                    Message("Steam catalog exported. Import the JSON on the dashboard's Desktop companion page.");
                }catch(Exception e){Message("Could not export the Steam catalog: "+e.Message);}
            }
        }
        HashSet<string> unlockedBaseline;
        async Task SyncSteam(bool forceCatalog=false){
            if(steamBusy||selected==null)return;
            string user=prefs.SteamId,id=selected.Id,key=steamKey.Text.Trim(),capture=attemptId;
            steamBusy=true;syncStatus.Text="Refreshing Steam achievements…";
            try{
                var result=await Task.Run(()=>AchievementStore.Refresh(id,user,key,forceCatalog));
                if(shuttingDown||selected.Id!=id||prefs.SteamId!=user)return;
                ShowSnapshot(result);
                ChallengeAchievementSnapshot(steamRows,result.PersonalFresh,capture);
                if(!result.PersonalFresh)return;
                var currentUnlocks=new HashSet<string>(steamRows.Where(x=>!x.Unknown&&x.Unlocked).SelectMany(a=>new[]{a.Name,a.ApiName}).Where(x=>!String.IsNullOrWhiteSpace(x)),StringComparer.OrdinalIgnoreCase);
                if(active&&capture==attemptId){
                    var p=prefs.For(id);var watched=(p.Endings??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim());
                    string hit=unlockedBaseline==null?null:watched.FirstOrDefault(x=>currentUnlocks.Contains(x)&&!unlockedBaseline.Contains(x));
                    unlockedBaseline=currentUnlocks;
                    if(p.AutoEnd&&hit!=null&&!IsChallengeTimingRun)FinishRun("Steam unlock observed · "+hit,"Completed");
                }
            }catch(Exception e){syncStatus.Text="Steam could not be checked. "+e.Message;}
            finally{steamBusy=false;if(active&&capture!=attemptId)nextSync=DateTime.MinValue;}
        }
    }
}

