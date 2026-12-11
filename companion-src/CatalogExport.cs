using System;
using System.Collections.Generic;
using System.Linq;

namespace CheckpointDesktop {
    internal static class CatalogExport {
        internal static object Create(string appId,string game,List<SteamAchievement> rows,DateTime? personalCheckedUtc,string accountId="") {
            return new {
                format="checkpoint.achievements/1", appId, game,
                accountId=System.Text.RegularExpressions.Regex.IsMatch(accountId??"",@"^[0-9]{17}$")?accountId:null,
                checkedUtc=personalCheckedUtc.HasValue?personalCheckedUtc.Value.ToUniversalTime().ToString("o"):null,
                rows=rows.Select(a=>new {
                    id=String.IsNullOrWhiteSpace(a.ApiName)?a.Name:a.ApiName,name=String.IsNullOrEmpty(a.Name)?a.ApiName:a.Name,description=a.Description??"",
                    status=a.Unknown?"unknown":a.Unlocked?"unlocked":"locked", percent=a.GlobalPercent, icon=a.Icon, hidden=a.Hidden
                }).ToArray()
            };
        }
    }
}
