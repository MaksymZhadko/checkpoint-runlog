// speedrun.com regressions use fixtures and isolated temporary cache folders.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace CheckpointDesktop {
    internal static class NativeSpeedrunComTests {
        static int checks;
        static readonly DateTime Now=new DateTime(2026,12,11,2,0,0,DateTimeKind.Utc);
        static void Test(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);checks++;}
        static void Invalid(Action action,string name){try{action();}catch(InvalidDataException){Test(true,name);return;}throw new Exception(name);}
        const string GameJson=@"{""data"":{""id"":""game1234"",""names"":{""international"":""Fixture game""},""weblink"":""https://www.speedrun.com/fixture"",
            ""ruleset"":{""run-times"":[""realtime"",""ingame""],""default-time"":""ingame"",""require-video"":true},
            ""categories"":{""data"":[{""id"":""cat12345"",""name"":""100%"",""type"":""per-game"",""rules"":""Full rules""},{""id"":""catlevel"",""name"":""Clear"",""type"":""per-level""}]},
            ""levels"":{""data"":[{""id"":""level123"",""name"":""Chapter 1""}]},
            ""variables"":{""data"":[
                {""id"":""version1"",""name"":""Version"",""scope"":{""type"":""global""},""mandatory"":true,""values"":{""values"":{""versionA"":{""label"":""Current""},""versionB"":{""label"":""Legacy""}},""default"":""versionA""}},
                {""id"":""fullgame"",""name"":""Difficulty"",""scope"":{""type"":""full-game""},""category"":""cat12345"",""mandatory"":true,""values"":{""values"":{""hardmode"":{""label"":""Hard"",""rules"":""Hard only""}}}},
                {""id"":""levelvar"",""name"":""Level rules"",""scope"":{""type"":""single-level"",""level"":""level123""},""category"":""catlevel"",""mandatory"":true,""values"":{""values"":{""standard"":{""label"":""Standard""}}}},
                {""id"":""alllevel"",""name"":""All levels"",""scope"":{""type"":""all-levels""},""mandatory"":false,""values"":{""values"":{""optvalue"":{""label"":""Option""}}}}
            ]}}}";
        const string BoardJson=@"{""data"":{""game"":""game1234"",""category"":""cat12345"",""level"":null,""timing"":""ingame"",""values"":{""version1"":""versionA"",""fullgame"":""hardmode""},""weblink"":""https://www.speedrun.com/fixture"",
            ""players"":{""data"":[{""id"":""player12"",""names"":{""international"":""Example runner""}}]},
            ""runs"":[{""place"":1,""run"":{""id"":""run12345"",""players"":[{""id"":""player12""},{""name"":""Guest runner""}],""times"":{""ingame_t"":12.345,""realtime_t"":99,""primary_t"":99},""weblink"":""https://www.speedrun.com/fixture/runs/run12345"",""status"":{""status"":""verified""}}}]}}";
        static SpeedrunComSelection Selection(){return new SpeedrunComSelection{GameId="game1234",CategoryId="cat12345",CategoryName="100%",CategoryType="per-game",TimingMethod="ingame",Variables=new Dictionary<string,string>{{"version1","versionA"},{"fullgame","hardmode"}}};}
        public static int Run(){
            checks=0;
            Test(SpeedrunComApi.SafeWebUrl("https://www.speedrun.com/celeste")=="https://www.speedrun.com/celeste","official community links use HTTPS");
            foreach(string value in new[]{"javascript:alert(1)","https://speedrun.com.evil.test/game","http://speedrun.com/game","https://user@speedrun.com/game","https://speedrun.com:444/game"," https://speedrun.com/game"})
                Test(SpeedrunComApi.SafeWebUrl(value)=="","untrusted community link is rejected: "+value);
            Test(!SpeedrunComApi.ValidId("../users")&&!SpeedrunComApi.ValidId("id?key=x")&&SpeedrunComApi.ValidId("game1234"),"public API IDs cannot alter request paths");
            var game=SpeedrunComApi.ParseGame(GameJson,"game1234");var selection=Selection();
            Test(game.Name=="Fixture game"&&game.RequireVideo&&game.DefaultTiming=="ingame"&&game.TimingMethods.SequenceEqual(new[]{"realtime","ingame"}),"game rules keep declared timing and recording requirements");
            Test(game.Categories[0].Rules=="Full rules"&&game.Variables[1].Values[0].Rules=="Hard only","category and variable rules remain available");
            Invalid(()=>SpeedrunComApi.ParseGame(GameJson,"other123"),"metadata for another game is rejected");
            Invalid(()=>SpeedrunComApi.ParseGame("{\"data\":{\"id\":\"game1234\",\"names\":{\"international\":\"Game\"}}}","game1234"),"metadata missing category embeds cannot replace a saved mapping");
            Invalid(()=>SpeedrunComApi.ParseSearch("{\"data\":{}}"),"invalid game searches are rejected");
            Test(SpeedrunComApi.ApplicableVariables(game,selection).Select(x=>x.Id).SequenceEqual(new[]{"version1","fullgame"}),"full-game categories only show applicable variables");
            var level=selection.Copy();level.CategoryId="catlevel";level.CategoryType="per-level";level.LevelId="level123";
            Test(SpeedrunComApi.ApplicableVariables(game,level).Select(x=>x.Id).SequenceEqual(new[]{"version1","levelvar","alllevel"}),"individual-level variables respect category and level scope");
            Test(SpeedrunComApi.ValidateSelection(selection,game).Count==0,"a matching category and explicit variable values validate");
            var empty=selection.Copy();empty.Variables.Clear();Test(SpeedrunComApi.ValidateSelection(empty,game).Count==2,"mandatory variables require runner choices even when API defaults exist");
            var incompatible=selection.Copy();incompatible.TimingMethod="realtime_noloads";Test(SpeedrunComApi.ValidateSelection(incompatible,game).Any(x=>x.Contains("timing")),"unsupported community timing methods are rejected");
            incompatible=selection.Copy();incompatible.Variables["levelvar"]="standard";Test(SpeedrunComApi.ValidateSelection(incompatible,game).Any(x=>x.Contains("does not apply")),"saved filters from another category must be removed");
            level.LevelId="";Test(SpeedrunComApi.ValidateSelection(level,game).Any(x=>x.Contains("level")),"individual-level categories require a selected level");
            Test(SpeedrunComApi.LeaderboardPath(selection)=="leaderboards/game1234/category/cat12345?top=10&embed=players&timing=ingame&var-fullgame=hardmode&var-version1=versionA","leaderboard requests contain the selected timing and sorted filters");
            level.LevelId="level123";Test(SpeedrunComApi.LeaderboardPath(level).Contains("/level/level123/catlevel"),"individual-level leaderboards use the documented route");
            Invalid(()=>SpeedrunComApi.LeaderboardPath(new SpeedrunComSelection{GameId="../users",CategoryId="cat12345"}),"malformed leaderboard IDs fail before networking");
            var board=SpeedrunComApi.ParseLeaderboard(BoardJson,selection);Test(board.Runs[0].TimeMs==12345&&board.Runs[0].Players=="Example runner, Guest runner"&&board.Runs[0].Verified,"leaderboard names and the selected timing field are parsed");
            var missing=BoardJson.Replace("\"ingame_t\":12.345,","");Test(!SpeedrunComApi.ParseLeaderboard(missing,selection).Runs[0].TimeMs.HasValue,"missing selected timing never borrows a different timing method");
            Invalid(()=>SpeedrunComApi.ParseLeaderboard(BoardJson.Replace("\"category\":\"cat12345\"","\"category\":\"othercat\""),selection),"a different leaderboard category is rejected");
            Invalid(()=>SpeedrunComApi.ParseLeaderboard(BoardJson.Replace("\"timing\":\"ingame\"","\"timing\":\"realtime\""),selection),"a different leaderboard timing method is rejected");
            Invalid(()=>SpeedrunComApi.ParseLeaderboard(BoardJson.Replace("\"fullgame\":\"hardmode\"","\"fullgame\":\"easy\""),selection),"server responses must apply requested leaderboard filters");
            string temp=Path.Combine(Path.GetTempPath(),"checkpoint-src-"+Guid.NewGuid().ToString("N"));
            try{
                int requests=0;string mode="ok";DateTime now=Now;
                var client=new SpeedrunComClient(temp,uri=>{
                    requests++;Test(uri.Scheme=="https"&&uri.Host=="www.speedrun.com"&&uri.AbsolutePath.StartsWith("/api/v1/"),"client uses only the official public API origin");
                    if(mode=="offline")throw new IOException("Offline");
                    if(mode=="limited")return new SpeedrunComHttpResponse{Status=420,RetryAfter="60"};
                    return new SpeedrunComHttpResponse{Status=200,Body=GameJson};
                },()=>now);
                var result=client.GameAsync("game1234").GetAwaiter().GetResult();Test(!result.Cached&&!result.Stale&&result.Data.Id=="game1234"&&requests==1,"successful public metadata is saved with its fetch time");
                result=client.GameAsync("game1234").GetAwaiter().GetResult();Test(result.Cached&&!result.Stale&&requests==1,"fresh native cache avoids duplicate requests");
                now=now.AddHours(7);mode="offline";result=client.GameAsync("game1234").GetAwaiter().GetResult();Test(result.Stale&&result.FetchedUtc==Now&&result.Message.Contains("saved data"),"offline native cache marks rules stale without changing their retrieval time");
                mode="limited";result=client.GameAsync("game1234",true).GetAwaiter().GetResult();int before=requests;result=client.GameAsync("game1234",true).GetAwaiter().GetResult();Test(requests==before&&result.Stale,"rate-limit cooldown prevents repeat requests while retaining saved data");
                var restored=new SpeedrunComClient(temp,uri=>{throw new Exception("Cache should avoid networking");},()=>Now.AddMinutes(1));
                result=restored.GameAsync("game1234").GetAwaiter().GetResult();Test(result.Cached&&!result.Stale&&result.Data.Id=="game1234","native persisted cache restores correctly");
                now=now.AddDays(31);mode="offline";bool expired=false;try{client.GameAsync("game1234").GetAwaiter().GetResult();}catch(IOException){expired=true;}Test(expired,"native cache older than thirty days cannot mask a network failure");
            }finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
            using(var entered=new ManualResetEventSlim(false))using(var complete=new ManualResetEventSlim(false)){
                var client=new SpeedrunComClient(null,uri=>{entered.Set();if(!complete.Wait(5000))throw new IOException("fixture timeout");return new SpeedrunComHttpResponse{Status=200,Body=BoardJson};});
                var mutable=Selection();var pending=client.LeaderboardAsync(mutable);if(!entered.Wait(5000))throw new Exception("fixture did not start");mutable.CategoryId="othercat";mutable.Variables["fullgame"]="changed";complete.Set();
                var result=pending.GetAwaiter().GetResult();Test(result.Data.Runs.Count==1&&result.Data.Runs[0].TimeMs==12345,"in-flight native leaderboard requests capture the original selection");
            }
            return checks;
        }
    }
}
