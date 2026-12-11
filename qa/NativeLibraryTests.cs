// Compile alongside companion-src/*.cs with the startup type CheckpointDesktop.ConsoleWindow.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CheckpointDesktop {
    public partial class ConsoleWindow {
        static int checks;
        static void Test(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);checks++;}
        static void Invalid(Action action,string name){try{action();}catch(InvalidDataException){Test(true,name);return;}throw new Exception(name);}
        static void TestOpportunityPopupLifecycle(ConsoleWindow window){
            var original=new AchievementSnapshot{Rows=window.steamRows,PersonalCheckedUtc=window.personalCheckedUtc,Message=window.syncStatus.Text};
            var context=window.playContext;var settings=window.prefs.For(window.selected.Id);
            string chapter=window.contextChapter.Text,savedChapter=settings.OpportunityChapter,running=window.runningGame,pinned= settings.PinnedFlag;
            bool spoilers=window.achievementSpoilers.Checked,alerts=window.opportunityAlerts.Checked,fromAdapter=window.opportunityFromAdapter;
            var announcements=window.announcedOpportunities.ToArray();var snooze=window.opportunitySnooze;
            var hidden=new SteamAchievement{ApiName="coachman",Name="Hidden popup fixture",Hidden=true,Unknown=false,Unlocked=false};
            try {
                window.opportunityAlerts.Checked=true;window.opportunitySnooze=DateTime.MinValue;window.achievementSpoilers.Checked=true;
                window.runningGame=window.selected.Id;window.announcedOpportunities.Clear();
                window.ShowSnapshot(new AchievementSnapshot{Rows=new List<SteamAchievement>{hidden}});
                var popup=window.opportunityPopup;
                Test(popup!=null&&popup.Visible&&popup.Controls.OfType<Label>().Any(label=>label.Text.Contains(hidden.Name)),"a verified hidden opportunity can appear after spoiler opt-in");
                window.achievementSpoilers.Checked=false;
                Test(!popup.Visible&&popup.Controls.OfType<Label>().All(label=>label.Text.Length==0),"disabling spoilers immediately dismisses and clears the visible hidden popup");
                Test(window.opportunityPopupIds.Length==0&&settings.PinnedFlag==pinned,"spoiler popup dismissal clears its tracked options and preserves the HUD pin");
                window.achievementSpoilers.Checked=true;window.announcedOpportunities.Clear();window.RefreshOpportunityView(true);
                Test(popup.Visible,"popup lifecycle fixture is visible before the chapter changes");
                window.contextChapter.Text="Volga";window.ApplyManualOpportunityContext();
                Test(!popup.Visible&&popup.Controls.OfType<Label>().All(label=>label.Text.Length==0),"a chapter change clears a previously available popup");
                window.announcedOpportunities.Clear();window.contextChapter.Text="Moscow";window.ApplyManualOpportunityContext();
                Test(popup.Visible,"popup lifecycle fixture is visible before the Steam unlock changes");
                hidden.Unlocked=true;window.ShowSnapshot(new AchievementSnapshot{Rows=new List<SteamAchievement>{hidden}});
                Test(!popup.Visible&&popup.Controls.OfType<Label>().All(label=>label.Text.Length==0),"a Steam refresh clears the popup when its achievement becomes unlocked");
            } finally {
                window.runningGame=running;window.ClearOpportunityPopup();window.opportunitySnooze=snooze;
                window.playContext=context;window.opportunityFromAdapter=fromAdapter;settings.OpportunityChapter=savedChapter;window.contextChapter.Text=chapter;
                window.opportunityAlerts.Checked=alerts;window.achievementSpoilers.Checked=spoilers;
                window.announcedOpportunities.Clear();foreach(string key in announcements)window.announcedOpportunities.Add(key);
                window.ShowSnapshot(original);window.Persist();
            }
        }
        [STAThread] public static void Main(){
            string temp=Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            if(!Path.GetFullPath(Disk.Root).StartsWith(temp,StringComparison.OrdinalIgnoreCase)||Directory.Exists(Disk.Root))
                throw new InvalidOperationException("Use a fresh, temporary local application-data profile for this test.");
            Disk.Init();
            var api=LocalGameLibrary.ParseJson("{\"response\":{\"game_count\":2,\"games\":[{\"appid\":412020,\"name\":\"Metro Exodus\"},{\"appid\":9999,\"name\":\"An uninstalled game\"}]}}",true);
            Test(api.games.Count==2&&api.games[0].appId=="9999","complete Valve owned-games response including uninstalled title");
            Invalid(()=>LocalGameLibrary.ParseJson("{\"response\":{}}",true),"private/missing catalog fails without a false empty success");
            Invalid(()=>LocalGameLibrary.ParseJson("{\"response\":{\"game_count\":2,\"games\":[]}}",true),"incomplete catalog fails");
            Test(LocalGameLibrary.ParseJson("{\"response\":{\"game_count\":0}}",true).games.Count==0,"valid empty account stays empty");
            Test(LocalGameLibrary.ParseJson("{\"response\":{\"game_count\":1,\"games\":[{\"appid\":9999}]}}",true).games[0].appId=="9999","delisted title with missing description retains its AppID");
            Test(LocalGameLibrary.ParseJson("{\"rgOwnedApps\":[412020,9999,9999]}").games.Count==2,"signed-in Steam Store export deduplicates AppIDs");
            Invalid(()=>LocalGameLibrary.ParseJson("{\"rgOwnedApps\":[0]}"),"invalid AppID rejected");
            string csv=Path.Combine(Disk.Root,"import.csv"),xml=Path.Combine(Disk.Root,"import.xml");
            File.WriteAllText(csv,"appid,title\n42,\"A, B and \"\"C\"\"\"\n");
            Test(LocalGameLibrary.Read(csv).games[0].name=="A, B and \"C\"","quoted CSV with commas and escaped quotes");
            File.WriteAllText(xml,"<gamesList><games><game><appID>9999</appID><name>Example</name></game></games></gamesList>");
            Test(LocalGameLibrary.Read(xml).games[0].appId=="9999","Steam Community saved XML");
            var goal=CatalogGoal.Create("412020",new[]{new SteamAchievement{ApiName="exodus",Name="Exodus",Unknown=true}})[0];
            Test(goal.Flag.Code=="A0E3E050E7065"&&CatalogGoal.IsCode(goal.Flag.Code),"stable cross-language exact AppID/API goal code");
            Test(!goal.Earned&&goal.Status=="Steam unknown"&&goal.Flag.Position==null,"unknown Steam progress and no invented proximity");
            var validGames=api.games;
            var processed=new HashSet<string>();var cancel=new CancellationTokenSource();var indexProgress=new Progress<string>();
            Func<string,AchievementStore.IndexResult> fetch=id=>new AchievementStore.IndexResult{State="ready",Count=2,Requested=processed.Add(id)};
            string first=LibraryIndex.Run(validGames,fetch,indexProgress,cancel.Token,(ms,token)=>{cancel.Cancel();return Task.FromResult(0);}).GetAwaiter().GetResult();
            Test(first.Contains("Index paused")&&processed.Count==1,"bulk index cancels between games and preserves completed work");
            int downloads=0;
            string resumed=LibraryIndex.Run(validGames,id=>{var r=fetch(id);if(r.Requested)downloads++;return r;},indexProgress,CancellationToken.None,(ms,t)=>Task.FromResult(0)).GetAwaiter().GetResult();
            Test(resumed.Contains("Index complete")&&downloads==1&&processed.Count==2,"resumed index fetches only missing catalogs");
            string statuses=LibraryIndex.Run(validGames,id=>new AchievementStore.IndexResult{State=id=="9999"?"empty":"unknown"},indexProgress,CancellationToken.None,(ms,t)=>Task.FromResult(0)).Result;
            Test(statuses.Contains("1 confirmed empty")&&statuses.Contains("1 unavailable"),"catalog absence and confirmed empty remain distinct");
            int attempted=0;
            string paused=LibraryIndex.Run(validGames,id=>{attempted++;return new AchievementStore.IndexResult{State="paused"};},indexProgress,CancellationToken.None,(ms,t)=>Task.FromResult(0)).Result;
            Test(attempted==1&&paused.Contains("paused requests"),"rate-limited index sends no further requests");
            var bundled=AchievementStore.IndexPublicCatalog("412020");
            Test(bundled.State=="ready"&&bundled.Count==68&&!bundled.Requested,"positive offline cache avoids all remote traffic");
            string retry=Path.Combine(Disk.Root,"Steam","catalog-retry-utc.txt");
            File.WriteAllText(retry,DateTime.UtcNow.AddMinutes(5).ToString("o"));
            Test(AchievementStore.IndexPublicCatalog("4294967294").State=="paused","persisted service backoff survives a restart");
            File.Delete(retry);
            var storeExport=LocalGameLibrary.ParseJson("{\"rgOwnedApps\":[412020]}");
            Test(storeExport.games[0].name=="Metro Exodus","actual offline Steam name index resolves Store IDs");
            Application.EnableVisualStyles();
            string pinned;
            using(var window=new ConsoleWindow()){
                window.StoreLibrary(api.games);window.StoreLibrary(api.games);
                Test(window.KnownLibrary().games.Count==2&&window.installed.Count==0,"repeat imports kept separate from game detection");
                byte[] data;string mime;
                Test(!LocalTracker.Read("/local-games",false,out data,out mime)&&LocalTracker.Read("/local-games",true,out data,out mime)&&
                     LocalGameLibrary.ParseJson(Encoding.UTF8.GetString(data)).games.Count==2,"local header required, demo catalog excluded from export");
                window.SelectGame(Builtin("412020","Metro Exodus"));
                Test(window.achievementCategory.Items.Count==10&&window.tabs.TabPages[OpportunityPageIndex].Text=="Available now","nine achievement categories and a dedicated opportunity page");
                Test(window.routeView.Text==AreaRoutes,"authored area view remains default for Metro");
                window.zones.SelectedItem="Moscow clinic";
                Test(window.visibleFlags.Any(f=>f.Code=="A02")&&window.visibleFlags.Any(f=>f.Code=="P01"),"existing landmark route remains fully available");
                Test(window.playContext.appId=="412020"&&window.playContext.source=="manual"&&window.playContext.chapter=="Moscow","manual route area publishes the matching achievement chapter");
                Test(!LocalTracker.Read("/play-context",false,out data,out mime)&&LocalTracker.Read("/play-context",true,out data,out mime)&&mime=="application/json","play context requires the local header");
                string contextSnapshot=Encoding.UTF8.GetString(data),contextTimestamp=window.playContext.updatedAt;
                LocalTracker.Read("/play-context",true,out data,out mime);
                Test(Encoding.UTF8.GetString(data)==contextSnapshot&&window.playContext.updatedAt==contextTimestamp,"polling the context endpoint does not refresh its observation timestamp");
                var exportedContext=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<PlayContext>(contextSnapshot);
                Test(exportedContext.appId=="412020"&&exportedContext.chapter=="Moscow"&&exportedContext.zone=="Moscow clinic"&&exportedContext.source=="manual","browser context snapshot carries only the selected game and observed area");
                window.ProcessEvent(new RouteEvent{Kind="Position",Value="1,2,3"},false);
                Test(window.playContext.source=="manual"&&window.playContext.updatedAt==contextTimestamp,"position alone cannot convert a manual area into detected evidence");
                window.ProcessEvent(new RouteEvent{Kind="Zone",Value="Moscow clinic"},false);
                Test(window.playContext.source=="detected"&&window.playContext.chapter=="Moscow","a new adapter area event supplies actual context");
                window.playContext.updatedAt=DateTime.UtcNow.AddMinutes(-5).ToString("o");string staleTimestamp=window.playContext.updatedAt;
                window.RefreshOpportunityView(true);
                Test(window.playContext.updatedAt==staleTimestamp&&!window.shownOpportunities.Any(option=>option.Availability=="available"),"view refresh leaves stale context stale");
                window.ApplyManualOpportunityContext();
                TestOpportunityPopupLifecycle(window);
                window.routeView.SelectedItem=SteamGoals;
                Test(window.visibleFlags.Count==68&&!window.zones.Enabled,"68 independent offline Metro goals");
                var ex=window.visibleFlags.FindIndex(f=>f.Title=="Exodus");window.flagList.SelectedIndex=ex;pinned=window.CurrentFlag().Code;
                Test(pinned==goal.Flag.Code&&window.prefs.For("412020").PinnedFlag==pinned,"selected goal stored for overlay");
                window.routeSearch.Text="Exodus";Test(window.visibleFlags.Any(f=>f.Code==pinned),"search targets codes, titles and descriptions");
                window.CompleteFlag(false);
                Test(window.route.Done.Contains(pinned)&&!window.steamRows.Any(a=>a.Unlocked),"manual completion does not change official achievement status");
                window.routeStatus.SelectedItem="Completed";Test(window.visibleFlags.Count==1&&window.CurrentFlag().Code==pinned,"completed goal review");
                window.UndoGoal();Test(!window.route.Done.Contains(pinned),"undo a manual check");
                window.routeStatus.SelectedItem="All";window.flagList.SelectedIndex=window.visibleFlags.FindIndex(f=>f.Code==pinned);window.CompleteFlag(false);
                window.routeSearch.Text="";window.Persist();
                var snapshot=AchievementStore.Load("1172470","");
                Test(snapshot.Rows.Count==12&&snapshot.Rows.All(x=>x.Unknown),"compact Apex Legends offline schema loads without personal statuses");
                Test(LocalTracker.Read("/tracker/goal-catalog/1172470.json",false,out data,out mime)&&mime=="application/json","web and native share compact route input");
                var verified=new AchievementSnapshot{Rows=new List<SteamAchievement>{new SteamAchievement{ApiName="other",Name="Other",Unlocked=true}}};
                window.ShowSnapshot(verified);window.routeStatus.SelectedItem="Available";
                Test(window.visibleFlags.Count==0,"Steam-unlocked goals removed from outstanding list");
                window.routeStatus.SelectedItem="Completed";
                Test(window.visibleFlags.Count==1&&!window.route.Done.Contains(window.CurrentFlag().Code),"verified completion is independent of manual history");
                window.saveDir.Clear();window.BeginRun("Regression test");window.AddSplit();
                window.FinishRun("Regression test","Completed");
                Test(window.runSplits.Count==1,"completed run retains its split summary");
                window.SelectGame(Builtin("504230","Celeste"));
                Test(window.runSplits.Count==0&&window.clock.ElapsedMilliseconds==0&&window.finishedLabel=="Ready","switching games clears the previous run's timer and splits");
                Test(window.contextMode.Items.Cast<string>().SequenceEqual(new[]{"Not set","A-Side","B-Side","C-Side"}),"known games offer their own mode choices without unrelated generic modes");
                Test(window.contextDifficulty.Items.Count==1&&window.contextDifficulty.Text=="Not set"&&ContextValue(window.contextDifficulty)=="","Celeste has no unrelated difficulty choices and Not set means unknown");
                window.prefs.For("504230").OpportunityMode="Custom chapter side";window.prefs.For("504230").OpportunityDifficulty="Custom challenge";window.ConfigureOpportunityContext();
                Test(window.contextMode.Text=="Custom chapter side"&&window.contextMode.Items.Contains("Custom chapter side")&&window.contextDifficulty.Text=="Custom challenge","saved custom context choices survive game-specific menus");
                window.SelectGame(Builtin("9999","An uninstalled game"));
                Test(window.contextMode.Items.Contains("Single player")&&window.contextMode.Items.Contains("Co-op")&&window.contextDifficulty.Items.Contains("Hard"),"unmapped games retain generic context choices");
                window.SelectGame(Builtin("412020","Metro Exodus"));
                window.feed.Dispose();
            }
            using(var reopened=new ConsoleWindow()){
                Test(reopened.selected.Id=="412020"&&reopened.UsingCatalog&&reopened.route.Done.Contains(pinned),"persisted game, route source and local completion on restart");
                Test(reopened.KnownLibrary().games.Count==2&&reopened.installed.Count==0,"offline library survives restart without simulated installed games");
                reopened.feed.Dispose();
            }
            Console.WriteLine(checks+" checks passed.");
        }
    }
}
