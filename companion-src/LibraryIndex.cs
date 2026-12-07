using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace CheckpointDesktop {
    internal static class LibraryIndex {
        internal static async Task<string> Run(IList<SteamLibraryEntry> games,Func<string,AchievementStore.IndexResult> read,
                IProgress<string> progress,CancellationToken token,Func<int,CancellationToken,Task> delay){
            int ready=0,empty=0,unknown=0,steps=0;
            var watch=Stopwatch.StartNew();
            Func<string> counts=()=>steps+"/"+games.Count+" games · "+ready+" indexed · "+empty+" confirmed empty · "+unknown+" unavailable";
            try{
                foreach(var game in games){
                    token.ThrowIfCancellationRequested();
                    var result=read(game.appId);
                    if(result.State=="paused")return "Steam paused requests. Resume after its retry interval. "+counts();
                    if(result.State=="offline")return "Steam is unreachable. Resume when connected. "+counts();
                    if(result.State=="uncached")return "The catalog could not be saved. Check local storage and resume. "+counts();
                    steps++;
                    if(result.State=="ready")ready++;
                    else if(result.State=="empty")empty++;
                    else unknown++;
                    if(watch.ElapsedMilliseconds>=200||steps==games.Count){
                        progress.Report(counts()+" · "+game.name);watch.Restart();
                    }
                    if(result.Requested&&steps<games.Count)await delay(1100,token).ConfigureAwait(false);
                }
                return "Index complete. "+counts();
            }catch(OperationCanceledException)when(token.IsCancellationRequested){return "Index paused. Completed catalogs are saved. "+counts();}
        }
    }
}
