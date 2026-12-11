// Windows installer-policy tests use only fresh temporary files.
// No registry, process launch, user profile, or actual installer is accessed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace CheckpointDesktop {
    internal static class NativeUpdateInstallTests {
        static int checks;
        static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
        static readonly byte[] InstallerBytes=Encoding.UTF8.GetBytes("An inert pending installer used only for file-integrity checks.");
        static void Test(bool value,string name) { if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);checks++; }
        static void Invalid(Action action,string name) {
            try { action(); } catch(InvalidDataException) { Test(true,name);return; }
            throw new Exception(name);
        }
        static string Hash(byte[] bytes) {
            using(var algorithm=SHA256.Create())return BitConverter.ToString(algorithm.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
        static PendingUpdate Pending(string id) {
            return new PendingUpdate{StageId=id,Version="1.4.0",Sha256=Hash(InstallerBytes),Size=InstallerBytes.Length,
                ReleaseUrl=UpdatePolicy.ReleasesUrl+"/tag/v1.4.0"};
        }
        static UpdateRelease Release(string version="1.4.0",long? size=null,string digest=null) {
            return new UpdateRelease(UpdatePolicy.NormalizeVersion(new Version(version)),"v"+version,"Fixture release","",UpdatePolicy.ReleasesUrl+"/tag/v"+version,
                "https://github.com/"+UpdatePolicy.Repository+"/releases/download/v"+version+"/"+UpdatePolicy.InstallerName,
                size??InstallerBytes.Length,digest??Hash(InstallerBytes),
                "https://github.com/"+UpdatePolicy.Repository+"/releases/download/v"+version+"/"+UpdatePolicy.ChecksumName,100,new Version(1,3,0,0));
        }
        static UpdateCheckResult Available(UpdateRelease release) { return new UpdateCheckResult(UpdateCheckStatus.Available,"Fixture update",release); }
        static InstallationManifest Manifest() {
            return new InstallationManifest{format="checkpoint.installation/1",version="1.3.0",files=new List<string>{UpdateInstaller.AppName,"assets/data.json","app-defaults.json"}};
        }
        static void WriteManifest(string directory,InstallationManifest manifest) {
            File.WriteAllText(Path.Combine(directory,"installation.json"),Json.Serialize(manifest),new UTF8Encoding(false));
        }
        static void CreateInstallation(string directory) {
            Directory.CreateDirectory(Path.Combine(directory,"assets"));
            File.WriteAllText(Path.Combine(directory,UpdateInstaller.AppName),"Original inert app bytes.");
            File.WriteAllText(Path.Combine(directory,"assets","data.json"),"{\"original\":true}");
            File.WriteAllText(Path.Combine(directory,"app-defaults.json"),"{\"theme\":\"dark\"}");
            File.WriteAllText(Path.Combine(directory,"Uninstall.exe"),"Original inert uninstall bytes.");
            WriteManifest(directory,Manifest());
        }
        static void BadManifest(string directory,Action<InstallationManifest> edit,string name) {
            var manifest=Manifest();edit(manifest);WriteManifest(directory,manifest);
            try { Invalid(()=>UpdateInstaller.InstalledFiles(directory),name); }
            finally { WriteManifest(directory,Manifest()); }
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        [return:MarshalAs(UnmanagedType.I1)]
        static extern bool CreateSymbolicLink(string link,string target,int flags);

        public static int Run() {
            checks=0;
            string root=Path.Combine(Path.GetTempPath(),"checkpoint-install-tests-"+Guid.NewGuid().ToString("N"));
            var links=new List<string>();Directory.CreateDirectory(root);
            try {
                string updates=Path.Combine(root,"updates");Directory.CreateDirectory(updates);
                string stageId=Guid.NewGuid().ToString("N"),stage=UpdateInstaller.StagePath(updates,stageId);
                Test(stage==Path.Combine(updates,stageId)&&!Directory.Exists(stage),"a valid staging identifier resolves to a direct child without creating files");
                foreach(string id in new[]{"", "../outside", "a/b",new string('A',32),Guid.NewGuid().ToString("D"),new string('a',31),new string('a',32)+"\n"})
                    Invalid(()=>UpdateInstaller.StagePath(updates,id),"noncanonical or escaping pending-stage identifiers are rejected");
                Test(UpdateInstaller.ReleaseVersion("1.4.0")==new Version(1,4,0),"pending installer versions use canonical three-part version numbers");
                foreach(string value in new[]{"v1.4.0","1.4.0-beta","01.4.0","1.4.0.0","1.4","1.4.0\n","65536.0.0","../1.4.0"})
                    Invalid(()=>UpdateInstaller.ReleaseVersion(value),"invalid pending installer version is rejected: "+value.Replace("\n","\\n"));
                Directory.CreateDirectory(stage);string installer=Path.Combine(stage,UpdateInstaller.InstallerName);File.WriteAllBytes(installer,InstallerBytes);
                var pending=Pending(stageId);UpdateInstaller.ValidatePending(pending,updates,true);
                Test(true,"a complete pending installer must match its declared size and SHA-256");
                pending.Sha256=pending.Sha256.ToUpperInvariant();UpdateInstaller.ValidatePending(pending,updates,true);
                Test(true,"canonical uppercase checksum bytes remain valid");
                pending=Pending(stageId);pending.Sha256=new string('a',64);
                Invalid(()=>UpdateInstaller.ValidatePending(pending,updates,true),"a changed installer checksum prevents installation");
                pending=Pending(stageId);pending.Size++;
                Invalid(()=>UpdateInstaller.ValidatePending(pending,updates,true),"a pending installer size mismatch prevents installation");
                pending=Pending(stageId);pending.Sha256="not-a-sha256";
                Invalid(()=>UpdateInstaller.ValidatePending(pending,updates,true),"invalid pending checksum metadata is rejected");
                pending=Pending(stageId);pending.Size=0;
                Invalid(()=>UpdateInstaller.ValidatePending(pending,updates,true),"empty pending installer metadata is rejected");
                pending=Pending(stageId);pending.Size=513L*1024*1024;
                Invalid(()=>UpdateInstaller.ValidatePending(pending,updates,true),"oversized pending installer metadata is rejected");
                File.Delete(installer);
                Invalid(()=>UpdateInstaller.ValidatePending(Pending(stageId),updates,true),"a deleted installer cannot remain ready for installation");
                File.WriteAllBytes(installer,InstallerBytes);

                string directory=Path.Combine(root,"Application folder with spaces");CreateInstallation(directory);
                Test(UpdateInstaller.LocalDirectory(directory+Path.DirectorySeparatorChar)==directory,"local installation paths preserve spaces and normalize only their trailing separator");
                foreach(string invalid in new[]{"relative-app",@"\\server\share\Checkpoint",@"\\?\C:\Checkpoint",@"\\.\C:\Checkpoint",
                    Path.GetPathRoot(directory),Path.Combine(directory,"item:stream"),Path.Combine(directory,"trailing."),
                    Path.Combine(directory,"trailing "),Path.Combine(directory,"..","outside"),directory+"\n",directory+"\"bad"})
                    Invalid(()=>UpdateInstaller.LocalDirectory(invalid),"unsafe installation directory is rejected");
                Test(UpdateInstaller.PayloadPath(directory,"assets/data.json")==Path.Combine(directory,"assets","data.json"),"manifest paths resolve inside the installation using forward slashes");
                foreach(string invalid in new[]{"../outside", "assets/../../outside", "/outside",@"C:\outside", @"assets\data.json", "assets//data.json",
                    "assets/./data.json","assets/item:stream","assets/trailing.","assets/trailing ","assets/bad\nname","assets/bad\"name"})
                    Invalid(()=>UpdateInstaller.PayloadPath(directory,invalid),"escaping or ambiguous installed-file paths are rejected");
                string arguments=UpdateInstaller.InstallerArguments(directory);
                Test(arguments=="/S /D="+directory&&arguments.IndexOf('"')<0,"silent installer arguments leave the space-containing /D directory last and unquoted as NSIS requires");
                var info=UpdateInstaller.InstallerStartInfo(installer,directory,stage);
                Test(!info.UseShellExecute&&info.CreateNoWindow&&info.FileName==installer&&info.Arguments==arguments&&info.WorkingDirectory==stage,
                    "the installer launch description runs the verified file directly without a shell");

                var owned=UpdateInstaller.InstalledFiles(directory);
                var expected=new HashSet<string>(Manifest().files,StringComparer.OrdinalIgnoreCase){"installation.json","Uninstall.exe"};
                Test(expected.SetEquals(owned)&&owned.Count==expected.Count,"the installation manifest adds only its own manifest and uninstaller to the owned payload");
                BadManifest(directory,m=>m.version="1.3.0-preview","unstable installation-manifest versions are rejected before backup");
                BadManifest(directory,m=>m.format="checkpoint.installation/99","unknown installation-manifest formats are rejected");
                BadManifest(directory,m=>m.files.Add("ASSETS/DATA.JSON"),"case-insensitive duplicate owned paths are rejected");
                BadManifest(directory,m=>m.files.Add("installation.json"),"a manifest cannot duplicate its implicit own file");
                BadManifest(directory,m=>m.files.Remove(UpdateInstaller.AppName),"a manifest without the application executable is rejected");
                BadManifest(directory,m=>m.files.Add("assets/missing.json"),"a manifest with a missing owned file is rejected");
                BadManifest(directory,m=>m.files.Add("../outside.txt"),"a manifest cannot refer to files outside the installation");
                string legacy=Path.Combine(root,"legacy");Directory.CreateDirectory(legacy);
                Invalid(()=>UpdateInstaller.InstalledFiles(legacy),"an installation without a file manifest requires the full installer");

                string unrelated=Path.Combine(directory,"my-notes.txt");File.WriteAllText(unrelated,"Keep this user-owned file.");
                var expectedBackup=new HashSet<string>(expected,StringComparer.OrdinalIgnoreCase){"my-notes.txt"};
                var before=expectedBackup.ToDictionary(name=>name,name=>File.ReadAllBytes(UpdateInstaller.PayloadPath(directory,name)),StringComparer.OrdinalIgnoreCase);
                string backup=Path.Combine(root,"backup");var copied=UpdateInstaller.BackupInstallation(directory,backup);
                var backupFiles=Directory.EnumerateFiles(backup,"*",SearchOption.AllDirectories).Select(path=>path.Substring(backup.Length+1).Replace('\\','/')).ToList();
                Test(expectedBackup.SetEquals(copied)&&expectedBackup.SetEquals(backupFiles),"backup protects every preexisting installation-folder file, including user-added files");
                Test(copied.All(name=>File.ReadAllBytes(UpdateInstaller.PayloadPath(backup,name)).SequenceEqual(before[name])),"backup preserves the exact bytes of each protected file");
                foreach(string name in copied)File.WriteAllText(UpdateInstaller.PayloadPath(directory,name),"Changed by an interrupted update: "+name);
                string newUnrelated=Path.Combine(directory,"new-user-file.txt");File.WriteAllText(newUnrelated,"Do not remove this file.");
                Directory.CreateDirectory(Path.Combine(directory,"routes"));
                string newRoute=Path.Combine(directory,"routes","new-release.json"),newUserRoute=Path.Combine(directory,"routes","my-new-route.json");
                File.WriteAllText(newRoute,"{\"addedByUpdate\":true}");File.WriteAllText(newUserRoute,"{\"userOwned\":true}");
                var replacement=Manifest();replacement.version="1.4.0";replacement.files.Add("routes/new-release.json");replacement.files.Add("my-notes.txt");WriteManifest(directory,replacement);
                bool cleaned=UpdateInstaller.RestoreInstallation(directory,backup,copied);
                Test(copied.All(name=>File.ReadAllBytes(UpdateInstaller.PayloadPath(directory,name)).SequenceEqual(before[name])),"rollback restores every protected file to its exact previous bytes");
                Test(File.ReadAllText(unrelated)=="Keep this user-owned file."&&File.ReadAllText(newUnrelated)=="Do not remove this file.","rollback restores user-added files overwritten by the installer and preserves new unrelated files");
                Test(cleaned&&!File.Exists(newRoute)&&File.ReadAllText(newUserRoute)=="{\"userOwned\":true}","rollback removes newly declared release files while retaining unlisted files in the same folder");
                bool backupRejected=false;try { UpdateInstaller.BackupInstallation(directory,backup); } catch(IOException) { backupRejected=true; }
                Test(backupRejected&&copied.All(name=>File.ReadAllBytes(UpdateInstaller.PayloadPath(backup,name)).SequenceEqual(before[name])),"an existing recovery backup is not overwritten by a retry");
                string outside=Path.Combine(root,"outside.txt");File.WriteAllText(outside,"Outside fixture remains unchanged.");
                Invalid(()=>UpdateInstaller.RestoreInstallation(directory,backup,new[]{"../outside.txt"}),"rollback refuses paths that escape its installation root");
                Test(File.ReadAllText(outside)=="Outside fixture remains unchanged.","an invalid rollback path leaves the outside file untouched");
                Test(copied.All(name=>File.Exists(UpdateInstaller.PayloadPath(directory,name))&&File.ReadAllBytes(UpdateInstaller.PayloadPath(directory,name)).SequenceEqual(before[name])),"invalid rollback paths are rejected before changing any protected files");
                byte[] beforeInvalidRequest=Encoding.UTF8.GetBytes("Preserve this current file when the rollback request is invalid.");
                string app=Path.Combine(directory,UpdateInstaller.AppName);File.WriteAllBytes(app,beforeInvalidRequest);
                Invalid(()=>UpdateInstaller.RestoreInstallation(directory,backup,new[]{UpdateInstaller.AppName,"../outside.txt"}),"a mixed valid and escaping rollback list is rejected as a whole");
                Test(File.ReadAllBytes(app).SequenceEqual(beforeInvalidRequest),"the complete rollback list is validated before its first file is copied");
                File.WriteAllBytes(app,before[UpdateInstaller.AppName]);
                replacement=Manifest();replacement.version="1.4.0";replacement.files.Add("../outside.txt");WriteManifest(directory,replacement);
                File.WriteAllText(app,"Partially replaced application bytes.");
                Test(!UpdateInstaller.RestoreInstallation(directory,backup,copied,new Version(1,4,0)),"an invalid replacement manifest reports incomplete cleanup without blocking restoration");
                Test(copied.All(name=>File.ReadAllBytes(UpdateInstaller.PayloadPath(directory,name)).SequenceEqual(before[name]))&&File.ReadAllText(outside)=="Outside fixture remains unchanged.",
                    "invalid replacement paths still restore every protected file without touching outside files");

                pending=Pending(stageId);
                Test(!UpdateInstaller.KeepPending(null,Available(Release())),"there is no fallback update when no verified update is staged");
                Test(UpdateInstaller.KeepPending(pending,new UpdateCheckResult(UpdateCheckStatus.Unavailable,"offline"))&&
                    UpdateInstaller.KeepPending(pending,new UpdateCheckResult(UpdateCheckStatus.RateLimited,"rate limit")),"temporary network and quota failures preserve an already verified pending update");
                Test(!UpdateInstaller.KeepPending(pending,new UpdateCheckResult(UpdateCheckStatus.Current,"current"))&&
                    !UpdateInstaller.KeepPending(pending,new UpdateCheckResult(UpdateCheckStatus.NotPublished,"withdrawn")),"an authoritative current or withdrawn release clears the pending update");
                Test(!UpdateInstaller.KeepPending(pending,Available(Release("1.3.5"))),"a pending version newer than the latest published release is no longer offered");
                Test(UpdateInstaller.KeepPending(pending,Available(Release("1.5.0"))),"a verified older pending version remains a fallback while a newer version is available");
                Test(UpdateInstaller.KeepPending(pending,Available(Release())),"unchanged release size and digest retain a verified pending update");
                Test(!UpdateInstaller.KeepPending(pending,Available(Release(size:InstallerBytes.Length+1))),"replaced same-version assets with changed sizes invalidate the pending update");
                Test(!UpdateInstaller.KeepPending(pending,Available(Release(digest:new string('a',64)))),"replaced same-version assets with changed digests invalidate the pending update");
                pending.Sha256=pending.Sha256.ToUpperInvariant();
                Test(UpdateInstaller.KeepPending(pending,Available(Release())),"digest matching for a retained update is case insensitive");
                Test(UpdateInstaller.KeepPending(pending,Available(Release(digest:""))),"a release without an API digest can retain its previously checksum-verified download");

                string linked=Path.Combine(root,"linked-app");
                if(Environment.OSVersion.Platform==PlatformID.Win32NT&&CreateSymbolicLink(linked,directory,3)) {
                    links.Add(linked);
                    Invalid(()=>UpdateInstaller.LocalDirectory(linked),"installation directory symlinks are rejected");
                    Invalid(()=>UpdateInstaller.RequireNoLinks(Path.Combine(linked,UpdateInstaller.AppName)),"a parent directory symlink cannot redirect an owned update file");
                    Invalid(()=>UpdateInstaller.PayloadPath(root,"linked-app/"+UpdateInstaller.AppName),"manifest paths cannot follow a symlink within the payload root");
                    Invalid(()=>UpdateInstaller.InstalledFiles(linked),"installed-file manifests cannot be loaded through a symlink");
                    string unlistedLink=Path.Combine(directory,"unlisted-link");
                    if(CreateSymbolicLink(unlistedLink,legacy,3)) {
                        links.Add(unlistedLink);
                        Invalid(()=>UpdateInstaller.BackupInstallation(directory,Path.Combine(root,"linked-backup")),"whole-folder backups reject even unlisted empty directory symlinks");
                    }
                } else {
                    Console.WriteLine("SKIP installer symlink checks: unprivileged directory symlink creation is unavailable (error "+Marshal.GetLastWin32Error()+").");
                }
            } finally {
                foreach(string link in links)if(Directory.Exists(link))Directory.Delete(link,false);
                Directory.Delete(root,true);
            }
            return checks;
        }
    }
}
