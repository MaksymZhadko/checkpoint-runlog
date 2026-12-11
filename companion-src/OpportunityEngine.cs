using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CheckpointDesktop {
    public sealed class PlayContext {
        public string appId="",chapter="",zone="",difficulty="",mode="",source="",updatedAt="";
        public string[] completedIds=new string[0];
    }
    internal sealed class OpportunityRule {
        public string name {get;set;}
        public string[] categories {get;set;}
        public string[] aliases {get;set;}
        public string[] chapters {get;set;}
        public string[] zones {get;set;}
        public string[] requires {get;set;}
        public string[] difficulty {get;set;}
        public string[] mode {get;set;}
        public string[] checks {get;set;}
        public string note {get;set;}
        public string warning {get;set;}
        public string source {get;set;}
        public bool partial {get;set;}
        public bool hidden {get;set;}
    }
    internal sealed class OpportunityGame {
        public string name {get;set;}
        public string[] chapters {get;set;}
        public string[] difficulties {get;set;}
        public string[] modes {get;set;}
        public Dictionary<string,string> zoneChapters {get;set;}
        public Dictionary<string,OpportunityRule> achievements {get;set;}
    }
    internal sealed class OpportunityRules {
        public int version {get;set;}
        public Dictionary<string,OpportunityGame> games {get;set;}
        public static OpportunityRules Load(string path){
            try {
                var file=new FileInfo(path);
                if(!file.Exists||file.Length>8*1024*1024)return Empty();
                var rules=new JavaScriptSerializer{MaxJsonLength=8*1024*1024}.Deserialize<OpportunityRules>(File.ReadAllText(path));
                return rules!=null&&rules.version==1&&rules.games!=null?rules:Empty();
            }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is InvalidOperationException){return Empty();}
        }
        public static OpportunityRules Empty(){return new OpportunityRules{version=1,games=new Dictionary<string,OpportunityGame>()};}
    }
    internal sealed class OpportunityCategory {
        public readonly string Id,Label;
        public OpportunityCategory(string id,string label){Id=id;Label=label;}
        public override string ToString(){return Label;}
    }
    internal sealed class OpportunityResult {
        public SteamAchievement Achievement;
        public string Id,Availability,Reason,Warning,Source;
        public string[] Categories;
        public bool Inferred,Partial,Hidden;
    }
    internal static class OpportunityEngine {
        public const int FreshSeconds=120;
        public static readonly OpportunityCategory[] Categories={
            new OpportunityCategory("story","Story & Progression"),
            new OpportunityCategory("challenge","Challenge & Difficulty"),
            new OpportunityCategory("playstyle","Playstyle & Self-Imposed Rules"),
            new OpportunityCategory("exploration","Collectibles & Exploration"),
            new OpportunityCategory("grind","Grind"),
            new OpportunityCategory("quirky","Misc & Quirky"),
            new OpportunityCategory("multiplayer","Multiplayer / Online"),
            new OpportunityCategory("missable","Missable & Timed"),
            new OpportunityCategory("completionist","Completionist")
        };
        public static string Normalize(string value){return Regex.Replace((value??"").Trim().ToLowerInvariant(),@"[^\p{L}\p{Nd}]+"," ").Trim();}
        public static OpportunityGame Game(OpportunityRules rules,string appId){
            OpportunityGame game;
            return rules!=null&&rules.games!=null&&appId!=null&&rules.games.TryGetValue(appId,out game)?game:null;
        }
        public static OpportunityRule Rule(OpportunityGame game,SteamAchievement row){
            if(game==null||game.achievements==null||row==null)return null;
            string id=String.IsNullOrEmpty(row.ApiName)?row.Name:row.ApiName;
            foreach(var pair in game.achievements){
                var value=pair.Value;if(value==null)continue;
                if(String.Equals(pair.Key,id,StringComparison.OrdinalIgnoreCase)||
                   (value.aliases??new string[0]).Any(alias=>String.Equals(alias,id,StringComparison.OrdinalIgnoreCase)))return value;
            }
            return null;
        }
        public static string[] Classify(SteamAchievement row,OpportunityRule rule,out bool inferred){
            var explicitCategories=Categories.Select(c=>c.Id).Where(id=>rule!=null&&(rule.categories??new string[0]).Contains(id)).ToArray();
            if(explicitCategories.Length>0){inferred=false;return explicitCategories;}
            inferred=true;string text=String.Join(" ",row==null?"":row.Name,row==null?"":row.Description).ToLowerInvariant();
            var found=new HashSet<string>();
            Action<string,string> match=(id,pattern)=>{if(Regex.IsMatch(text,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))found.Add(id);};
            match("story",@"\b(?:complete|finish|beat|clear)\b.{0,80}\b(?:chapter|level|campaign|game|quest|mission)\b|\b(?:defeat|rescue|reach|escape|pass)\b");
            match("challenge",@"\b(?:hardcore|difficulty|hardest|nightmare|steel soul|iron mode|b[- ]side|c[- ]sides?|trial|pantheon|boss|defeat|speedrun)\b|without (?:dying|taking.{0,20}damage)|under \d+ (?:hours?|minutes?|seconds?)");
            match("playstyle",@"\b(?:without|pacifist|no[- ]kill|one weapon|single weapon|only|stealthily|unnoticed|speedrun|steel soul|iron mode)\b|under \d+ (?:hours?|minutes?)|with (?:a |the )?(?:crossbow|tikhar|revolver|shotgun|rifle|throwing kniv|flamethrower|pneumatic weapon)|every ranged weapon");
            match("exploration",@"\b(?:collect|find|discover|explore|secret|hidden|diar(?:y|ies)|post ?cards?|stashes?|treasure|map|charms?|mask shards?|vessel fragments?|strawberr(?:y|ies)|cassette|crystal heart|grubs?|lore|upgrades?)\b");
            match("grind",@"\b(?:kill|defeat|win|stun|knock|craft|spend|use|make|earn|farm|exchange|disarm|wipe|collect|acquire|save|open)\b.{0,30}\b\d+\b|\b(?:cumulative|in total|total of|times|currency|coins)\b");
            match("multiplayer",@"\b(?:multiplayer|online|co[- ]op|cooperative|pvp|ranked|teammates?|other players?|friends? in|with (?:a |your )?friend)\b");
            match("missable",@"\b(?:missable|limited[- ]time|time[- ]limited|timed event|point of no return|before leaving|one chance|seasonal event)\b");
            match("completionist",@"(?:earn|unlock|complete|obtain|achieve).{0,35}(?:all (?:other )?achievements|all (?:other )?trophies|100\s*%|112\s*%)|\b(?:platinum|completionist|complete collection)\b");
            if(found.Count==0)found.Add("quirky");
            return Categories.Where(c=>found.Contains(c.Id)).Select(c=>c.Id).ToArray();
        }
        public static string Chapter(PlayContext context,OpportunityGame game){
            if(context==null)return "";
            if(!String.IsNullOrWhiteSpace(context.chapter))return context.chapter;
            if(game!=null&&game.zoneChapters!=null){
                foreach(var pair in game.zoneChapters)if(Normalize(pair.Key)==Normalize(context.zone))return pair.Value;
            }
            return "";
        }
        public static bool ContextFresh(PlayContext context,string appId,DateTime now){
            if(context==null||context.appId!=appId)return false;
            if(context.source=="manual")return true;
            if(context.source!="detected")return false;
            DateTime stamp;
            if(String.IsNullOrEmpty(context.updatedAt)||!context.updatedAt.EndsWith("Z",StringComparison.Ordinal)||
               !DateTime.TryParse(context.updatedAt,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out stamp))return false;
            var age=now.ToUniversalTime()-stamp.ToUniversalTime();
            return age.TotalSeconds>=-5&&age.TotalSeconds<=FreshSeconds;
        }
        static bool Match(string[] choices,string value){return choices!=null&&choices.Any(c=>Normalize(c)==Normalize(value));}
        static bool Has(string[] choices){return choices!=null&&choices.Length>0;}
        static bool Unknown(string value){return String.IsNullOrWhiteSpace(value)||Normalize(value)=="unknown";}
        public static List<OpportunityResult> Evaluate(IEnumerable<SteamAchievement> rows,string appId,PlayContext context,OpportunityRules rules,bool showHidden=false,DateTime? at=null){
            var result=new List<OpportunityResult>();
            var entries=(rows??Enumerable.Empty<SteamAchievement>()).Where(a=>a!=null).ToList();
            var game=Game(rules,appId);string chapter=Chapter(context,game);
            var completed=new HashSet<string>((context==null?new string[0]:context.completedIds??new string[0])
                .Concat(entries.Where(a=>!a.Unknown&&a.Unlocked).Select(a=>String.IsNullOrEmpty(a.ApiName)?a.Name:a.ApiName)),StringComparer.OrdinalIgnoreCase);
            bool fresh=ContextFresh(context,appId,at??DateTime.UtcNow);
            foreach(var row in entries){
                var rule=Rule(game,row);bool inferred;
                var categories=Classify(row,rule,out inferred);
                bool earned=!row.Unknown&&row.Unlocked,hidden=row.Hidden||(rule!=null&&rule.hidden);
                if(hidden&&!showHidden&&!earned)continue;
                var item=new OpportunityResult{Achievement=row,Id=String.IsNullOrEmpty(row.ApiName)?row.Name:row.ApiName,Categories=categories,Inferred=inferred,
                    Hidden=hidden,Partial=rule!=null&&rule.partial,Source=rule==null?"":rule.source??"",Warning=rule==null?"":rule.warning??"",
                    Availability="context-needed",Reason="No current-area rule is available. Check the achievement description."};
                if(earned){item.Availability="completed";item.Reason="Unlocked in the Steam snapshot.";}
                else if(!fresh){item.Reason=context!=null&&context.source=="detected"?"Game context is stale. Confirm your current chapter or wait for a fresh signal.":"Choose your current chapter or area first.";}
                else if(rule!=null&&(Has(rule.chapters)||Has(rule.zones))){
                    bool matches=(!String.IsNullOrWhiteSpace(context.zone)&&Match(rule.zones,context.zone))||(!String.IsNullOrWhiteSpace(chapter)&&Match(rule.chapters,chapter));
                    if(String.IsNullOrWhiteSpace(chapter)&&String.IsNullOrWhiteSpace(context.zone)){item.Reason="Choose your current chapter or area first.";}
                    else if(!matches){item.Availability="later";item.Reason="Different area: "+String.Join(", ",Has(rule.chapters)?rule.chapters:rule.zones)+". Replay access is not verified.";}
                    else if(Has(rule.requires)&&!rule.requires.All(completed.Contains)){
                        item.Availability="needs-check";item.Reason="Confirm prerequisites: "+String.Join(", ",rule.requires.Where(id=>!completed.Contains(id)))+".";
                    }else if((Has(rule.difficulty)&&!Unknown(context.difficulty)&&!Match(rule.difficulty,context.difficulty))||(Has(rule.mode)&&!Unknown(context.mode)&&!Match(rule.mode,context.mode))){
                        item.Availability="later";item.Reason="This needs a different difficulty or game mode.";
                    }else if((Has(rule.difficulty)&&Unknown(context.difficulty))||(Has(rule.mode)&&Unknown(context.mode))){
                        item.Availability="needs-check";item.Reason="Confirm "+(Has(rule.difficulty)&&Unknown(context.difficulty)?"difficulty: "+String.Join(", ",rule.difficulty):"mode: "+String.Join(", ",rule.mode))+".";
                    }else if(Has(rule.checks)){item.Availability="needs-check";item.Reason=String.Join(" ",rule.checks);}
                    else if(row.Unknown){item.Availability="needs-check";item.Reason="This area matches, but your Steam progress is unknown. Check whether it is already unlocked.";}
                    else{item.Availability="available";item.Reason=String.IsNullOrWhiteSpace(rule.note)?"You can pursue this in the selected area; the game still decides the unlock.":rule.note;
                        if(rule.partial)item.Reason+=" This is progress toward a cumulative goal; it does not guarantee completion.";}
                }
                result.Add(item);
            }
            return result;
        }
        public static string CategoryLabel(string id){var category=Categories.FirstOrDefault(c=>c.Id==id);return category==null?id:category.Label;}
    }
}
