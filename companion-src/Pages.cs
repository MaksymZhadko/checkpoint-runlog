using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace CheckpointDesktop {
    public partial class ConsoleWindow {
        static ComboBox Choice(){return new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=200,BackColor=Palette.Field,ForeColor=Ink,FlatStyle=FlatStyle.Flat,Margin=new Padding(0,4,10,3)};}
        static TextBox Input(){return new TextBox{Width=270,BackColor=Palette.Field,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle,Margin=new Padding(0,4,10,3)};}
        static Label Note(){return new Label{AutoSize=false,ForeColor=Muted,BackColor=Color.Transparent,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft};}
        static CheckBox Check(string text){return new CheckBox{AutoSize=false,Height=26,Text=text,ForeColor=Ink,UseVisualStyleBackColor=false};}
        static ListBox List(){return new ListBox{BackColor=Palette.Field,ForeColor=Ink,BorderStyle=BorderStyle.None,IntegralHeight=false,HorizontalScrollbar=true,Font=Palette.Body(10)};}
        static Button Button(string label){
            var b=new ActionButton{Text=label,AccessibleName=label,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Margin=new Padding(0,3,7,3),BackColor=Palette.Field,ForeColor=Ink,Cursor=Cursors.Hand,
                FlatStyle=FlatStyle.Flat,Padding=new Padding(9,3,9,3),Font=Palette.Body(9,FontStyle.Bold),UseVisualStyleBackColor=false};b.FlatAppearance.BorderColor=Palette.Line;
            b.FlatAppearance.MouseOverBackColor=Color.FromArgb(48,48,52);return b;
        }
        static Button Primary(Button b){b.BackColor=Accent;b.ForeColor=Bg;b.FlatAppearance.BorderColor=Accent;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(255,140,116);return b;}
        static void Action(FlowLayoutPanel row,string title,EventHandler handler){var b=Button(title);b.Click+=handler;row.Controls.Add(b);}
        static FlowLayoutPanel Actions(Stack parent,params Control[] controls){
            var row=new FlowLayoutPanel{AutoSize=false,FlowDirection=FlowDirection.LeftToRight,WrapContents=true,Margin=Padding.Empty,Padding=Padding.Empty};
            row.Controls.AddRange(controls);parent.Place(row);return row;
        }
        static void TextNote(Stack parent,string text){var l=Note();l.Text=text;l.Font=Palette.Body(9.5f);parent.Place(l);}
        static void Field(Stack parent,string title,Control control,int height=0){
            var l=Note();l.Text=title;l.ForeColor=Ink;l.Font=Palette.Body(9,FontStyle.Bold);parent.Place(l);
            control.AccessibleName=title;parent.Place(control,height);
        }
        static Stack Section(string title,string glyph){
            var card=new Stack(true,8);card.Place(new SectionTitle(title,glyph),29);return card;
        }
        void Go(int index){tabs.SelectedIndex=index;ActivatePage();}
        void ActivatePage(){
            int current=tabs.SelectedIndex;if(current<0||current>=navNames.Length)return;
            crumb.Text="Workspace   /   "+navNames[current];
            for(int i=0;i<nav.Count;i++){nav[i].Current=i==current;nav[i].Invalidate();}
            LayoutPage(tabs.SelectedTab);
        }
        void OpenDashboard(){if(feed.Url!=null)OpenFolder(feed.Url+"tracker/");else Message("Local dashboard is unavailable.");}
        void BuildShell(){
            SuspendLayout();
            var rail=new Panel{Dock=DockStyle.Left,Width=194,BackColor=Palette.Rail};
            var line=new Panel{Dock=DockStyle.Right,Width=1,BackColor=Palette.Line};rail.Controls.Add(line);
            var brand=new BrandPanel();
            var navScroll=new Panel{Dock=DockStyle.Fill,BackColor=Palette.Rail,AutoScroll=true};
            var navBox=new Panel{BackColor=Palette.Rail,Top=0,Left=10,Width=174};
            for(int i=0;i<navNames.Length;i++){
                int index=i;var b=new RailButton(navNames[i],navIcons[i]){Left=0,Width=navBox.Width,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};
                b.Click+=(s,e)=>Go(index);nav.Add(b);navBox.Controls.Add(b);
            }
            int navY=4;
            string[] groups={"PLAY","PLAN","TOOLS"};int[][] items={new[]{0,8,6,2},new[]{1,9,10},new[]{3,4,5,7}};
            for(int group=0;group<groups.Length;group++){
                var label=Note();label.Text=groups[group];label.Font=Palette.Body(8,FontStyle.Bold);label.SetBounds(13,navY,155,25);navBox.Controls.Add(label);navY+=29;
                foreach(int index in items[group]){nav[index].Top=navY;navY+=45;}navY+=8;
            }
            navBox.Height=navY;navScroll.Controls.Add(navBox);rail.Controls.Add(navScroll);rail.Controls.Add(brand);
            var local=new RailButton("Local dashboard","web"){Dock=DockStyle.Bottom,Height=50};local.Click+=(s,e)=>OpenDashboard();rail.Controls.Add(local);
            var main=new Panel{Dock=DockStyle.Fill,BackColor=Bg};var top=new Panel{Height=61,Dock=DockStyle.Top,Padding=new Padding(18,8,18,8),BackColor=Bg};
            var divider=new Panel{Height=1,Dock=DockStyle.Bottom,BackColor=Palette.Line};top.Controls.Add(divider);
            crumb.Font=Palette.Body(10,FontStyle.Bold);crumb.Dock=DockStyle.Left;crumb.Width=273;crumb.AutoEllipsis=true;top.Controls.Add(crumb);
            games.AccessibleName="Selected Steam game";games.Width=228;games.Anchor=AnchorStyles.Top|AnchorStyles.Right;top.Controls.Add(games);
            var gameLabel=Note();gameLabel.Text="Steam game";gameLabel.TextAlign=ContentAlignment.MiddleRight;top.Controls.Add(gameLabel);
            top.Resize+=(s,e)=>{
                games.Left=Math.Max(170,top.Width-games.Width-23);games.Top=(top.Height-games.Height)/2;
                gameLabel.SetBounds(games.Left-104,0,94,top.Height);gameLabel.Visible=top.Width>=685;
                crumb.Width=Math.Max(72,Math.Min(273,(gameLabel.Visible?gameLabel.Left:games.Left)-top.Padding.Left-8));
            };
            footer.Height=29;footer.Padding=new Padding(16,0,10,0);footer.Dock=DockStyle.Bottom;footer.AutoEllipsis=true;footer.BackColor=Palette.Rail;footer.Font=Palette.Body(9);footer.Text="Ready";
            main.Controls.Add(tabHost);main.Controls.Add(footer);main.Controls.Add(top);
            tabHost.BackColor=Bg;tabHost.Controls.Add(tabs);tabHost.Resize+=(s,e)=>LayoutTabs();tabs.SelectedIndexChanged+=(s,e)=>ActivatePage();
            Controls.Add(main);Controls.Add(rail);ResumeLayout(true);
        }
        void LayoutTabs(){
            if(layingOut||tabHost.Width<180||!tabs.IsHandleCreated||tabs.TabCount==0)return;
            layingOut=true;try{
                var d=tabs.DisplayRectangle;int borderX=Math.Max(0,tabs.Width-d.Width),borderY=Math.Max(0,tabs.Height-d.Height);
                tabs.SetBounds(-Math.Max(0,d.Left),-Math.Max(0,d.Top),tabHost.ClientSize.Width+borderX,tabHost.ClientSize.Height+borderY);
                LayoutPage(tabs.SelectedTab);
            }finally{layingOut=false;}
        }
        void LayoutPage(TabPage page){
            if(page==null||page.Controls.Count==0||page.ClientSize.Width<80)return;
            var body=page.Controls[0] as Stack;if(body==null)return;
            const int inset=23;
            // Leave room for a vertical scroll bar on platforms that draw it inside the viewport.
            int width=Math.Max(120,page.ClientSize.Width-(2*inset)-SystemInformation.VerticalScrollBarWidth);
            int h=body.ContentHeight(width,false);var scroll=page.AutoScrollPosition;
            body.SetBounds(inset+scroll.X,15+scroll.Y,width,h);page.AutoScrollMinSize=new Size(0,h+35);
        }
        Stack Page(string title){
            var tab=new TabPage(title){BackColor=Bg,ForeColor=Ink,AutoScroll=true,Padding=Padding.Empty};
            var stack=new Stack(false,13);tab.Controls.Add(stack);tabs.TabPages.Add(tab);
            var h=Note();h.Text=title;h.ForeColor=Ink;h.Font=Palette.Header(27);stack.Place(h,45);
            tab.Resize+=(s,e)=>LayoutPage(tab);return stack;
        }
        void BuildPages(){
            var run=Page("Dashboard");run.Place(hero,150);
            var timer=Section("Speedrun timer","clock");timeLabel.Font=new Font("Consolas",28,FontStyle.Bold);
            timeLabel.ForeColor=Ink;timeLabel.Text="00:00:00.00";timer.Place(timeLabel,48);
            timer.Place(runState,27);Primary(startButton);Actions(timer,startButton,pauseButton,splitButton,endButton);
            Action(Actions(timer),"Splits, comparisons & export",(s,e)=>Go(8));
            startButton.Click+=(s,e)=>BeginRun("Manual");pauseButton.Click+=(s,e)=>PauseRun();splitButton.Click+=(s,e)=>AddSplit();endButton.Click+=(s,e)=>FinishRun("Manual","Completed");
            var focus=Section("Current focus","flag");focus.Place(focusFlag,79);Action(Actions(focus),"Choose route flag",(s,e)=>Go(1));run.Place(new Pair(timer,focus));
            var preview=Section("Available now","trophy");preview.Place(opportunityPreviewNote);preview.Place(achPreview,108);achPreview.AccessibleName="Current achievement opportunities";achPreview.DoubleClick+=(s,e)=>Go(OpportunityPageIndex);
            Action(Actions(preview),"View options / set chapter",(s,e)=>Go(OpportunityPageIndex));run.Place(preview);
            var session=Section("Session events","report");session.Place(logList,74);session.Place(hotkeys);run.Place(session);
            var detection=Section("Game detection","settings");detection.Place(autoSelect,26);Action(Actions(detection),"Rescan Steam",async(s,e)=>await ScanGames());var library=Actions(detection);
            Action(library,"Import game library",(s,e)=>ImportLibrary());Action(library,"Export game library",(s,e)=>ExportLibrary());
            indexButton.Click+=async(s,e)=>await IndexLibrary();Actions(detection,indexButton);
            indexStatus.Text="Index the available achievements for all installed and imported games. You can pause and resume.";detection.Place(indexStatus);
            Field(detection,"Steam AppID",newGameId);Field(detection,"Game title",newGameName);Action(Actions(detection),"Add game by AppID",(s,e)=>AddGameById());run.Place(detection);
            // Runs.cs writes this on every state change; refresh only when the displayed game actually changes.
            gameLine.TextChanged+=(s,e)=>{if(selected!=null)hero.ShowGame(selected.Id,selected.Name);};
            var f=Page("Route flags");var flags=Section("Route library","flag");
            routeView.Items.AddRange(new object[]{AreaRoutes,SteamGoals});routeStatus.Items.AddRange(new object[]{"Available","Completed","All"});routeStatus.SelectedIndex=0;
            Field(flags,"Flag source",routeView);Field(flags,"Current area",zones);Field(flags,"Area route focus",goals);
            Field(flags,"Steam goal status",routeStatus);Field(flags,"Find a flag by code or name",routeSearch);
            TextNote(flags,"Select a flag to pin it to the overlay. Area routes follow their landmarks and prerequisites. Steam goals use the achievement description and can be checked by hand.");flags.Place(flagList,136);
            var fa=Actions(flags);Action(fa,"Complete selected flag",(s,e)=>CompleteFlag(false));Action(fa,"Undo manual goal",(s,e)=>UndoGoal());Action(fa,"Reset route checklist",(s,e)=>ResetRoute());f.Place(flags);
            var adapters=Section("Route sources","settings");adapters.Place(signalStatus);var fr=Actions(adapters);Action(fr,"Open route packs",(s,e)=>OpenFolder(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"routes")));
            Action(fr,"Open Celeste add-on folder",(s,e)=>OpenFolder(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","optional")));f.Place(adapters);
            var a=Page("Achievements");var catalog=Section("Steam achievement catalog","trophy");achSummary.Font=Palette.Body(12,FontStyle.Bold);achSummary.ForeColor=Ink;catalog.Place(achSummary);catalog.Place(syncStatus);
            achSearch.Width=220;achSearch.AccessibleName="Search achievements";achFilter.AccessibleName="Achievement status";achFilter.Width=130;achFilter.Items.AddRange(new object[]{"All","Unlocked","Locked","Unknown"});achFilter.SelectedIndex=0;
            var searchLabel=Note();searchLabel.Text="Search achievements";searchLabel.Font=Palette.Body(9,FontStyle.Bold);catalog.Place(searchLabel);
            Field(catalog,"Achievement category",achievementCategory);
            TextNote(catalog,"An achievement can appear in several categories. Categories without a reviewed mapping are suggested from its description.");
            Actions(catalog,achSearch,achFilter);achSearch.TextChanged+=(s,e)=>DrawAchievements();achFilter.SelectedIndexChanged+=(s,e)=>DrawAchievements();
            catalog.Place(achList,285);var ar=Actions(catalog);Action(ar,"Check Steam now",async(s,e)=>await SyncSteam(true));Action(ar,"Export catalog",(s,e)=>ExportSteamCatalog());Action(ar,"Steam settings",(s,e)=>Go(3));a.Place(catalog);
            achList.DoubleClick+=(s,e)=>ShowAchievement();achList.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){ShowAchievement();e.Handled=true;}};
            var cfg=Page("Steam & timing");var account=Section("Steam account","settings");account.Place(useActiveAccount,28);Field(account,"SteamID64",steamId);steamKey.UseSystemPasswordChar=true;
            Field(account,"Steam Web API key · optional, session only",steamKey);Action(Actions(account),"Import owned games from Steam",async(s,e)=>await ImportOwnedGames());PathField(account,"Additional Steam library folder",steamRoot,true);cfg.Place(account);
            var setup=Section("Run timing","clock");startMode.Items.AddRange(new object[]{"Game launch","Start event","Manual"});Field(setup,"Category",category);Field(setup,"Automatic start",startMode);setup.Place(steamEnd,28);
            endings.Multiline=true;Field(setup,"Ending achievement names or API IDs · one per line",endings,60);cfg.Place(setup);
            var files=Section("Local game files","report");PathField(files,"Save folder for the run report",saveDir,true);PathField(files,"Compatible event log",eventFile,false);PathField(files,"Celeste save slot (.celeste)",slotFile,false);cfg.Place(files);
            var apply=Primary(Button("Apply settings"));apply.Click+=(s,e)=>ApplySettings();Actions(cfg,apply);
            var o=Page("Recording");var hud=Section("Desktop overlay","display");hud.Place(showHud,28);hud.Place(CreateKeepVisibleControl(),28);corner.Items.AddRange(new object[]{"Top right","Top left","Bottom right","Bottom left"});
            foreach(var screen in Screen.AllScreens)monitor.Items.Add("Display "+(monitor.Items.Count+1)+"  "+screen.Bounds.Width+" × "+screen.Bounds.Height);
            Field(hud,"Screen corner",corner);Field(hud,"Display",monitor);TextNote(hud,"Use windowed or borderless mode to see the click-through overlay over your game.");o.Place(hud);
            var obs=Section("OBS Browser Source","display");obs.Place(sourceUrl);
            TextNote(obs,"Add a Browser source above Game Capture. Turn Local file off, paste the address, and keep the companion open.");
            var orow=Actions(obs);Action(orow,"Copy overlay URL",(s,e)=>{if(feed.Url!=null)try{Clipboard.SetText(feed.Url);Message("Overlay URL copied.");}catch{Message("Clipboard is busy. Use the displayed address.");}});
            AddOverlayPreviewControls(orow);o.Place(obs);
            var hpage=Page("Reports");var reports=Section("Saved runs","report");reports.Place(history,235);var hr=Actions(reports);
            Action(hr,"Open report",(s,e)=>ShowReport());Action(hr,"Open reports folder",(s,e)=>OpenFolder(Disk.Reports));Action(hr,"Refresh",(s,e)=>ReloadHistory());hpage.Place(reports);
            history.DoubleClick+=(s,e)=>ShowReport();
            BuildOpportunityPage();
            BuildUpdatePage();
            BuildSpeedrunPage();
            BuildChallengePage();
            BuildSpeedrunComPage();
            syncStatus.TextChanged+=(s,e)=>LayoutPage(tabs.SelectedTab);achSummary.TextChanged+=(s,e)=>LayoutPage(tabs.SelectedTab);hotkeys.TextChanged+=(s,e)=>LayoutPage(tabs.SelectedTab);
            foreach(TabPage page in tabs.TabPages)LayoutPage(page);
        }
        internal void RefreshCatalogPreview(){
            RefreshOpportunityView(true);
        }
        void ShowAchievement(){
            var item=achList.SelectedItem as AchievementDisplay;if(item==null)return;
            MessageBox.Show(this,item.Title+Environment.NewLine+Environment.NewLine+item.Description+Environment.NewLine+Environment.NewLine+"Status · "+item.Status,"Achievement details",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
        void PathField(Stack parent,string title,TextBox input,bool directory){
            var l=Note();l.Text=title;l.Font=Palette.Body(9,FontStyle.Bold);l.ForeColor=Ink;parent.Place(l);input.AccessibleName=title;
            var box=new TableLayoutPanel{ColumnCount=2,RowCount=1,Padding=Padding.Empty,Margin=Padding.Empty};
            box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));box.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            input.Dock=DockStyle.Fill;input.Anchor=AnchorStyles.Left|AnchorStyles.Right;var browse=Button("Browse…");
            browse.AccessibleName="Browse "+title;browse.Click+=(s,e)=>{
                if(directory){using(var d=new FolderBrowserDialog()){if(Directory.Exists(input.Text))d.SelectedPath=input.Text;if(d.ShowDialog(this)==DialogResult.OK)input.Text=d.SelectedPath;}}
                else{using(var d=new OpenFileDialog()){d.CheckFileExists=false;d.FileName=input.Text;if(d.ShowDialog(this)==DialogResult.OK)input.Text=d.FileName;}}
            };
            box.Controls.Add(input,0,0);box.Controls.Add(browse,1,0);parent.Place(box,40);
        }
    }
}
