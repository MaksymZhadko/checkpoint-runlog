// Update regressions use fake HTTP responses and a fresh temporary folder.
// They never contact GitHub, run an installer, or access the user's profile.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CheckpointDesktop {
    internal static class NativeUpdateTests {
        static int checks;
        static readonly Version Current=new Version(1,3,0,0);
        static readonly byte[] Payload=Encoding.UTF8.GetBytes("An inert installer fixture. This is never executed.");
        static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
        static void Test(bool value,string name) { if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);checks++; }
        static void Invalid(Action action,string name) {
            try { action(); } catch(InvalidDataException) { Test(true,name);return; }
            throw new Exception(name);
        }
        static string BytesHash(byte[] bytes) {
            using(var algorithm=SHA256.Create())return BitConverter.ToString(algorithm.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
        static string Sums(byte[] bytes) { return BytesHash(bytes)+"  "+UpdatePolicy.InstallerName+"\n"; }
        static Dictionary<string,object> Asset(string name,long size,string tag="v1.4.0") {
            return new Dictionary<string,object>{{"name",name},{"state","uploaded"},{"size",size},
                {"browser_download_url","https://github.com/"+UpdatePolicy.Repository+"/releases/download/"+tag+"/"+name}};
        }
        static Dictionary<string,object> Metadata() {
            var installer=Asset(UpdatePolicy.InstallerName,Payload.Length);installer["digest"]="sha256:"+BytesHash(Payload);
            return new Dictionary<string,object>{{"draft",false},{"prerelease",false},{"tag_name","v1.4.0"},
                {"name","Checkpoint 1.4"},{"body","A test release."},{"html_url",UpdatePolicy.ReleasesUrl+"/tag/v1.4.0"},
                {"assets",new object[]{installer,Asset(UpdatePolicy.ChecksumName,Encoding.UTF8.GetByteCount(Sums(Payload)))}}};
        }
        static UpdateRelease Release(Dictionary<string,object> data=null) { return UpdatePolicy.ParseLatest(Json.Serialize(data??Metadata()),Current); }
        static Dictionary<string,object> Installer(Dictionary<string,object> data) { return (Dictionary<string,object>)((object[])data["assets"])[0]; }
        static void BadMetadata(Action<Dictionary<string,object>> edit,string name) {
            var data=Metadata();edit(data);Invalid(()=>Release(data),name);
        }
        sealed class Response {
            public int Status=200;
            public byte[] Body=new byte[0];
            public IDictionary<string,string> Headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        }
        sealed class FakeTransport : IUpdateTransport {
            public readonly Dictionary<string,Response> Responses=new Dictionary<string,Response>();
            public readonly List<string> Requests=new List<string>();
            public string FailUrl="",CancelUrl="";
            public CancellationTokenSource CancelSource;
            public Task<UpdateTransfer> GetAsync(Uri uri,Stream destination,long maximumBytes,IProgress<UpdateProgress> progress,CancellationToken cancellation) {
                cancellation.ThrowIfCancellationRequested();UpdatePolicy.ValidateDownloadUrl(uri);Requests.Add(uri.AbsoluteUri);
                Response response;
                if(!Responses.TryGetValue(uri.AbsoluteUri,out response))throw new IOException("Offline fixture.");
                if(response.Status!=200)return Task.FromResult(new UpdateTransfer{StatusCode=response.Status,Headers=response.Headers});
                if(response.Body.Length>maximumBytes)throw new InvalidDataException("Oversized response fixture.");
                if(uri.AbsoluteUri==FailUrl||uri.AbsoluteUri==CancelUrl) {
                    destination.Write(response.Body,0,Math.Min(1,response.Body.Length));
                    if(uri.AbsoluteUri==CancelUrl) { CancelSource.Cancel();cancellation.ThrowIfCancellationRequested(); }
                    throw new IOException("Interrupted transfer fixture.");
                }
                destination.Write(response.Body,0,response.Body.Length);
                if(progress!=null)progress.Report(new UpdateProgress(response.Body.Length,response.Body.Length));
                return Task.FromResult(new UpdateTransfer{StatusCode=200,Bytes=response.Body.Length,Headers=response.Headers});
            }
            public static FakeTransport For(UpdateRelease release) {
                var result=new FakeTransport();
                result.Responses[UpdatePolicy.LatestUrl]=new Response{Body=Encoding.UTF8.GetBytes(Json.Serialize(Metadata()))};
                result.Responses[release.ChecksumUrl]=new Response{Body=Encoding.UTF8.GetBytes(Sums(Payload))};
                result.Responses[release.InstallerUrl]=new Response{Body=Payload};return result;
            }
        }
        sealed class ProgressSink : IProgress<UpdateProgress> {
            public UpdateProgress Last;
            public void Report(UpdateProgress value) { Last=value; }
        }
        static UpdateCheckResult Check(FakeTransport transport) { return new UpdateClient(transport).CheckAsync(Current,CancellationToken.None).GetAwaiter().GetResult(); }
        static PreparedUpdate Download(FakeTransport transport,UpdateRelease release,string folder,CancellationToken cancellation=default(CancellationToken),IProgress<UpdateProgress> progress=null) {
            return new UpdateClient(transport).DownloadAsync(release,folder,progress,cancellation).GetAwaiter().GetResult();
        }
        public static int Run() {
            checks=0;
            Version parsed;
            Test(UpdatePolicy.TryStableVersion("v2.10.0",out parsed)&&parsed>new Version(2,9,0,0),"update versions compare numerically rather than alphabetically");
            Test(new[]{"v1.4.0-beta","v1.4.0+dev","1.04.0","v1.4","v1.4.0.1","v65536.0.0","../1.4.0"}.All(tag=>!UpdatePolicy.TryStableVersion(tag,out parsed)),"only bounded stable release version tags are accepted");
            Test(!UpdatePolicy.TryStableVersion("v1.4.0\n",out parsed)&&!UpdatePolicy.ValidSha256(BytesHash(Payload)+"\n"),"release tags and digest fields cannot hide terminal newline characters");
            Test(UpdatePolicy.ParseLatest(Json.Serialize(Metadata()),new Version(1,4,0))==null,"three-part installed versions do not update to the identical four-part version");
            var old=new Dictionary<string,object>{{"draft",false},{"prerelease",false},{"tag_name","v1.2.0"}};
            Test(UpdatePolicy.ParseLatest(Json.Serialize(old),Current)==null,"old legacy releases need no new updater assets and cannot downgrade the app");
            old["draft"]=true;old["tag_name"]="v2.0.0";
            Test(UpdatePolicy.ParseLatest(Json.Serialize(old),Current)==null,"draft releases are never update candidates");
            old["draft"]=false;old["prerelease"]=true;
            Test(UpdatePolicy.ParseLatest(Json.Serialize(old),Current)==null,"prereleases are excluded from automatic stable updates");
            var release=Release();
            Test(release.Version==new Version(1,4,0,0)&&release.InstallerSize==Payload.Length&&release.InstallerDigest==BytesHash(Payload),"official complete release metadata produces a bounded immutable candidate");
            BadMetadata(data=>data["prerelease"]="false","text instead of a release boolean is rejected");
            BadMetadata(data=>data["tag_name"]="v1.4.0-beta","a prerelease-like tag cannot masquerade as stable");
            BadMetadata(data=>data["assets"]=new object[]{Installer(data)},"new releases without the checksum asset fail closed");
            BadMetadata(data=>data["assets"]=((object[])data["assets"]).Concat(new object[]{Installer(data)}).ToArray(),"duplicate installer assets are rejected");
            BadMetadata(data=>Installer(data)["browser_download_url"]="https://github.com/someone/else/releases/download/v1.4.0/"+UpdatePolicy.InstallerName,"installer URLs cannot switch repositories");
            BadMetadata(data=>Installer(data)["browser_download_url"]="https://github.com/"+UpdatePolicy.Repository+"/releases/download/v1.3.0/"+UpdatePolicy.InstallerName,"installer URLs must use the selected release tag");
            BadMetadata(data=>Installer(data)["size"]=UpdatePolicy.MaxInstallerBytes+1,"oversized installer metadata is rejected before download");
            BadMetadata(data=>Installer(data)["size"]="100","installer sizes must be numbers rather than text");
            BadMetadata(data=>Installer(data)["size"]=1.5,"fractional installer sizes are rejected");
            BadMetadata(data=>Installer(data)["state"]="new","an incompletely uploaded release asset is rejected");
            BadMetadata(data=>Installer(data)["digest"]="md5:"+new string('a',32),"unexpected digest algorithms are rejected");
            BadMetadata(data=>data["html_url"]="https://github.com/someone/else/releases/tag/v1.4.0","release details must link to the official repository and tag");
            foreach(string url in new[]{"http://github.com/"+UpdatePolicy.Repository+"/releases/download/v1.4.0/a.exe", "https://github.com.attacker.invalid/file", "https://attacker.invalid/file", "https://github.com:444/"+UpdatePolicy.Repository+"/releases/download/v1.4.0/a.exe", "https://user:secret@release-assets.githubusercontent.com/file", "https://api.github.com/repos/someone/else/releases/latest"})
                Invalid(()=>UpdatePolicy.ValidateDownloadUrl(new Uri(url)),"unsafe update URL rejected: "+new Uri(url).Host);
            UpdatePolicy.ValidateDownloadUrl(new Uri("https://release-assets.githubusercontent.com/github-production-release-asset/123/file?sig=fixture"));
            Test(true,"GitHub's signed release asset CDN redirect is permitted");
            Test(UpdatePolicy.ParseInstallerChecksum("\uFEFF"+BytesHash(Payload).ToUpperInvariant()+" *"+UpdatePolicy.InstallerName+"\r\n")==BytesHash(Payload),"SHA-256 checksum parsing accepts BOM, CRLF, uppercase hashes and binary marker");
            Invalid(()=>UpdatePolicy.ParseInstallerChecksum(BytesHash(Payload)+"  wrong-file.exe\n"),"checksum files must identify the exact installer filename");
            Invalid(()=>UpdatePolicy.ParseInstallerChecksum(Sums(Payload)+Sums(Payload)),"duplicate installer checksum lines are rejected");
            Invalid(()=>UpdatePolicy.ParseInstallerChecksum(BytesHash(Payload)+"  ../"+UpdatePolicy.InstallerName+"\n"),"checksum filenames cannot escape their release asset name");
            Invalid(()=>UpdatePolicy.ParseInstallerChecksum("not-a-checksum  "+UpdatePolicy.InstallerName),"malformed checksum data is rejected");
            DateTime now=new DateTime(2026,12,10,19,0,0,DateTimeKind.Utc);
            Test(UpdatePolicy.IsCheckDue(DateTime.MinValue,now)&&UpdatePolicy.IsCheckDue(now.AddHours(-6),now),"first-run and six-hour update checks are due");
            Test(!UpdatePolicy.IsCheckDue(now.AddHours(-1),now)&&!UpdatePolicy.IsCheckDue(DateTime.MinValue,now,now.AddMinutes(1)),"recent checks and server retry deadlines prevent repeated polling");
            Test(UpdatePolicy.IsCheckDue(now.AddDays(2),now),"a backwards system-clock change cannot suppress update checks indefinitely");
            var fake=FakeTransport.For(release);
            Test(Check(fake).Status==UpdateCheckStatus.Available,"a complete newer public release is offered without credentials");
            fake.Responses[UpdatePolicy.LatestUrl]=new Response{Status=404};
            Test(Check(fake).Status==UpdateCheckStatus.NotPublished,"a repository without a stable release has a normal no-release state");
            fake.Responses[UpdatePolicy.LatestUrl]=new Response{Status=429,Headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{"Retry-After","120"}}};
            var limited=Check(fake);
            Test(limited.Status==UpdateCheckStatus.RateLimited&&limited.RetryUtc>DateTime.UtcNow.AddSeconds(100),"rate-limited checks honor GitHub's retry interval");
            fake.Responses[UpdatePolicy.LatestUrl]=new Response{Status=403,Headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{"X-RateLimit-Remaining","0"}}};
            Test(Check(fake).Status==UpdateCheckStatus.RateLimited,"exhausted unauthenticated API quota is handled without a login requirement");
            fake.Responses[UpdatePolicy.LatestUrl]=new Response{Status=403};
            Test(Check(fake).Status==UpdateCheckStatus.Unavailable,"an unrelated HTTP denial is not mislabeled as an update or a quota reset");
            fake.Responses[UpdatePolicy.LatestUrl]=new Response{Body=Encoding.UTF8.GetBytes("{broken")};
            var malformed=Check(fake);
            Test(malformed.Status==UpdateCheckStatus.Unavailable&&malformed.Message=="GitHub returned invalid release metadata.","invalid release JSON returns an unavailable status and its validation explanation");
            fake.Responses[UpdatePolicy.LatestUrl]=new Response{Body=new byte[UpdatePolicy.MaxMetadataBytes+1]};
            Test(Check(fake).Status==UpdateCheckStatus.Unavailable,"transport size validation failures also return a recoverable update status");
            Test(Check(new FakeTransport()).Status==UpdateCheckStatus.Unavailable,"offline checks return a recoverable status");
            fake.Responses[UpdatePolicy.LatestUrl]=new Response{Body=new byte[]{0xff,0xff}};
            Test(Check(fake).Status==UpdateCheckStatus.Unavailable,"invalid UTF-8 release responses fail safely");
            string root=Path.Combine(Path.GetTempPath(),"checkpoint-update-tests-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try {
                fake=FakeTransport.For(release);var progress=new ProgressSink();
                var prepared=Download(fake,release,Path.Combine(root,"success"),progress:progress);
                Guid stageId;
                Test(prepared.Release==release&&Guid.TryParseExact(Path.GetFileName(prepared.StageDirectory),"N",out stageId)&&Path.GetDirectoryName(prepared.StageDirectory)==Path.Combine(root,"success"),"a verified update is staged in a unique direct child of the requested update folder");
                Test(prepared.InstallerPath==Path.Combine(prepared.StageDirectory,UpdatePolicy.InstallerName)&&File.ReadAllBytes(prepared.InstallerPath).SequenceEqual(Payload)&&prepared.Sha256==BytesHash(Payload),"downloaded installer bytes and checksum are verified before exposing a prepared update");
                Test(progress.Last!=null&&progress.Last.Percent==100&&!File.Exists(prepared.InstallerPath+".part"),"completed staging reports progress and leaves no partial installer");
                var changed=Metadata();Installer(changed)["digest"]="sha256:"+new string('a',64);var conflicting=Release(changed);
                fake=FakeTransport.For(conflicting);
                Invalid(()=>Download(fake,conflicting,Path.Combine(root,"digest")),"a checksum file that disagrees with GitHub's digest cannot stage an installer");
                Test(!fake.Requests.Contains(release.InstallerUrl)&&!Directory.Exists(Path.Combine(root,"digest")),"a digest disagreement is rejected before installer transfer or staging");
                fake=FakeTransport.For(release);fake.Responses[release.InstallerUrl].Body=Enumerable.Repeat((byte)'x',Payload.Length).ToArray();
                string failureRoot=Path.Combine(root,"hash");
                Invalid(()=>Download(fake,release,failureRoot),"a same-length corrupted download fails the SHA-256 integrity check");
                Test(!Directory.EnumerateFileSystemEntries(failureRoot).Any(),"failed integrity checks remove the partial installer and its staging directory");
                fake=FakeTransport.For(release);fake.Responses[release.InstallerUrl].Body=Payload.Take(Payload.Length-1).ToArray();
                failureRoot=Path.Combine(root,"short");
                Invalid(()=>Download(fake,release,failureRoot),"a truncated installer cannot become a prepared update");
                Test(!Directory.EnumerateFileSystemEntries(failureRoot).Any(),"truncated transfers leave no staged executable");
                fake=FakeTransport.For(release);fake.FailUrl=release.InstallerUrl;failureRoot=Path.Combine(root,"disconnect");
                bool failed=false;try { Download(fake,release,failureRoot); } catch(IOException) { failed=true; }
                Test(failed&&!Directory.EnumerateFileSystemEntries(failureRoot).Any(),"a disconnected transfer removes its partial bytes and can be retried");
                fake=FakeTransport.For(release);failureRoot=Path.Combine(root,"cancel");
                using(var cancellation=new CancellationTokenSource()) {
                    fake.CancelSource=cancellation;fake.CancelUrl=release.InstallerUrl;bool cancelled=false;
                    try { Download(fake,release,failureRoot,cancellation.Token); } catch(OperationCanceledException) { cancelled=true; }
                    Test(cancelled&&!Directory.EnumerateFileSystemEntries(failureRoot).Any(),"cancelling an in-progress installer transfer cleans up its temporary executable");
                }
                fake=FakeTransport.For(release);
                using(var cancellation=new CancellationTokenSource()) {
                    cancellation.Cancel();bool cancelled=false;
                    try { Download(fake,release,Path.Combine(root,"pre-cancel"),cancellation.Token); } catch(OperationCanceledException) { cancelled=true; }
                    Test(cancelled&&fake.Requests.Count==0&&!Directory.Exists(Path.Combine(root,"pre-cancel")),"a pre-cancelled update makes no network request and writes no files");
                }
                fake=FakeTransport.For(release);
                Invalid(()=>Download(fake,release,"relative-update-folder"),"staging rejects relative filesystem destinations");
            } finally { Directory.Delete(root,true); }
            return checks;
        }
    }
}
