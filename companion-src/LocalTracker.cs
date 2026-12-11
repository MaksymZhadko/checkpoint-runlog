using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CheckpointDesktop {
    static class LocalTracker {
        static readonly string Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","tracker");
        static readonly string SteamCatalogRoot=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","steam-catalog");
        static volatile string selectedAccount="";
        static volatile Dictionary<string,string> gameNames=new Dictionary<string,string>();
        static volatile byte[] libraryJson=Encoding.UTF8.GetBytes("{\"format\":\"checkpoint.library/1\",\"games\":[]}");
        static volatile byte[] playContextJson=Encoding.UTF8.GetBytes("{\"appId\":\"\",\"chapter\":\"\",\"zone\":\"\",\"source\":\"\",\"updatedAt\":\"\"}");
        public static void SetPlayContext(PlayContext context){
            playContextJson=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(context??new PlayContext()));
        }
        public static void SetLibrary(object library) {
            libraryJson=Encoding.UTF8.GetBytes(new JavaScriptSerializer{MaxJsonLength=16*1024*1024}.Serialize(library));
        }
        public static void SetGames(IEnumerable<SteamGame> games){
            gameNames=games.Where(g=>g!=null&&!String.IsNullOrWhiteSpace(g.Id)).GroupBy(g=>g.Id).ToDictionary(g=>g.Key,g=>g.First().Name);
        }
        public static void SelectSteamAccount(string id){selectedAccount=id??"";}
        static readonly Regex ReportName=new Regex(@"^\d{8}-\d{6}-[0-9a-f-]{36}\.json$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Dictionary<string,string> Types=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {".json","application/json"},{".js","application/javascript"},{".html","text/html"},{".css","text/css"},{".jpg","image/jpeg"},{".svg","image/svg+xml"},{".ttf","font/ttf"},{".txt","text/plain"}
        };
        public static bool Read(string target,bool localHeader,out byte[] bytes,out string mime){
            bytes=null;mime="text/plain";
            try{
                if(target=="/local-games" && localHeader){bytes=libraryJson;mime="application/json";return true;}
                if(target=="/play-context" && localHeader){bytes=playContextJson;mime="application/json";return true;}
                if(target.StartsWith("/achievement-catalog/",StringComparison.Ordinal) && localHeader){
                    string id=target.Substring("/achievement-catalog/".Length);
                    if(!Regex.IsMatch(id,@"^[1-9][0-9]{0,9}$"))return false;
                    string account=selectedAccount;var data=AchievementStore.Load(id,account);
                    if(data.Rows==null||data.Rows.Count==0)return false;
                    var serializer=new JavaScriptSerializer{MaxJsonLength=16*1024*1024};
                    string title; if(!gameNames.TryGetValue(id,out title))title="Steam app "+id;
                    bytes=Encoding.UTF8.GetBytes(serializer.Serialize(CatalogExport.Create(id,title,data.Rows,data.PersonalCheckedUtc,account)));
                    mime="application/json";return true;
                }
                if(target=="/run-reports" && localHeader){
                    var files=Directory.EnumerateFiles(Disk.Reports,"*.json").Select(Path.GetFileName).Where(x=>ReportName.IsMatch(x)).OrderByDescending(x=>x).ToArray();
                    bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(files));mime="application/json";return true;
                }
                if(target.StartsWith("/run-report/")&&localHeader){
                    string name=target.Substring("/run-report/".Length);if(!ReportName.IsMatch(name))return false;
                    var file=new FileInfo(Path.Combine(Disk.Reports,name));
                    if(!file.Exists||file.Length>16*1024*1024||(file.Attributes&FileAttributes.ReparsePoint)!=0)return false;
                    bytes=File.ReadAllBytes(file.FullName);mime="application/json";return true;
                }
                if(!target.StartsWith("/tracker/",StringComparison.Ordinal))return false;
                string rel=target.Substring(9);if(rel=="")rel="index.html";
                if(!Regex.IsMatch(rel,@"^[a-z0-9A-Z/_\-.]+$")||rel.Split('/').Any(x=>x==""||x=="."||x==".."))return false;
                if(!Types.TryGetValue(Path.GetExtension(rel),out mime))return false;
                string baseDir=Root;
                if(rel.StartsWith("steam-catalog/",StringComparison.Ordinal)){
                    rel=rel.Substring("steam-catalog/".Length);
                    if(!Regex.IsMatch(rel,@"^(?:[1-9][0-9]{0,9}\.json|icons/[0-9a-fA-F]{40}\.jpg)$"))return false;
                    baseDir=SteamCatalogRoot;
                }
                if(rel=="app-names.json")baseDir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets");
                if(rel.StartsWith("goal-catalog/",StringComparison.Ordinal)){
                    rel=rel.Substring("goal-catalog/".Length);
                    if(!Regex.IsMatch(rel,@"^(?:index|[1-9][0-9]{0,9})\.json$"))return false;
                    baseDir=AchievementStore.GoalCatalogDir;
                }
                string path=Path.GetFullPath(Path.Combine(baseDir,rel.Replace('/',Path.DirectorySeparatorChar)));
                if(!path.StartsWith(Path.GetFullPath(baseDir)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!File.Exists(path))return false;
                bytes=File.ReadAllBytes(path);return true;
            } catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException){return false;}
        }
    }
}

