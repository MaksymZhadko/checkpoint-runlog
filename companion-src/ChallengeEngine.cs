using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CheckpointDesktop {
    public sealed class ChallengeGoal {
        public string id="",label="",kind="manual",target="",scope="during-attempt";
        public long limit;
    }
    public sealed class ChallengeDefinition {
        public string id="",title="",rules="",level="Custom",presetId="";
        public List<ChallengeGoal> goals=new List<ChallengeGoal>();
    }
    public sealed class ChallengeGoalEvidence {
        public string goalId="",result="pending",evidence="none",detail="",checkedUtc="";
        public long observedNumber;
    }
    public sealed class ChallengeAttempt {
        public string id="",definitionId="",appId="",runId="",status="Armed",startedUtc="",finishedUtc="",outcome="",note="";
        public ChallengeDefinition definition;
        public List<ChallengeGoalEvidence> goals=new List<ChallengeGoalEvidence>();
        public List<string> baselineAchievements=new List<string>(),seenEvents=new List<string>();
        public bool baselineKnown;
        public long? realTimeMs;
        public long deathCount;
    }
    public sealed class ChallengeWorkspace {
        public List<ChallengeDefinition> definitions=new List<ChallengeDefinition>();
        public List<ChallengeAttempt> attempts=new List<ChallengeAttempt>();
        public string activeAttemptId="";
    }
    public sealed class ChallengePreset {
        public string id="",title="",description="";
        public string[] appIds=new string[0];
        public ChallengeDefinition definition;
    }
    public sealed class ChallengePresetCatalog {
        public int version=1;
        public string notice="";
        public List<ChallengePreset> presets=new List<ChallengePreset>();
        public static ChallengePresetCatalog Load(string path) {
            var data=Disk.Load<ChallengePresetCatalog>(path)??new ChallengePresetCatalog();
            if(data.presets==null)data.presets=new List<ChallengePreset>();
            data.presets=data.presets.Where(p=>p!=null&&p.appIds!=null&&p.definition!=null&&ChallengeEngine.ValidDefinition(p.definition)).ToList();
            return data;
        }
    }
    public sealed class ChallengeObservation {
        public string appId="",runId="",kind="",target="",eventId="",source="adapter",at="";
        public string[] ids;
    }
    public static class ChallengeEngine {
        public const int MaximumDefinitions=100,MaximumGoals=100,MaximumAttempts=500;
        static readonly string[] Kinds={"manual","checkpoint","achievement","finish","time","deaths"};
        static readonly StringComparer Same=StringComparer.OrdinalIgnoreCase;
        static string Stamp(DateTime now){return now.ToUniversalTime().ToString("o",CultureInfo.InvariantCulture);}
        public static bool IsOpen(ChallengeAttempt a){return a!=null&&(a.status=="Armed"||a.status=="Active"||a.status=="Needs review");}
        public static ChallengeAttempt Current(ChallengeWorkspace w){return w==null||w.attempts==null?null:w.attempts.FirstOrDefault(a=>a!=null&&a.id==w.activeAttemptId);}
        public static bool ValidDefinition(ChallengeDefinition d) {
            if(d==null||String.IsNullOrWhiteSpace(d.id)||d.id.Length>80||String.IsNullOrWhiteSpace(d.title)||d.title.Length>200||
               d.rules==null||d.rules.Length>8000||d.level==null||d.level.Length>100||d.goals==null||d.goals.Count==0||d.goals.Count>MaximumGoals)return false;
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var g in d.goals)if(g==null||g.id==null||!Regex.IsMatch(g.id,@"^[A-Za-z0-9_-]{1,64}$")||!ids.Add(g.id)||
                String.IsNullOrWhiteSpace(g.label)||g.label.Length>500||!Kinds.Contains(g.kind)||g.target==null||g.target.Length>200||
                (g.kind=="checkpoint"||g.kind=="achievement")&&String.IsNullOrWhiteSpace(g.target)||g.limit<0||g.limit>31536000000L||
                g.kind=="time"&&g.limit==0||g.kind=="deaths"&&g.limit>1000000||g.scope!="during-attempt"&&g.scope!="owned")return false;
            return true;
        }
        public static ChallengeDefinition Clone(ChallengeDefinition d) {
            if(!ValidDefinition(d))throw new ArgumentException("A challenge needs a name and valid goals. Time limits are milliseconds; death limits are whole counts.");
            return new ChallengeDefinition{id=d.id,title=d.title.Trim(),rules=d.rules.Trim(),level=d.level.Trim(),presetId=d.presetId??"",
                goals=d.goals.Select(g=>new ChallengeGoal{id=g.id,label=g.label.Trim(),kind=g.kind,target=g.target.Trim(),limit=g.limit,scope=g.scope}).ToList()};
        }
        static bool Short(string s,int maximum=100){return s!=null&&s.Length<=maximum;}
        static bool DateValue(string s){DateTimeOffset value;return Short(s,64)&&DateTimeOffset.TryParse(s,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out value);}
        static bool IdList(List<string> values){return values!=null&&values.Count<=10000&&values.All(s=>Short(s,200)&&!String.IsNullOrWhiteSpace(s));}
        public static bool ValidAttempt(ChallengeAttempt a){
            if(a==null||!Short(a.id)||a.id==""||!Short(a.definitionId,80)||!Short(a.appId)||a.appId==""||!Short(a.runId)||
                !new[]{"Armed","Active","Needs review","Completed","Failed","Cancelled"}.Contains(a.status)||!DateValue(a.startedUtc)||
                !(a.finishedUtc==""||DateValue(a.finishedUtc))||!Short(a.outcome)||!Short(a.note,1000)||!ValidDefinition(a.definition)||
                a.definitionId!=a.definition.id||a.goals==null||a.goals.Count!=a.definition.goals.Count||!IdList(a.baselineAchievements)||!IdList(a.seenEvents)||
                a.realTimeMs.HasValue&&(a.realTimeMs.Value<0||a.realTimeMs.Value>31536000000L)||a.deathCount<0||a.deathCount>10000)return false;
            var ids=new HashSet<string>(a.definition.goals.Select(g=>g.id),StringComparer.Ordinal);
            foreach(var e in a.goals)if(e==null||!ids.Remove(e.goalId)||!new[]{"pending","pass","fail"}.Contains(e.result)||
                !new[]{"none","automatic","manual"}.Contains(e.evidence)||!Short(e.detail,1000)||!(e.checkedUtc==""||DateValue(e.checkedUtc))||
                e.observedNumber<0||e.observedNumber>31536000000L||e.result!="pending"&&(e.evidence=="none"||!DateValue(e.checkedUtc)))return false;
            if(new[]{"Active","Needs review","Completed"}.Contains(a.status)&&String.IsNullOrWhiteSpace(a.runId))return false;
            if(new[]{"Needs review","Completed"}.Contains(a.status)&&(a.outcome!="Completed"||!a.realTimeMs.HasValue||!DateValue(a.finishedUtc)))return false;
            if(a.status=="Completed"&&a.goals.Any(g=>g.result!="pass"))return false;
            if(a.status=="Needs review"&&(!a.goals.Any(g=>g.result=="pending")||a.goals.Any(g=>g.result=="fail")))return false;
            return true;
        }
        public static ChallengeWorkspace Repair(ChallengeWorkspace w){
            if(w==null)return new ChallengeWorkspace();
            w.definitions=(w.definitions??new List<ChallengeDefinition>()).Where(ValidDefinition).GroupBy(d=>d.id,StringComparer.Ordinal).Select(g=>g.First()).Take(MaximumDefinitions).ToList();
            w.attempts=(w.attempts??new List<ChallengeAttempt>()).Where(ValidAttempt).GroupBy(a=>a.id,StringComparer.Ordinal).Select(g=>g.First()).Take(MaximumAttempts).ToList();
            if(!w.attempts.Any(a=>a.id==w.activeAttemptId))w.activeAttemptId="";
            foreach(var a in w.attempts.Where(a=>IsOpen(a)&&a.id!=w.activeAttemptId)){a.status="Cancelled";a.note="Recovered an orphaned attempt from saved preferences.";}
            return w;
        }
        public static ChallengeDefinition AddDefinition(ChallengeWorkspace w,ChallengeDefinition d) {
            var copy=Clone(d);if(w==null)throw new ArgumentNullException("w");
            if(w.definitions==null)w.definitions=new List<ChallengeDefinition>();
            var active=Current(w);if(IsOpen(active)&&active.definitionId==copy.id)throw new InvalidOperationException("Finish or cancel this attempt before changing its rules.");
            int index=w.definitions.FindIndex(x=>x!=null&&x.id==copy.id);
            if(index<0){if(w.definitions.Count>=MaximumDefinitions)throw new InvalidOperationException("This game already has 100 challenge definitions.");w.definitions.Add(copy);}else w.definitions[index]=copy;
            return copy;
        }
        public static ChallengeDefinition DuplicateDefinition(ChallengeWorkspace w,string id) {
            var source=w.definitions.FirstOrDefault(d=>d.id==id);if(source==null)throw new ArgumentException("Challenge not found.");
            var copy=Clone(source);copy.id=Guid.NewGuid().ToString("N");copy.title=(copy.title.Length>192?copy.title.Substring(0,192):copy.title)+" (copy)";return AddDefinition(w,copy);
        }
        public static bool RemoveDefinition(ChallengeWorkspace w,string id) {
            var active=Current(w);if(IsOpen(active)&&active.definitionId==id)throw new InvalidOperationException("Finish or cancel this attempt before deleting its definition.");
            return w!=null&&w.definitions!=null&&w.definitions.RemoveAll(d=>d!=null&&d.id==id)>0;
        }
        public static ChallengeAttempt Arm(ChallengeWorkspace w,string id,string appId,DateTime now) {
            if(w==null||String.IsNullOrWhiteSpace(appId))throw new ArgumentException("Select a game first.");
            if(IsOpen(Current(w)))throw new InvalidOperationException("Finish or cancel the current challenge attempt first.");
            var d=w.definitions==null?null:w.definitions.FirstOrDefault(x=>x!=null&&x.id==id);
            var a=new ChallengeAttempt{id=Guid.NewGuid().ToString("N"),definitionId=id,appId=appId,definition=Clone(d),startedUtc=Stamp(now)};
            a.goals=a.definition.goals.Select(g=>new ChallengeGoalEvidence{goalId=g.id}).ToList();
            if(w.attempts==null)w.attempts=new List<ChallengeAttempt>();w.attempts.Insert(0,a);
            if(w.attempts.Count>MaximumAttempts)w.attempts.RemoveRange(MaximumAttempts,w.attempts.Count-MaximumAttempts);
            w.activeAttemptId=a.id;return a;
        }
        public static bool BindRun(ChallengeWorkspace w,string appId,string runId,DateTime now,IEnumerable<string> baselineAchievements=null) {
            var a=Current(w);if(a==null||a.status!="Armed"||a.appId!=appId||String.IsNullOrWhiteSpace(runId))return false;
            a.runId=runId;a.status="Active";a.startedUtc=Stamp(now);a.baselineKnown=baselineAchievements!=null;
            a.baselineAchievements=CleanIds(baselineAchievements);
            if(a.baselineKnown)ApplyAchievements(a,a.baselineAchievements,now,true);return true;
        }
        static List<string> CleanIds(IEnumerable<string> values){return (values??new string[0]).Where(s=>!String.IsNullOrWhiteSpace(s)&&s.Length<=200).Distinct(Same).Take(10000).ToList();}
        static void Set(ChallengeGoalEvidence e,string result,string evidence,string detail,DateTime now,long count=0) {
            e.result=result;e.evidence=evidence;e.detail=detail;e.checkedUtc=Stamp(now);e.observedNumber=count;
        }
        static void ApplyAchievements(ChallengeAttempt a,IEnumerable<string> ids,DateTime now,bool baselineOnly) {
            var values=new HashSet<string>(ids,Same);
            foreach(var g in a.definition.goals.Where(g=>g.kind=="achievement")) {
                var e=a.goals.First(x=>x.goalId==g.id);if(e.result=="fail"||!values.Contains(g.target))continue;
                if(g.scope=="owned")Set(e,"pass","automatic","Owned achievement confirmed by a fresh Steam snapshot; this is account progress.",now);
                else if(!baselineOnly&&a.baselineKnown&&!a.baselineAchievements.Contains(g.target,Same))
                    Set(e,"pass","automatic","Achievement changed from locked to unlocked after this attempt's baseline.",now);
            }
        }
        public static bool Observe(ChallengeWorkspace w,ChallengeObservation ev,DateTime now) {
            var a=Current(w);DateTimeOffset at,start;
            if(a==null||a.status!="Active"||ev==null||ev.appId!=a.appId||String.IsNullOrEmpty(ev.runId)||ev.runId!=a.runId||
                !DateTimeOffset.TryParse(ev.at,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out at)||
                !DateTimeOffset.TryParse(a.startedUtc,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out start)||
                at<start||at.UtcDateTime>now.ToUniversalTime().AddSeconds(5)||now.ToUniversalTime()-at.UtcDateTime>TimeSpan.FromMinutes(2))return false;
            bool changed=false;
            if(ev.kind=="achievements"&&ev.source=="steam"&&ev.ids!=null) {
                var ids=CleanIds(ev.ids);ApplyAchievements(a,ids,now,!a.baselineKnown);
                if(!a.baselineKnown){a.baselineAchievements=ids;a.baselineKnown=true;}changed=true;
            } else if(ev.kind=="checkpoint"&&(ev.source=="adapter"||ev.source=="save"||ev.source=="manual")) {
                foreach(var g in a.definition.goals.Where(g=>g.kind=="checkpoint"&&Same.Equals(g.target,ev.target))) {
                    var e=a.goals.First(x=>x.goalId==g.id);if(e.result=="pass")continue;
                    Set(e,"pass",ev.source=="manual"?"manual":"automatic","Checkpoint recorded by "+ev.source+" during this attempt.",now);changed=true;
                }
            } else if(ev.kind=="death"&&(ev.source=="adapter"||ev.source=="manual")&&ev.eventId!=null&&Regex.IsMatch(ev.eventId,@"^[A-Za-z0-9_-]{1,64}$")) {
                string key="death:"+ev.eventId;if(a.seenEvents.Contains(key))return false;
                // Once the bounded evidence log is full, require review instead of accepting duplicate count ambiguity.
                if(a.seenEvents.Count>=10000)return false;a.seenEvents.Add(key);a.deathCount++;changed=true;
                foreach(var g in a.definition.goals.Where(g=>g.kind=="deaths")) {
                    var e=a.goals.First(x=>x.goalId==g.id);bool failed=a.deathCount>g.limit;
                    Set(e,failed?"fail":"pending",ev.source=="manual"?"manual":"automatic",
                        failed?"Observed death count exceeded the allowed maximum.":"Observed deaths remain within the limit. Confirm full-run coverage after finishing.",now,a.deathCount);
                }
            }
            Evaluate(a);return changed;
        }
        public static bool ConfirmGoal(ChallengeWorkspace w,string goalId,bool passed,string detail,DateTime now) {
            var a=Current(w);if(a==null||(a.status!="Active"&&a.status!="Needs review"))return false;
            var g=a.definition.goals.FirstOrDefault(x=>x.id==goalId);if(g==null||g.kind=="time"||g.kind=="finish")return false;
            if((g.kind=="manual"||g.kind=="deaths")&&a.status!="Needs review")return false;
            var e=a.goals.First(x=>x.goalId==goalId);if(e.result=="fail")return false;
            if(g.kind=="deaths"&&a.deathCount>g.limit)return false;
            Set(e,passed?"pass":"fail","manual",String.IsNullOrWhiteSpace(detail)?"Confirmed by the runner.":detail.Substring(0,Math.Min(1000,detail.Length)),now,a.deathCount);
            Evaluate(a);return true;
        }
        public static bool WithdrawCheckpoint(ChallengeWorkspace w,string target,DateTime now){
            var a=Current(w);if(a==null||a.status!="Active")return false;bool changed=false;
            foreach(var g in a.definition.goals.Where(g=>g.kind=="checkpoint"&&Same.Equals(g.target,target))){
                var e=a.goals.First(x=>x.goalId==g.id);if(e.result!="pass")continue;
                Set(e,"pending","none","The matching checkpoint was undone; record it again.",now);changed=true;
            }
            return changed;
        }
        public static bool FinishRun(ChallengeWorkspace w,string appId,string runId,string outcome,long realTimeMs,DateTime now) {
            var a=Current(w);if(a==null||String.IsNullOrEmpty(runId)||a.appId!=appId||a.runId!=runId||(a.status!="Active"&&a.status!="Failed")||realTimeMs<0||realTimeMs>31536000000L)return false;
            a.realTimeMs=realTimeMs;a.finishedUtc=Stamp(now);a.outcome=outcome??"";
            foreach(var g in a.definition.goals) {
                var e=a.goals.First(x=>x.goalId==g.id);
                if(g.kind=="finish")Set(e,outcome=="Completed"?"pass":"fail","automatic","Matching timer run ended as "+outcome+"; game completion still follows your chosen finish condition.",now);
                if(g.kind=="time")Set(e,realTimeMs<=g.limit?"pass":"fail","automatic","Continuous real time, including manual pauses, checked against the limit.",now,realTimeMs);
            }
            if(outcome!="Completed") {a.status="Failed";a.note="The linked run ended as "+outcome+".";}
            Evaluate(a);return true;
        }
        public static string Evaluate(ChallengeAttempt a) {
            if(a==null)return "";
            if(a.status=="Cancelled"||a.status=="Failed")return a.status;
            if(a.goals.Any(g=>g.result=="fail")){a.status="Failed";a.note="One or more challenge rules failed.";return a.status;}
            if(a.realTimeMs.HasValue&&a.outcome=="Completed")a.status=a.goals.Count>0&&a.goals.All(g=>g.result=="pass")?"Completed":"Needs review";
            return a.status;
        }
        public static bool Fail(ChallengeWorkspace w,string reason,DateTime now) {
            var a=Current(w);if(!IsOpen(a))return false;a.status="Failed";a.note=String.IsNullOrWhiteSpace(reason)?"Marked failed by the runner.":reason.Substring(0,Math.Min(reason.Length,1000));a.finishedUtc=Stamp(now);return true;
        }
        public static bool Cancel(ChallengeWorkspace w,DateTime now) {
            var a=Current(w);if(!IsOpen(a))return false;a.status="Cancelled";a.note="Attempt cancelled; its evidence remains in history.";a.finishedUtc=Stamp(now);return true;
        }
    }
}
