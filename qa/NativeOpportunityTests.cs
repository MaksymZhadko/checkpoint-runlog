// Pure opportunity regressions. These tests need no game, Steam account, or UI.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CheckpointDesktop {
    internal static class NativeOpportunityTests {
        static int checks;
        static readonly DateTime Now=new DateTime(2026,12,10,12,0,0,DateTimeKind.Utc);
        static void Test(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);checks++;}
        static SteamAchievement Goal(bool unknown=false){return new SteamAchievement{ApiName="GOAL",Name="A chapter goal",Description="Finish the current chapter.",Unknown=unknown,Unlocked=false};}
        static PlayContext Context(){return new PlayContext{appId="412020",chapter="Moscow",source="manual",updatedAt=Now.ToString("o")};}
        static OpportunityRules Fixture(){
            var rule=new OpportunityRule{name="A chapter goal",categories=new[]{"story","missable"},chapters=new[]{"Moscow"}};
            var game=new OpportunityGame{chapters=new[]{"Moscow","Volga"},zoneChapters=new Dictionary<string,string>{{"Moscow clinic","Moscow"}},
                achievements=new Dictionary<string,OpportunityRule>{{"GOAL",rule}}};
            return new OpportunityRules{version=1,games=new Dictionary<string,OpportunityGame>{{"412020",game}}};
        }
        static OpportunityResult Evaluate(SteamAchievement row,PlayContext context,OpportunityRules rules){return OpportunityEngine.Evaluate(new[]{row},"412020",context,rules,false,Now).Single();}
        public static int Run(){
            checks=0;
            Test(String.Join(",",OpportunityEngine.Categories.Select(c=>c.Id))=="story,challenge,playstyle,exploration,grind,quirky,multiplayer,missable,completionist","all nine achievement categories have stable order");
            bool inferred;var categories=OpportunityEngine.Classify(new SteamAchievement{Name="Win 100 online matches without dying"},null,out inferred);
            Test(inferred&&String.Join(",",categories)=="challenge,playstyle,grind,multiplayer","unknown catalog inference supports multiple categories");
            Test(OpportunityEngine.Classify(new SteamAchievement{Name="A strange surprise"},null,out inferred).SequenceEqual(new[]{"quirky"}),"uncategorized achievements remain browsable");
            var rules=Fixture();var rule=rules.games["412020"].achievements["GOAL"];var context=Context();var row=Goal();
            Test(Evaluate(row,context,rules).Availability=="available","verified locked achievement with a mapped current chapter can be pursued");
            Test(!Evaluate(row,context,rules).Inferred&&Evaluate(row,context,rules).Categories.SequenceEqual(new[]{"story","missable"}),"curated category tags take precedence");
            Test(Evaluate(Goal(true),context,rules).Availability=="needs-check","unknown Steam status never becomes available");
            row.Unlocked=true;Test(Evaluate(row,context,rules).Availability=="completed","unlocked Steam status is completed");row.Unlocked=false;
            context.chapter="Volga";Test(Evaluate(row,context,rules).Availability=="later","another chapter is not a current opportunity");context.chapter="Moscow";
            context.appId="504230";Test(Evaluate(row,context,rules).Availability=="context-needed","context from another game is rejected");context.appId="412020";
            context.source="";Test(Evaluate(row,context,rules).Availability=="context-needed","a chapter without manual or detected evidence is insufficient");
            context.source="detected";context.updatedAt=Now.AddSeconds(-121).ToString("o");
            Test(Evaluate(row,context,rules).Availability=="context-needed","detected context expires after two minutes");
            context.updatedAt=Now.AddSeconds(-119).ToString("o");Test(Evaluate(row,context,rules).Availability=="available","recent detected context remains usable");
            context.updatedAt=Now.AddSeconds(6).ToString("o");Test(Evaluate(row,context,rules).Availability=="context-needed","future timestamps do not create current evidence");
            context.source="manual";context.updatedAt=Now.AddYears(-1).ToString("o");
            Test(Evaluate(row,context,rules).Availability=="available","an explicit manual chapter remains selected until changed");
            context.chapter="";Test(Evaluate(row,context,rules).Availability=="context-needed","empty manual context does not claim another-area availability");
            context.zone="MOSCOW CLINIC";Test(Evaluate(row,context,rules).Availability=="available","known route zones map to their parent chapter");
            context=Context();rule.zones=new[]{"Moscow clinic"};context.zone="Another landmark";
            Test(Evaluate(row,context,rules).Availability=="available","a chapter mapping or a zone mapping can match");rule.zones=null;
            rule.requires=new[]{"C01"};Test(Evaluate(row,context,rules).Availability=="needs-check","unconfirmed prerequisites block ready status");
            context.completedIds=new[]{"c01"};Test(Evaluate(row,context,rules).Availability=="available","explicit completed prerequisites match without case sensitivity");rule.requires=null;
            rule.difficulty=new[]{"Hard"};rule.mode=new[]{"New Game+"};
            Test(Evaluate(row,context,rules).Availability=="needs-check","missing difficulty or mode remains a check");
            context.mode="Normal";Test(Evaluate(row,context,rules).Availability=="later","an explicit mode mismatch takes precedence over unknown difficulty");
            context.mode="New Game+";context.difficulty="unknown";Test(Evaluate(row,context,rules).Availability=="needs-check","literal unknown difficulty is not a confirmed choice");
            context.difficulty="Hard";Test(Evaluate(row,context,rules).Availability=="available","all explicit mode and difficulty constraints must match");
            rule.checks=new[]{"Confirm that no enemies were attacked earlier in this chapter."};
            Test(Evaluate(row,context,rules).Availability=="needs-check","unobserved run history cannot be inferred from current context");rule.checks=null;
            rule.partial=true;var partial=Evaluate(row,context,rules);Test(partial.Partial&&partial.Reason.Contains("cumulative"),"cumulative opportunities describe progress rather than a guaranteed unlock");
            rule.hidden=true;Test(OpportunityEngine.Evaluate(new[]{row},"412020",context,rules,false,Now).Count==0,"hidden locked achievements are excluded by default");
            Test(OpportunityEngine.Evaluate(new[]{row},"412020",context,rules,true,Now).Single().Hidden,"spoiler opt-in allows hidden achievement options");
            rule.hidden=false;row.Hidden=true;Test(OpportunityEngine.Evaluate(new[]{row},"412020",context,rules,false,Now).Count==0,"Steam's hidden field also protects unmapped spoilers");row.Hidden=false;
            rule.aliases=new[]{"legacy-goal"};row.ApiName="LEGACY-GOAL";
            Test(Evaluate(row,context,rules).Availability=="available","reviewed API aliases are case insensitive");
            row.ApiName="different-api";Test(Evaluate(row,context,rules).Availability=="context-needed","identical display names do not borrow another official API rule");
            row=Goal();Test(Evaluate(row,context,OpportunityRules.Empty()).Availability=="context-needed","an unmapped game never infers now from categories alone");
            return checks;
        }
    }
}
