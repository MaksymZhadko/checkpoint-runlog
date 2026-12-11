using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace CheckpointDesktop {
    internal static class Program {
        [STAThread] static void Main(string[] args) {
            if(UpdateInstaller.TryRunWorker(args))return;
            bool first;Mutex appMutex;
            using(var updateGuard=new Mutex(false,UpdateInstaller.GuardName)) {
                bool ownsGuard=false;try{ownsGuard=updateGuard.WaitOne(0);}catch(AbandonedMutexException){ownsGuard=true;}
                if(!ownsGuard){MessageBox.Show("Checkpoint is installing an update. Open it again when installation finishes.","Updating Checkpoint");return;}
                try{appMutex=new Mutex(true,UpdateInstaller.AppMutexName,out first);}finally{updateGuard.ReleaseMutex();}
            }
            using(var mutex=appMutex){
                if(!first){MessageBox.Show("Checkpoint Companion is already running.");return;}
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                try{Disk.Init();Application.Run(new ConsoleWindow());}
                catch(Exception e){MessageBox.Show(e.Message,"Checkpoint Companion");}
            }
        }
    }
    class GameChoice {
        public SteamGame Game;
        public override string ToString(){return Game.Name;}
    }
    public partial class ConsoleWindow : Form {
        static ConsoleWindow(){Palette.RegisterFonts();}
        static readonly Color Bg=Palette.Background,Ink=Palette.Text,Muted=Palette.Muted,Accent=Palette.Accent;
        readonly Preferences prefs;
        readonly string settingsPath=Path.Combine(Disk.Root,"settings.json");
        readonly ComboBox games=Choice(), zones=Choice(), goals=Choice(), startMode=Choice(), corner=Choice(), monitor=Choice(), achFilter=Choice();
        readonly Label gameLine=Note(), timeLabel=Note(), runState=Note(), footer=Note(), focusFlag=Note(), syncStatus=Note(), sourceUrl=Note(), hotkeys=Note(), signalStatus=Note(),achSummary=Note();
        readonly Button startButton=Button("Start"), pauseButton=Button("Pause"), splitButton=Button("Split"), endButton=Button("Finish");
        readonly CheckBox useActiveAccount=Check("Use signed-in Steam account"), autoSelect=Check("Detect the running Steam game"), showHud=Check("Show the click-through mini overlay"), steamEnd=Check("Finish on a new Steam ending unlock");
        readonly TextBox steamId=Input(), steamKey=Input(), steamRoot=Input(), saveDir=Input(), eventFile=Input(), slotFile=Input(), endings=Input(), category=Input(), achSearch=Input();
        readonly ListBox flagList=List(), logList=List(), history=List();
        readonly AchievementList achList=new AchievementList();
        readonly TabControl tabs=new TabControl {Dock=DockStyle.None,Appearance=TabAppearance.FlatButtons,SizeMode=TabSizeMode.Fixed,ItemSize=new Size(15,20),TabStop=false,Multiline=false};
        readonly List<RailButton> nav=new List<RailButton>();
        readonly Panel tabHost=new Panel{Dock=DockStyle.Fill};
        readonly Label crumb=Note();
        readonly GameHero hero=new GameHero();
        readonly AchievementList achPreview=new AchievementList();
        readonly string[] navNames={"Dashboard","Route flags","Achievements","Steam & timing","Recording","Reports","Available now","Updates","Speedrun workbench","Challenges","speedrun.com"};
        readonly string[] navIcons={"run","flag","trophy","settings","display","report","trophy","settings","clock","flag","web"};
        readonly RecorderFeed feed=new RecorderFeed();
        readonly MiniOverlay overlay=new MiniOverlay();
        readonly List<RoutePack> packs=new List<RoutePack>();
        List<SteamGame> installed=new List<SteamGame>();
        List<SteamAchievement> steamRows=new List<SteamAchievement>();
        RoutePack pack;RouteProgress route;SignalReader reader;CelesteSaveReader celeste;
        SteamGame selected;
        bool rendering,steamBusy,detectBusy,shuttingDown,layingOut;
        string runningGame="";
        bool seenDetection;
        int vanished;
        DateTime nextDetect=DateTime.MinValue,nextSync=DateTime.MinValue;
        readonly System.Windows.Forms.Timer beat=new System.Windows.Forms.Timer{Interval=130};
        public ConsoleWindow(){
            Text="Checkpoint Companion";AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterScreen;
            Rectangle work=Screen.PrimaryScreen.WorkingArea;Size=new Size(Math.Min(1150,work.Width),Math.Min(820,work.Height));
            MinimumSize=new Size(Math.Min(744,work.Width),Math.Min(520,work.Height));
            BackColor=Bg;ForeColor=Ink;Font=Palette.Body(10);
            prefs=Disk.Load<Preferences>(settingsPath)??new Preferences();if(prefs.Games==null)prefs.Games=new Dictionary<string,GamePrefs>();
            BuildShell();BuildPages();ActivatePage();
            ConfigureSteamAccount();steamRoot.Text=prefs.SteamRoot;
            autoSelect.Checked=prefs.Detect;showHud.Checked=prefs.Overlay;corner.SelectedItem=prefs.Corner;monitor.SelectedIndex=Math.Max(0,Math.Min(prefs.Monitor,monitor.Items.Count-1));
            try{feed.Start();sourceUrl.Text=feed.Url;}catch(Exception e){sourceUrl.Text="Recorder feed unavailable: "+e.Message;}
            ReadLibrary();LoadPacks();PopulateGames(new List<SteamGame>());
            games.SelectedIndexChanged+=(s,e)=>{if(rendering)return;var item=games.SelectedItem as GameChoice;if(item!=null)SelectGame(item.Game);};
            zones.SelectedIndexChanged+=(s,e)=>{if(!rendering&&route!=null){route.SetZone(Convert.ToString(zones.SelectedItem));RememberRoute();DrawFlags();ManualRouteContext();Message("Selected route area · "+route.Zone);}};
            goals.SelectedIndexChanged+=(s,e)=>{if(!rendering&&route!=null){prefs.For(selected.Id).RouteFocus=Convert.ToString(goals.SelectedItem);Persist();DrawFlags();}};
            routeView.SelectedIndexChanged+=(s,e)=>{if(rendering||route==null)return;prefs.For(selected.Id).RouteView=Convert.ToString(routeView.SelectedItem);Persist();DrawFlags();};
            routeSearch.TextChanged+=(s,e)=>{if(!rendering&&route!=null)DrawFlags();};
            routeStatus.SelectedIndexChanged+=(s,e)=>{if(!rendering&&route!=null)DrawFlags();};
            flagList.SelectedIndexChanged+=(s,e)=>{
                if(rendering||drawingFlags||route==null)return;
                var flag=CurrentFlag();
                if(flag!=null){prefs.For(selected.Id).PinnedFlag=flag.Code;Persist();UpdateHUD();}
            };
            autoSelect.CheckedChanged+=(s,e)=>{prefs.Detect=autoSelect.Checked;Persist();};
            showHud.CheckedChanged+=(s,e)=>{prefs.Overlay=showHud.Checked;Persist();};
            corner.SelectedIndexChanged+=(s,e)=>{prefs.Corner=Convert.ToString(corner.SelectedItem);Persist();};
            monitor.SelectedIndexChanged+=(s,e)=>{prefs.Monitor=monitor.SelectedIndex;Persist();};
            Shown+=async(s,e)=>{LayoutTabs();ActivatePage();RegisterKeys();ReloadHistory();_=InitializeUpdates();await ScanGames();if(!shuttingDown)beat.Start();};
            FormClosing+=OnClosingWindow;
            beat.Tick+=(s,e)=>Tick();
        }
        void Message(string value){footer.Text=value;}
        void Log(string value){logList.Items.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"   "+value);if(logList.Items.Count>160)logList.Items.RemoveAt(160);Message(value);}
        void Persist(){try{Disk.Write(settingsPath,prefs);}catch(Exception e){Message("Settings could not be saved: "+e.Message);}}
        void OpenFolder(string dir){try{Process.Start(new ProcessStartInfo(dir){UseShellExecute=true});}catch(Exception e){Message(e.Message);}}
    }
}

