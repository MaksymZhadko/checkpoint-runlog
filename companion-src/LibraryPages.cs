using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Windows.Forms;

namespace CheckpointDesktop {
    public partial class ConsoleWindow {
        const string AreaRoutes="Area routes",SteamGoals="Steam achievement goals";
        readonly ComboBox routeView=Choice(),routeStatus=Choice();
        readonly TextBox routeSearch=Input(),newGameId=Input(),newGameName=Input();
        List<SteamLibraryEntry> importedGames=new List<SteamLibraryEntry>();
        List<SteamLibraryEntry> indexedCatalogs=new List<SteamLibraryEntry>();
        List<CatalogGoal> catalogGoals=new List<CatalogGoal>();
        Dictionary<string,CatalogGoal> goalsByCode=new Dictionary<string,CatalogGoal>(StringComparer.Ordinal);
        readonly Label indexStatus=Note();
        readonly Button indexButton=Button("Index library achievements");
        CancellationTokenSource indexCancellation;
        bool drawingFlags,fetchingLibrary;
        async Task IndexLibrary(){
            if(indexCancellation!=null){indexCancellation.Cancel();indexStatus.Text="Pausing after the current game…";return;}
            var gamesToIndex=KnownLibrary().games;
            if(gamesToIndex.Count==0){indexStatus.Text="Import your Steam library or rescan installed games first.";return;}
            var cancel=new CancellationTokenSource();indexCancellation=cancel;
            indexButton.Text="Pause indexing";indexStatus.Text="Checking "+gamesToIndex.Count+" games…";
            var progress=new Progress<string>(status=>{if(!shuttingDown&&indexCancellation==cancel&&!cancel.IsCancellationRequested)indexStatus.Text=status;});
            try{
                string summary=await Task.Run(()=>LibraryIndex.Run(gamesToIndex,AchievementStore.IndexPublicCatalog,progress,cancel.Token,Task.Delay));
                if(!shuttingDown){indexStatus.Text=summary;LoadSteamCache();}
            }catch(Exception ex){if(!shuttingDown)indexStatus.Text="Index interrupted. "+ex.Message;}
            finally{indexCancellation=null;cancel.Dispose();if(!shuttingDown)indexButton.Text="Index library achievements";}
        }
        bool UsingCatalog {get{return Convert.ToString(routeView.SelectedItem)==SteamGoals;}}

        void ReadLibrary(){
            if(File.Exists(LocalGameLibrary.StorePath))try{importedGames=LocalGameLibrary.Read(LocalGameLibrary.StorePath).games;}
            catch(Exception ex){Log("Could not read saved game library: "+ex.Message);}
            var index=Path.Combine(AchievementStore.GoalCatalogDir,"index.json");
            if(File.Exists(index))try{indexedCatalogs=LocalGameLibrary.Read(index).games;}
            catch(Exception ex){Log("Could not read bundled game index: "+ex.Message);}
        }
        SteamLibraryFile KnownLibrary(){
            return LocalGameLibrary.Merge(importedGames,installed.Select(g=>new SteamLibraryEntry{appId=g.Id,name=g.Name}));
        }
        void StoreLibrary(IEnumerable<SteamLibraryEntry> incoming){
            var known=installed.Select(g=>new SteamLibraryEntry{appId=g.Id,name=g.Name}).Concat(importedGames).Concat(indexedCatalogs)
                .GroupBy(g=>g.appId).ToDictionary(group=>group.Key,group=>group.First().name);
            var titles=incoming.Select(g=>g.name=="Steam app "+g.appId&&known.ContainsKey(g.appId)?new SteamLibraryEntry{appId=g.appId,name=known[g.appId]}:g);
            var updated=LocalGameLibrary.Merge(importedGames,titles);
            Disk.Write(LocalGameLibrary.StorePath,updated);importedGames=updated.games;
            PopulateGames(installed);Message(KnownLibrary().games.Count+" installed or imported games in this library.");
        }
        void ImportLibrary(){
            using(var dialog=new OpenFileDialog{Title="Import Steam game library",Filter="Game library (*.json;*.csv;*.xml)|*.json;*.csv;*.xml"}){
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                try {var data=LocalGameLibrary.Read(dialog.FileName);StoreLibrary(data.games);}
                catch(Exception ex){MessageBox.Show(this,"Could not import this library. "+ex.Message);}
            }
        }
        void ExportLibrary(){
            var library=KnownLibrary();
            using(var save=new SaveFileDialog{Title="Export installed and imported games",Filter="Checkpoint library (*.json)|*.json",FileName="Checkpoint-game-library.json"}){
                if(save.ShowDialog(this)!=DialogResult.OK)return;
                try{Disk.Write(save.FileName,library);Message("Exported "+library.games.Count+" installed or imported games.");}
                catch(Exception ex){Message("Could not export the library. "+ex.Message);}
            }
        }
        async Task ImportOwnedGames(){
            if(fetchingLibrary)return;
            string id=steamId.Text.Trim(),key=steamKey.Text.Trim();
            if(id.Length!=17||!id.All(c=>c>='0'&&c<='9')||key.Length==0){
                MessageBox.Show(this,"Select your Steam account and enter your session-only Steam Web API key on this page.");return;
            }
            fetchingLibrary=true;Message("Reading owned games from Steam…");
            try{
                var library=await Task.Run(()=>LocalGameLibrary.FetchOwned(id,key));if(shuttingDown)return;
                StoreLibrary(library.games);Message("Steam returned "+library.games.Count+" owned games. Your game library now has "+KnownLibrary().games.Count+" entries.");
            }catch(Exception){if(!shuttingDown)MessageBox.Show(this,"Steam did not return a complete owned-games list. Check the account and API key, game details visibility, or import a library file.");}
            finally{fetchingLibrary=false;}
        }
        void AddGameById(){
            try{
                var entry=LocalGameLibrary.Entry(newGameId.Text.Trim(),newGameName.Text.Trim());StoreLibrary(new[]{entry});
                if(!active)PickAutomatically(Builtin(entry.appId,entry.name));
                newGameId.Clear();newGameName.Clear();
            }catch(Exception ex){MessageBox.Show(this,ex.Message);}
        }
        void UpdateCatalogGoals(){
            catalogGoals=CatalogGoal.Create(selected.Id,steamRows);
            goalsByCode=catalogGoals.ToDictionary(goal=>goal.Flag.Code,StringComparer.Ordinal);
            DrawFlags();
        }
        void UndoGoal(){
            var flag=CurrentFlag();
            if(!UsingCatalog||flag==null||!route.Done.Remove(flag.Code)){Message("Select a manually checked Steam goal to undo it.");return;}
            RememberRoute();DrawFlags();UpdateHUD();Message("Manual goal check removed.");
        }
        IEnumerable<CatalogGoal> FilterGoals(){
            string state=Convert.ToString(routeStatus.SelectedItem);
            return catalogGoals.Where(goal=>{
                bool completed=goal.Earned||route.Done.Contains(goal.Flag.Code);
                return state=="All"||(state=="Completed"?completed:!completed);
            });
        }
        string GoalLabel(CatalogGoal goal) {
            return goal.Status+(route.Done.Contains(goal.Flag.Code)?" · manually checked":"");
        }
    }
}
