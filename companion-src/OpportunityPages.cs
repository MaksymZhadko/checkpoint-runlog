using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace CheckpointDesktop {
    public partial class ConsoleWindow {
        const int OpportunityPageIndex=6;
        readonly OpportunityRules opportunityRules=OpportunityRules.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","opportunity-rules.json"));
        readonly ComboBox achievementCategory=Choice(),opportunityCategory=Choice(),opportunityFilter=Choice(),contextChapter=Choice(),contextDifficulty=Choice(),contextMode=Choice();
        readonly CheckBox followOpportunitySignals=Check("Follow a supported game adapter or save file"),opportunityAlerts=Check("Show quiet achievement popups while playing"),achievementSpoilers=Check("Show hidden achievement details (spoilers)");
        readonly Label opportunityContextLabel=Note(),opportunitySummary=Note(),opportunityPreviewNote=Note();
        readonly AchievementList opportunityList=new AchievementList();
        List<OpportunityResult> shownOpportunities=new List<OpportunityResult>();
        List<OpportunityResult> opportunityPreviewRows=new List<OpportunityResult>();
        PlayContext playContext=new PlayContext();
        readonly HashSet<string> announcedOpportunities=new HashSet<string>(StringComparer.Ordinal);
        DateTime nextOpportunityRefresh=DateTime.MinValue,opportunitySnooze=DateTime.MinValue;
        string opportunitySignature="";
        bool opportunityFromAdapter;
        OpportunityPopup opportunityPopup;
        string opportunityPopupContext="";
        string[] opportunityPopupIds=new string[0];

        static void FillCategories(ComboBox choice){
            choice.Width=320;choice.Items.Add(new OpportunityCategory("all","All categories"));
            choice.Items.AddRange(OpportunityEngine.Categories.Cast<object>().ToArray());choice.SelectedIndex=0;
        }
        static string SelectedCategory(ComboBox choice){var item=choice.SelectedItem as OpportunityCategory;return item==null?"all":item.Id;}
        static string ContextValue(ComboBox choice){
            string value=choice.Text.Trim(),normalized=OpportunityEngine.Normalize(value);
            return normalized=="unknown"||normalized=="not set"?"":value;
        }
        static void ConfigureContextChoices(ComboBox choice,string saved,string[] values){
            choice.Items.Clear();choice.Items.Add("Not set");
            foreach(var value in (values??new string[0]).Where(v=>!String.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase))choice.Items.Add(value);
            string current=(saved??"").Trim();
            if(current.Length==0||OpportunityEngine.Normalize(current)=="unknown"||OpportunityEngine.Normalize(current)=="not set")current="Not set";
            if(!choice.Items.Cast<string>().Contains(current,StringComparer.OrdinalIgnoreCase))choice.Items.Add(current);
            choice.Text=current;
        }
        void BuildOpportunityPage(){
            FillCategories(achievementCategory);FillCategories(opportunityCategory);
            achievementCategory.SelectedIndexChanged+=(s,e)=>DrawAchievements();
            var page=Page("Available now");
            TextNote(page,"Choose where you are, then see achievements you can pursue in this area. A match is an opportunity, not a guaranteed unlock.");
            var context=Section("Where are you playing?","flag");
            contextChapter.DropDownStyle=ComboBoxStyle.DropDown;contextChapter.MaxLength=200;
            contextDifficulty.DropDownStyle=ComboBoxStyle.DropDown;contextDifficulty.MaxLength=80;
            contextMode.DropDownStyle=ComboBoxStyle.DropDown;contextMode.MaxLength=80;
            Field(context,"Current chapter or area",contextChapter);
            Field(context,"Difficulty (if a goal requires it)",contextDifficulty);
            Field(context,"Game mode / chapter side",contextMode);
            context.Place(followOpportunitySignals,28);
            var actions=Actions(context);
            Action(actions,"Use this context",(s,e)=>ApplyManualOpportunityContext());
            Action(actions,"Choose route area",(s,e)=>Go(1));
            opportunityContextLabel.Text="Select a game and chapter. Game process detection alone does not reveal your location.";context.Place(opportunityContextLabel);
            page.Place(context);
            var options=Section("Achievement options","trophy");
            opportunityCategory.AccessibleName="Filter opportunities by achievement category";opportunityFilter.AccessibleName="Opportunity availability";opportunityList.AccessibleName="Current achievement opportunities";
            opportunityFilter.Items.AddRange(new object[]{"Can pursue now","Needs checking","All unfinished"});opportunityFilter.SelectedIndex=0;
            Actions(options,opportunityCategory,opportunityFilter);
            opportunityCategory.SelectedIndexChanged+=(s,e)=>RefreshOpportunityView(true);
            opportunityFilter.SelectedIndexChanged+=(s,e)=>RefreshOpportunityView(true);
            options.Place(opportunitySummary);options.Place(opportunityList,268);
            opportunityList.DoubleClick+=(s,e)=>ShowOpportunity();
            opportunityList.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){ShowOpportunity();e.Handled=true;}};
            var row=Actions(options);Action(row,"View selected details",(s,e)=>ShowOpportunity());Action(row,"Pin selected goal to HUD",(s,e)=>PinOpportunity());
            Action(row,"Check Steam now",async(s,e)=>await SyncSteam(true));page.Place(options);
            var alerts=Section("Popups & spoilers","settings");
            opportunityAlerts.Checked=prefs.OpportunityAlerts;achievementSpoilers.Checked=prefs.ShowAchievementSpoilers;
            alerts.Place(opportunityAlerts,28);alerts.Place(achievementSpoilers,28);
            TextNote(alerts,"Popups appear only for verified locked achievements with matching context. They do not change your pinned HUD goal. Each option is announced once per area during this session.");
            Action(Actions(alerts),"Snooze popups for 10 minutes",(s,e)=>{
                opportunitySnooze=DateTime.UtcNow.AddMinutes(10);ClearOpportunityPopup();Message("Achievement popups snoozed for 10 minutes.");
            });
            opportunityAlerts.CheckedChanged+=(s,e)=>{prefs.OpportunityAlerts=opportunityAlerts.Checked;if(!prefs.OpportunityAlerts)ClearOpportunityPopup();Persist();};
            achievementSpoilers.CheckedChanged+=(s,e)=>{
                prefs.ShowAchievementSpoilers=achievementSpoilers.Checked;
                if(!prefs.ShowAchievementSpoilers)ClearOpportunityPopup();
                Persist();DrawAchievements();RefreshOpportunityView(true);
            };
            followOpportunitySignals.CheckedChanged+=(s,e)=>{
                if(rendering||selected==null)return;prefs.For(selected.Id).FollowOpportunitySignals=followOpportunitySignals.Checked;Persist();
                if(!followOpportunitySignals.Checked)ApplyManualOpportunityContext();
            };
            page.Place(alerts);
            opportunityContextLabel.TextChanged+=(s,e)=>LayoutPage(tabs.SelectedTab);opportunitySummary.TextChanged+=(s,e)=>LayoutPage(tabs.SelectedTab);opportunityPreviewNote.TextChanged+=(s,e)=>LayoutPage(tabs.SelectedTab);
        }
        void ConfigureOpportunityContext(){
            if(selected==null)return;
            ClearOpportunityPopup();
            var settings=prefs.For(selected.Id);var definition=OpportunityEngine.Game(opportunityRules,selected.Id);
            rendering=true;
            try {
                contextChapter.Items.Clear();
                foreach(var chapter in (definition==null?new string[0]:definition.chapters??new string[0]).Concat(pack.Zones??new string[0]).Distinct(StringComparer.OrdinalIgnoreCase))contextChapter.Items.Add(chapter);
                contextChapter.Text=settings.OpportunityChapter??"";
                ConfigureContextChoices(contextDifficulty,settings.OpportunityDifficulty,definition==null?new[]{"Normal","Hard","Hardcore","Ranger Hardcore"}:definition.difficulties);
                ConfigureContextChoices(contextMode,settings.OpportunityMode,definition==null?new[]{"Single player","Co-op","Multiplayer"}:definition.modes);
                followOpportunitySignals.Checked=settings.FollowOpportunitySignals;
            }finally{rendering=false;}
            opportunityFromAdapter=false;playContext=new PlayContext{appId=selected.Id};
            if(!String.IsNullOrWhiteSpace(settings.OpportunityChapter))playContext=ManualContext(settings.OpportunityChapter);
            opportunitySignature="";PublishPlayContext();RefreshOpportunityView(true);
        }
        PlayContext ManualContext(string value){
            var game=OpportunityEngine.Game(opportunityRules,selected.Id);
            string chapter=value,zone="";
            if(game!=null&&game.zoneChapters!=null){
                var match=game.zoneChapters.FirstOrDefault(pair=>OpportunityEngine.Normalize(pair.Key)==OpportunityEngine.Normalize(value));
                if(match.Key!=null){zone=match.Key;chapter=match.Value;}
            }
            if(zone.Length==0&&pack.Zones.Contains(value,StringComparer.OrdinalIgnoreCase))zone=value;
            return new PlayContext{appId=selected.Id,chapter=chapter,zone=zone,difficulty=ContextValue(contextDifficulty),mode=ContextValue(contextMode),source=String.IsNullOrWhiteSpace(value)?"":"manual",updatedAt=DateTime.UtcNow.ToString("o")};
        }
        void ApplyManualOpportunityContext(){
            if(selected==null)return;
            string chapter=contextChapter.Text.Trim();
            if(chapter.Length==0){Message("Choose or type your current chapter or area first.");return;}
            var settings=prefs.For(selected.Id);settings.OpportunityChapter=chapter;settings.OpportunityDifficulty=ContextValue(contextDifficulty);settings.OpportunityMode=ContextValue(contextMode);
            opportunityFromAdapter=false;playContext=ManualContext(chapter);Persist();PublishPlayContext();RefreshOpportunityView(true);
            Message("Achievement options updated from your selected context.");
        }
        void ManualRouteContext(){
            if(selected==null||route==null||String.IsNullOrEmpty(route.Zone))return;
            contextChapter.Text=route.Zone;ApplyManualOpportunityContext();
        }
        void ObserveOpportunityContext(bool saved,string zone){
            if(selected==null||!prefs.For(selected.Id).FollowOpportunitySignals||String.IsNullOrWhiteSpace(zone))return;
            var definition=OpportunityEngine.Game(opportunityRules,selected.Id);
            DateTime observed=saved&&celeste!=null&&celeste.ObservedUtc.HasValue?celeste.ObservedUtc.Value:DateTime.UtcNow;
            opportunityFromAdapter=!saved;
            playContext=new PlayContext{appId=selected.Id,zone=zone,source="detected",updatedAt=observed.ToUniversalTime().ToString("o"),
                difficulty=ContextValue(contextDifficulty),mode=saved&&celeste!=null&&!String.IsNullOrEmpty(celeste.ObservedMode)?celeste.ObservedMode:ContextValue(contextMode)};
            playContext.chapter=OpportunityEngine.Chapter(playContext,definition);
            contextChapter.Text=String.IsNullOrEmpty(playContext.chapter)?zone:playContext.chapter;
            if(saved&&celeste!=null&&!String.IsNullOrEmpty(celeste.ObservedMode))contextMode.Text=celeste.ObservedMode;
            PublishPlayContext();RefreshOpportunityView(true);
        }
        void RefreshOpportunitySignalTimestamp(){
            if(!opportunityFromAdapter||selected==null||playContext.appId!=selected.Id||playContext.source!="detected"||!prefs.For(selected.Id).FollowOpportunitySignals)return;
            playContext.updatedAt=DateTime.UtcNow.ToString("o");PublishPlayContext();
        }
        void PublishPlayContext(){
            if(selected==null)return;
            playContext.completedIds=(route==null?Enumerable.Empty<string>():route.Done).Concat(steamRows.Where(a=>!a.Unknown&&a.Unlocked).Select(a=>String.IsNullOrEmpty(a.ApiName)?a.Name:a.ApiName)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            LocalTracker.SetPlayContext(playContext);
        }
        static string OpportunityBadge(OpportunityResult result){
            return result.Availability=="available"?"Ready":result.Availability=="needs-check"?"Check":result.Availability=="later"?"Other area":result.Availability=="completed"?"Unlocked":"Context";
        }
        AchievementDisplay OpportunityDisplay(OpportunityResult result){
            string detail=result.Reason+(result.Warning.Length>0?" · "+result.Warning:"");
            string art=String.IsNullOrEmpty(result.Achievement.LocalIcon)?null:Path.Combine(AppDomain.CurrentDomain.BaseDirectory,result.Achievement.LocalIcon);
            return new AchievementDisplay(result.Achievement.Name??result.Id,detail,OpportunityBadge(result),art);
        }
        void RefreshOpportunityView(bool force=false){
            if(selected==null||opportunityFilter.Items.Count==0)return;
            var evaluated=OpportunityEngine.Evaluate(steamRows,selected.Id,playContext,opportunityRules,prefs.ShowAchievementSpoilers);
            var unfinished=evaluated.Where(r=>r.Availability!="completed").ToList();
            int ready=unfinished.Count(r=>r.Availability=="available"),check=unfinished.Count(r=>r.Availability=="needs-check");
            bool fresh=OpportunityEngine.ContextFresh(playContext,selected.Id,DateTime.UtcNow);
            string source=playContext.source=="manual"?"Manual selection":playContext.source=="detected"?(fresh?"Recent game/save signal":"Stale game/save signal"):"No area selected";
            opportunityContextLabel.Text=source+(String.IsNullOrEmpty(playContext.chapter)?"":" · "+playContext.chapter)+
                (playContext.source=="detected"?". Signals expire after two minutes; confirm the chapter manually if needed. Difficulty and unsupported modes use your selections.":". The running game alone does not confirm the current area.");
            opportunitySummary.Text=ready+" can pursue now · "+check+" need checking. Unknown Steam progress is never treated as a confirmed locked achievement.";
            opportunityPreviewNote.Text=source+" · "+ready+" ready · "+check+" need checking";
            string categoryId=SelectedCategory(opportunityCategory),filter=Convert.ToString(opportunityFilter.SelectedItem);
            var filtered=unfinished.Where(r=>(categoryId=="all"||r.Categories.Contains(categoryId))&&
                (filter=="All unfinished"||(filter=="Needs checking"?(r.Availability=="needs-check"||r.Availability=="context-needed"):r.Availability=="available")))
                .OrderBy(r=>r.Availability=="available"?0:r.Availability=="needs-check"?1:r.Availability=="context-needed"?2:3)
                .ThenByDescending(r=>r.Categories.Contains("missable")).ThenBy(r=>r.Achievement.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
            string signature=selected.Id+"|"+categoryId+"|"+filter+"|"+String.Join("|",evaluated.Select(r=>r.Id+":"+r.Availability+":"+r.Reason));
            if(force||signature!=opportunitySignature){
                string selectedId=opportunityList.SelectedIndex>=0&&opportunityList.SelectedIndex<shownOpportunities.Count?shownOpportunities[opportunityList.SelectedIndex].Id:null;
                shownOpportunities=filtered;opportunityList.BeginUpdate();achPreview.BeginUpdate();
                try {
                    opportunityList.Items.Clear();foreach(var result in shownOpportunities)opportunityList.Items.Add(OpportunityDisplay(result));
                    if(shownOpportunities.Count>0)opportunityList.SelectedIndex=Math.Max(0,shownOpportunities.FindIndex(r=>r.Id==selectedId));
                    opportunityPreviewRows=unfinished.Where(r=>r.Availability=="available"||r.Availability=="needs-check")
                        .OrderBy(r=>r.Availability=="available"?0:1).ThenByDescending(r=>r.Categories.Contains("missable")).Take(2).ToList();
                    achPreview.Items.Clear();foreach(var result in opportunityPreviewRows)achPreview.Items.Add(OpportunityDisplay(result));
                    if(opportunityPreviewRows.Count==0)achPreview.Items.Add(new AchievementDisplay("Set your current chapter",unfinished.Count==0?"Load a catalog or enable spoilers to see more options.":"Open Available now to choose context and browse requirements.","Context"));
                }finally{opportunityList.EndUpdate();achPreview.EndUpdate();}
                opportunitySignature=signature;
            }
            MaybeShowOpportunityPopup(unfinished.Where(r=>r.Availability=="available").ToList());
            PublishPlayContext();
        }
        void ShowOpportunity(){
            if(opportunityList.SelectedIndex<0||opportunityList.SelectedIndex>=shownOpportunities.Count)return;
            var result=shownOpportunities[opportunityList.SelectedIndex];
            string details=result.Achievement.Name+Environment.NewLine+String.Join(" · ",result.Categories.Select(OpportunityEngine.CategoryLabel))+
                (result.Inferred?" (suggested categories)":"")+Environment.NewLine+Environment.NewLine+result.Achievement.Description+Environment.NewLine+Environment.NewLine+result.Reason+
                (result.Partial?Environment.NewLine+"This is progress toward a cumulative goal, not a guaranteed completion.":"")+
                (result.Warning.Length>0?Environment.NewLine+result.Warning:"")+Environment.NewLine+Environment.NewLine+"Steam status: "+(result.Achievement.Unknown?"Unknown":result.Achievement.Unlocked?"Unlocked":"Locked")+
                (result.Source.Length>0?Environment.NewLine+"Reference: "+result.Source:"");
            MessageBox.Show(this,details,"Achievement opportunity",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
        void PinOpportunity(){
            if(opportunityList.SelectedIndex<0||opportunityList.SelectedIndex>=shownOpportunities.Count)return;
            var result=shownOpportunities[opportunityList.SelectedIndex];var goal=CatalogGoal.Create(selected.Id,new[]{result.Achievement}).FirstOrDefault();if(goal==null)return;
            prefs.For(selected.Id).PinnedFlag=goal.Flag.Code;routeSearch.Clear();routeStatus.SelectedItem="All";routeView.SelectedItem=SteamGoals;
            DrawFlags();Persist();UpdateHUD();Message("Pinned "+result.Achievement.Name+". Steam unlock status was not changed.");
        }
        void MaybeShowOpportunityPopup(List<OpportunityResult> available){
            if(!prefs.OpportunityAlerts||DateTime.UtcNow<opportunitySnooze||!(active||runningGame==selected.Id)){ClearOpportunityPopup();return;}
            string context=String.Join("|",selected.Id,OpportunityEngine.Normalize(playContext.chapter),OpportunityEngine.Normalize(playContext.zone),
                OpportunityEngine.Normalize(playContext.difficulty),OpportunityEngine.Normalize(playContext.mode));
            if(opportunityPopup!=null&&opportunityPopup.Visible){
                var eligible=new HashSet<string>(available.Select(r=>r.Id),StringComparer.OrdinalIgnoreCase);
                if(opportunityPopupContext!=context||opportunityPopupIds.Any(id=>!eligible.Contains(id)))ClearOpportunityPopup();
            }
            if(opportunityPopup!=null&&opportunityPopup.Visible)return;
            string area=selected.Id+"|"+OpportunityEngine.Normalize(playContext.chapter)+"|"+OpportunityEngine.Normalize(playContext.zone)+"|";
            var fresh=available.Where(r=>!announcedOpportunities.Contains(area+r.Id)).OrderByDescending(r=>r.Categories.Contains("missable")).ToList();
            if(fresh.Count==0)return;
            foreach(var option in fresh)announcedOpportunities.Add(area+option.Id);
            if(opportunityPopup==null)opportunityPopup=new OpportunityPopup();
            opportunityPopupContext=context;opportunityPopupIds=fresh.Select(r=>r.Id).ToArray();
            opportunityPopup.Present(selected.Name,playContext.chapter,fresh.Take(3).Select(r=>r.Achievement.Name).ToArray(),fresh.Count,prefs.Monitor,prefs.Corner,()=>{
                Go(OpportunityPageIndex);if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;Activate();
            });
        }
        void ClearOpportunityPopup(){
            if(opportunityPopup!=null)opportunityPopup.Clear();
            opportunityPopupContext="";opportunityPopupIds=new string[0];
        }
    }
    internal sealed class OpportunityPopup:Form {
        readonly Label title=new Label(),details=new Label();
        readonly Button view=new Button(),dismiss=new Button();
        readonly System.Windows.Forms.Timer expire=new System.Windows.Forms.Timer{Interval=12000};
        System.Action open;
        public OpportunityPopup(){
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
            BackColor=Palette.Card;ForeColor=Palette.Text;Size=new Size(390,190);Padding=new Padding(15);Font=Palette.Body(10);
            title.SetBounds(15,10,360,26);title.Font=Palette.Body(11,FontStyle.Bold);title.ForeColor=Palette.Accent;
            details.SetBounds(15,38,360,96);details.AutoEllipsis=true;details.ForeColor=Palette.Text;
            view.Text="View options";view.SetBounds(15,145,125,30);dismiss.Text="Dismiss";dismiss.SetBounds(150,145,100,30);
            foreach(var button in new[]{view,dismiss}){button.FlatStyle=FlatStyle.Flat;button.BackColor=Palette.Field;button.ForeColor=Palette.Text;button.FlatAppearance.BorderColor=Palette.Line;}
            view.Click+=(s,e)=>{var action=open;Clear();if(action!=null)action();};dismiss.Click+=(s,e)=>Clear();
            expire.Tick+=(s,e)=>Clear();Controls.AddRange(new Control[]{title,details,view,dismiss});
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x00000080;return cp;}}
        public void Clear(){expire.Stop();Hide();title.Text="";details.Text="";open=null;}
        public void Present(string game,string chapter,string[] names,int count,int screen,string hudCorner,System.Action show){
            open=show;title.Text="Achievement options · "+game;
            details.Text=(String.IsNullOrEmpty(chapter)?"Current area":chapter)+Environment.NewLine+String.Join(Environment.NewLine,names.Select(name=>"• "+name))+(count>names.Length?Environment.NewLine+"+ "+(count-names.Length)+" more":"");
            var screens=Screen.AllScreens;Rectangle work=screens[Math.Max(0,Math.Min(screen,screens.Length-1))].WorkingArea;
            // Use the opposite vertical corner from the timer HUD, preserving its pinned objective.
            Location=new Point(Math.Max(work.Left,work.Right-Width-16),(hudCorner??"").StartsWith("Bottom",StringComparison.Ordinal)?work.Top+16:Math.Max(work.Top,work.Bottom-Height-16));
            expire.Stop();Show();expire.Start();
        }
        protected override void Dispose(bool disposing){if(disposing)expire.Dispose();base.Dispose(disposing);}
    }
}
