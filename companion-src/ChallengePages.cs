using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace CheckpointDesktop {
    public partial class ConsoleWindow {
        readonly ChallengePresetCatalog challengePresets=ChallengePresetCatalog.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","challenge-presets.json"));
        readonly ComboBox challengePresetChoice=Choice();
        readonly ListBox challengeDefinitions=List(),challengeGoalList=List(),challengeHistoryList=List();
        readonly Label challengeSummary=Note(),challengeRules=Note();
        readonly List<ChallengeAttempt> shownChallengeHistory=new List<ChallengeAttempt>();
        bool drawingChallenges;
        readonly HashSet<string> armedChallengeIds=new HashSet<string>(StringComparer.Ordinal);
        string challengeSteamAccount="";

        sealed class ChallengeDefinitionChoice {
            public ChallengeDefinition Definition;
            public override string ToString(){return Definition.title+"  ·  "+Definition.level;}
        }
        sealed class ChallengePresetChoice {
            public ChallengePreset Preset;
            public override string ToString(){return Preset.title;}
        }
        ChallengeWorkspace ChallengeState(){
            if(selected==null)return null;var p=prefs.For(selected.Id);
            p.Challenges=ChallengeEngine.Repair(p.Challenges);
            return p.Challenges;
        }
        string SelectedChallengeId(){var choice=challengeDefinitions.SelectedItem as ChallengeDefinitionChoice;return choice==null?"":choice.Definition.id;}
        void BuildChallengePage(){
            var page=Page("Personal challenges");
            var templates=Section("Ready-made templates","flag");
            TextNote(templates,"Pick a personal template, adjust its scope, then start. Difficulty, 100% completion, and no-death coverage need your final review when a game cannot report them.");
            Field(templates,"Template for this game",challengePresetChoice);
            Action(Actions(templates),"Use template",(s,e)=>AddChallengePreset());page.Place(templates);
            var definitions=Section("Your challenges","flag");definitions.Place(challengeDefinitions,130);
            var actions=Actions(definitions);Action(actions,"New challenge",(s,e)=>EditChallenge(null));Action(actions,"Edit rules",(s,e)=>EditSelectedChallenge());
            Action(actions,"Duplicate",(s,e)=>DuplicateSelectedChallenge());Action(actions,"Delete definition",(s,e)=>DeleteSelectedChallenge());
            var startActions=Actions(definitions);Action(startActions,"Start challenge + timer",(s,e)=>StartSelectedChallenge());Action(startActions,"Arm for automatic start",(s,e)=>ArmSelectedChallenge());definitions.Place(challengeRules);page.Place(definitions);
            var attempt=Section("Current attempt","clock");attempt.Place(challengeSummary);attempt.Place(challengeGoalList,180);
            var progress=Actions(attempt);Action(progress,"Confirm selected goal",(s,e)=>ConfirmChallengeGoal());Action(progress,"Log a death",(s,e)=>LogChallengeDeath());
            Action(progress,"Mark attempt failed",(s,e)=>FailChallengeAttempt());Action(progress,"Cancel challenge",(s,e)=>CancelChallengeAttempt());
            TextNote(attempt,"Automatic evidence comes from the linked run and fresh supported signals. Runner confirmations are saved as manual evidence. Time limits use continuous real time, including timer pauses. Finishing the timer never confirms every rule by itself.");page.Place(attempt);
            var historyCard=Section("Attempt history","report");historyCard.Place(challengeHistoryList,130);
            var historyActions=Actions(historyCard);Action(historyActions,"View attempt",(s,e)=>ShowChallengeAttempt());Action(historyActions,"Export attempt JSON",(s,e)=>ExportChallengeAttempt());page.Place(historyCard);
            challengeDefinitions.SelectedIndexChanged+=(s,e)=>{if(!drawingChallenges)RefreshChallengeDetails();};
            challengeHistoryList.DoubleClick+=(s,e)=>ShowChallengeAttempt();
        }
        void RefreshChallengeView(){
            var w=ChallengeState();if(w==null)return;
            var unfinished=ChallengeEngine.Current(w);
            if(!active&&unfinished!=null&&(unfinished.status=="Active"||unfinished.status=="Armed"&&!armedChallengeIds.Contains(unfinished.id))){
                ChallengeEngine.Fail(w,"The companion session ended before the linked run finished. Start a new attempt.",DateTime.UtcNow);Persist();
            }
            string id=SelectedChallengeId();drawingChallenges=true;
            try {
                challengeDefinitions.Items.Clear();
                foreach(var d in w.definitions.Where(ChallengeEngine.ValidDefinition))challengeDefinitions.Items.Add(new ChallengeDefinitionChoice{Definition=d});
                var choice=challengeDefinitions.Items.Cast<ChallengeDefinitionChoice>().FirstOrDefault(d=>d.Definition.id==id);
                if(choice!=null)challengeDefinitions.SelectedItem=choice;else if(challengeDefinitions.Items.Count>0)challengeDefinitions.SelectedIndex=0;
                string presetId=(challengePresetChoice.SelectedItem as ChallengePresetChoice)==null?"":((ChallengePresetChoice)challengePresetChoice.SelectedItem).Preset.id;
                challengePresetChoice.Items.Clear();
                foreach(var preset in challengePresets.presets.Where(p=>p.appIds.Contains("*")||p.appIds.Contains(selected.Id)))challengePresetChoice.Items.Add(new ChallengePresetChoice{Preset=preset});
                var old=challengePresetChoice.Items.Cast<ChallengePresetChoice>().FirstOrDefault(p=>p.Preset.id==presetId);
                if(old!=null)challengePresetChoice.SelectedItem=old;else if(challengePresetChoice.Items.Count>0)challengePresetChoice.SelectedIndex=0;
            } finally {drawingChallenges=false;}
            RefreshChallengeDetails();
        }
        void RefreshChallengeDetails(){
            var w=ChallengeState();if(w==null)return;
            var definition=w.definitions.FirstOrDefault(d=>d.id==SelectedChallengeId());challengeRules.Text=definition==null?"Create a challenge or use a template to begin.":definition.rules;
            var a=ChallengeEngine.Current(w);int selection=challengeGoalList.SelectedIndex;challengeGoalList.Items.Clear();
            if(a==null)challengeSummary.Text="No challenge attempt yet.";
            else {
                challengeSummary.Text=a.definition.title+" · "+a.status+" · "+a.goals.Count(g=>g.result=="pass")+" / "+a.goals.Count+" goals"+
                    (a.realTimeMs.HasValue?" · RTA "+Disk.Time(a.realTimeMs.Value):"")+Environment.NewLine+(String.IsNullOrEmpty(a.note)?"Run evidence and runner confirmations remain separate.":a.note);
                foreach(var goal in a.definition.goals){var evidence=a.goals.First(g=>g.goalId==goal.id);challengeGoalList.Items.Add(evidence.result.ToUpperInvariant()+" · "+goal.label+" · "+evidence.evidence);}
                if(challengeGoalList.Items.Count>0)challengeGoalList.SelectedIndex=Math.Max(0,Math.Min(selection,challengeGoalList.Items.Count-1));
            }
            int historyIndex=challengeHistoryList.SelectedIndex;shownChallengeHistory.Clear();challengeHistoryList.Items.Clear();
            foreach(var attempt in w.attempts.Where(x=>x!=null&&x.definition!=null).Take(100)) {
                shownChallengeHistory.Add(attempt);challengeHistoryList.Items.Add(attempt.definition.title+" · "+attempt.status+" · "+attempt.startedUtc+(attempt.realTimeMs.HasValue?" · "+Disk.Time(attempt.realTimeMs.Value):""));
            }
            if(challengeHistoryList.Items.Count>0)challengeHistoryList.SelectedIndex=Math.Max(0,Math.Min(historyIndex,challengeHistoryList.Items.Count-1));
            LayoutPage(tabs.SelectedTab);
        }
        void ChooseChallenge(string id){
            var item=challengeDefinitions.Items.Cast<ChallengeDefinitionChoice>().FirstOrDefault(d=>d.Definition.id==id);if(item!=null)challengeDefinitions.SelectedItem=item;
        }
        void ChallengeChanged(string message){Persist();RefreshChallengeView();Message(message);}
        void AddChallengePreset(){
            var choice=challengePresetChoice.SelectedItem as ChallengePresetChoice;if(choice==null||selected==null)return;
            try {var definition=ChallengeEngine.Clone(choice.Preset.definition);definition.id=Guid.NewGuid().ToString("N");ChallengeEngine.AddDefinition(ChallengeState(),definition);ChallengeChanged("Template added. Edit its scope and goals before starting.");ChooseChallenge(definition.id);}
            catch(Exception ex){Message(ex.Message);}
        }
        void EditSelectedChallenge(){var w=ChallengeState();if(w==null)return;var d=w.definitions.FirstOrDefault(x=>x.id==SelectedChallengeId());if(d!=null)EditChallenge(d);}
        void DuplicateSelectedChallenge(){try{var d=ChallengeEngine.DuplicateDefinition(ChallengeState(),SelectedChallengeId());ChallengeChanged("Challenge duplicated.");ChooseChallenge(d.id);}catch(Exception ex){Message(ex.Message);}}
        void DeleteSelectedChallenge(){
            var w=ChallengeState();if(w==null||String.IsNullOrEmpty(SelectedChallengeId()))return;
            if(MessageBox.Show(this,"Delete this challenge definition? Existing attempts and evidence stay in history.","Delete definition",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            try{ChallengeEngine.RemoveDefinition(w,SelectedChallengeId());ChallengeChanged("Definition deleted; history retained.");}catch(Exception ex){Message(ex.Message);}
        }
        void ArmSelectedChallenge(){
            if(active||selected==null){Message("Finish or reset the current timer before arming a challenge.");return;}
            if(prefs.For(selected.Id).StartMode=="Manual"){Message("Choose Game launch or Start event in Steam & timing, then arm the challenge.");Go(3);return;}
            try{
                var w=ChallengeState();var definition=w.definitions.FirstOrDefault(d=>d.id==SelectedChallengeId());
                if(definition==null){Message("Select a challenge first.");return;}
                if(definition.goals.Any(g=>g.kind=="checkpoint"&&!TimingEvents.SplitLabel(g.target)))throw new ArgumentException("Use checkpoint names of 1–120 characters without pipes or control characters.");
                var attempt=ChallengeEngine.Arm(w,definition.id,selected.Id,DateTime.UtcNow);armedChallengeIds.Add(attempt.id);
                ChallengeChanged("Challenge armed for "+prefs.For(selected.Id).StartMode+". The next matching start binds its timer and evidence.");
            }catch(Exception ex){Message(ex.Message);}
        }
        void StartSelectedChallenge(){
            if(active){Message("Finish or reset the current timer before starting a challenge.");return;}
            try {
                var w=ChallengeState();if(w==null)return;ChallengeEngine.Arm(w,SelectedChallengeId(),selected.Id,DateTime.UtcNow);
                BeginRun("Challenge start");
                if(!active){string reason=footer.Text;ChallengeEngine.Cancel(w,DateTime.UtcNow);ChallengeChanged("Challenge did not start: "+reason);return;}
                ChallengeChanged("Challenge and timer started. Automatic goals follow this run only.");
            }catch(Exception ex){Message(ex.Message);}
        }
        void ConfirmChallengeGoal(){
            var w=ChallengeState();var a=ChallengeEngine.Current(w);int index=challengeGoalList.SelectedIndex;
            if(a==null||index<0||index>=a.definition.goals.Count)return;var goal=a.definition.goals[index];
            if(goal.kind=="time"||goal.kind=="finish"){Message("This goal is evaluated from the linked timer report.");return;}
            if((goal.kind=="manual"||goal.kind=="deaths")&&a.status!="Needs review"){Message("Finish the timer first, then confirm this full-run rule.");return;}
            string note=ChallengeEvidencePrompt(goal.label);if(note==null)return;
            if(ChallengeEngine.ConfirmGoal(w,goal.id,true,note,DateTime.UtcNow))ChallengeChanged("Manual confirmation recorded.");else Message("This attempt cannot accept that confirmation.");
        }
        string ChallengeEvidencePrompt(string goal){
            using(var form=new Form{Text="Confirm challenge evidence",StartPosition=FormStartPosition.CenterParent,Size=new Size(600,300),BackColor=Bg,ForeColor=Ink,Font=Font,MinimizeBox=false,MaximizeBox=false}) {
                var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1,RowCount=3};layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var label=new Label{Text=goal+Environment.NewLine+"Describe what you checked. This is saved as runner-confirmed evidence.",AutoSize=true,MaximumSize=new Size(550,0)};
                var text=new TextBox{Multiline=true,Dock=DockStyle.Fill,MaxLength=1000,ScrollBars=ScrollBars.Vertical,Text="Confirmed by the runner."};
                var controls=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill};Button accept=Button("Record confirmation"),cancel=Button("Cancel");accept.DialogResult=DialogResult.OK;cancel.DialogResult=DialogResult.Cancel;controls.Controls.AddRange(new Control[]{accept,cancel});
                layout.Controls.Add(label,0,0);layout.Controls.Add(text,0,1);layout.Controls.Add(controls,0,2);form.Controls.Add(layout);form.AcceptButton=accept;form.CancelButton=cancel;
                return form.ShowDialog(this)==DialogResult.OK?text.Text:null;
            }
        }
        void LogChallengeDeath(){
            var w=ChallengeState();var a=ChallengeEngine.Current(w);if(a==null||a.status!="Active"){Message("Start a challenge attempt before logging deaths.");return;}
            var now=DateTime.UtcNow;if(ChallengeEngine.Observe(w,new ChallengeObservation{appId=selected.Id,runId=a.runId,kind="death",eventId=Guid.NewGuid().ToString("N"),source="manual",at=now.ToString("o")},now))ChallengeChanged("Death recorded for this attempt.");
        }
        void FailChallengeAttempt(){if(ChallengeEngine.Fail(ChallengeState(),"Marked failed by the runner.",DateTime.UtcNow))ChallengeChanged("Challenge failed; the timer remains available.");}
        void CancelChallengeAttempt(){if(ChallengeEngine.Cancel(ChallengeState(),DateTime.UtcNow))ChallengeChanged("Challenge cancelled; evidence retained. The timer remains available.");}
        void ChallengeRunStarted(string runId){
            var w=ChallengeState();if(w==null)return;
            IEnumerable<string> baseline=null;
            if(personalCheckedUtc.HasValue&&DateTime.UtcNow-personalCheckedUtc.Value.ToUniversalTime()<TimeSpan.FromMinutes(2)&&personalCheckedUtc.Value.ToUniversalTime()<=DateTime.UtcNow.AddSeconds(5)&&steamRows.All(row=>!row.Unknown)&&ChallengeTargetsPresent(w,steamRows))baseline=steamRows.Where(row=>row.Unlocked).Select(row=>row.ApiName);
            if(ChallengeEngine.BindRun(w,selected.Id,runId,DateTime.UtcNow,baseline)){armedChallengeIds.Remove(ChallengeEngine.Current(w).id);challengeSteamAccount=prefs.SteamId??"";Persist();RefreshChallengeView();}
        }
        ChallengeDefinition ChallengeRunDefinition(){
            var a=ChallengeEngine.Current(ChallengeState());
            return a!=null&&(a.status=="Armed"||a.status=="Active"&&a.runId==attemptId)?a.definition:null;
        }
        string ChallengeRunContextKey(){
            var definition=ChallengeRunDefinition();return definition==null?"":"challenge:"+Disk.Json.Serialize(definition);
        }
        void ChallengeRunFinished(RunReport report){
            if(report==null||selected==null)return;
            long realTime=report.timing==null?report.durationMs:report.timing.RealTimeMs;
            if(ChallengeEngine.FinishRun(ChallengeState(),report.appId,report.id,report.outcome,realTime,DateTime.UtcNow)){Persist();RefreshChallengeView();}
        }
        void ChallengeAbandonRun(string runId){
            var w=ChallengeState();var a=ChallengeEngine.Current(w);
            if(a!=null&&a.runId==runId&&ChallengeEngine.Fail(w,"The linked timer attempt was reset.",DateTime.UtcNow)){Persist();RefreshChallengeView();}
        }
        void ChallengeSignal(RouteEvent ev,bool native){
            if(selected==null||!active||ev==null||ev.Baseline)return;
            if(ev.Kind!="FlagComplete"&&ev.Kind!="Death")return;
            var now=DateTime.UtcNow;
            if(ChallengeEngine.Observe(ChallengeState(),new ChallengeObservation{appId=selected.Id,runId=attemptId,kind=ev.Kind=="Death"?"death":"checkpoint",target=ev.Value,eventId=ev.Kind=="Death"?ev.Value:"",source=native?"save":"adapter",at=now.ToString("o")},now)){Persist();RefreshChallengeDetails();}
        }
        void ChallengeCheckpointRecorded(string code,bool automatic){
            if(selected==null||!active)return;var now=DateTime.UtcNow;
            if(ChallengeEngine.Observe(ChallengeState(),new ChallengeObservation{appId=selected.Id,runId=attemptId,kind="checkpoint",target=code,source=automatic?"adapter":"manual",at=now.ToString("o")},now)){Persist();RefreshChallengeDetails();}
        }
        void ChallengeUndoCheckpoint(string code){
            if(ChallengeEngine.WithdrawCheckpoint(ChallengeState(),code,DateTime.UtcNow)){Persist();RefreshChallengeDetails();}
        }
        bool ChallengeTargetsPresent(ChallengeWorkspace w,IEnumerable<SteamAchievement> rows){
            var attempt=ChallengeEngine.Current(w);if(attempt==null)return false;
            var known=new HashSet<string>(rows.Select(row=>row.ApiName),StringComparer.OrdinalIgnoreCase);
            return attempt.definition.goals.Where(goal=>goal.kind=="achievement").All(goal=>known.Contains(goal.target));
        }
        void ChallengeAchievementSnapshot(IEnumerable<SteamAchievement> rows,bool fresh,string capturedRunId){
            if(selected==null||!active||!fresh||rows==null||capturedRunId!=attemptId||challengeSteamAccount!=(prefs.SteamId??""))return;
            var values=rows.ToList();if(values.Any(row=>row.Unknown)||!ChallengeTargetsPresent(ChallengeState(),values))return;var now=DateTime.UtcNow;
            if(ChallengeEngine.Observe(ChallengeState(),new ChallengeObservation{appId=selected.Id,runId=capturedRunId,kind="achievements",source="steam",ids=values.Where(row=>row.Unlocked).Select(row=>row.ApiName).ToArray(),at=now.ToString("o")},now)){Persist();RefreshChallengeDetails();}
        }
        ChallengeAttempt SelectedChallengeAttempt(){int i=challengeHistoryList.SelectedIndex;return i<0||i>=shownChallengeHistory.Count?null:shownChallengeHistory[i];}
        void ShowChallengeAttempt(){
            var a=SelectedChallengeAttempt();if(a==null)return;
            string detail=a.definition.title+Environment.NewLine+a.status+" · "+a.appId+Environment.NewLine+"Linked run: "+a.runId+Environment.NewLine+"Started: "+a.startedUtc+Environment.NewLine+
                (a.realTimeMs.HasValue?"Real time: "+Disk.Time(a.realTimeMs.Value)+Environment.NewLine:"")+a.note+Environment.NewLine+Environment.NewLine+a.definition.rules+Environment.NewLine+Environment.NewLine+
                String.Join(Environment.NewLine+Environment.NewLine,a.definition.goals.Select(g=>{var e=a.goals.First(x=>x.goalId==g.id);return g.label+Environment.NewLine+e.result+" · "+e.evidence+" · "+e.checkedUtc+Environment.NewLine+e.detail;}));
            using(var form=new Form{Text="Checkpoint · Challenge evidence",Size=new Size(690,580),StartPosition=FormStartPosition.CenterParent}) {
                form.Controls.Add(new TextBox{Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical,Text=detail,BackColor=Bg,ForeColor=Ink,Font=Font});form.ShowDialog(this);
            }
        }
        void ExportChallengeAttempt(){
            var a=SelectedChallengeAttempt();if(a==null)return;
            using(var dialog=new SaveFileDialog{Filter="Challenge evidence (*.json)|*.json",FileName="Checkpoint-challenge-"+a.id+".json"}) {
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                try{Disk.Write(dialog.FileName,new{format="checkpoint.challenge/1",notice="Personal challenge evidence; not official leaderboard verification.",attempt=a});Message("Challenge evidence exported.");}catch(Exception ex){Message(ex.Message);}
            }
        }
        void EditChallenge(ChallengeDefinition existing){
            var w=ChallengeState();if(w==null)return;
            if(existing!=null&&ChallengeEngine.IsOpen(ChallengeEngine.Current(w))&&ChallengeEngine.Current(w).definitionId==existing.id){Message("Finish or cancel this attempt before editing its rules.");return;}
            var d=existing==null?new ChallengeDefinition{id=Guid.NewGuid().ToString("N"),title="My challenge",rules="Define the start, finish, difficulty, and exact completion checklist.",goals=new List<ChallengeGoal>{new ChallengeGoal{id="finish",label="Finish the linked timer run.",kind="finish"},new ChallengeGoal{id="rules",label="Confirm all written challenge rules were followed."}}}:ChallengeEngine.Clone(existing);
            using(var form=new Form{Text=existing==null?"New challenge":"Edit challenge",Size=new Size(860,650),MinimumSize=new Size(680,500),StartPosition=FormStartPosition.CenterParent,BackColor=Bg,ForeColor=Ink,Font=Font}) {
                var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=1,RowCount=7};
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute,50));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,50));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,112));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,40));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
                var title=Input();title.Text=d.title;title.MaxLength=200;var level=Input();level.Text=d.level;level.MaxLength=100;
                var rules=Input();rules.Text=d.rules;rules.Multiline=true;rules.MaxLength=8000;rules.ScrollBars=ScrollBars.Vertical;
                layout.Controls.Add(ChallengeEditorField("Challenge name",title),0,0);layout.Controls.Add(ChallengeEditorField("Difficulty / content label",level),0,1);layout.Controls.Add(ChallengeEditorField("Rules and 100% scope",rules),0,2);
                layout.Controls.Add(new Label{Text="Goal types: manual review, checkpoint code, Steam API achievement ID, timer finish, real-time limit (minutes), or maximum deaths. Use ‘owned’ only for account-wide achievement goals.",Dock=DockStyle.Fill,ForeColor=Muted},0,3);
                var grid=new DataGridView{Dock=DockStyle.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,BackgroundColor=Palette.Field,RowHeadersVisible=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false};
                grid.DefaultCellStyle.BackColor=Palette.Field;grid.DefaultCellStyle.ForeColor=Ink;grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(70,70,76);grid.DefaultCellStyle.SelectionForeColor=Ink;grid.ColumnHeadersDefaultCellStyle.BackColor=Palette.Field;grid.ColumnHeadersDefaultCellStyle.ForeColor=Ink;grid.EnableHeadersVisualStyles=false;
                grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Goal",HeaderText="Goal",FillWeight=190});
                var types=new DataGridViewComboBoxColumn{Name="Kind",HeaderText="Type",FillWeight=80};types.Items.AddRange(new object[]{"manual","checkpoint","achievement","finish","time","deaths"});grid.Columns.Add(types);
                grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Target",HeaderText="Code / API ID",FillWeight=90});grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Limit",HeaderText="Limit",FillWeight=60});
                var scopes=new DataGridViewComboBoxColumn{Name="Scope",HeaderText="Scope",FillWeight=85};scopes.Items.AddRange(new object[]{"during-attempt","owned"});grid.Columns.Add(scopes);
                foreach(var goal in d.goals){int index=grid.Rows.Add(goal.label,goal.kind,goal.target,goal.kind=="time"?(goal.limit/60000m).ToString(CultureInfo.InvariantCulture):goal.limit.ToString(CultureInfo.InvariantCulture),goal.scope);grid.Rows[index].Tag=goal.id;}
                grid.DataError+=(s,e)=>{e.ThrowException=false;};layout.Controls.Add(grid,0,4);
                var rows=new FlowLayoutPanel{Dock=DockStyle.Fill};Button add=Button("Add goal"),remove=Button("Remove goal");rows.Controls.AddRange(new Control[]{add,remove});layout.Controls.Add(rows,0,5);
                add.Click+=(s,e)=>{if(grid.Rows.Count>=ChallengeEngine.MaximumGoals)return;int index=grid.Rows.Add("New goal","manual","","0","during-attempt");grid.Rows[index].Tag=Guid.NewGuid().ToString("N");};
                remove.Click+=(s,e)=>{if(grid.SelectedRows.Count>0)grid.Rows.Remove(grid.SelectedRows[0]);};
                var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill};Button save=Primary(Button("Save challenge")),cancel=Button("Cancel");cancel.DialogResult=DialogResult.Cancel;buttons.Controls.AddRange(new Control[]{save,cancel});layout.Controls.Add(buttons,0,6);form.Controls.Add(layout);form.CancelButton=cancel;
                save.Click+=(s,e)=>{
                    try {
                        grid.EndEdit();var goals=new List<ChallengeGoal>();
                        foreach(DataGridViewRow row in grid.Rows) {
                            string kind=Convert.ToString(row.Cells["Kind"].Value);decimal value;
                            if(!Decimal.TryParse(Convert.ToString(row.Cells["Limit"].Value),NumberStyles.Number,CultureInfo.InvariantCulture,out value)||value<0||value>31536000000m)throw new ArgumentException("Each limit must be a nonnegative number. Time limits are in minutes.");
                            if(kind=="time")value*=60000m;if(value!=Decimal.Truncate(value)||value>31536000000m)throw new ArgumentException("Use whole death counts and a time limit up to one year.");
                            goals.Add(new ChallengeGoal{id=Convert.ToString(row.Tag),label=Convert.ToString(row.Cells["Goal"].Value),kind=kind,target=Convert.ToString(row.Cells["Target"].Value),limit=(long)value,scope=Convert.ToString(row.Cells["Scope"].Value)});
                        }
                        d.title=title.Text;d.level=level.Text;d.rules=rules.Text;d.goals=goals;ChallengeEngine.AddDefinition(w,d);form.DialogResult=DialogResult.OK;form.Close();
                    }catch(Exception ex){MessageBox.Show(form,ex.Message,"Check challenge rules",MessageBoxButtons.OK,MessageBoxIcon.Information);}
                };
                if(form.ShowDialog(this)==DialogResult.OK){ChallengeChanged("Challenge saved.");ChooseChallenge(d.id);}
            }
        }
        static Control ChallengeEditorField(string label,TextBox value){
            var panel=new Panel{Dock=DockStyle.Fill,Padding=new Padding(0,0,0,6)};var caption=new Label{Text=label,Dock=DockStyle.Top,Height=21,ForeColor=Ink};value.Dock=DockStyle.Fill;value.AccessibleName=label;panel.Controls.Add(value);panel.Controls.Add(caption);return panel;
        }
    }
}
