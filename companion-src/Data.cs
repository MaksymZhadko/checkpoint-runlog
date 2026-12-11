using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace CheckpointDesktop {
    public class Preferences {
        public string SteamId = "", SteamRoot = "", Selected = "412020", Corner = "Top right";
        public bool Detect = true, Overlay = true, OverlayWhileIdle = false;
        public bool OpportunityAlerts = true, ShowAchievementSpoilers = false;
        public bool CheckForUpdates = true, DownloadUpdates = true, InstallUpdatesOnExit = true;
        public string UpdateCheckedUtc = "", UpdateRetryUtc = "";
        public int Monitor = 0;
        public bool? DetectSteamAccount;
        public Dictionary<string, GamePrefs> Games = new Dictionary<string, GamePrefs>();
        public GamePrefs For(string id) {
            if (!Games.ContainsKey(id)) Games[id] = new GamePrefs {AutoEnd=id=="412020"||id=="1449560"};
            return Games[id];
        }
    }
    public class GamePrefs {
        public string StartMode = "Game launch", Category = "Any%", EventFile = "", SaveFolder = "", Zone = "", Endings = "", CelesteFile = "";
        public bool AutoEnd = false, CustomEndings = false;
        public SpeedrunSettings Timing = new SpeedrunSettings();
        public SpeedrunComSelection SpeedrunCom = new SpeedrunComSelection();
        public ChallengeWorkspace Challenges = new ChallengeWorkspace();
        public string RouteView="", PinnedFlag="", RouteFocus="";
        public string OpportunityChapter="", OpportunityDifficulty="", OpportunityMode="";
        public bool FollowOpportunitySignals=true;
        public List<string> Done = new List<string>();
        public List<string> Checkpoints = new List<string>();
    }
    public class RunSplit {
        public string label;
        public long elapsed, segment;
    }
    public class RunReport {
        public string format = "checkpoint.desktop/1", id, appId, game, category, startedUtc, finishedUtc, startSource, endSource, outcome, zone, fileAnalysis;
        public long durationMs;
        public SpeedrunEvidence timing;
        public ChallengeAttempt challenge;
        public SpeedrunComSelection speedrunCom;
        public List<RunSplit> splits;
        public List<string> flags, steamUnlocked, flagsThisAttempt, remainingRouteFlags, lockedAchievements;
        public string steamCheckedUtc;
    }
    public static class Disk {
        public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CheckpointCompanion");
        public static readonly string Reports = Path.Combine(Root,"Reports");
        public static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16*1024*1024 };
        public static void Init() {Directory.CreateDirectory(Root);Directory.CreateDirectory(Reports);Directory.CreateDirectory(Path.Combine(Root,"Steam"));}
        public static T Load<T>(string file) where T:class {
            if(!File.Exists(file))return null;
            try {return Json.Deserialize<T>(File.ReadAllText(file));}
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidOperationException){return null;}
        }
        public static void Write(string file, object data) {
            string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {File.WriteAllText(tmp,Json.Serialize(data),new UTF8Encoding(false));
                if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
            } finally {if(File.Exists(tmp))File.Delete(tmp);}
        }
        public static string Time(long ms) {
            ms=Math.Max(0,ms);
            // Keep elapsed values integral: TimeSpan converts through double and can overflow
            // on an invalid report duration before the report viewer can display it.
            return String.Format(System.Globalization.CultureInfo.InvariantCulture,"{0:00}:{1:00}:{2:00}.{3:00}",
                ms/3600000,(ms/60000)%60,(ms/1000)%60,(ms%1000)/10);
        }
    }
}

