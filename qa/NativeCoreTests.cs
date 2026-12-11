// No WinForms, live network requests, or user profile are needed.
// Updater tests use fake HTTP and isolated temporary folders.
// Compile Data.cs, SteamGames.cs, RouteSignals.cs, LibraryRoutes.cs,
// OpportunityEngine.cs and NativeOpportunityTests.cs alongside
// this file with /main:CheckpointDesktop.NativeCoreTests and references to
// System.Core, System.Xml and System.Web.Extensions.
using System;
using System.IO;

namespace CheckpointDesktop {
    internal static class NativeCoreTests {
        static int checks;
        static void Test(bool value,string name){
            if(!value)throw new Exception(name);
            Console.WriteLine("PASS "+name);checks++;
        }
        static void Invalid(string text,string name){
            try{LocalGameLibrary.ParseJson(text);}
            catch(InvalidDataException){Test(true,name);return;}
            throw new Exception(name);
        }
        static int Main(){
            try{
                var complete=LocalGameLibrary.ParseJson("{\"response\":{\"game_count\":1,\"games\":[{\"appid\":400,\"name\":\"Portal\"}]}}");
                Test(complete.games.Count==1&&complete.games[0].appId=="400","saved complete Steam response imports");
                Test(LocalGameLibrary.ParseJson("{\"response\":{\"game_count\":0}}").games.Count==0,"saved empty Steam account without a games array imports");
                Test(LocalGameLibrary.ParseJson("{\"response\":{\"game_count\":0,\"games\":[]}}").games.Count==0,"saved empty Steam account with a games array imports");
                Invalid("{\"response\":{\"game_count\":2,\"games\":[{\"appid\":400}]}}","partial saved Steam response is rejected");
                Invalid("{\"response\":{\"game_count\":0,\"games\":[{\"appid\":400}]}}","Steam count below the actual row count is rejected");
                Invalid("{\"response\":{\"games\":[{\"appid\":400}]}}","Steam response without a count is rejected");
                Invalid("{\"response\":{\"game_count\":\"1\",\"games\":[{\"appid\":400}]}}","text Steam count is rejected");
                Invalid("{\"response\":{\"game_count\":-1,\"games\":[]}}","negative Steam count is rejected");
                Invalid("{\"response\":{\"game_count\":50001,\"games\":[]}}","oversized Steam count is rejected");
                Invalid("{\"response\":null}","null Steam response is rejected");
                Test(LocalGameLibrary.ParseJson("{\"games\":[{\"appId\":\"400\",\"name\":\"Portal\"}]}").games.Count==1,"generic library JSON remains compatible");
                Test(LocalGameLibrary.ParseJson("{\"format\":\"checkpoint.library/1\",\"games\":[{\"appId\":\"400\",\"name\":\"Portal\"}]}").games.Count==1,"Checkpoint export remains compatible");
                Test(LocalGameLibrary.ParseJson("[{\"appid\":400,\"name\":\"Portal\"}]").games.Count==1,"plain game arrays remain compatible");
                Test(LocalGameLibrary.ParseJson("{\"rgOwnedApps\":[400,400]}").games.Count==1,"Steam Store ID lists still deduplicate");
                Test(Disk.Time(0)=="00:00:00.00"&&Disk.Time(-1)=="00:00:00.00","empty and negative durations display zero");
                Test(Disk.Time(9)=="00:00:00.00"&&Disk.Time(10)=="00:00:00.01"&&Disk.Time(999)=="00:00:00.99","hundredths truncate without rolling over early");
                Test(Disk.Time(3661123)=="01:01:01.12","elapsed hours minutes seconds and hundredths are retained");
                Test(Disk.Time(360000000)=="100:00:00.00","hours do not wrap at 24 or 99");
                Test(Disk.Time(Int64.MaxValue)=="2562047788015:12:55.80","oversized report durations cannot overflow the formatter");
                checks+=NativeOpportunityTests.Run();
                checks+=NativeTimingTests.Run();
                checks+=NativeSpeedrunComTests.Run();
                checks+=NativeChallengeTests.Run();
                checks+=NativeCelesteTimingTests.Run();
                checks+=NativeUpdateTests.Run();
                checks+=NativeUpdateInstallTests.Run();
                Console.WriteLine(checks+" native core checks passed.");return 0;
            }catch(Exception error){Console.Error.WriteLine(error);return 1;}
        }
    }
}
