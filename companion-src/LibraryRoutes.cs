using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Xml;

namespace CheckpointDesktop {
    public sealed class SteamLibraryEntry {
        public string appId {get;set;}
        public string name {get;set;}
    }

    public sealed class SteamLibraryFile {
        public string format {get;set;}
        public List<SteamLibraryEntry> games {get;set;}
    }

    internal static class LocalGameLibrary {
        const int MaxBytes=16*1024*1024, MaxGames=50000;
        public static string StorePath {get{return Path.Combine(Disk.Root,"library-v1.json");}}

        static readonly Lazy<Dictionary<string,string>> PublicNames=new Lazy<Dictionary<string,string>>(()=>{
            string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","app-names.json");
            try{
                var file=new FileInfo(path);
                if(file.Exists&&file.Length<=64*1024*1024)return new JavaScriptSerializer{MaxJsonLength=64*1024*1024}.Deserialize<Dictionary<string,string>>(File.ReadAllText(path))??new Dictionary<string,string>();
            }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is InvalidOperationException){}
            return new Dictionary<string,string>();
        });
        internal static SteamLibraryEntry Entry(string id,string name) {
            uint n;
            if(!UInt32.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out n) || n==0 ||
                id!=n.ToString(CultureInfo.InvariantCulture))throw new InvalidDataException("Each game needs a numeric Steam AppID.");
            if(String.IsNullOrWhiteSpace(name)&&(!PublicNames.Value.TryGetValue(id,out name)||String.IsNullOrWhiteSpace(name)))name="Steam app "+id;
            name=new string(name.Trim().Select(c=>Char.IsControl(c)?' ':c).ToArray());
            return new SteamLibraryEntry {appId=id,name=name.Length<=512?name:name.Substring(0,512)};
        }
        internal static SteamLibraryFile Merge(params IEnumerable<SteamLibraryEntry>[] sources) {
            var merged=new Dictionary<string,SteamLibraryEntry>(StringComparer.Ordinal);
            foreach(var source in sources)foreach(var game in source)merged[game.appId]=game;
            if(merged.Count>MaxGames)throw new InvalidDataException("The library exceeds 50,000 games.");
            return new SteamLibraryFile{format="checkpoint.library/1",games=merged.Values.OrderBy(x=>x.name,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.appId,StringComparer.Ordinal).ToList()};
        }
        internal static SteamLibraryFile Read(string path) {
            var f=new FileInfo(path);
            if(f.Length>MaxBytes)throw new InvalidDataException("The library file exceeds 16 MiB.");
            var entries=new List<SteamLibraryEntry>();
            if(f.Extension.Equals(".xml",StringComparison.OrdinalIgnoreCase)) {
                var doc=new XmlDocument{XmlResolver=null};
                using(var reader=XmlReader.Create(path,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxBytes}))doc.Load(reader);
                if(doc.SelectSingleNode("/gamesList/games")==null)throw new InvalidDataException("Choose a Steam Community games XML export.");
                foreach(XmlNode node in doc.SelectNodes("/gamesList/games/game"))entries.Add(Entry(node["appID"]?.InnerText,node["name"]?.InnerText));
            } else if(f.Extension.Equals(".csv",StringComparison.OrdinalIgnoreCase)) {
                using(var reader=File.OpenText(path)) {
                    var header=Fields(reader.ReadLine()??"").Select(x=>x.Trim().ToLowerInvariant()).ToList();
                    int id=header.FindIndex(h=>h=="appid"||h=="app_id"),name=header.FindIndex(h=>h=="name"||h=="game"||h=="title");
                    if(id<0||name<0)throw new InvalidDataException("CSV headers must include AppID and Name (or Title).");
                    string line;
                    while((line=reader.ReadLine())!=null){
                        if(String.IsNullOrWhiteSpace(line))continue;
                        var fields=Fields(line);
                        if(Math.Max(id,name)>=fields.Count)throw new InvalidDataException("Incomplete CSV row.");
                        entries.Add(Entry(fields[id].Trim(),fields[name]));
                    }
                }
            } else {
                return ParseJson(File.ReadAllText(path));
            }
            return Merge(entries);
        }
        internal static SteamLibraryFile FetchOwned(string id,string key) {
            var url="https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/?steamid="+Uri.EscapeDataString(id)+"&include_appinfo=1&include_played_free_games=1";
            var req=(HttpWebRequest)WebRequest.Create(url);req.Headers["X-WebAPI-Key"]=key;
            req.Timeout=20000;req.ReadWriteTimeout=20000;req.AllowAutoRedirect=false;req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            using(var resp=(HttpWebResponse)req.GetResponse())using(var stream=resp.GetResponseStream())using(var output=new MemoryStream()){
                if(resp.StatusCode!=HttpStatusCode.OK||resp.ContentLength>MaxBytes)throw new InvalidDataException();
                int read;var buffer=new byte[16384];
                while((read=stream.Read(buffer,0,buffer.Length))>0){if(output.Length+read>MaxBytes)throw new InvalidDataException();output.Write(buffer,0,read);}
                return ParseJson(Encoding.UTF8.GetString(output.ToArray()),true);
            }
        }
        internal static SteamLibraryFile ParseJson(string text,bool requireSteamCount=false){
                var entries=new List<SteamLibraryEntry>();
                var json=new JavaScriptSerializer{MaxJsonLength=MaxBytes};
                object value=json.DeserializeObject(text);
                int expected=-1;
                var root=value as Dictionary<string,object>;
                if(root!=null) {
                    object response,format,items,owned;
                    if(!requireSteamCount && root.TryGetValue("rgOwnedApps",out owned)){
                        var ids=owned as object[];
                        if(ids==null||ids.Length>MaxGames)throw new InvalidDataException("Invalid Steam Store owned-games list.");
                        foreach(object n in ids){
                            entries.Add(Entry(Convert.ToString(n,CultureInfo.InvariantCulture),null));
                        }
                        return Merge(entries);
                    }
                    if(root.TryGetValue("format",out format)&&Convert.ToString(format)!="checkpoint.library/1")throw new InvalidDataException("Unsupported library format.");
                    // Saved Valve exports need the same completeness check as live API responses.
                    if(root.TryGetValue("response",out response)){
                        root=response as Dictionary<string,object>;
                        requireSteamCount=true;
                    }
                    if(requireSteamCount){
                        object count;
                        if(root==null||!root.TryGetValue("game_count",out count)||!(count is int)||(int)count<0||(int)count>MaxGames)throw new InvalidDataException("Missing or invalid Steam library size.");
                        expected=(int)count;
                        if(expected==0&&!root.ContainsKey("games"))return Merge(entries);
                    }
                    if(root==null||!root.TryGetValue("games",out items))throw new InvalidDataException("This JSON has no games array.");
                    value=items;
                }
                var rows=value as object[];
                if(rows==null||rows.Length>MaxGames)throw new InvalidDataException("Choose a library JSON containing a games array.");
                if(requireSteamCount&&(expected<0||expected!=rows.Length))throw new InvalidDataException("Incomplete Steam library.");
                foreach(var raw in rows){
                    var row=raw as Dictionary<string,object>;object id,name;
                    if(row==null || (!row.TryGetValue("appId",out id)&&!row.TryGetValue("appid",out id)))
                        throw new InvalidDataException("A library entry is missing its AppID.");
                    row.TryGetValue("name",out name);
                    if(name!=null&&!(name is string))throw new InvalidDataException("Invalid game title.");
                    entries.Add(Entry(Convert.ToString(id,CultureInfo.InvariantCulture),(string)name));
                }
                return Merge(entries);
        }
        static List<string> Fields(string line) {
            var fields=new List<string>();var value=new StringBuilder();bool quoted=false;
            for(int i=0;i<line.Length;i++){
                char c=line[i];
                if(c=='"'){
                    if(quoted&&i+1<line.Length&&line[i+1]=='"'){value.Append('"');i++;}
                    else quoted=!quoted;
                }else if(c==','&&!quoted){fields.Add(value.ToString());value.Clear();}
                else value.Append(c);
            }
            if(quoted)throw new InvalidDataException("Unclosed CSV quote.");
            fields.Add(value.ToString());return fields;
        }
    }

    internal sealed class CatalogGoal {
        public RouteFlag Flag;
        public string Status;
        public bool Earned;
        internal static List<CatalogGoal> Create(string appId,IEnumerable<SteamAchievement> rows) {
            var result=new List<CatalogGoal>();
            using(var hash=SHA256.Create())foreach(var row in rows) {
                string id=String.IsNullOrWhiteSpace(row.ApiName)?row.Name:row.ApiName;
                if(String.IsNullOrWhiteSpace(id))continue;
                byte[] digest=hash.ComputeHash(Encoding.UTF8.GetBytes(appId+"|"+id));
                string code="A"+BitConverter.ToString(digest,0,6).Replace("-","");
                string title=String.IsNullOrWhiteSpace(row.Name)?id:row.Name;
                result.Add(new CatalogGoal{
                    Flag=new RouteFlag{Code=code,Title=title,Zone="",Achievement=title,Requires=new string[0],
                        Hint=String.IsNullOrWhiteSpace(row.Description)?"Steam lists no public description for this goal.":row.Description,
                        Source="https://steamcommunity.com/stats/"+appId+"/achievements/"},
                    Status=row.Unknown?"Steam unknown":row.Unlocked?"Steam unlocked":"Steam locked",Earned=!row.Unknown&&row.Unlocked});
            }
            return result.OrderBy(x=>x.Flag.Title,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Flag.Code,StringComparer.Ordinal).ToList();
        }
        internal static bool IsCode(string value) {
            return value!=null&&value.Length==13&&value[0]=='A'&&value.Skip(1).All(c=>(c>='0'&&c<='9')||(c>='A'&&c<='F'));
        }
    }
}
