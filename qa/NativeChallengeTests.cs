using System;
using System.Collections.Generic;
using System.Linq;

namespace CheckpointDesktop {
    internal static class NativeChallengeTests {
        static int checks;
        static readonly DateTime Now=new DateTime(2026,12,10,18,0,0,DateTimeKind.Utc);
        static void Test(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);checks++;}
        static ChallengeGoal Goal(string id,string kind="manual",string target="",long limit=0,string scope="during-attempt") {
            return new ChallengeGoal{id=id,label=id+" requirement",kind=kind,target=target,limit=limit,scope=scope};
        }
        static ChallengeDefinition Definition(params ChallengeGoal[] goals){return new ChallengeDefinition{id="test",title="Personal challenge",rules="The whole chosen route.",level="Custom",goals=(goals.Length==0?new[]{Goal("finish","finish"),Goal("review")}:goals).ToList()};}
        static ChallengeWorkspace Workspace(ChallengeDefinition definition=null,IEnumerable<string> baseline=null){
            var w=new ChallengeWorkspace();var d=definition??Definition();ChallengeEngine.AddDefinition(w,d);ChallengeEngine.Arm(w,d.id,"504230",Now);ChallengeEngine.BindRun(w,"504230","run-1",Now,baseline);return w;
        }
        static ChallengeGoalEvidence Evidence(ChallengeWorkspace w,string id){return ChallengeEngine.Current(w).goals.First(g=>g.goalId==id);}
        static bool Observe(ChallengeWorkspace w,string kind="checkpoint",string target="C01",string source="adapter",string eventId="",string[] ids=null){
            return ChallengeEngine.Observe(w,new ChallengeObservation{appId="504230",runId="run-1",kind=kind,target=target,source=source,eventId=eventId,ids=ids,at=Now.AddSeconds(1).ToString("o")},Now.AddSeconds(1));
        }
        static bool Finish(ChallengeWorkspace w,long time=1000,string outcome="Completed"){return ChallengeEngine.FinishRun(w,"504230","run-1",outcome,time,Now.AddSeconds(1));}
        static bool Throws(Action action){try{action();return false;}catch(ArgumentException){return true;}catch(InvalidOperationException){return true;}}
        public static int Run(){
            checks=0;
            Test(ChallengeEngine.ValidDefinition(Definition()),"challenge definition accepts explicit valid goals");
            Test(!ChallengeEngine.ValidDefinition(Definition(Goal("x"),Goal("x"))),"challenge rejects duplicate goal IDs");
            Test(!ChallengeEngine.ValidDefinition(Definition(Goal("time","time"))),"challenge time limit must be positive");
            Test(!ChallengeEngine.ValidDefinition(Definition(Goal("chapter","checkpoint"))),"challenge checkpoint needs an exact code or split label");
            Test(!ChallengeEngine.ValidDefinition(new ChallengeDefinition{id="empty",title="Empty"}),"challenge cannot complete with an empty goal list");
            var w=new ChallengeWorkspace();ChallengeEngine.AddDefinition(w,Definition());ChallengeEngine.Arm(w,"test","504230",Now);
            Test(!ChallengeEngine.BindRun(w,"367520","run-1",Now),"challenge cannot bind a different game's run");
            Test(!ChallengeEngine.BindRun(w,"504230","",Now),"challenge cannot bind an empty run ID");
            Test(ChallengeEngine.BindRun(w,"504230","run-1",Now),"challenge binds the exact first run");
            Test(!ChallengeEngine.BindRun(w,"504230","run-2",Now),"challenge cannot silently rebind a later run");
            Test(Throws(()=>ChallengeEngine.Arm(w,"test","504230",Now)),"challenge requires resolving the current attempt before rearming");
            Test(!ChallengeEngine.ConfirmGoal(w,"review",true,"Premature",Now),"full-run manual restrictions cannot be confirmed before the finish");
            Finish(w);Test(ChallengeEngine.Current(w).status=="Needs review","timer finish leaves unobserved rules pending");
            Test(Evidence(w,"finish").evidence=="automatic"&&Evidence(w,"review").result=="pending","automatic timer evidence is separate from manual rule evidence");
            Test(ChallengeEngine.ConfirmGoal(w,"review",true,"Reviewed replay",Now.AddSeconds(2)),"runner can confirm the completed attempt's rules");
            Test(ChallengeEngine.Current(w).status=="Completed"&&Evidence(w,"review").evidence=="manual","all satisfied goals complete a personal challenge with provenance");
            Test(ChallengeEngine.ValidAttempt(ChallengeEngine.Current(w)),"completed native evidence is valid for persistence");

            w=Workspace(Definition(Goal("chapter","checkpoint","C01")));
            var ev=new ChallengeObservation{appId="504230",runId="old-run",kind="checkpoint",target="C01",source="adapter",at=Now.ToString("o")};
            Test(!ChallengeEngine.Observe(w,ev,Now),"stale run ID cannot update challenge progress");ev.runId="run-1";ev.appId="367520";
            Test(!ChallengeEngine.Observe(w,ev,Now),"another game's signal cannot update challenge progress");ev.appId="504230";ev.at=Now.AddTicks(-1).ToString("o");
            Test(!ChallengeEngine.Observe(w,ev,Now),"pre-run telemetry cannot update challenge progress");ev.at=Now.AddSeconds(6).ToString("o");
            Test(!ChallengeEngine.Observe(w,ev,Now),"future telemetry cannot update challenge progress");ev.at=Now.ToString("o");
            Test(!ChallengeEngine.Observe(w,ev,Now.AddSeconds(121)),"old telemetry expires before it can satisfy a goal");
            Test(Observe(w)&&Evidence(w,"chapter").evidence=="automatic","fresh matching checkpoint supplies automatic evidence");
            Test(ChallengeEngine.WithdrawCheckpoint(w,"c01",Now)&&Evidence(w,"chapter").result=="pending","undoing a checkpoint revokes its challenge evidence");
            Test(Observe(w,source:"manual")&&Evidence(w,"chapter").evidence=="manual","manual checkpoints retain manual provenance");

            w=Workspace(Definition(Goal("time","time",limit:1000)));
            Test(!ChallengeEngine.ConfirmGoal(w,"time",true,"Skip limit",Now),"time goals cannot be manually overridden");
            Finish(w,1001);Test(ChallengeEngine.Current(w).status=="Failed"&&Evidence(w,"time").observedNumber==1001,"continuous real time beyond the limit fails the challenge");
            w=Workspace(Definition(Goal("time","time",limit:1000)));Finish(w,1000);
            Test(ChallengeEngine.Current(w).status=="Completed","exactly meeting the time limit succeeds");
            w=Workspace(Definition(Goal("deaths","deaths")));Finish(w);
            Test(ChallengeEngine.Current(w).status=="Needs review"&&Evidence(w,"deaths").result=="pending","no death events do not prove complete no-death coverage");
            Test(ChallengeEngine.ConfirmGoal(w,"deaths",true,"Entire replay reviewed",Now.AddSeconds(2))&&ChallengeEngine.Current(w).status=="Completed","no-death rule can be completed with explicit runner evidence");
            w=Workspace(Definition(Goal("deaths","deaths",limit:1)));
            Test(Observe(w,"death",eventId:"life-1")&&ChallengeEngine.Current(w).deathCount==1,"death event increments the current attempt");
            Test(!Observe(w,"death",eventId:"life-1")&&ChallengeEngine.Current(w).deathCount==1,"duplicate death event never increments twice");
            Test(!Observe(w,"death",eventId:""),"death events require a bounded unique ID");
            Observe(w,"death",eventId:"life-2");Finish(w);
            Test(ChallengeEngine.Current(w).status=="Failed"&&!ChallengeEngine.ConfirmGoal(w,"deaths",true,"Erase failure",Now),"exceeded death limits remain failed after finishing");

            w=Workspace(Definition(Goal("fresh","achievement","OLD"),Goal("owned","achievement","OLD",scope:"owned")),new[]{"OLD"});
            Test(Evidence(w,"owned").result=="pass"&&Evidence(w,"fresh").result=="pending","owned progress is not a fresh achievement unlock");
            Observe(w,"achievements",source:"steam",ids:new[]{"OLD"});Test(Evidence(w,"fresh").result=="pending","repeated Steam snapshots cannot re-earn a baseline achievement");
            w=Workspace(Definition(Goal("old","achievement","OLD"),Goal("new","achievement","NEW")));
            Test(!Observe(w,"achievements",source:"manual",ids:new[]{"OLD"}),"manual achievement data cannot masquerade as fresh Steam evidence");
            Observe(w,"achievements",source:"steam",ids:new[]{"OLD"});Test(Evidence(w,"old").result=="pending","first late Steam snapshot establishes the baseline only");
            Observe(w,"achievements",source:"steam",ids:new[]{"OLD","NEW"});Test(Evidence(w,"new").result=="pass","fresh achievement changes after the baseline count for the attempt");

            w=Workspace(Definition(Goal("finish","finish")));
            Test(!ChallengeEngine.FinishRun(w,"504230","old-run","Completed",1,Now),"wrong run finish cannot complete a challenge");
            Test(!Finish(w,-1),"invalid report duration cannot complete a challenge");
            Finish(w,1000,"Interrupted");Test(ChallengeEngine.Current(w).status=="Failed","process interruption fails the linked challenge");
            w=Workspace();var attempt=ChallengeEngine.Current(w);
            Test(Throws(()=>ChallengeEngine.AddDefinition(w,Definition()))&&Throws(()=>ChallengeEngine.RemoveDefinition(w,"test")),"active challenge rules cannot be edited or deleted");
            var duplicate=ChallengeEngine.DuplicateDefinition(w,"test");Test(duplicate.id!="test"&&w.definitions.Count==2,"duplicating a challenge produces an independently editable definition");
            ChallengeEngine.Cancel(w,Now);ChallengeEngine.RemoveDefinition(w,"test");
            Test(w.attempts.Count==1&&attempt.definition.title=="Personal challenge","deleting a definition preserves attempt snapshots");
            w=Workspace();string old=ChallengeEngine.Current(w).id;ChallengeEngine.Fail(w,"Bad route",Now);ChallengeEngine.Arm(w,"test","504230",Now);
            Test(ChallengeEngine.Current(w).id!=old&&w.attempts[1].status=="Failed"&&ChallengeEngine.Current(w).goals.All(g=>g.result=="pending"),"retry starts clean while retaining the failed attempt");
            var restored=Disk.Json.Deserialize<ChallengeWorkspace>(Disk.Json.Serialize(w));
            Test(ChallengeEngine.Repair(restored).attempts.Count==2,"valid challenge snapshots survive JSON persistence");
            restored.attempts[0].goals[0].goalId="unknown";restored.definitions.Add(new ChallengeDefinition());
            ChallengeEngine.Repair(restored);Test(restored.attempts.Count==1&&restored.definitions.Count==1&&restored.activeAttemptId=="","malformed saved evidence is safely removed during repair");
            return checks;
        }
    }
}
