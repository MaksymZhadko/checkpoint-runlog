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
        readonly SpeedrunComClient communityClient=new SpeedrunComClient(Path.Combine(Disk.Root,"SpeedrunCom"));
        readonly TextBox communitySearch=Input(),communityRules=Input();
        readonly ListBox communityGames=List(),communityRuns=List();
        readonly ComboBox communityCategory=Choice(),communityLevel=Choice(),communityTiming=Choice();
        readonly Label communityStatus=Note(),communityMapping=Note(),communityRequirements=Note(),communityBoardStatus=Note();
        readonly FlowLayoutPanel communityVariables=new FlowLayoutPanel{FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Margin=Padding.Empty};
        readonly Dictionary<string,ComboBox> communityVariableInputs=new Dictionary<string,ComboBox>();
        readonly Button communitySearchButton=Button("Find game"),communityChooseButton=Button("Use selected game"),communitySaveButton=Button("Save connection"),communityRefreshButton=Button("Load leaderboard"),communityRulesButton=Button("Refresh rules"),communityApplyButton=Button("Use category for timer");
        SpeedrunComGame communityGame;
        SpeedrunComLeaderboard communityBoard;
        int communityGeneration;
        bool communityDrawing,communityBusy;
        DateTime communityRulesFetched;
        bool communityRulesStale;

        void BuildSpeedrunComPage(){
            var page=Page("speedrun.com");
            var search=Section("Connect the correct game","web");
            TextNote(search,"Find your game, choose its community category, and save the connection. Public leaderboards need no account or API key.");
            Field(search,"Game name on speedrun.com",communitySearch);Actions(search,communitySearchButton,communityChooseButton);
            Field(search,"Search results · choose the exact game and edition",communityGames,150);search.Place(communityMapping,40);search.Place(communityStatus,60);page.Place(search);
            var choose=Section("Category, rules and timing","settings");
            Field(choose,"Community category",communityCategory);Field(choose,"Individual level (when required)",communityLevel);Field(choose,"Leaderboard timing method",communityTiming);
            TextNote(choose,"Choose the required game version, difficulty and other variables below. An empty optional value includes all values on the leaderboard.");
            choose.Place(communityVariables);choose.Place(communityRequirements,60);
            communityRules.Multiline=true;communityRules.ReadOnly=true;communityRules.ScrollBars=ScrollBars.Vertical;communityRules.WordWrap=true;
            Field(choose,"Category and selected variable rules",communityRules,210);Actions(choose,communitySaveButton,communityApplyButton,communityRefreshButton,communityRulesButton);
            var links=Actions(choose);Action(links,"Open official game page",(s,e)=>OpenCommunityUrl(communityGame!=null?communityGame.Weblink:SavedCommunityUrl()));
            Action(links,"Open category / leaderboard",(s,e)=>OpenCommunityUrl(communityBoard!=null?communityBoard.Weblink:(communityCategory.SelectedItem as SpeedrunComCategory)?.Weblink));
            TextNote(choose,"Read the current community rules before a ranked attempt. Checkpoint's personal timer and challenge completion do not verify a leaderboard run. Submit your recording yourself on speedrun.com.");page.Place(choose);
            var board=Section("Community leaderboard · top 10 places","trophy");board.Place(communityBoardStatus,50);Field(board,"Runners and times",communityRuns,215);
            Action(Actions(board),"Open selected run",(s,e)=>{var run=communityRuns.SelectedItem as SpeedrunComRun;if(run!=null)OpenCommunityUrl(run.Weblink);});
            TextNote(board,"Data from speedrun.com, licensed CC BY-NC 4.0. Saved data is labeled with its retrieval time; network problems do not stop your local run.");page.Place(board);
            communitySearchButton.Click+=async(s,e)=>await SearchCommunityGames();
            communityChooseButton.Click+=async(s,e)=>{var game=communityGames.SelectedItem as SpeedrunComGame;if(game!=null)await LoadCommunityGame(game.Id,null,false);};
            communitySaveButton.Click+=(s,e)=>SaveCommunitySelection();
            communityApplyButton.Click+=(s,e)=>ApplyCommunityToTimer();
            communityRefreshButton.Click+=async(s,e)=>await LoadCommunityLeaderboard();
            communityRulesButton.Click+=async(s,e)=>{if(communityGame!=null&&!communityBusy)await LoadCommunityGame(communityGame.Id,ReadCommunitySelection(),true);};
            communityCategory.SelectedIndexChanged+=(s,e)=>{if(!communityDrawing){ClearCommunityBoard();DrawCommunityVariables(null);}};
            communityLevel.SelectedIndexChanged+=(s,e)=>{if(!communityDrawing){ClearCommunityBoard();DrawCommunityVariables(null);}};
            communityTiming.SelectedIndexChanged+=(s,e)=>{if(!communityDrawing)ClearCommunityBoard();};
            communityGames.SelectedIndexChanged+=(s,e)=>RefreshCommunityControls();
            communityStatus.Text="Search for a game to begin.";communityBoardStatus.Text="Choose a category and filters, then load its leaderboard.";RefreshCommunityControls();
        }
        string SavedCommunityUrl(){return selected==null?"":SpeedrunComApi.SafeWebUrl(prefs.For(selected.Id).SpeedrunCom?.GameUrl);}
        void OpenCommunityUrl(string value){
            string url=SpeedrunComApi.SafeWebUrl(value);if(url==""){Message("Choose a game or run with an official speedrun.com link first.");return;}
            try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception error){Message("Could not open speedrun.com: "+error.Message);}
        }
        void ConfigureSpeedrunCom(){
            communityGeneration++;communityBusy=false;communityGame=null;communityBoard=null;communityGames.Items.Clear();communityRuns.Items.Clear();
            communityDrawing=true;communityCategory.Items.Clear();communityLevel.Items.Clear();communityTiming.Items.Clear();communityDrawing=false;
            ClearCommunityVariableControls();communityRules.Text="";communityRequirements.Text="";communitySearch.Text=selected==null?"":selected.Name;
            var saved=selected==null?null:prefs.For(selected.Id).SpeedrunCom;
            communityMapping.Text=saved!=null&&SpeedrunComApi.ValidId(saved.GameId)?"Saved connection · "+saved.GameName+" · "+saved.CategoryName:"No speedrun.com game connected yet.";
            communityStatus.Text="Search for the exact game and edition.";ClearCommunityBoard();RefreshCommunityControls();
            if(saved!=null&&SpeedrunComApi.ValidId(saved.GameId))_=LoadCommunityGame(saved.GameId,saved.Copy(),false);
        }
        bool CurrentCommunityRequest(int generation,string appId){return !shuttingDown&&!IsDisposed&&selected!=null&&selected.Id==appId&&generation==communityGeneration;}
        void RefreshCommunityControls(){
            bool ready=selected!=null&&!communityBusy;communitySearchButton.Enabled=ready;communityChooseButton.Enabled=ready&&communityGames.SelectedItem is SpeedrunComGame;
            communitySaveButton.Enabled=ready&&communityGame!=null;communityRefreshButton.Enabled=ready&&communityGame!=null;communityRulesButton.Enabled=ready&&communityGame!=null;
            communityApplyButton.Enabled=ready&&communityGame!=null;
            communityCategory.Enabled=ready&&communityGame!=null;communityTiming.Enabled=ready&&communityGame!=null;
            communityLevel.Enabled=ready&&communityGame!=null&&(communityCategory.SelectedItem as SpeedrunComCategory)?.Type=="per-level";
            foreach(var input in communityVariableInputs.Values)input.Enabled=ready;
        }
        async Task SearchCommunityGames(){
            if(selected==null||communityBusy)return;string appId=selected.Id;int generation=++communityGeneration;communityBusy=true;communityStatus.Text="Searching speedrun.com…";RefreshCommunityControls();
            try{
                var result=await communityClient.SearchAsync(communitySearch.Text);if(!CurrentCommunityRequest(generation,appId))return;
                communityGames.Items.Clear();communityGames.Items.AddRange(result.Data.Cast<object>().ToArray());if(communityGames.Items.Count>0)communityGames.SelectedIndex=0;
                communityStatus.Text=result.Data.Count==0?"No games found. Try a shorter title or the original edition name.":result.Message+" Select a result and choose Use selected game.";
            }catch(Exception error){if(CurrentCommunityRequest(generation,appId))communityStatus.Text=error.Message;}
            finally{if(CurrentCommunityRequest(generation,appId)){communityBusy=false;RefreshCommunityControls();}}
        }
        async Task LoadCommunityGame(string gameId,SpeedrunComSelection saved,bool refresh){
            if(selected==null)return;string appId=selected.Id;int generation=++communityGeneration;communityBusy=true;communityStatus.Text="Loading game categories and rules…";RefreshCommunityControls();
            try{
                var result=await communityClient.GameAsync(gameId,refresh);if(!CurrentCommunityRequest(generation,appId))return;
                communityGame=result.Data;communityRulesFetched=result.FetchedUtc;communityRulesStale=result.Stale;ClearCommunityBoard();
                communityDrawing=true;communityCategory.Items.Clear();communityCategory.Items.AddRange(communityGame.Categories.Cast<object>().ToArray());
                communityLevel.Items.Clear();communityLevel.Items.AddRange(communityGame.Levels.Cast<object>().ToArray());
                communityTiming.Items.Clear();communityTiming.Items.AddRange(communityGame.TimingMethods.Cast<object>().ToArray());
                communityCategory.SelectedItem=communityGame.Categories.FirstOrDefault(c=>c.Id==saved?.CategoryId)??communityGame.Categories.FirstOrDefault(c=>c.Type=="per-game")??communityGame.Categories.FirstOrDefault();
                communityLevel.SelectedItem=communityGame.Levels.FirstOrDefault(l=>l.Id==saved?.LevelId);
                communityTiming.SelectedItem=communityGame.TimingMethods.Contains(saved?.TimingMethod??"")?saved.TimingMethod:communityGame.DefaultTiming;
                communityDrawing=false;DrawCommunityVariables(saved);communityStatus.Text=result.Message+" Rules retrieved "+result.FetchedUtc.ToLocalTime().ToString("g")+".";
                communityMapping.Text="Selected · "+communityGame.Name+" · "+communityGame.Id+(saved==null?" · Save connection to remember this choice.":"");
            }catch(Exception error){if(CurrentCommunityRequest(generation,appId))communityStatus.Text=error.Message;}
            finally{if(CurrentCommunityRequest(generation,appId)){communityDrawing=false;communityBusy=false;RefreshCommunityControls();LayoutPage(tabs.TabPages[10]);}}
        }
        void ClearCommunityVariableControls(){
            communityVariableInputs.Clear();foreach(Control c in communityVariables.Controls.Cast<Control>().ToArray()){communityVariables.Controls.Remove(c);c.Dispose();}
        }
        void DrawCommunityVariables(SpeedrunComSelection saved){
            var previous=ReadCommunitySelection();ClearCommunityVariableControls();if(communityGame==null)return;
            var selection=ReadCommunitySelection();var values=saved!=null?saved.Variables:previous.Variables;
            foreach(var variable in SpeedrunComApi.ApplicableVariables(communityGame,selection)){
                var label=Note();label.Text=variable.Name+(variable.Mandatory?" · required":" · optional");label.Width=470;label.Height=25;
                var input=Choice();input.Width=450;input.AccessibleName=label.Text;input.Items.Add(new SpeedrunComValue{Id="",Label=variable.Mandatory?"Choose a value…":"All values"});input.Items.AddRange(variable.Values.Cast<object>().ToArray());
                string value=null;if(values!=null)values.TryGetValue(variable.Id,out value);
                input.SelectedItem=variable.Values.FirstOrDefault(v=>v.Id==value);if(input.SelectedIndex<0)input.SelectedIndex=0;
                communityVariableInputs[variable.Id]=input;communityVariables.Controls.Add(label);communityVariables.Controls.Add(input);
                input.SelectedIndexChanged+=(s,e)=>{if(!communityDrawing){ClearCommunityBoard();DrawCommunityRules();}};
            }
            DrawCommunityRules();RefreshCommunityControls();if(tabs.TabPages.Count>10)LayoutPage(tabs.TabPages[10]);
        }
        SpeedrunComSelection ReadCommunitySelection(){
            var c=communityCategory.SelectedItem as SpeedrunComCategory;var l=c?.Type=="per-level"?communityLevel.SelectedItem as SpeedrunComLevel:null;
            var selection=new SpeedrunComSelection{GameId=communityGame?.Id??"",GameName=communityGame?.Name??"",GameUrl=communityGame?.Weblink??"",CategoryId=c?.Id??"",CategoryName=c?.Name??"",CategoryType=c?.Type??"per-game",LevelId=l?.Id??"",LevelName=l?.Name??"",TimingMethod=Convert.ToString(communityTiming.SelectedItem)};
            foreach(var pair in communityVariableInputs){var value=pair.Value.SelectedItem as SpeedrunComValue;if(value!=null&&!String.IsNullOrEmpty(value.Id))selection.Variables[pair.Key]=value.Id;}
            return selection;
        }
        void DrawCommunityRules(){
            if(communityGame==null)return;var selection=ReadCommunitySelection();var c=communityCategory.SelectedItem as SpeedrunComCategory;
            var lines=new List<string>{c?.Rules??"No category rules supplied. Read the official game page."};
            var level=communityGame.Levels.FirstOrDefault(l=>l.Id==selection.LevelId);if(level!=null&&!String.IsNullOrWhiteSpace(level.Rules))lines.Add("LEVEL RULES\r\n"+level.Rules);
            foreach(var v in SpeedrunComApi.ApplicableVariables(communityGame,selection)){string selectedValue;if(!selection.Variables.TryGetValue(v.Id,out selectedValue))continue;var value=v.Values.FirstOrDefault(x=>x.Id==selectedValue);if(value!=null&&!String.IsNullOrWhiteSpace(value.Rules))lines.Add(v.Name+" · "+value.Label+"\r\n"+value.Rules);}
            communityRules.Text=String.Join("\r\n\r\n",lines).Replace("\r\n","\n").Replace("\n","\r\n");
            communityRequirements.Text=(communityGame.RequireVideo?"Video required by this game's rules. ":"")+"Supported timing: "+String.Join(", ",communityGame.TimingMethods)+". "+
                (communityRulesStale?"Saved rules may be out of date. ":"")+"Retrieved "+communityRulesFetched.ToLocalTime().ToString("g")+".";
        }
        void ClearCommunityBoard(){communityBoard=null;communityRuns.Items.Clear();communityBoardStatus.Text="Choose a category and filters, then load its leaderboard.";}
        void SaveCommunitySelection(){
            if(selected==null||communityGame==null)return;if(active){Message("Finish this attempt before changing its community category.");return;}
            var selection=ReadCommunitySelection();var issues=SpeedrunComApi.ValidateSelection(selection,communityGame);if(issues.Count>0){communityStatus.Text=String.Join(" ",issues);return;}
            prefs.For(selected.Id).SpeedrunCom=selection.Copy();Persist();RefreshTimingComparison();communityMapping.Text="Saved connection · "+selection.GameName+" · "+selection.CategoryName;
            communityStatus.Text="Connection saved for "+selected.Name+". Check your timer setup before starting an attempt.";
        }
        void ApplyCommunityToTimer(){
            if(selected==null||communityGame==null||communityBusy)return;
            if(active){Message("Finish or reset this attempt before changing its timer category.");return;}
            var selection=ReadCommunitySelection();var issues=SpeedrunComApi.ValidateSelection(selection,communityGame);
            if(issues.Count>0){communityStatus.Text=String.Join(" ",issues);return;}
            string title=(selection.CategoryName+(String.IsNullOrWhiteSpace(selection.LevelName)?"":" · "+selection.LevelName)).Trim();
            if(title.Length==0||title.Length>160||title.Any(Char.IsControl)){communityStatus.Text="This community category needs a shorter local name. Save the connection, then enter a category name in Speedrun setup.";return;}
            try{
                var preference=prefs.For(selected.Id);var timing=(preference.Timing??new SpeedrunSettings()).Copy();
                timing.Method=selection.TimingMethod=="ingame"?"Game time":selection.TimingMethod=="realtime_noloads"?"Real time without loads":"Real time";
                timing.Validate();preference.SpeedrunCom=selection.Copy();preference.Category=title;preference.Timing=timing;category.Text=title;
                RefreshSpeedrunPage();Persist();UpdateHUD();Go(8);
                communityMapping.Text="Saved connection · "+selection.GameName+" · "+selection.CategoryName;
                Message(selection.TimingMethod=="realtime"?"Community category selected. Add or review your split route before starting.":
                    selection.TimingMethod=="ingame"?"Community category selected. Game time needs fresh CP|GameTime samples from a compatible adapter.":
                    "Community category selected. Real time without loads needs fresh CP|LoadState samples from a compatible adapter.");
            }catch(Exception error){communityStatus.Text="Could not apply this category: "+error.Message;}
        }
        async Task LoadCommunityLeaderboard(){
            if(selected==null||communityGame==null||communityBusy)return;var selection=ReadCommunitySelection();var issues=SpeedrunComApi.ValidateSelection(selection,communityGame);
            if(issues.Count>0){communityBoardStatus.Text=String.Join(" ",issues);return;}
            string appId=selected.Id;int generation=++communityGeneration;communityBusy=true;communityBoardStatus.Text="Loading the selected leaderboard…";RefreshCommunityControls();
            try{
                var result=await communityClient.LeaderboardAsync(selection,true);if(!CurrentCommunityRequest(generation,appId))return;
                communityBoard=result.Data;communityRuns.Items.Clear();communityRuns.Items.AddRange(communityBoard.Runs.Cast<object>().ToArray());if(communityRuns.Items.Count>0)communityRuns.SelectedIndex=0;
                communityBoardStatus.Text=result.Message+" Retrieved "+result.FetchedUtc.ToLocalTime().ToString("g")+" · "+communityBoard.TimingMethod+" · "+communityBoard.Runs.Count+" runs"+(communityBoard.Truncated?" (display limited).":communityBoard.Runs.Count==0?". No runs match these filters.":".");
            }catch(Exception error){if(CurrentCommunityRequest(generation,appId))communityBoardStatus.Text=error.Message;}
            finally{if(CurrentCommunityRequest(generation,appId)){communityBusy=false;RefreshCommunityControls();}}
        }
    }
}
