using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CheckpointDesktop
{
    public sealed class AchievementSnapshot
    {
        public List<SteamAchievement> Rows = new List<SteamAchievement>();
        public bool PersonalFresh;
        public string Message = "";
        public DateTime? PersonalCheckedUtc;
    }

    // Steam's title-wide catalog and per-account progress have different lifetimes.
    // Only a verified profile response may replace that account's successful cache.
    public static class AchievementStore
    {
        private const int MaxBytes = 16 * 1024 * 1024;
        private static readonly object retryLock = new object();
        private static readonly Dictionary<string, DateTime> retryAfter = new Dictionary<string, DateTime>();
        private static readonly Regex IconName = new Regex(@"\A[a-f0-9]{40}\.(?:jpg|png)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly string SteamDir = Path.Combine(Disk.Root, "Steam");
        private static readonly string BundleDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "steam-catalog");

        internal static readonly string GoalCatalogDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","goal-catalog");
        internal sealed class GoalEntry {public string id {get;set;} public string name {get;set;} public string description {get;set;} public bool hidden {get;set;}}
        internal sealed class GoalCatalog {public string appId {get;set;} public List<GoalEntry> achievements {get;set;}}

        // Field names correspond to Valve's IPlayerService JSON contract.
        internal sealed class CatalogLeaf {
            public string internal_name {get;set;} public string localized_name {get;set;} public string localized_desc {get;set;}
            public string icon {get;set;} public string player_percent_unlocked {get;set;}
            public uint? internal_key {get;set;} public bool archived {get;set;} public bool hidden {get;set;}
        }
        internal sealed class CatalogBody {public uint? schema_hash {get;set;} public List<CatalogLeaf> achievements {get;set;}}
        internal sealed class CatalogFile {public CatalogBody response {get;set;}}
        internal sealed class PlayerLeaf {public uint? internal_key {get;set;} public bool unlocked {get;set;}}
        internal sealed class PlayerGroup {public uint? completed_achievements {get;set;}}
        internal sealed class PlayerBody {public uint? schema_hash {get;set;} public List<PlayerGroup> groups {get;set;} public List<PlayerLeaf> achievements {get;set;}}
        internal sealed class PlayerFile {public PlayerBody response {get;set;}}

        private static JavaScriptSerializer Serializer() {return new JavaScriptSerializer {MaxJsonLength=MaxBytes};}
        private static bool ValidApp(string id) {uint n;return id!=null && UInt32.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out n) && n>0 && n.ToString(CultureInfo.InvariantCulture)==id;}
        private static bool ValidUser(string id) {return id!=null && id.Length==17 && id.All(c=>c>='0' && c<='9');}
        private static string PersonalPath(string app,string user) {return Path.Combine(SteamDir,user+"-"+app+".json");}
        private static string CatalogPath(string app) {return Path.Combine(SteamDir,"catalog-"+app+".json");}
        private static bool ReadFailure(Exception e) {return e is IOException||e is UnauthorizedAccessException||e is InvalidOperationException||e is ArgumentException;}
        private static T Read<T>(string path) where T:class {
            try{
                var f=new FileInfo(path);
                if(!f.Exists||f.Length>MaxBytes)return null;
                return Serializer().Deserialize<T>(File.ReadAllText(path,Encoding.UTF8));
            }catch(Exception e) when(ReadFailure(e)){return null;}
        }
        private static bool StoreRaw(string path,string json) {
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                Directory.CreateDirectory(SteamDir);
                File.WriteAllText(temp,json,new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
                return true;
            }catch(Exception e) when(ReadFailure(e)){return false;}
            finally{try{if(File.Exists(temp))File.Delete(temp);}catch(Exception e) when(ReadFailure(e)){}}
        }
        private static CatalogBody ValidCatalog(CatalogBody data) {
            if(data==null||data.achievements==null||data.achievements.Any(x=>x==null)||!data.schema_hash.HasValue)return null;
            var rows=data.achievements.Where(x=>x!=null&&!x.archived).ToList();
            if(rows.Any(x=>!x.internal_key.HasValue||String.IsNullOrWhiteSpace(x.internal_name)))return null;
            if(rows.Select(x=>x.internal_key.Value).Distinct().Count()!=rows.Count||
               rows.Select(x=>x.internal_name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=rows.Count)return null;
            return data;
        }
        private static CatalogBody GetSavedCatalog(string app) {
            var cached=Read<CatalogFile>(CatalogPath(app));
            var catalog=ValidCatalog(cached==null?null:cached.response);
            if(catalog!=null)return catalog;
            var seed=Read<CatalogFile>(Path.Combine(BundleDir,app+".json"));
            var full=ValidCatalog(seed==null?null:seed.response);
            if(full!=null)return full;
            var compact=Read<GoalCatalog>(Path.Combine(GoalCatalogDir,app+".json"));
            if(compact==null||compact.appId!=app||compact.achievements==null||compact.achievements.Count>20000)return null;
            if(compact.achievements.Any(a=>a==null||String.IsNullOrWhiteSpace(a.id))||
               compact.achievements.Select(a=>a.id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=compact.achievements.Count)return null;
            // Compact public data has no Valve schema hash. Never use its list as a player unlock bitmap.
            return new CatalogBody{achievements=compact.achievements.Select(a=>new CatalogLeaf{internal_name=a.id,localized_name=a.name,localized_desc=a.description,hidden=a.hidden}).ToList()};
        }
        private static SteamAchievement FromCatalog(string app,CatalogLeaf def) {
            double percent;
            var row=new SteamAchievement{ApiName=def.internal_name,Name=String.IsNullOrWhiteSpace(def.localized_name)?def.internal_name:def.localized_name,
                Description=def.localized_desc??"",Unknown=true,Hidden=def.hidden};
            if(Double.TryParse(def.player_percent_unlocked,NumberStyles.Float,CultureInfo.InvariantCulture,out percent)&&percent>=0&&percent<=100)row.GlobalPercent=percent;
            if(def.icon!=null&&IconName.IsMatch(def.icon)){
                row.Icon="https://shared.fastly.steamstatic.com/community_assets/images/apps/"+app+"/"+def.icon;
                if(File.Exists(Path.Combine(BundleDir,"icons",def.icon)))row.LocalIcon="assets/steam-catalog/icons/"+def.icon;
            }
            return row;
        }
        private static string Id(SteamAchievement row){return String.IsNullOrWhiteSpace(row.ApiName)?row.Name:row.ApiName;}
        internal static List<SteamAchievement> Merge(string app,CatalogBody catalog,List<SteamAchievement> personal) {
            var mapped=new Dictionary<string,SteamAchievement>(StringComparer.OrdinalIgnoreCase);
            if(catalog!=null)foreach(var def in catalog.achievements.Where(d=>!d.archived))mapped.Add(def.internal_name,FromCatalog(app,def));
            if(personal!=null)foreach(var profile in personal){
                if(profile==null||profile.Unknown||String.IsNullOrWhiteSpace(Id(profile)))continue;
                SteamAchievement row;
                if(!mapped.TryGetValue(Id(profile),out row)){
                    row=new SteamAchievement{ApiName=profile.ApiName,Name=String.IsNullOrWhiteSpace(profile.Name)?profile.ApiName:profile.Name,Description=profile.Description,Hidden=profile.Hidden};
                    mapped[Id(profile)]=row;
                }
                row.Unlocked=profile.Unlocked;row.Unknown=false;
            }
            return mapped.Values.ToList();
        }
        private static List<SteamAchievement> SavedPersonal(string app,string user,out DateTime? checkedUtc){
            checkedUtc=null;if(!ValidUser(user))return null;
            string path=PersonalPath(app,user);var rows=Read<List<SteamAchievement>>(path);
            if(rows==null||rows.Count==0||rows.Any(r=>r==null||r.Unknown||String.IsNullOrWhiteSpace(Id(r))))return null;
            try{checkedUtc=File.GetLastWriteTimeUtc(path);}catch(Exception e) when(ReadFailure(e)){}
            return rows;
        }
        public static AchievementSnapshot Load(string appId,string steamId){
            if(!ValidApp(appId))return new AchievementSnapshot{Message="Choose a valid Steam game."};
            var catalog=GetSavedCatalog(appId);DateTime? when;var personal=SavedPersonal(appId,steamId,out when);
            var snapshot=new AchievementSnapshot{Rows=Merge(appId,catalog,personal),PersonalCheckedUtc=when};
            snapshot.Message=personal!=null?"Showing the last verified Steam profile snapshot.":
                snapshot.Rows.Count>0?"Game catalog loaded. Personal progress is unverified.":catalog!=null?"The bundled catalog reports no Steam achievements for this title.":"Waiting for the Steam catalog.";
            return snapshot;
        }
        private static string Get(string url,out int resultCode) {
            var request=(HttpWebRequest)WebRequest.Create(url);
            request.Timeout=7500;request.ReadWriteTimeout=7500;request.UserAgent="CheckpointCompanion/2.0";
            request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;request.AllowAutoRedirect=false;
            using(var response=(HttpWebResponse)request.GetResponse())
            using(var stream=response.GetResponseStream())
            using(var buffer=new MemoryStream()){
                int code; resultCode=Int32.TryParse(response.Headers["x-eresult"],out code)?code:0;
                if((int)response.StatusCode!=200)throw new IOException("Unexpected Steam response.");
                if(response.ContentLength>MaxBytes)throw new IOException("Steam response is too large.");
                var block=new byte[16384];int n;
                while((n=stream.Read(block,0,block.Length))>0){if(buffer.Length+n>MaxBytes)throw new IOException("Steam response is too large.");buffer.Write(block,0,n);}
                return Encoding.UTF8.GetString(buffer.ToArray());
            }
        }
        internal sealed class IndexResult {
            public string State; public int Count; public bool Requested;
        }
        static readonly string pauseFile=Path.Combine(SteamDir,"catalog-retry-utc.txt");
        static DateTime ReadPause(){
            try{DateTime date;if(File.Exists(pauseFile)&&DateTime.TryParse(File.ReadAllText(pauseFile),CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out date))return date.ToUniversalTime();}
            catch(Exception e)when(ReadFailure(e)){}
            return DateTime.MinValue;
        }
        static void PauseRequests(string retry){
            DateTime until=DateTime.UtcNow.AddMinutes(1);int seconds;DateTimeOffset date;
            if(Int32.TryParse(retry,NumberStyles.None,CultureInfo.InvariantCulture,out seconds)&&seconds>0)until=DateTime.UtcNow.AddSeconds(seconds);
            else if(DateTimeOffset.TryParse(retry,out date)&&date.UtcDateTime>until)until=date.UtcDateTime;
            StoreRaw(pauseFile,until.ToString("o",CultureInfo.InvariantCulture));
        }
        internal static IndexResult IndexPublicCatalog(string app){
            if(!ValidApp(app))return new IndexResult{State="unknown"};
            var cached=GetSavedCatalog(app);
            if(cached!=null){int count=cached.achievements.Count(a=>!a.archived);return new IndexResult{State=count==0?"empty":"ready",Count=count};}
            if(ReadPause()>DateTime.UtcNow)return new IndexResult{State="paused"};
            string unavailable=Path.Combine(SteamDir,"unavailable-"+app+".txt");
            if(File.Exists(unavailable)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(unavailable)<TimeSpan.FromHours(6))return new IndexResult{State="unknown"};
            string issue,state;var catalog=DownloadCatalog(app,out issue,out state);
            if(state=="unknown")StoreRaw(unavailable,"Steam returned no confirmed schema.");
            return new IndexResult{State=state,Count=catalog==null?0:catalog.achievements.Count(a=>!a.archived),Requested=true};
        }
        private static bool ShouldRefresh(string app,CatalogBody catalog,bool force) {
            if(ReadPause()>DateTime.UtcNow)return false;
            if(force)return true;
            lock(retryLock){DateTime after;if(retryAfter.TryGetValue(app,out after)&&DateTime.UtcNow<after)return false;}
            try{return catalog==null||!File.Exists(CatalogPath(app))||DateTime.UtcNow-File.GetLastWriteTimeUtc(CatalogPath(app))>TimeSpan.FromDays(1);}
            catch(IOException){return true;}
        }
        private static CatalogBody DownloadCatalog(string app,out string issue,out string state){
            issue=null;state="unknown";
            try{
                int result;string json=Get("https://api.steampowered.com/IPlayerService/GetGameAchievements/v1/?appid="+app+"&language=english",out result);
                var payload=Serializer().Deserialize<CatalogFile>(json);
                var catalog=ValidCatalog(payload==null?null:payload.response);
                if((result!=1&&result!=0)||catalog==null){issue="Steam returned no usable achievement catalog for this game.";return null;}
                state=catalog.achievements.Any(a=>!a.archived)?"ready":"empty";
                if(!StoreRaw(CatalogPath(app),json)){issue="The catalog loaded, but its disk cache could not be updated.";state="uncached";}
                return catalog;
            }catch(WebException e){
                using(var response=e.Response as HttpWebResponse){
                    int code=response==null?0:(int)response.StatusCode;
                    if(code==429||code==403||code>=500){
                        PauseRequests(response.Headers["Retry-After"]);state="paused";
                    }else if(code==0)state="offline";
                }
                issue="The Steam catalog service could not be reached.";return null;
            }
            catch(Exception e) when(ReadFailure(e)){issue="Steam's catalog response could not be read.";return null;}
            finally{lock(retryLock)retryAfter[app]=DateTime.UtcNow.AddMinutes(10);}
        }
        // The public endpoint returns sparse progress. Bind each numeric key to the same schema hash;
        // a successful group/entry payload provides evidence even for an account with zero unlocks.
        internal static List<SteamAchievement> DecodePlayer(string app,CatalogBody catalog,PlayerBody profile,int result){
            if(result!=1||catalog==null||profile==null||!profile.schema_hash.HasValue||profile.schema_hash!=catalog.schema_hash)return null;
            var entries=profile.achievements??new List<PlayerLeaf>();var groups=profile.groups??new List<PlayerGroup>();
            if((entries.Count==0 && !groups.Any(g=>g!=null&&g.completed_achievements.HasValue))||
                entries.Any(x=>x==null||!x.internal_key.HasValue))return null;
            var schemaIds=new HashSet<uint>(catalog.achievements.Where(x=>x.internal_key.HasValue).Select(x=>x.internal_key.Value));
            if(entries.Any(x=>!schemaIds.Contains(x.internal_key.Value)))return null;
            var earned=new HashSet<uint>(entries.Where(x=>x.unlocked).Select(x=>x.internal_key.Value));
            if(groups.Any(g=>g!=null&&g.completed_achievements.GetValueOrDefault()>earned.Count))return null;
            return catalog.achievements.Where(x=>!x.archived).Select(d=>new SteamAchievement{ApiName=d.internal_name,Name=String.IsNullOrWhiteSpace(d.localized_name)?d.internal_name:d.localized_name,
                Description=d.localized_desc,Unlocked=earned.Contains(d.internal_key.Value),Hidden=d.hidden}).ToList();
        }
        public static AchievementSnapshot Refresh(string appId,string steamId,string apiKey,bool forceCatalog=false){
            if(!ValidApp(appId))return new AchievementSnapshot{Message="Choose a valid Steam game."};
            var catalog=GetSavedCatalog(appId);string catalogIssue=null,state;
            if(ShouldRefresh(appId,catalog,forceCatalog))catalog=DownloadCatalog(appId,out catalogIssue,out state)??catalog;
            string msg="Enter your SteamID64 to check personal progress.";List<SteamAchievement> live=null;
            if(ValidUser(steamId)){
                bool denied=false;
                if(String.IsNullOrWhiteSpace(apiKey)&&catalog!=null&&catalog.schema_hash.HasValue){
                    try{
                        int code;var json=Get("https://api.steampowered.com/IPlayerService/GetUserAchievements/v1/?appid="+appId+"&steamid="+steamId,out code);
                        denied=code==15;
                        if(denied)msg="Steam has not made this profile's game details available.";
                        var payload=Serializer().Deserialize<PlayerFile>(json);
                        live=DecodePlayer(appId,catalog,payload==null?null:payload.response,code);
                    }catch(WebException e){if(e.Response!=null)e.Response.Close();}
                    catch(Exception e) when(ReadFailure(e)){}
                }
                if(live==null&&!denied)live=SteamTools.FetchAchievements(steamId,appId,apiKey,out msg);
                if(live!=null)msg=String.Format(CultureInfo.InvariantCulture,"Steam verified {0} unlocked of {1} listed.",live.Count(r=>r.Unlocked),live.Count);
            }
            DateTime? when=null;bool fresh=live!=null;
            if(fresh){when=DateTime.UtcNow;if(!StoreRaw(PersonalPath(appId,steamId),Serializer().Serialize(live)))msg+=" This check could not be cached.";}
            else{live=SavedPersonal(appId,steamId,out when);if(live!=null)msg+=" Showing the last verified personal snapshot.";}
            var rows=Merge(appId,catalog,live);
            if(catalogIssue!=null)msg+=" "+catalogIssue;
            return new AchievementSnapshot{Rows=rows,PersonalFresh=fresh,PersonalCheckedUtc=when,Message=msg};
        }
    }
}
