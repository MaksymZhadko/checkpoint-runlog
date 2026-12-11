// Public, read-only speedrun.com API client. No account keys or submissions are used.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CheckpointDesktop {
    public sealed class SpeedrunComSelection {
        public string GameId="",GameName="",GameUrl="",CategoryId="",CategoryName="",CategoryType="per-game",LevelId="",LevelName="",TimingMethod="realtime";
        public Dictionary<string,string> Variables=new Dictionary<string,string>();
        public SpeedrunComSelection Copy(){return new SpeedrunComSelection{GameId=GameId,GameName=GameName,GameUrl=GameUrl,CategoryId=CategoryId,CategoryName=CategoryName,CategoryType=CategoryType,LevelId=LevelId,LevelName=LevelName,TimingMethod=TimingMethod,Variables=new Dictionary<string,string>(Variables??new Dictionary<string,string>())};}
    }
    public sealed class SpeedrunComGame {
        public string Id="",Name="",Weblink="",DefaultTiming="";
        public bool RequireVideo,RequireVerification,EmulatorsAllowed;
        public List<string> TimingMethods=new List<string>();
        public List<SpeedrunComCategory> Categories=new List<SpeedrunComCategory>();
        public List<SpeedrunComLevel> Levels=new List<SpeedrunComLevel>();
        public List<SpeedrunComVariable> Variables=new List<SpeedrunComVariable>();
        public override string ToString(){return Name+" · "+Id;}
    }
    public sealed class SpeedrunComCategory {
        public string Id="",Name="",Type="",Rules="",Weblink="";
        public bool Miscellaneous;
        public override string ToString(){return Name+(Type=="per-level"?" · Individual level":" · Full game");}
    }
    public sealed class SpeedrunComLevel {
        public string Id="",Name="",Rules="",Weblink="";
        public override string ToString(){return Name;}
    }
    public sealed class SpeedrunComValue {
        public string Id="",Label="",Rules="";
        public override string ToString(){return Label;}
    }
    public sealed class SpeedrunComVariable {
        public string Id="",Name="",CategoryId="",Scope="",LevelId="",DefaultValue="";
        public bool Mandatory,Subcategory,UserDefined;
        public List<SpeedrunComValue> Values=new List<SpeedrunComValue>();
    }
    public sealed class SpeedrunComRun {
        public string Id="",Players="",Weblink="",Date="";
        public long? TimeMs;
        public int? Place;
        public bool Verified;
        public override string ToString(){return (Place.HasValue?Place.Value.ToString(CultureInfo.InvariantCulture):"—")+". "+Players+"  ·  "+(TimeMs.HasValue?Disk.Time(TimeMs.Value):"Time unavailable");}
    }
    public sealed class SpeedrunComLeaderboard {
        public string Weblink="",TimingMethod="";
        public bool Truncated;
        public List<SpeedrunComRun> Runs=new List<SpeedrunComRun>();
    }
    public sealed class SpeedrunComResult<T> {
        public T Data;
        public bool Cached,Stale;
        public DateTime FetchedUtc;
        public string Message="";
    }
    public sealed class SpeedrunComHttpResponse {
        public int Status;
        public string Body="",RetryAfter="";
    }
    public sealed class SpeedrunComCache {
        public string Path="",Body="";
        public DateTime FetchedUtc;
    }
    public static class SpeedrunComApi {
        public const string BaseUrl="https://www.speedrun.com/api/v1/";
        public static readonly string[] TimingMethods={"realtime","realtime_noloads","ingame"};
        public static bool ValidId(string value){return !String.IsNullOrEmpty(value)&&Regex.IsMatch(value,@"\A[a-zA-Z0-9]{1,32}\z");}
        public static string SafeWebUrl(string value){
            Uri uri;return !String.IsNullOrWhiteSpace(value)&&!Regex.IsMatch(value,@"[\s\x00-\x1f]")&&Uri.TryCreate(value,UriKind.Absolute,out uri)&&
                uri.Scheme==Uri.UriSchemeHttps&&(uri.Host=="www.speedrun.com"||uri.Host=="speedrun.com")&&uri.IsDefaultPort&&String.IsNullOrEmpty(uri.UserInfo)?uri.AbsoluteUri:"";
        }
        internal static Dictionary<string,object> Obj(object value){return value as Dictionary<string,object>??new Dictionary<string,object>();}
        internal static object Val(object value,string key){object result;return Obj(value).TryGetValue(key,out result)?result:null;}
        internal static IEnumerable<object> Array(object value){var a=value as object[];return a??Enumerable.Empty<object>();}
        internal static string Str(object value,int max=500){var s=value as string;return s==null?"":s.Substring(0,Math.Min(max,s.Length));}
        internal static string Id(object value){var s=value as string;return ValidId(s)?s:"";}
        internal static bool Yes(object value){return value is bool&&(bool)value;}
        internal static object ParseData(string text){
            if(text==null||text.Length>4*1024*1024)throw new InvalidDataException("The speedrun.com response is too large.");
            var serializer=new JavaScriptSerializer{MaxJsonLength=4*1024*1024,RecursionLimit=50};
            try{var envelope=Obj(serializer.DeserializeObject(text));if(!envelope.ContainsKey("data"))throw new InvalidDataException("speedrun.com returned an incomplete response.");return envelope["data"];}
            catch(Exception e) when(e is ArgumentException||e is InvalidOperationException){throw new InvalidDataException("speedrun.com returned unreadable data.",e);}
        }
        public static List<SpeedrunComGame> ParseSearch(string text){
            var data=ParseData(text);if(!(data is object[]))throw new InvalidDataException("speedrun.com returned an invalid game search.");
            return Array(data).Take(20).Select(x=>ReadGame(x,false)).ToList();
        }
        public static SpeedrunComGame ParseGame(string text,string expectedId){var game=ReadGame(ParseData(text),true);if(game.Id!=expectedId)throw new InvalidDataException("speedrun.com returned a different game.");return game;}
        static SpeedrunComGame ReadGame(object raw,bool detail){
            string gameId=Id(Val(raw,"id")),name=Str(Val(Val(raw,"names"),"international"));
            if(gameId==""||name=="")throw new InvalidDataException("speedrun.com returned an incomplete game.");
            if(detail&&new[]{"categories","levels","variables"}.Any(key=>!(Val(Val(raw,key),"data") is object[])))throw new InvalidDataException("speedrun.com did not include categories, levels and variables.");
            var rules=Val(raw,"ruleset");var game=new SpeedrunComGame{Id=gameId,Name=name,Weblink=SafeWebUrl(Str(Val(raw,"weblink"),2000)),
                DefaultTiming=Str(Val(rules,"default-time")),RequireVideo=Yes(Val(rules,"require-video")),RequireVerification=Yes(Val(rules,"require-verification")),EmulatorsAllowed=Yes(Val(rules,"emulators-allowed"))};
            game.TimingMethods=Array(Val(rules,"run-times")).Select(x=>Str(x)).Where(x=>TimingMethods.Contains(x)).Distinct().ToList();
            if(!game.TimingMethods.Contains(game.DefaultTiming))game.DefaultTiming=game.TimingMethods.FirstOrDefault()??"";
            foreach(var c in Array(Val(Val(raw,"categories"),"data")).Take(500))if(ValidId(Str(Val(c,"id")))&&new[]{"per-game","per-level"}.Contains(Str(Val(c,"type"))))game.Categories.Add(new SpeedrunComCategory{
                Id=Id(Val(c,"id")),Name=Str(Val(c,"name")),Type=Str(Val(c,"type")),Rules=Str(Val(c,"rules"),100000),Weblink=SafeWebUrl(Str(Val(c,"weblink"),2000)),Miscellaneous=Yes(Val(c,"miscellaneous"))});
            foreach(var l in Array(Val(Val(raw,"levels"),"data")).Take(2000))if(ValidId(Str(Val(l,"id"))))game.Levels.Add(new SpeedrunComLevel{
                Id=Id(Val(l,"id")),Name=Str(Val(l,"name")),Rules=Str(Val(l,"rules"),100000),Weblink=SafeWebUrl(Str(Val(l,"weblink"),2000))});
            foreach(var v in Array(Val(Val(raw,"variables"),"data")).Take(500))if(ValidId(Str(Val(v,"id")))){
                var scope=Val(v,"scope");var values=Val(v,"values");var variable=new SpeedrunComVariable{Id=Id(Val(v,"id")),Name=Str(Val(v,"name")),CategoryId=Id(Val(v,"category")),Scope=Str(Val(scope,"type")),LevelId=Id(Val(scope,"level")),
                    Mandatory=Yes(Val(v,"mandatory")),Subcategory=Yes(Val(v,"is-subcategory")),UserDefined=Yes(Val(v,"user-defined")),DefaultValue=Id(Val(values,"default"))};
                foreach(var value in Obj(Val(values,"values")).Take(2000))if(ValidId(value.Key))variable.Values.Add(new SpeedrunComValue{Id=value.Key,Label=Str(Val(value.Value,"label")),Rules=Str(Val(value.Value,"rules"),100000)});
                game.Variables.Add(variable);
            }
            return game;
        }
        public static List<SpeedrunComVariable> ApplicableVariables(SpeedrunComGame game,SpeedrunComSelection selection){
            bool level=selection.CategoryType=="per-level";return game.Variables.Where(v=>(String.IsNullOrEmpty(v.CategoryId)||v.CategoryId==selection.CategoryId)&&
                (v.Scope=="global"||v.Scope=="full-game"&&!level||v.Scope=="all-levels"&&level||v.Scope=="single-level"&&level&&v.LevelId==selection.LevelId)).ToList();
        }
        public static List<string> ValidateSelection(SpeedrunComSelection selection,SpeedrunComGame game){
            var issues=new List<string>();if(selection==null||game==null){issues.Add("Choose a speedrun.com game and category.");return issues;}
            if(!ValidId(selection.GameId)||selection.GameId!=game.Id)issues.Add("Choose the correct speedrun.com game.");
            var category=game.Categories.FirstOrDefault(c=>c.Id==selection.CategoryId);if(category==null||category.Type!=selection.CategoryType)issues.Add("Choose a category for this game.");
            if(selection.CategoryType=="per-level"&&!game.Levels.Any(l=>l.Id==selection.LevelId))issues.Add("Choose an individual level.");
            if(selection.CategoryType=="per-game"&&!String.IsNullOrEmpty(selection.LevelId))issues.Add("Clear the individual level for a full-game run.");
            if(!game.TimingMethods.Contains(selection.TimingMethod))issues.Add("Choose a timing method supported by this game.");
            var variables=ApplicableVariables(game,selection);var chosen=selection.Variables??new Dictionary<string,string>();
            foreach(var v in variables){string value;chosen.TryGetValue(v.Id,out value);if(String.IsNullOrEmpty(value)){if(v.Mandatory)issues.Add("Choose "+v.Name+".");}
                else if(!v.Values.Any(x=>x.Id==value))issues.Add("Choose a current value for "+v.Name+".");}
            if(chosen.Keys.Any(key=>!variables.Any(v=>v.Id==key)))issues.Add("Remove a variable that does not apply to this category or level.");
            return issues;
        }
        public static string LeaderboardPath(SpeedrunComSelection selection){
            if(selection==null||!ValidId(selection.GameId)||!ValidId(selection.CategoryId)||!new[]{"per-game","per-level"}.Contains(selection.CategoryType)||
                selection.CategoryType=="per-level"&&!ValidId(selection.LevelId)||selection.CategoryType=="per-game"&&!String.IsNullOrEmpty(selection.LevelId)||!TimingMethods.Contains(selection.TimingMethod))throw new InvalidDataException("Choose a game, category, timing method and any required level.");
            var values=selection.Variables??new Dictionary<string,string>();if(values.Any(pair=>!ValidId(pair.Key)||!ValidId(pair.Value)))throw new InvalidDataException("Invalid leaderboard variable.");
            string route=selection.CategoryType=="per-level"?"level/"+selection.LevelId+"/"+selection.CategoryId:"category/"+selection.CategoryId;
            return "leaderboards/"+selection.GameId+"/"+route+"?top=10&embed=players&timing="+selection.TimingMethod+String.Concat(values.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(pair=>"&var-"+pair.Key+"="+pair.Value));
        }
        public static SpeedrunComLeaderboard ParseLeaderboard(string text,SpeedrunComSelection selection){
            var data=ParseData(text);if(Str(Val(data,"game"))!=selection.GameId||Str(Val(data,"category"))!=selection.CategoryId||Str(Val(data,"level"))!=(selection.LevelId??"")||Str(Val(data,"timing"))!=selection.TimingMethod||!(Val(data,"runs") is object[]))throw new InvalidDataException("speedrun.com returned a leaderboard for a different selection.");
            foreach(var pair in selection.Variables??new Dictionary<string,string>())if(Str(Val(Val(data,"values"),pair.Key))!=pair.Value)throw new InvalidDataException("speedrun.com did not apply the selected leaderboard filters.");
            var players=new Dictionary<string,string>();foreach(var p in Array(Val(Val(data,"players"),"data"))){string playerId=Id(Val(p,"id"));if(playerId!="")players[playerId]=Str(Val(Val(p,"names"),"international"));}
            var runs=Array(Val(data,"runs")).ToList();var board=new SpeedrunComLeaderboard{Weblink=SafeWebUrl(Str(Val(data,"weblink"),2000)),TimingMethod=selection.TimingMethod,Truncated=runs.Count>200};
            foreach(var entry in runs.Take(200)){
                var run=Val(entry,"run");var seconds=Val(Val(run,"times"),selection.TimingMethod+"_t");double number;long? ms=null;
                if(seconds!=null&&!(seconds is string)&&Double.TryParse(Convert.ToString(seconds,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&!Double.IsNaN(number)&&!Double.IsInfinity(number)&&number>=0&&number<=315576000)ms=(long)Math.Round(number*1000,MidpointRounding.AwayFromZero);
                int place;int? rank=Int32.TryParse(Convert.ToString(Val(entry,"place"),CultureInfo.InvariantCulture),out place)&&place>=0?(int?)place:null;
                var names=Array(Val(run,"players")).Select(p=>{string name=Str(Val(p,"name")),pid=Id(Val(p,"id")),known;return name!=""?name:players.TryGetValue(pid,out known)&&known!=""?known:pid!=""?"Runner "+pid:"Guest";});
                board.Runs.Add(new SpeedrunComRun{Id=Id(Val(run,"id")),Players=String.Join(", ",names),TimeMs=ms,Place=rank,Weblink=SafeWebUrl(Str(Val(run,"weblink"),2000)),Date=Str(Val(run,"date"),30),Verified=Str(Val(Val(run,"status"),"status"))=="verified"});
            }
            return board;
        }
    }
    public sealed class SpeedrunComClient {
        readonly Func<Uri,SpeedrunComHttpResponse> request;
        readonly Func<DateTime> utcNow;
        readonly string cacheDirectory;
        readonly object gate=new object();
        readonly Dictionary<string,SpeedrunComCache> memory=new Dictionary<string,SpeedrunComCache>();
        DateTime retryUtc=DateTime.MinValue;
        public SpeedrunComClient(string cacheDirectory=null,Func<Uri,SpeedrunComHttpResponse> request=null,Func<DateTime> utcNow=null){this.cacheDirectory=cacheDirectory;this.request=request??ReadHttp;this.utcNow=utcNow??(()=>DateTime.UtcNow);}
        public Task<SpeedrunComResult<List<SpeedrunComGame>>> SearchAsync(string name,bool refresh=false){
            string query=(name??"").Trim();if(query.Length<2||query.Length>150)throw new ArgumentException("Enter a game name between 2 and 150 characters.");
            return Task.Run(()=>Get("games?name="+Uri.EscapeDataString(query)+"&max=20",TimeSpan.FromMinutes(5),SpeedrunComApi.ParseSearch,refresh));
        }
        public Task<SpeedrunComResult<SpeedrunComGame>> GameAsync(string gameId,bool refresh=false){
            if(!SpeedrunComApi.ValidId(gameId))throw new ArgumentException("Choose a valid speedrun.com game.");
            return Task.Run(()=>Get("games/"+gameId+"?embed=categories,levels,variables",TimeSpan.FromHours(6),text=>SpeedrunComApi.ParseGame(text,gameId),refresh));
        }
        public Task<SpeedrunComResult<SpeedrunComLeaderboard>> LeaderboardAsync(SpeedrunComSelection selection,bool refresh=false){
            var captured=selection.Copy();string path=SpeedrunComApi.LeaderboardPath(captured);
            return Task.Run(()=>Get(path,TimeSpan.FromSeconds(90),text=>SpeedrunComApi.ParseLeaderboard(text,captured),refresh));
        }
        SpeedrunComResult<T> Get<T>(string path,TimeSpan age,Func<string,T> parse,bool refresh){
            lock(gate){
                DateTime now=utcNow();var old=ReadCache(path);bool usable=old!=null&&old.FetchedUtc<=now.AddSeconds(5)&&old.FetchedUtc>now.AddDays(-30);
                if(usable&&!refresh&&now-old.FetchedUtc<age){try{return Result(old,parse,true,false,"Cached from speedrun.com.");}catch{usable=false;}}
                try{
                    if(now<retryUtc)throw new IOException("speedrun.com asked us to wait before refreshing. Try again after "+retryUtc.ToLocalTime().ToString("t")+".");
                    var response=request(new Uri(SpeedrunComApi.BaseUrl+path));
                    if(response.Status==420||response.Status==429){double seconds;retryUtc=now.AddSeconds(Double.TryParse(response.RetryAfter,NumberStyles.Float,CultureInfo.InvariantCulture,out seconds)&&!Double.IsNaN(seconds)&&seconds>0?Math.Min(3600,seconds):60);throw new IOException("speedrun.com is rate limiting requests. Wait before refreshing.");}
                    if(response.Status!=200)throw new IOException("speedrun.com is unavailable (HTTP "+response.Status+").");
                    var fresh=new SpeedrunComCache{Path=path,Body=response.Body,FetchedUtc=utcNow()};var result=Result(fresh,parse,false,false,"Loaded from speedrun.com.");WriteCache(fresh);return result;
                }catch(Exception error) when(error is IOException||error is WebException||error is InvalidDataException||error is ArgumentException||error is InvalidOperationException){
                    if(usable){try{return Result(old,parse,true,true,error.Message+" Showing saved data; check current rules on speedrun.com.");}catch(Exception e) when(e is IOException||e is InvalidDataException||e is ArgumentException||e is InvalidOperationException){}}
                    throw new IOException(error.Message+" You can still open the official game page and use local timing.",error);
                }
            }
        }
        static SpeedrunComResult<T> Result<T>(SpeedrunComCache row,Func<string,T> parse,bool cached,bool stale,string message){return new SpeedrunComResult<T>{Data=parse(row.Body),Cached=cached,Stale=stale,FetchedUtc=row.FetchedUtc,Message=message};}
        string CachePath(string path){if(String.IsNullOrEmpty(cacheDirectory))return null;using(var sha=SHA256.Create())return Path.Combine(cacheDirectory,BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path))).Replace("-","")+".json");}
        SpeedrunComCache ReadCache(string path){
            SpeedrunComCache value;if(memory.TryGetValue(path,out value))return value;string file=CachePath(path);if(file==null)return null;
            try{if(!File.Exists(file)||new FileInfo(file).Length>5*1024*1024)return null;value=Disk.Load<SpeedrunComCache>(file);if(value==null||value.Path!=path||value.Body==null||value.Body.Length>4*1024*1024)return null;
                value.FetchedUtc=value.FetchedUtc.Kind==DateTimeKind.Local?value.FetchedUtc.ToUniversalTime():DateTime.SpecifyKind(value.FetchedUtc,DateTimeKind.Utc);memory[path]=value;return value;}
            catch(Exception e) when(e is IOException||e is UnauthorizedAccessException){return null;}
        }
        void WriteCache(SpeedrunComCache row){
            memory[row.Path]=row;foreach(var key in memory.OrderByDescending(x=>x.Value.FetchedUtc).Skip(32).Select(x=>x.Key).ToArray())memory.Remove(key);
            string file=CachePath(row.Path);if(file==null)return;
            try{Directory.CreateDirectory(cacheDirectory);Disk.Write(file,row);foreach(var old in new DirectoryInfo(cacheDirectory).GetFiles("*.json").OrderByDescending(x=>x.LastWriteTimeUtc).Skip(32))old.Delete();}
            catch(Exception e) when(e is IOException||e is UnauthorizedAccessException){/* Optional cache failure cannot break reading public data. */}
        }
        static SpeedrunComHttpResponse ReadHttp(Uri uri){
            if(uri.Scheme!="https"||uri.Host!="www.speedrun.com"||!uri.IsDefaultPort||!uri.AbsolutePath.StartsWith("/api/v1/",StringComparison.Ordinal))throw new InvalidDataException("Unsupported speedrun.com API address.");
            var request=(HttpWebRequest)WebRequest.Create(uri);request.Method="GET";request.UserAgent="CheckpointRunlog/1.4 (+https://github.com/MaksymZhadko/checkpoint-runlog)";
            request.Accept="application/json";request.AllowAutoRedirect=false;request.Timeout=15000;request.ReadWriteTimeout=15000;request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            HttpWebResponse response;
            try{response=(HttpWebResponse)request.GetResponse();}catch(WebException error){response=error.Response as HttpWebResponse;if(response==null)throw;}
            using(response){
                var result=new SpeedrunComHttpResponse{Status=(int)response.StatusCode,RetryAfter=response.Headers["Retry-After"]??""};if(result.Status!=200)return result;
                if(response.ContentLength>4*1024*1024)throw new InvalidDataException("The speedrun.com response is too large.");
                using(var stream=response.GetResponseStream())using(var output=new MemoryStream()){
                    var buffer=new byte[8192];int read;while((read=stream.Read(buffer,0,buffer.Length))>0){if(output.Length+read>4*1024*1024)throw new InvalidDataException("The speedrun.com response is too large.");output.Write(buffer,0,read);}result.Body=Encoding.UTF8.GetString(output.ToArray());
                }
                return result;
            }
        }
    }
}
