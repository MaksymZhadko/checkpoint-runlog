using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace CheckpointDesktop {
    internal static class NativeTimingTests {
        static int checks;
        static void Test(bool condition,string name) { if(!condition)throw new Exception(name);checks++;Console.WriteLine("PASS "+name); }
        static void Invalid(System.Action action,string name) { try{action();}catch(InvalidDataException){Test(true,name);return;}throw new Exception(name); }
        static SpeedrunSettings Setup(string method="Real time") { return new SpeedrunSettings{Method=method,Splits=new List<string>{"First","Finish"}}; }
        static RunReport Report(long first,long final,string method="Real time",string category="Any%",string source="Manual") {
            long now=0;var clock=new SpeedrunTimer(()=>now);clock.Begin(Setup(method));
            now=first;if(method=="Game time")clock.ObserveGameTime(first);clock.Split();
            now=final;if(method=="Game time")clock.ObserveGameTime(final);clock.Finish();
            var evidence=clock.Snapshot(source);
            return new RunReport{appId="504230",game="Celeste",category=category,startSource=source,outcome="Completed",durationMs=evidence.TimedMs??evidence.RealTimeMs,timing=evidence};
        }
        static void Timing() {
            long now=100;var clock=new SpeedrunTimer(()=>now);clock.Begin(Setup());
            now=1100;clock.Stop();clock.Stop();now=3100;
            Test(clock.RealTimeMilliseconds==3000&&clock.ActiveTimeMilliseconds==1000&&!clock.IsRunning,"RTA keeps running during a manual practice pause");
            clock.Start();now=4100;clock.Split();now=5100;clock.Finish();var snapshot=clock.Snapshot("Manual");
            Test(snapshot.RealTimeMs==5000&&snapshot.ActiveTimeMs==3000&&snapshot.ManualPauseMs==2000&&snapshot.ManualPauses==1,"pause accounting and repeat-pause protection preserve both clocks");
            Test(snapshot.Practice&&snapshot.CompleteRoute&&snapshot.Splits.Count==2,"manual pauses are explicit practice evidence and Finish records the final checkpoint");
            now=9100;Test(clock.RealTimeMilliseconds==5000&&!clock.IsRunning,"finished timer is frozen");
            clock.Reset();Test(clock.ElapsedMilliseconds==0&&clock.Splits.Count==0&&!clock.IsActive,"reset clears timer and splits");
            clock.Begin(Setup());now=10100;Test(clock.RealTimeMilliseconds==1000,"new attempt starts with zero elapsed");
            now=9600;Test(clock.RealTimeMilliseconds==1000,"a backwards clock input cannot decrease elapsed time");
            now=11100;Test(clock.RealTimeMilliseconds==2000,"a monotonic clock resumes after an input rollback");
            var changed=Setup();clock.Begin(changed);changed.Splits[0]="Changed";
            Test(clock.NextSplit=="First","editing persisted setup cannot mutate an active route");
            Test(clock.Split("Finish","Adapter")==null&&clock.Splits.Count==0,"out-of-order automatic split is ignored");
            now=12100;Test(clock.Split("First","Adapter")!=null,"expected adapter checkpoint records a split");
            Test(clock.Split("First","Adapter")==null&&clock.Splits.Count==1,"duplicate adapter checkpoint cannot advance the route twice");
            Test(clock.Undo()&&clock.Split("First","Adapter")==null,"undo does not rearm a consumed adapter event");
            Test(clock.Split()!=null,"manual split can correct an undone automatic split");
            now=13100;clock.Split();now=15100;clock.Finish();
            Test(clock.RealTimeMilliseconds==2000,"saving after the final configured split retains its finish timestamp");
            clock.Begin(Setup());now=16100;clock.Split();now=17100;clock.Split();now=19100;clock.Finish(false);
            Test(clock.RealTimeMilliseconds==4000,"an interrupted attempt retains the actual interruption time");
            clock.Begin(Setup());now=20100;clock.Skip();now=21100;var afterSkip=clock.Split();clock.Finish();
            Test(afterSkip.SegmentMs==null&&!clock.Snapshot("Manual").CompleteRoute,"skipping a checkpoint cannot invent a gold segment or complete route");
            clock.Begin(Setup());clock.Stop();Test(clock.Split()==null,"adapter/manual splits cannot advance a paused attempt");
            clock.Begin(new SpeedrunSettings{Method="Active time"});now=22100;clock.Stop();now=24100;clock.Start();now=25100;clock.Finish();
            Test(clock.ElapsedMilliseconds==2000&&clock.Snapshot("Manual").Practice&&clock.RealTimeMilliseconds==4000,"active timing is explicitly practice and keeps real elapsed evidence");
            Invalid(()=>new SpeedrunSettings{Method="Guessed game time"}.Validate(),"unsupported timing methods are rejected");
            Invalid(()=>new SpeedrunSettings{Splits=new List<string>{"First","first"}}.Validate(),"duplicate split labels are rejected to make auto splits unambiguous");
            Invalid(()=>new SpeedrunSettings{Splits=new List<string>{"Bad|split"}}.Validate(),"adapter separators cannot be embedded in split names");
            Invalid(()=>new SpeedrunSettings{Splits=Enumerable.Range(0,201).Select(i=>"S"+i).ToList()}.Validate(),"routes are bounded to 200 checkpoints");
        }
        static void AdapterTimes() {
            long now=0;var clock=new SpeedrunTimer(()=>now);clock.Begin(Setup("Game time"));
            Test(!clock.TimedMilliseconds.HasValue&&!clock.GameTimeFresh,"game time stays unavailable without adapter evidence");
            now=1000;Test(clock.ObserveGameTime(700)&&clock.ElapsedMilliseconds==700,"explicit game-time samples drive game timing");
            Test(!clock.ObserveGameTime(699)&&!clock.ObserveGameTime(-1)&&!clock.ObserveGameTime(TimingEvents.MaxDurationMs+1),"game-time rollback, negative and oversized samples are ignored");
            now=4001;Test(!clock.GameTimeFresh&&!clock.TimedMilliseconds.HasValue&&clock.GameTimeMilliseconds==700,"stale game time is preserved as evidence but not displayed as current timing");
            Test(clock.ObserveGameTime(700)&&clock.GameTimeFresh,"an unchanged game-time heartbeat refreshes paused in-game time");
            clock.Split();now=5000;clock.ObserveGameTime(1500);clock.Finish();
            Test(clock.Snapshot("Adapter start").TimedMs==1500&&clock.Snapshot("Adapter start").RealTimeMs==5000,"completed reports retain separate RTA and adapter game time");
            clock.Begin(Setup("Game time"));now=9001;clock.Finish(false);var missing=clock.Snapshot("Manual");
            Test(!missing.TimingAvailable&&!missing.TimedMs.HasValue&&missing.Notes.Any(n=>n.Contains("fallback")),"missing game time produces labelled RTA fallback evidence");
            clock.Begin(new SpeedrunSettings());now=10001;clock.ObserveLoad(true);now=11001;clock.ObserveLoad(true);now=12001;clock.ObserveLoad(false);clock.ObserveLoad(false);clock.Finish();
            Test(clock.Snapshot("Manual").ObservedLoadMs==2000&&clock.RealTimeMilliseconds==3000,"loading transitions deduplicate without modifying RTA");
            Test(!clock.GameTimeMilliseconds.HasValue,"observed loading never fabricates game time");
            clock.Begin(Setup("Game time"));now=13001;clock.Split();now=14001;clock.ObserveGameTime(900);clock.Finish();
            var legacy=clock.LegacySplits();var fallback=clock.Snapshot("Manual");
            Test(fallback.UsesRealTimeFallback&&fallback.DurationMethod=="Real time"&&clock.ReportMilliseconds==2000&&legacy[0].elapsed==1000&&legacy[1].elapsed==2000&&legacy[1].segment==1000,
                "one missing game-time split switches the entire legacy report to consistent RTA");
            clock.Begin(Setup());now=15001;clock.Skip();now=16001;clock.Finish();legacy=clock.LegacySplits();
            Test(legacy[0].elapsed==1000&&legacy[0].segment==1000&&legacy[1].elapsed==2000&&legacy[1].segment==1000,
                "legacy skipped splits retain monotonic elapsed and correct deltas without changing detailed skip evidence");
        }
        static void ComparisonsAndExport() {
            var first=Report(3000,7000);var second=Report(4000,6000);var settings=Setup();
            var comparison=SpeedrunComparison.Build(new[]{first,second},"504230","Any%",settings,"Manual");
            Test(comparison.PersonalBest==second&&comparison.MatchingRuns==2,"PB chooses the fastest complete matching attempt");
            Test(comparison.SumOfBestMs==5000&&comparison.BestSegments.SequenceEqual(new long?[]{3000,2000}),"sum of best combines valid individual segments across matching runs");
            Test(comparison.SplitDelta(0,3500)==-500&&comparison.SplitDelta(1,6500)==500,"split comparisons retain ahead and behind signs");
            var mixed=new List<RunReport>{first,Report(10,20,"Game time"),Report(10,20,category:"100%"),Report(10,20,source:"Game launch detected")};
            var otherGame=Report(10,20);otherGame.appId="999";mixed.Add(otherGame);
            var practice=Report(10,20);practice.timing.Practice=true;mixed.Add(practice);
            var missing=Report(10,20);missing.timing.TimingAvailable=false;mixed.Add(missing);
            var incomplete=Report(10,20);incomplete.timing.CompleteRoute=false;mixed.Add(incomplete);
            var route=Report(10,20);route.timing.SplitPlan[0]="Other";mixed.Add(route);
            var board=Report(10,20);board.timing.CommunityKey="another category variable";mixed.Add(board);
            var badSegment=Report(10,20);badSegment.timing.Splits[1].SegmentMs=1;mixed.Add(badSegment);
            var skipped=Report(10,20);skipped.timing.Splits[0].Skipped=true;mixed.Add(skipped);
            var reset=Report(10,20);reset.outcome="Reset";mixed.Add(reset);
            Test(SpeedrunComparison.Build(mixed,"504230","Any%",settings,"Manual").MatchingRuns==1,"comparison identity isolates games, categories, timing, start source, route and board variables and rejects invalid evidence");
            first.game="Cats & <Foxes>";first.category="100% <no deaths>";
            string xml=LiveSplitExport.Create(first);var doc=new XmlDocument();doc.LoadXml(xml);
            Test(doc.SelectSingleNode("/Run/GameName").InnerText==first.game&&doc.SelectNodes("/Run/Segments/Segment").Count==2,"LiveSplit XML escapes names and preserves ordered checkpoints");
            Test(doc.SelectSingleNode("/Run/AttemptHistory/Attempt/RealTime").InnerText=="00:00:07"&&doc.SelectSingleNode("/Run/Segments/Segment[1]/SplitTimes/SplitTime/RealTime").InnerText=="00:00:03","LiveSplit export keeps true RTA and cumulative split times");
            Test(doc.SelectNodes("//GameTime").Count==0,"LiveSplit export does not manufacture absent game time");
            var game=Report(2000,5000,"Game time");doc.LoadXml(LiveSplitExport.Create(game));
            Test(doc.SelectSingleNode("/Run/AttemptHistory/Attempt/GameTime").InnerText=="00:00:05","LiveSplit export includes fresh adapter game time");
            var old=new RunReport{durationMs=1000};Invalid(()=>LiveSplitExport.Create(old),"legacy reports without timing evidence cannot be mislabelled as detailed LiveSplit runs");
        }
        static void LoadRemoval() {
            long now=0;var clock=new SpeedrunTimer(()=>now);var setup=Setup("Real time without loads");clock.Begin(setup);
            now=1000;clock.ObserveLoad(true);now=2000;clock.ObserveLoad(false);
            Test(!clock.LoadRemovedMilliseconds.HasValue&&clock.UsesRealTimeFallback,"occasional loading transitions cannot establish load-removed timing");
            now=0;clock=new SpeedrunTimer(()=>now);clock.Begin(setup,false);
            now=1000;clock.ObserveLoadState(true);now=2000;clock.ObserveLoadState(true);now=2500;clock.Split();
            Test(clock.LoadRemovedMilliseconds==1000&&clock.Splits[0].LoadRemovedMs==1000&&clock.Splits[0].RealTimeMs==2500,"fresh loading heartbeats freeze load-removed time while preserving RTA");
            now=3000;clock.ObserveLoadState(false);now=4000;clock.ObserveLoadState(false);clock.Finish();var evidence=clock.Snapshot("Adapter start");
            Test(evidence.LoadRemovedMs==2000&&evidence.RealTimeMs==4000&&evidence.LoadCoverageComplete&&evidence.LoadStateFresh&&evidence.TimingAvailable,"full load coverage produces a distinct load-removed timing method");
            Test(!evidence.GameTimeMs.HasValue&&evidence.DurationMethod=="Real time without loads"&&clock.LegacySplits()[1].elapsed==2000,"load removal never fills the adapter game-time field");
            var complete=new RunReport{appId="504230",game="Celeste",category="Any%",outcome="Completed",durationMs=2000,timing=evidence};
            Test(SpeedrunComparison.Build(new[]{complete},"504230","Any%",setup,"Adapter start").PersonalBest==complete,"valid load-removed attempts can set their own scoped PB");
            clock.Begin(new SpeedrunSettings{Method="Real time without loads"},false);now=5000;clock.Stop();now=6000;clock.ObserveLoadState(false);now=7000;clock.Start();now=8000;clock.ObserveLoadState(false);clock.Finish();
            Test(clock.LoadRemovedMilliseconds==4000&&clock.ActiveTimeMilliseconds==2000,"manual pauses do not remove time from RTA without loads");
            clock.Begin(setup,false);now=11001;clock.ObserveLoadState(false);now=12000;clock.ObserveLoadState(false);
            Test(clock.LoadStateFresh&&clock.LoadCoverageLost&&!clock.LoadRemovedMilliseconds.HasValue,"a heartbeat gap permanently invalidates coverage even after telemetry recovers");
            clock.Finish(false);var gap=clock.Snapshot("Adapter start");
            Test(gap.UsesRealTimeFallback&&!gap.TimingAvailable&&!gap.LoadCoverageComplete&&clock.ReportMilliseconds==4000,"incomplete coverage saves a labelled RTA fallback");
            var damaged=new RunReport{appId="504230",category="Any%",outcome="Completed",timing=gap};
            Test(SpeedrunComparison.Build(new[]{damaged},"504230","Any%",setup,"Adapter start").PersonalBest==null,"coverage gaps cannot create load-removed personal bests");
            clock.Begin(new SpeedrunSettings{Method="Real time without loads"});now=14000;clock.ObserveLoadState(true);now=15000;clock.ObserveLoadState(false);now=16000;clock.Finish();
            Test(clock.LoadRemovedMilliseconds==3000&&clock.Snapshot("Manual").InitialLoadSampleDelayMs==2000,"startup grace keeps every unobserved initial millisecond in RTA");
            clock.Begin(new SpeedrunSettings{Method="Real time without loads"});now=19001;clock.ObserveLoadState(false);
            Test(!clock.LoadRemovedMilliseconds.HasValue&&clock.LoadCoverageLost,"an initial load-state sample arriving after the three-second grace cannot establish coverage");
            now=20000;clock.Begin(setup,false,2900);now=20100;
            Test(clock.LoadRemovedMilliseconds==100,"a buffered pre-start state keeps its actual heartbeat age");
            now=20101;Test(!clock.LoadRemovedMilliseconds.HasValue,"pre-start buffering cannot extend heartbeat freshness beyond three seconds");
            clock.Begin(setup,false,3001);Test(!clock.LoadRemovedMilliseconds.HasValue,"a stale pre-start load state is rejected");
            now=22000;clock.Begin(setup,false);now=23000;clock.ObserveLoadState(false);clock.Split();now=24000;clock.ObserveLoadState(false);clock.Split();now=28000;
            Test(!clock.LoadRemovedMilliseconds.HasValue,"live telemetry expires while waiting to save a finished split route");
            clock.Finish();Test(clock.LoadRemovedMilliseconds==2000&&clock.Snapshot("Manual").LoadCoverageComplete,"saving later preserves valid coverage at the recorded final split");
            now=30000;clock.Begin(setup,false);now=31000;clock.ObserveGameTime(800);clock.ObserveLoadState(true);now=32000;clock.ObserveGameTime(850);clock.ObserveLoadState(false);clock.Split();now=33000;clock.ObserveGameTime(1800);clock.ObserveLoadState(false);clock.Finish();
            var both=new RunReport{appId="504230",game="Celeste",category="Any%",outcome="Completed",durationMs=2000,timing=clock.Snapshot("Manual")};
            var xml=new XmlDocument();xml.LoadXml(LiveSplitExport.Create(both));
            Test(xml.SelectSingleNode("/Run/AttemptHistory/Attempt/RealTime").InnerText=="00:00:03"&&xml.SelectSingleNode("/Run/AttemptHistory/Attempt/GameTime").InnerText=="00:00:01.8000000"&&
                xml.SelectSingleNode("/Run/Metadata/CustomVariables/Variable[@name='Checkpoint load-removed time']").InnerText=="00:00:02","LiveSplit keeps RTA, explicit game time and load-removed metadata distinct");
            clock.Begin(setup);now=34000;clock.Split();clock.ObserveLoadState(false);now=35000;clock.ObserveLoadState(false);clock.Finish();
            Test(clock.UsesRealTimeFallback&&!clock.Snapshot("Manual").TimingAvailable&&clock.LegacySplits()[0].elapsed==1000&&clock.LegacySplits()[1].elapsed==2000,
                "a missing split load sample keeps the entire legacy report on RTA");
        }
        static void SplitHud() {
            long now=0;var clock=new SpeedrunTimer(()=>now);clock.Begin(Setup());
            var comparison=SpeedrunComparison.Build(new[]{Report(4000,6000)},"504230","Any%",Setup(),"Manual");
            var first=TimingHudSummary.Build(clock,comparison);
            Test(first!=null&&first.Code=="S1/2"&&first.Title=="Next: First"&&first.Hint.Contains("0/2 splits"),"split HUD starts with the next configured checkpoint and count");
            now=3500;clock.Split();var next=TimingHudSummary.Build(clock,comparison);
            Test(next.Code=="S2/2"&&next.Title=="Next: Finish"&&next.Hint.Contains("PB −00:00:00.50"),"split HUD displays the next checkpoint and signed last-split PB delta");
            clock.Settings.ShowSplitInHud=false;Test(TimingHudSummary.Build(clock,comparison)==null&&!clock.Settings.Copy().ShowSplitInHud,"turning split HUD off preserves achievement focus and the saved setting");
            clock.Settings.ShowSplitInHud=true;clock.Finish();Test(TimingHudSummary.Build(clock,comparison)==null,"split HUD restores achievement focus when the attempt ends");
            clock.Begin(new SpeedrunSettings());Test(TimingHudSummary.Build(clock,comparison)==null,"a free timer leaves the pinned achievement HUD intact");
        }
        static void Parser() {
            string dir=Path.Combine(Path.GetTempPath(),"checkpoint-timing-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
            string path=Path.Combine(dir,"events.log");
            try {
                File.WriteAllText(path,"CP|RunStart\nCP|Split|First\n",new UTF8Encoding(false));var reader=new SignalReader(path,null);
                Test(reader.Poll().Count==0,"opening a timing log never replays an old start or split");
                File.AppendAllText(path,"CP|Split|First\nCP|GameTime|1200\nCP|LoadStart\nCP|LoadEnd\nCP|LoadState|0\nCP|LoadState|1\nCP|Death|attempt_1-death2\n",new UTF8Encoding(false));
                var events=reader.Poll();Test(events.Select(e=>e.Kind).SequenceEqual(new[]{"Split","GameTime","LoadStart","LoadEnd","LoadState","LoadState","Death"}),"timing and death events parse without a game-specific route pack");
                Test(reader.Poll().Count==0,"a timing log line is emitted only once");
                File.AppendAllText(path,"CP|Split|\nCP|Split|bad|extra\nCP|GameTime|-1\nCP|GameTime|1.2\nCP|GameTime|001\nCP|GameTime|99999999999\nCP|LoadStart|oops\nCP|LoadState|2\nCP|LoadState|true\nCP|LoadState|01\nCP|Death|bad value\n",new UTF8Encoding(false));
                Test(reader.Poll().Count==0,"malformed and oversized adapter timing data are rejected");
                Test(!TimingEvents.Valid("Death","x\n")&&!TimingEvents.Valid("GameTime","1\n"),"event validators reject trailing control characters");
            } finally {Directory.Delete(dir,true);}
        }
        public static int Run() { checks=0;Timing();AdapterTimes();ComparisonsAndExport();LoadRemoval();SplitHud();Parser();return checks; }
    }
}
