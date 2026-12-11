using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace CheckpointDesktop {
    internal sealed class PendingUpdate {
        public string StageId, Version, Sha256, ReleaseUrl;
        public long Size;
    }
    internal sealed class UpdateApplyTicket {
        public PendingUpdate Update;
        public string TargetDirectory;
        public int ParentId;
        public long ParentStartedTicks;
        public bool Restart;
    }
    internal sealed class UpdateOutcome {
        public string StageId, Version, Message, FinishedUtc;
        public bool Success;
    }
    internal sealed class InstallationManifest {
        public string format, version;
        public List<string> files;
    }
    internal static class UpdateInstaller {
        internal const string GuardName = @"Local\CheckpointCompanionUpdate-66BDC614";
        internal const string AppMutexName = @"Local\CheckpointCompanion-66BDC614";
        internal const string InstallerName = "CheckpointCompanion-Setup.exe";
        internal const string AppName = "CheckpointCompanion.exe";
        internal static readonly string UpdateRoot = Path.Combine(Disk.Root, "Updates");
        static readonly string PendingPath = Path.Combine(UpdateRoot, "pending.json");
        static readonly string ResultPath = Path.Combine(UpdateRoot, "result.json");
        internal static Version CurrentVersion { get { var v=Assembly.GetExecutingAssembly().GetName().Version;return new Version(v.Major,v.Minor,Math.Max(0,v.Build)); } }

        internal static string LocalDirectory(string path) {
            if(String.IsNullOrWhiteSpace(path)||path.Any(c=>Char.IsControl(c)||c=='"')||!Regex.IsMatch(path,@"^[A-Za-z]:[\\/]")||
               path.Substring(2).Contains(":")||path.Substring(3).Split('\\','/').Any(p=>p.Length>0&&(p.EndsWith(".",StringComparison.Ordinal)||p.EndsWith(" ",StringComparison.Ordinal))))
                throw new InvalidDataException("Updates require a local Windows installation folder.");
            string full=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            if(full.Length<=3)throw new InvalidDataException("The drive root is not an application folder.");
            RequireNoLinks(full);return full;
        }
        internal static void RequireNoLinks(string path) {
            string full=Path.GetFullPath(path);
            for(string item=full;!String.IsNullOrEmpty(item);item=Path.GetDirectoryName(item)) {
                if((File.Exists(item)||Directory.Exists(item))&&(File.GetAttributes(item)&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidDataException("Update files cannot use symbolic links or junctions.");
                if(item==Path.GetPathRoot(item))break;
            }
        }
        internal static string StagePath(string root,string id) {
            if(!Regex.IsMatch(id??"",@"\A[0-9a-f]{32}\z"))throw new InvalidDataException("Invalid update staging identifier.");
            RequireNoLinks(root);string path=Path.Combine(Path.GetFullPath(root),id);RequireNoLinks(path);return path;
        }
        internal static string PayloadPath(string root,string relative) {
            if(String.IsNullOrWhiteSpace(relative)||relative.Length>512||relative.IndexOf('\\')>=0||relative.Any(c=>Char.IsControl(c)||c==':'||c=='"')||
               relative.StartsWith("/",StringComparison.Ordinal)||relative.Split('/').Any(p=>p==""||p=="."||p==".."||p.EndsWith(".",StringComparison.Ordinal)||p.EndsWith(" ",StringComparison.Ordinal)))
                throw new InvalidDataException("Invalid installed-file path.");
            string path=Path.GetFullPath(Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar)));
            if(!path.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Installed-file path escapes the application folder.");
            RequireNoLinks(path);return path;
        }
        static RegistryView UserRegistryView { get { return Environment.Is64BitOperatingSystem?RegistryView.Registry64:RegistryView.Registry32; } }
        internal static string RegisteredDirectory() {
            using(var user=RegistryKey.OpenBaseKey(RegistryHive.CurrentUser,UserRegistryView))
            using(var key=user.OpenSubKey(@"Software\CheckpointCompanion\Installer")) {
                string value=key==null?null:key.GetValue("Directory") as string;
                return String.IsNullOrWhiteSpace(value)?null:LocalDirectory(value);
            }
        }
        internal static bool IsInstalledCopy(string directory) {
            try {
                string registered=RegisteredDirectory();
                return registered!=null&&String.Equals(registered,LocalDirectory(directory),StringComparison.OrdinalIgnoreCase)&&
                    !String.Equals(registered,UpdateRoot,StringComparison.OrdinalIgnoreCase)&&
                    !UpdateRoot.StartsWith(registered+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&
                    !registered.StartsWith(UpdateRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&
                    File.Exists(Path.Combine(registered,AppName))&&File.Exists(Path.Combine(registered,"Uninstall.exe"));
            }catch(Exception e) when(e is IOException||e is InvalidDataException||e is UnauthorizedAccessException||e is ArgumentException||e is System.Security.SecurityException){return false;}
        }
        internal static bool UpdateIsRunning() {
            try {using(var guard=Mutex.OpenExisting(GuardName)){bool acquired=false;try{acquired=guard.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
                if(acquired)guard.ReleaseMutex();return !acquired;}}
            catch(WaitHandleCannotBeOpenedException){return false;}
            catch(UnauthorizedAccessException){return true;}
        }
        internal static Version ReleaseVersion(string text) {
            Version result;
            if(!Regex.IsMatch(text??"",@"\A(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z")||!Version.TryParse(text,out result)||
               result.Major>65535||result.Minor>65535||result.Build>65535)throw new InvalidDataException("Invalid pending update version.");
            return result;
        }
        internal static void ValidatePending(PendingUpdate update,string root,bool verifyFile) {
            if(update==null||update.Size<=0||update.Size>512L*1024*1024||!Regex.IsMatch(update.Sha256??"",@"\A[0-9a-fA-F]{64}\z"))
                throw new InvalidDataException("The pending update record is invalid.");
            ReleaseVersion(update.Version);
            string file=Path.Combine(StagePath(root,update.StageId),InstallerName);RequireNoLinks(file);
            if(!File.Exists(file)||new FileInfo(file).Length!=update.Size)throw new InvalidDataException("The downloaded installer is missing or incomplete. Download it again.");
            if(verifyFile)using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))using(var sha=SHA256.Create())
                if(!String.Equals(BitConverter.ToString(sha.ComputeHash(input)).Replace("-",""),update.Sha256,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The downloaded installer failed its checksum. Download it again.");
        }
        static T ReadJson<T>(string path) where T:class {
            RequireNoLinks(path);if(!File.Exists(path))return null;
            if(new FileInfo(path).Length>1024*1024)throw new InvalidDataException("Update metadata is too large.");
            return new JavaScriptSerializer{MaxJsonLength=1024*1024}.Deserialize<T>(File.ReadAllText(path));
        }
        internal static PendingUpdate SavePending(PreparedUpdate prepared) {
            if(prepared==null||prepared.Release==null)throw new InvalidDataException("No verified update has been downloaded.");
            string id=new DirectoryInfo(prepared.StageDirectory).Name;
            string stage=StagePath(UpdateRoot,id);
            if(!String.Equals(Path.GetFullPath(prepared.StageDirectory),stage,StringComparison.OrdinalIgnoreCase)||
               !String.Equals(Path.GetFullPath(prepared.InstallerPath),Path.Combine(stage,InstallerName),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The installer is outside its update staging folder.");
            var update=new PendingUpdate{StageId=id,Version=prepared.Release.Version.ToString(3),Sha256=prepared.Sha256,
                Size=prepared.Release.InstallerSize,ReleaseUrl=prepared.Release.PageUrl};
            ValidatePending(update,UpdateRoot,true);Directory.CreateDirectory(UpdateRoot);Disk.Write(PendingPath,update);return update;
        }
        internal static PendingUpdate LoadPending() {
            var update=ReadJson<PendingUpdate>(PendingPath);if(update==null)return null;
            if(ReleaseVersion(update.Version)<=CurrentVersion){File.Delete(PendingPath);return null;}
            ValidatePending(update,UpdateRoot,true);return update;
        }
        internal static UpdateOutcome LastOutcome() {try{return ReadJson<UpdateOutcome>(ResultPath);}catch{return null;}}
        internal static void ForgetPending() {RequireNoLinks(PendingPath);if(File.Exists(PendingPath))File.Delete(PendingPath);}
        internal static bool KeepPending(PendingUpdate pending,UpdateCheckResult check) {
            if(pending==null)return false;
            if(check.Status==UpdateCheckStatus.Unavailable||check.Status==UpdateCheckStatus.RateLimited)return true;
            if(check.Status!=UpdateCheckStatus.Available||check.Release==null)return false;
            Version staged=ReleaseVersion(pending.Version),latest=UpdatePolicy.NormalizeVersion(check.Release.Version);
            int compared=UpdatePolicy.NormalizeVersion(staged).CompareTo(latest);
            if(compared>0)return false;
            return compared<0||(pending.Size==check.Release.InstallerSize&&(String.IsNullOrEmpty(check.Release.InstallerDigest)||
                String.Equals(pending.Sha256,check.Release.InstallerDigest,StringComparison.OrdinalIgnoreCase)));
        }
        internal static void StartWorker(PendingUpdate update,bool restart) {
            string current=LocalDirectory(AppDomain.CurrentDomain.BaseDirectory);
            if(!IsInstalledCopy(current))throw new InvalidOperationException("Automatic installation is available for the installed copy. Open the installer to set up this portable copy.");
            ValidatePending(update,UpdateRoot,true);
            if(ReleaseVersion(update.Version)<=CurrentVersion)throw new InvalidOperationException("This update is not newer than the running app.");
            if(UpdateIsRunning())throw new InvalidOperationException("An update is already being installed.");
            string stage=StagePath(UpdateRoot,update.StageId),worker=Path.Combine(stage,"CheckpointUpdateWorker.exe");
            RequireNoLinks(worker);File.Copy(Assembly.GetExecutingAssembly().Location,worker,true);
            string config=Assembly.GetExecutingAssembly().Location+".config";
            if(File.Exists(config)){RequireNoLinks(config);RequireNoLinks(worker+".config");File.Copy(config,worker+".config",true);}
            using(var parent=Process.GetCurrentProcess())Disk.Write(Path.Combine(stage,"apply.json"),new UpdateApplyTicket{Update=update,TargetDirectory=current,
                ParentId=parent.Id,ParentStartedTicks=parent.StartTime.ToUniversalTime().Ticks,Restart=restart});
            using(var process=Process.Start(new ProcessStartInfo(worker,"--apply-update "+update.StageId){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=stage})) {
                if(process==null)throw new IOException("The update worker could not start.");
            }
        }
        internal static List<string> InstalledFiles(string directory) {
            var manifest=ReadJson<InstallationManifest>(Path.Combine(directory,"installation.json"));
            if(manifest==null||manifest.format!="checkpoint.installation/1"||manifest.files==null||manifest.files.Count==0||manifest.files.Count>10000)
                throw new InvalidDataException("This installation needs the full installer before automatic updates can be applied.");
            ReleaseVersion(manifest.version);
            var files=new List<string>(manifest.files){"installation.json"};
            if(File.Exists(Path.Combine(directory,"Uninstall.exe")))files.Add("Uninstall.exe");
            if(!files.Contains(AppName)||files.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=files.Count)
                throw new InvalidDataException("The installed-file manifest is invalid.");
            foreach(string relative in files){string path=PayloadPath(directory,relative);if(!File.Exists(path))throw new InvalidDataException("An installed file is missing: "+relative);}
            return files;
        }
        internal static List<string> BackupInstallation(string directory,string backup) {
            RequireNoLinks(backup);if(Directory.Exists(backup))throw new IOException("This update already has a backup. Download a fresh update before retrying.");
            InstalledFiles(directory);
            // Protect user-added files inside the application folder as well as owned payload files.
            var files=new List<string>();var folders=new Stack<string>();folders.Push(directory);long total=0;
            while(folders.Count>0)foreach(string entry in Directory.EnumerateFileSystemEntries(folders.Pop())) {
                RequireNoLinks(entry);if(Directory.Exists(entry)){folders.Push(entry);continue;}
                string relative=entry.Substring(directory.TrimEnd(Path.DirectorySeparatorChar).Length+1).Replace(Path.DirectorySeparatorChar,'/');
                PayloadPath(directory,relative);files.Add(relative);total+=new FileInfo(entry).Length;
                if(files.Count>10000||total>1024L*1024*1024)throw new IOException("The application folder is too large for an automatic backup. Use the full installer.");
            }
            Directory.CreateDirectory(backup);
            foreach(string relative in files){string to=PayloadPath(backup,relative);Directory.CreateDirectory(Path.GetDirectoryName(to));File.Copy(PayloadPath(directory,relative),to,false);}
            return files;
        }
        internal static bool RestoreInstallation(string directory,string backup,IEnumerable<string> files,Version attemptedVersion=null) {
            var originals=files==null?new List<string>():files.ToList();
            var original=new HashSet<string>(originals,StringComparer.OrdinalIgnoreCase);var added=new List<string>();bool complete=false;
            if(originals.Count==0||originals.Count>10000||original.Count!=originals.Count)throw new InvalidDataException("Invalid backup file list.");
            foreach(string relative in original){PayloadPath(directory,relative);if(!File.Exists(PayloadPath(backup,relative)))throw new InvalidDataException("A backup file is missing: "+relative);}
            try {
                var newer=ReadJson<InstallationManifest>(Path.Combine(directory,"installation.json"));
                var older=ReadJson<InstallationManifest>(Path.Combine(backup,"installation.json"));
                if(newer!=null&&newer.format=="checkpoint.installation/1"&&newer.files!=null&&newer.files.Count<=10000&&older!=null&&
                   ReleaseVersion(newer.version)>ReleaseVersion(older.version)&&(attemptedVersion==null||ReleaseVersion(newer.version)==attemptedVersion)) {
                    if(newer.files.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=newer.files.Count)throw new InvalidDataException("Duplicate update file paths.");
                    foreach(string relative in newer.files){PayloadPath(directory,relative);if(!original.Contains(relative))added.Add(relative);}
                    complete=true;
                }
            }catch(Exception e) when(e is IOException||e is InvalidDataException||e is ArgumentException||e is InvalidOperationException){added.Clear();}
            foreach(string relative in original){string to=PayloadPath(directory,relative);Directory.CreateDirectory(Path.GetDirectoryName(to));File.Copy(PayloadPath(backup,relative),to,true);}
            foreach(string relative in added){string path=PayloadPath(directory,relative);if(File.Exists(path))File.Delete(path);}
            return complete;
        }
        internal static string InstallerArguments(string directory) {return "/S /D="+LocalDirectory(directory);}
        internal static ProcessStartInfo InstallerStartInfo(string installerPath,string directory,string workingDirectory) {
            return new ProcessStartInfo(installerPath,InstallerArguments(directory)){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=workingDirectory};
        }
        static Version ExecutableVersion(string path) {var info=FileVersionInfo.GetVersionInfo(path);return new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart);}
        static void Record(PendingUpdate update,bool success,string message) {
            Directory.CreateDirectory(UpdateRoot);RequireNoLinks(UpdateRoot);Disk.Write(ResultPath,new UpdateOutcome{StageId=update==null?"":update.StageId,
                Version=update==null?"":update.Version,Success=success,Message=message,FinishedUtc=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)});
        }
        static void RestoreRegistryVersion(string version) {
            using(var user=RegistryKey.OpenBaseKey(RegistryHive.CurrentUser,UserRegistryView)) {
                using(var key=user.OpenSubKey(@"Software\CheckpointCompanion\Installer",true)){if(key!=null)key.SetValue("Version",version);}
                using(var key=user.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion",true)){if(key!=null)key.SetValue("DisplayVersion",version);}
            }
        }
        internal static bool TryRunWorker(string[] args) {
            if(args.Length==0||args[0]!="--apply-update")return false;
            PendingUpdate update=null;bool owned=false,restart=false;string target=null;
            using(var guard=new Mutex(false,GuardName))try {
                try{owned=guard.WaitOne(0);}catch(AbandonedMutexException){owned=true;}
                if(!owned)return true;
                if(args.Length!=2)throw new InvalidDataException("Invalid update worker arguments.");
                string stage=StagePath(UpdateRoot,args[1]);
                if(!String.Equals(Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar),stage,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The update worker must run from its staging folder.");
                var ticket=ReadJson<UpdateApplyTicket>(Path.Combine(stage,"apply.json"));
                if(ticket==null||ticket.Update==null||ticket.Update.StageId!=args[1]||ticket.ParentId<=0||ticket.ParentStartedTicks<=0)
                    throw new InvalidDataException("Invalid update installation request.");
                update=ticket.Update;target=LocalDirectory(ticket.TargetDirectory);
                if(!IsInstalledCopy(target))throw new InvalidDataException("The installed application folder changed. Use the full installer.");
                using(var parent=FindParent(ticket.ParentId))if(parent!=null) {
                    try {
                        if(!parent.HasExited&&parent.StartTime.ToUniversalTime().Ticks==ticket.ParentStartedTicks) {
                            if(!String.Equals(Path.GetFullPath(parent.MainModule.FileName),Path.Combine(target,AppName),StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("The update was not requested by the installed application.");
                            if(!parent.WaitForExit(120000))throw new IOException("Checkpoint did not close in time. The update remains downloaded.");
                        }
                    }catch(InvalidOperationException){if(!parent.HasExited)throw;}
                    catch(System.ComponentModel.Win32Exception){if(!parent.HasExited)throw;}
                }
                if(ApplicationMutexExists())throw new IOException("Checkpoint was reopened before installation. Close it and try the update again.");
                ValidatePending(update,UpdateRoot,true);Version before=ExecutableVersion(Path.Combine(target,AppName)),wanted=ReleaseVersion(update.Version);
                if(wanted<=before){Record(update,true,"The installed application already has this version or a newer one.");restart=ticket.Restart;}
                else {
                    string backup=Path.Combine(stage,"backup");var files=BackupInstallation(target,backup);
                    try {
                        using(var input=new FileStream(Path.Combine(stage,InstallerName),FileMode.Open,FileAccess.Read,FileShare.Read)) {
                            // Keep the verified installer locked against replacement until its process exits.
                            using(var hash=SHA256.Create())if(!String.Equals(BitConverter.ToString(hash.ComputeHash(input)).Replace("-",""),update.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Installer checksum changed.");
                            using(var installer=Process.Start(InstallerStartInfo(Path.Combine(stage,InstallerName),target,stage))) {
                                if(installer==null)throw new IOException("The installer could not start.");
                                installer.WaitForExit();if(installer.ExitCode!=0)throw new IOException("Installer returned exit code "+installer.ExitCode+".");
                            }
                        }
                        if(ExecutableVersion(Path.Combine(target,AppName))!=wanted)throw new IOException("The installed version does not match the downloaded release.");
                        Record(update,true,"Checkpoint updated to "+update.Version+".");restart=ticket.Restart;
                    }catch(Exception failure) {
                        bool complete;
                        try{complete=RestoreInstallation(target,backup,files,wanted);RestoreRegistryVersion(before.ToString(3));}
                        catch(Exception rollback){throw new IOException("Update failed and some application files could not be restored. Run the full installer. "+rollback.Message,failure);}
                        throw new IOException("Update failed; the previous application files were restored."+(complete?" New update files were removed.":" The failed release did not provide a complete installed-file list; additional files may need the full installer.")+" Download the update again. "+failure.Message,failure);
                    }
                }
                var pending=ReadJson<PendingUpdate>(PendingPath);if(pending!=null&&pending.StageId==update.StageId)File.Delete(PendingPath);
            }catch(Exception error) {try{Record(update,false,error.Message);}catch{} }
            finally {if(owned)guard.ReleaseMutex();}
            if(restart&&target!=null)try{Process.Start(new ProcessStartInfo(Path.Combine(target,AppName)){UseShellExecute=false,WorkingDirectory=target});}catch(Exception error){try{Record(update,true,"Update installed; open Checkpoint from the Start menu. "+error.Message);}catch{}}
            return true;
        }
        static Process FindParent(int id) {try{return Process.GetProcessById(id);}catch(ArgumentException){return null;}}
        static bool ApplicationMutexExists() {try{using(var app=Mutex.OpenExisting(AppMutexName))return true;}catch(WaitHandleCannotBeOpenedException){return false;}}
        internal static void CleanSuccessfulStage() {
            var result=LastOutcome();if(result==null||!result.Success||ReleaseVersion(result.Version)>CurrentVersion)return;
            string stage=StagePath(UpdateRoot,result.StageId);if(!Directory.Exists(stage))return;
            // Refuse recursive deletion if anything in our unique staging folder is a link.
            var stack=new Stack<string>();stack.Push(stage);
            while(stack.Count>0)foreach(string entry in Directory.EnumerateFileSystemEntries(stack.Pop())){RequireNoLinks(entry);if(Directory.Exists(entry))stack.Push(entry);}
            Directory.Delete(stage,true);
        }
    }
}
