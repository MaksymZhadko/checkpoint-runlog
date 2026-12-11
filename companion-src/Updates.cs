using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CheckpointDesktop {
    internal enum UpdateCheckStatus { Available, Current, NotPublished, RateLimited, Unavailable }

    internal sealed class UpdateRelease {
        public Version Version { get; private set; }
        public string Tag { get; private set; }
        public string Name { get; private set; }
        public string Notes { get; private set; }
        public string PageUrl { get; private set; }
        public string InstallerUrl { get; private set; }
        public long InstallerSize { get; private set; }
        public string InstallerDigest { get; private set; }
        public string ChecksumUrl { get; private set; }
        public long ChecksumSize { get; private set; }
        internal Version CheckedAgainst { get; private set; }
        internal UpdateRelease(Version version, string tag, string name, string notes, string page,
            string installer, long installerSize, string digest, string checksum, long checksumSize, Version current) {
            Version=version; Tag=tag; Name=name; Notes=notes; PageUrl=page;
            InstallerUrl=installer; InstallerSize=installerSize; InstallerDigest=digest;
            ChecksumUrl=checksum; ChecksumSize=checksumSize; CheckedAgainst=current;
        }
    }

    internal sealed class UpdateCheckResult {
        public UpdateCheckStatus Status { get; private set; }
        public UpdateRelease Release { get; private set; }
        public string Message { get; private set; }
        public DateTime? RetryUtc { get; private set; }
        internal UpdateCheckResult(UpdateCheckStatus status, string message, UpdateRelease release=null, DateTime? retry=null) {
            Status=status; Message=message; Release=release; RetryUtc=retry;
        }
    }

    internal sealed class UpdateProgress {
        public long DownloadedBytes { get; private set; }
        public long TotalBytes { get; private set; }
        public int Percent { get { return TotalBytes>0?(int)Math.Min(100, DownloadedBytes*100/TotalBytes):-1; } }
        internal UpdateProgress(long downloaded, long total) { DownloadedBytes=downloaded; TotalBytes=total; }
    }

    internal sealed class PreparedUpdate {
        public UpdateRelease Release { get; private set; }
        public string StageDirectory { get; private set; }
        public string InstallerPath { get; private set; }
        public string Sha256 { get; private set; }
        internal PreparedUpdate(UpdateRelease release, string directory, string path, string hash) {
            Release=release; StageDirectory=directory; InstallerPath=path; Sha256=hash;
        }
    }

    // Pure validation is kept separate from networking and process installation.
    internal static class UpdatePolicy {
        public const string Repository="MaksymZhadko/checkpoint-runlog";
        public const string ReleasesUrl="https://github.com/"+Repository+"/releases";
        public const string LatestUrl="https://api.github.com/repos/"+Repository+"/releases/latest";
        public const string InstallerName="CheckpointCompanion-Setup.exe";
        public const string ChecksumName="SHA256SUMS.txt";
        public const int MaxMetadataBytes=2*1024*1024;
        public const int MaxChecksumBytes=64*1024;
        public const long MaxInstallerBytes=256L*1024*1024;
        public static readonly TimeSpan CheckInterval=TimeSpan.FromHours(6);
        static readonly Regex StableTag=new Regex(@"\Av?(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z",RegexOptions.CultureInvariant);
        static readonly Regex Hash=new Regex(@"\A[a-fA-F0-9]{64}\z",RegexOptions.CultureInvariant);
        static readonly Regex ChecksumLine=new Regex(@"\A([a-fA-F0-9]{64})[ \t]+\*?([A-Za-z0-9_.-]{1,256})\z",RegexOptions.CultureInvariant);

        public static Version NormalizeVersion(Version version) {
            if(version==null)throw new ArgumentNullException("version");
            return new Version(version.Major,version.Minor,Math.Max(0,version.Build),Math.Max(0,version.Revision));
        }
        public static bool TryStableVersion(string tag, out Version version) {
            version=null;
            if(String.IsNullOrEmpty(tag)||tag.Length>32)return false;
            var match=StableTag.Match(tag);
            if(!match.Success)return false;
            int major,minor,patch;
            if(!Int32.TryParse(match.Groups[1].Value,out major)||!Int32.TryParse(match.Groups[2].Value,out minor)||
                !Int32.TryParse(match.Groups[3].Value,out patch)||major>65535||minor>65535||patch>65535)return false;
            version=new Version(major,minor,patch,0); return true;
        }
        public static bool IsCheckDue(DateTime lastCheckUtc, DateTime nowUtc, DateTime? retryUtc=null) {
            if(retryUtc.HasValue&&retryUtc.Value>nowUtc)return false;
            // Recover from a changed system clock rather than suppressing checks indefinitely.
            return lastCheckUtc==DateTime.MinValue||lastCheckUtc>nowUtc.AddMinutes(5)||nowUtc-lastCheckUtc>=CheckInterval;
        }
        public static bool ValidSha256(string hash) { return hash!=null&&Hash.IsMatch(hash); }

        public static void ValidateDownloadUrl(Uri uri) {
            if(uri==null||!uri.IsAbsoluteUri||uri.Scheme!=Uri.UriSchemeHttps||uri.Port!=443||
                uri.UserInfo.Length!=0||uri.Fragment.Length!=0||uri.OriginalString.Length>8192)
                throw new InvalidDataException("Update downloads must use the official HTTPS release service.");
            string host=uri.DnsSafeHost;
            if(host.Equals("api.github.com",StringComparison.OrdinalIgnoreCase)) {
                if(uri.AbsoluteUri!=LatestUrl)throw new InvalidDataException("The update API address is not the official repository.");
                return;
            }
            if(host.Equals("github.com",StringComparison.OrdinalIgnoreCase)) {
                if(uri.Query.Length!=0||!uri.AbsolutePath.StartsWith("/"+Repository+"/releases/download/",StringComparison.Ordinal))
                    throw new InvalidDataException("The update asset is not in the official repository.");
                return;
            }
            // GitHub redirects public release assets to signed CDN URLs. Never forward credentials.
            if(host.Equals("release-assets.githubusercontent.com",StringComparison.OrdinalIgnoreCase)||
                host.Equals("objects.githubusercontent.com",StringComparison.OrdinalIgnoreCase)||
                host.Equals("github-releases.githubusercontent.com",StringComparison.OrdinalIgnoreCase))return;
            throw new InvalidDataException("The update redirected outside GitHub's release download hosts.");
        }
        static string OfficialAsset(string tag, string name, string value) {
            Uri uri;
            string expected="https://github.com/"+Repository+"/releases/download/"+tag+"/"+name;
            if(!Uri.TryCreate(value,UriKind.Absolute,out uri)||value!=expected)
                throw new InvalidDataException("The release asset does not match its repository, version and filename.");
            ValidateDownloadUrl(uri); return value;
        }
        static object Required(Dictionary<string,object> source, string key) {
            object value;
            if(!source.TryGetValue(key,out value)||value==null)throw new InvalidDataException("The release is missing "+key+".");
            return value;
        }
        static string Text(Dictionary<string,object> source, string key, int limit, bool required=true) {
            object value;
            if(!source.TryGetValue(key,out value)||value==null) {
                if(required)throw new InvalidDataException("The release is missing "+key+".");
                return "";
            }
            var text=value as string;
            if(text==null||text.Length>limit)throw new InvalidDataException("The release has an invalid "+key+" value.");
            return text;
        }
        static bool Boolean(Dictionary<string,object> source, string key) {
            object value=Required(source,key);
            if(!(value is bool))throw new InvalidDataException("The release has an invalid "+key+" flag.");
            return (bool)value;
        }
        static long Size(Dictionary<string,object> source, long maximum) {
            object value=Required(source,"size");
            long number;
            if(value is int)number=(int)value;
            else if(value is long)number=(long)value;
            else throw new InvalidDataException("The release asset size is invalid.");
            if(number<=0||number>maximum)throw new InvalidDataException("The release asset size is outside the allowed range.");
            return number;
        }
        static Dictionary<string,object> Asset(object[] assets, string name) {
            var matches=assets.OfType<Dictionary<string,object>>().Where(asset=>Text(asset,"name",256,false).Equals(name,StringComparison.OrdinalIgnoreCase)).ToList();
            if(matches.Count!=1||Text(matches[0],"name",256)!=name)
                throw new InvalidDataException("The new release must contain exactly one "+name+" asset.");
            if(Text(matches[0],"state",32)!="uploaded")throw new InvalidDataException("The new release asset is not fully uploaded yet.");
            return matches[0];
        }
        public static UpdateRelease ParseLatest(string json, Version current) {
            current=NormalizeVersion(current);
            if(String.IsNullOrWhiteSpace(json)||Encoding.UTF8.GetByteCount(json)>MaxMetadataBytes)
                throw new InvalidDataException("The release metadata is empty or too large.");
            Dictionary<string,object> data;
            try { data=new JavaScriptSerializer{MaxJsonLength=MaxMetadataBytes,RecursionLimit=32}.DeserializeObject(json) as Dictionary<string,object>; }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException) {
                throw new InvalidDataException("GitHub returned invalid release metadata.",error);
            }
            if(data==null)throw new InvalidDataException("GitHub returned invalid release metadata.");
            if(Boolean(data,"draft")||Boolean(data,"prerelease"))return null;
            Version version; string tag=Text(data,"tag_name",32);
            if(!TryStableVersion(tag,out version))throw new InvalidDataException("The release does not use a stable version tag.");
            // Legacy releases need not contain updater assets when they are not an upgrade.
            if(version<=current)return null;
            string page=Text(data,"html_url",2048);
            if(page!=ReleasesUrl+"/tag/"+tag)throw new InvalidDataException("The release page does not belong to the official repository.");
            var assets=Required(data,"assets") as object[];
            if(assets==null||assets.Length>2000)throw new InvalidDataException("The release asset list is invalid.");
            var installer=Asset(assets,InstallerName); var checksums=Asset(assets,ChecksumName);
            string digest=Text(installer,"digest",80,false);
            if(digest.Length!=0&&(!digest.StartsWith("sha256:",StringComparison.Ordinal)||!ValidSha256(digest.Substring(7))))
                throw new InvalidDataException("The release installer digest is invalid.");
            return new UpdateRelease(version,tag,Text(data,"name",256,false),Text(data,"body",200000,false),page,
                OfficialAsset(tag,InstallerName,Text(installer,"browser_download_url",2048)),Size(installer,MaxInstallerBytes),
                digest.Length==0?"":digest.Substring(7).ToLowerInvariant(),
                OfficialAsset(tag,ChecksumName,Text(checksums,"browser_download_url",2048)),Size(checksums,MaxChecksumBytes),current);
        }
        public static string ParseInstallerChecksum(string text) {
            if(String.IsNullOrWhiteSpace(text)||Encoding.UTF8.GetByteCount(text)>MaxChecksumBytes)
                throw new InvalidDataException("The release checksum file is empty or too large.");
            string result=null; var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string raw in text.TrimStart('\uFEFF').Split(new[]{'\n'},StringSplitOptions.None)) {
                string line=raw.TrimEnd('\r'); if(String.IsNullOrWhiteSpace(line))continue;
                var match=ChecksumLine.Match(line);
                if(!match.Success||!names.Add(match.Groups[2].Value))throw new InvalidDataException("The release checksum file is malformed or contains duplicate filenames.");
                if(match.Groups[2].Value==InstallerName)result=match.Groups[1].Value.ToLowerInvariant();
            }
            if(result==null)throw new InvalidDataException("The release checksum file does not identify the installer.");
            return result;
        }
        public static string FileSha256(string path) {
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var algorithm=SHA256.Create())return BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }
        internal static DateTime RetryAt(IDictionary<string,string> headers, DateTime now) {
            string value; long seconds;
            if(headers!=null&&headers.TryGetValue("Retry-After",out value)) {
                if(Int64.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out seconds)&&seconds>=0)
                    return now.AddSeconds(Math.Max(60,Math.Min(86400,seconds)));
                DateTime parsed;
                if(DateTime.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out parsed))
                    return now.AddSeconds(Math.Max(60,Math.Min(86400,(parsed-now).TotalSeconds)));
            }
            if(headers!=null&&headers.TryGetValue("X-RateLimit-Reset",out value)&&Int64.TryParse(value,out seconds)&&seconds>0&&seconds<253402300799L) {
                DateTime reset=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(seconds);
                return now.AddSeconds(Math.Max(60,Math.Min(86400,(reset-now).TotalSeconds)));
            }
            return now.AddHours(1);
        }
    }

    internal sealed class UpdateTransfer {
        public int StatusCode;
        public long Bytes;
        public IDictionary<string,string> Headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    }
    internal interface IUpdateTransport {
        Task<UpdateTransfer> GetAsync(Uri uri, Stream destination, long maximumBytes, IProgress<UpdateProgress> progress, CancellationToken cancellation);
    }
    internal sealed class HttpUpdateTransport : IUpdateTransport {
        public Task<UpdateTransfer> GetAsync(Uri uri, Stream destination, long maximumBytes, IProgress<UpdateProgress> progress, CancellationToken cancellation) {
            return Task.Run(()=>Transfer(uri,destination,maximumBytes,progress,cancellation),cancellation);
        }
        static UpdateTransfer Transfer(Uri uri, Stream destination, long maximumBytes, IProgress<UpdateProgress> progress, CancellationToken cancellation) {
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation)) {
                timeout.CancelAfter(maximumBytes>UpdatePolicy.MaxMetadataBytes?TimeSpan.FromMinutes(10):TimeSpan.FromSeconds(45));
                try {
                    for(int redirects=0;redirects<=4;redirects++) {
                        timeout.Token.ThrowIfCancellationRequested(); UpdatePolicy.ValidateDownloadUrl(uri);
                        var request=(HttpWebRequest)WebRequest.Create(uri);
                        request.Method="GET";request.AllowAutoRedirect=false;request.Timeout=15000;request.ReadWriteTimeout=15000;
                        request.KeepAlive=false;request.UseDefaultCredentials=false;request.Credentials=null;request.PreAuthenticate=false;
                        request.UserAgent="CheckpointCompanion/"+Assembly.GetExecutingAssembly().GetName().Version+" (+"+UpdatePolicy.ReleasesUrl+")";
                        request.Accept=uri.Host=="api.github.com"?"application/vnd.github+json":"application/octet-stream";
                        if(uri.Host=="api.github.com")request.Headers["X-GitHub-Api-Version"]="2026-03-10";
                        using(timeout.Token.Register(()=>request.Abort())) {
                            HttpWebResponse response;
                            try { response=(HttpWebResponse)request.GetResponse(); }
                            catch(WebException error) {
                                timeout.Token.ThrowIfCancellationRequested();response=error.Response as HttpWebResponse;
                                if(response==null)throw new IOException("GitHub could not be reached. Check your connection and try again.",error);
                            }
                            using(response) {
                                int status=(int)response.StatusCode;
                                if(status==301||status==302||status==303||status==307||status==308) {
                                    Uri next;
                                    if(redirects==4||!Uri.TryCreate(uri,response.Headers["Location"],out next))
                                        throw new InvalidDataException("The update download redirected too many times or returned an invalid location.");
                                    UpdatePolicy.ValidateDownloadUrl(next);uri=next;continue;
                                }
                                var result=new UpdateTransfer{StatusCode=status};
                                foreach(string key in response.Headers.AllKeys)result.Headers[key]=response.Headers[key];
                                if(status!=200)return result;
                                long expected=response.ContentLength;
                                if(expected>maximumBytes)throw new InvalidDataException("The update response is larger than expected.");
                                using(var input=response.GetResponseStream()) {
                                    if(input==null)throw new IOException("GitHub returned an empty download stream.");
                                    var buffer=new byte[65536];int count;
                                    while((count=input.Read(buffer,0,buffer.Length))!=0) {
                                        timeout.Token.ThrowIfCancellationRequested();
                                        if(result.Bytes+count>maximumBytes)throw new InvalidDataException("The update response exceeded its size limit.");
                                        destination.Write(buffer,0,count);result.Bytes+=count;
                                        if(progress!=null)progress.Report(new UpdateProgress(result.Bytes,expected));
                                    }
                                }
                                if(expected>=0&&result.Bytes!=expected)throw new InvalidDataException("The update response ended before the download was complete.");
                                return result;
                            }
                        }
                    }
                    throw new InvalidDataException("The update download redirected too many times.");
                } catch(Exception error) when(error is InvalidDataException||error is WebException||error is IOException||error is OperationCanceledException) {
                    cancellation.ThrowIfCancellationRequested();
                    if(timeout.IsCancellationRequested)throw new IOException("The update request timed out. It can be retried later.",error);
                    throw;
                }
            }
        }
    }

    internal sealed class UpdateClient {
        readonly IUpdateTransport transport;
        public UpdateClient():this(new HttpUpdateTransport()){}
        internal UpdateClient(IUpdateTransport transport) { this.transport=transport??throw new ArgumentNullException("transport"); }
        public async Task<UpdateCheckResult> CheckAsync(Version current, CancellationToken cancellation) {
            try {
                using(var data=new MemoryStream()) {
                    var result=await transport.GetAsync(new Uri(UpdatePolicy.LatestUrl),data,UpdatePolicy.MaxMetadataBytes,null,cancellation).ConfigureAwait(false);
                    cancellation.ThrowIfCancellationRequested();
                    if(result.StatusCode==404)return new UpdateCheckResult(UpdateCheckStatus.NotPublished,"No stable release has been published yet.");
                    string remaining;
                    if(result.StatusCode==429||(result.StatusCode==403&&(result.Headers.TryGetValue("X-RateLimit-Remaining",out remaining)&&remaining=="0"||result.Headers.ContainsKey("Retry-After"))))
                        return new UpdateCheckResult(UpdateCheckStatus.RateLimited,"GitHub has temporarily limited update checks. Checkpoint will try again later.",retry:UpdatePolicy.RetryAt(result.Headers,DateTime.UtcNow));
                    if(result.StatusCode!=200)return new UpdateCheckResult(UpdateCheckStatus.Unavailable,"Update check failed (GitHub HTTP "+result.StatusCode+"). Your installed version is unchanged.");
                    var release=UpdatePolicy.ParseLatest(new UTF8Encoding(false,true).GetString(data.ToArray()),current);
                    return release==null?new UpdateCheckResult(UpdateCheckStatus.Current,"You have the latest available stable version."):
                        new UpdateCheckResult(UpdateCheckStatus.Available,"Checkpoint "+release.Tag+" is available.",release);
                }
            } catch(OperationCanceledException) { throw; }
            catch(Exception error) when(error is InvalidDataException||error is IOException||error is WebException||error is ArgumentException||error is InvalidOperationException) {
                return new UpdateCheckResult(UpdateCheckStatus.Unavailable,error is InvalidDataException?error.Message:"The update service could not be reached or read. Your installed version is unchanged.");
            }
        }
        public async Task<PreparedUpdate> DownloadAsync(UpdateRelease release, string stagingRoot, IProgress<UpdateProgress> progress, CancellationToken cancellation) {
            if(release==null)throw new ArgumentNullException("release");
            if(release.Version<=release.CheckedAgainst)throw new InvalidDataException("An older or identical version cannot be staged as an update.");
            cancellation.ThrowIfCancellationRequested();
            string expected;
            using(var data=new MemoryStream()) {
                var response=await transport.GetAsync(new Uri(release.ChecksumUrl),data,release.ChecksumSize,null,cancellation).ConfigureAwait(false);
                if(response.StatusCode!=200)throw new IOException("The release checksum could not be downloaded (GitHub HTTP "+response.StatusCode+").");
                if(data.Length!=release.ChecksumSize)throw new InvalidDataException("The release checksum size does not match its metadata.");
                expected=UpdatePolicy.ParseInstallerChecksum(new UTF8Encoding(false,true).GetString(data.ToArray()));
            }
            if(release.InstallerDigest.Length!=0&&!expected.Equals(release.InstallerDigest,StringComparison.Ordinal))
                throw new InvalidDataException("The installer checksum disagrees with GitHub's release digest.");
            cancellation.ThrowIfCancellationRequested();
            string directory=CreateStage(stagingRoot),part=Path.Combine(directory,UpdatePolicy.InstallerName+".part"),installer=Path.Combine(directory,UpdatePolicy.InstallerName);
            try {
                using(var output=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    var response=await transport.GetAsync(new Uri(release.InstallerUrl),output,release.InstallerSize,progress,cancellation).ConfigureAwait(false);
                    if(response.StatusCode!=200)throw new IOException("The installer could not be downloaded (GitHub HTTP "+response.StatusCode+").");
                    if(output.Length!=release.InstallerSize)throw new InvalidDataException("The downloaded installer is incomplete or its size changed.");
                    output.Flush(true);
                }
                cancellation.ThrowIfCancellationRequested();
                if(!UpdatePolicy.FileSha256(part).Equals(expected,StringComparison.Ordinal))
                    throw new InvalidDataException("The downloaded installer failed its SHA-256 integrity check. It was not installed.");
                cancellation.ThrowIfCancellationRequested();
                File.Move(part,installer);
                return new PreparedUpdate(release,directory,installer,expected);
            } catch {
                TryDelete(part);TryDelete(installer);
                try { Directory.Delete(directory,false); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                throw;
            }
        }
        static string CreateStage(string root) {
            if(String.IsNullOrWhiteSpace(root)||!Path.IsPathRooted(root))throw new InvalidDataException("The update staging folder must be an absolute local path.");
            root=Path.GetFullPath(root);
            if(root.StartsWith(@"\\",StringComparison.Ordinal))throw new InvalidDataException("The update staging folder must be on a local drive.");
            for(var directory=new DirectoryInfo(root);directory!=null;directory=directory.Parent)
                if(directory.Exists&&(directory.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("The update staging folder cannot use symbolic links or junctions.");
            Directory.CreateDirectory(root);
            for(var directory=new DirectoryInfo(root);directory!=null;directory=directory.Parent)
                if((directory.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("The update staging folder cannot use symbolic links or junctions.");
            string path=Path.Combine(root,Guid.NewGuid().ToString("N"));
            if(Directory.Exists(path)||File.Exists(path))throw new IOException("The update staging folder is already in use.");
            Directory.CreateDirectory(path);
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("The update staging folder cannot use a symbolic link.");
            return path;
        }
        static void TryDelete(string file) { try { File.Delete(file); } catch(IOException) {} catch(UnauthorizedAccessException) {} }
    }
}
