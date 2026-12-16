using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class SixM {
    internal class Release { public int schema; public string version; public string url; public string sha256; public long size; }
    const string Origin = "https://sixm.win";
    static string Root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    static readonly string Self = System.Reflection.Assembly.GetExecutingAssembly().Location;
    static SixM() {
        try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288; }
        catch (NotSupportedException) { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
    }
    static string SafePath(string path) {
        if (String.IsNullOrEmpty(path) || path.IndexOfAny(new[] { '"', '\r', '\n', '\0' }) >= 0)
            throw new InvalidDataException("Invalid installation path.");
        return Path.GetFullPath(path).TrimEnd('\\');
    }
    internal static string Quote(string path) {
        string clean = SafePath(path);
        int trailing = 0;
        for (int i = clean.Length - 1; i >= 0 && clean[i] == '\\'; i--) trailing++;
        return "\"" + clean + new string('\\', trailing) + "\"";
    }
    static byte[] Fetch(string url, long limit, Stream destination) {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.AllowAutoRedirect = false; request.Timeout = 12000; request.ReadWriteTimeout = 20000;
        using (var response = (HttpWebResponse)request.GetResponse())
        using (var input = response.GetResponseStream())
        using (var memory = new MemoryStream()) {
            if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > limit) throw new IOException("Unexpected update response.");
            Stream output = destination ?? memory; var buffer = new byte[81920]; long length = 0; int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) > 0) {
                length += n;
                if (length > limit) throw new InvalidDataException("Update exceeded declared size.");
                output.Write(buffer, 0, n);
            }
            if (destination != null && length != limit) throw new EndOfStreamException("Incomplete update.");
            return destination == null ? memory.ToArray() : null;
        }
    }
    internal static Release Inspect(byte[] envelope, string pin) {
        if (!Regex.IsMatch(pin,"^[a-fA-F0-9]{64}$")) throw new InvalidDataException("Update signing identity is not configured.");
        var cms = new SignedCms(); cms.Decode(envelope);
        if (cms.SignerInfos.Count != 1) throw new InvalidDataException("Expected one release signature.");
        var signer = cms.SignerInfos[0];
        if (signer.Certificate == null || signer.DigestAlgorithm.Value != "2.16.840.1.101.3.4.2.1") throw new InvalidDataException("Invalid release signature.");
        using (var sha = SHA256.Create())
            if (!String.Equals(InstallStore.Hex(sha.ComputeHash(signer.Certificate.RawData)), pin, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Untrusted release signer.");
        DateTime now = DateTime.UtcNow;
        if (now < signer.Certificate.NotBefore.ToUniversalTime() || now > signer.Certificate.NotAfter.ToUniversalTime())
            throw new InvalidDataException("Release signing certificate is outside its validity window.");
        cms.CheckSignature(true);
        var release = InstallStore.Json.Deserialize<Release>(System.Text.Encoding.UTF8.GetString(cms.ContentInfo.Content));
        if (release == null || release.schema != 1 || !Regex.IsMatch(release.version ?? "",@"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$") ||
            (release.url != Origin + "/releases/" + release.version + "/SixM%20Setup.exe" &&
             release.url != "https://downloads.sixm.win/releases/" + release.version + "/SixM%20Setup.exe") ||
            !Regex.IsMatch(release.sha256 ?? "","^[a-fA-F0-9]{64}$") || release.size <= 0 || release.size > 2147483647)
            throw new InvalidDataException("Invalid signed release metadata.");
        return release;
    }
    internal sealed class Downloaded { public string File; public string Hash; }
    static Downloaded Download(string highest) { return DownloadVerified(highest, Build.FeedPin, Fetch); }
    internal static Downloaded DownloadVerified(string highest,string pin,Func<string,long,Stream,byte[]> fetch) {
        if (pin.Length == 0) return null;
        string directory = null;
        try {
            // The signed feed sits beside the installers on the download host: one upload publishes a release.
            var r = Inspect(fetch("https://downloads.sixm.win/releases/windows-x64/latest.p7m", 65536, null), pin);
            if (Version.Parse(r.version) <= Version.Parse(highest)) return null;
            directory = Path.Combine(Path.GetTempPath(),"SixM-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            InstallStore.Plain(directory);
            string file = Path.Combine(directory, "SixM Setup.exe");
            InstallStore.Plain(file);
            using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { fetch(r.url, r.size, output); if (output.Length != r.size) throw new EndOfStreamException(); }
            if (!String.Equals(InstallStore.Hash(file), r.sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Update checksum mismatch.");
            // Retain the authenticated digest in memory until the installer starts.
            return new Downloaded {File=file, Hash=r.sha256};
        } catch (Exception e) {
            Log(e.Message);
            if (directory != null) CleanUpdate(directory);
            return null;
        }
    }
    static void CleanUpdate(string dir) {
        try {
            InstallStore.Plain(dir);
            string file = Path.Combine(dir,"SixM Setup.exe");
            if (File.Exists(file)) { InstallStore.Plain(file); File.Delete(file); }
            if (Directory.Exists(dir)) Directory.Delete(dir);
        } catch (IOException) {}
    }
    static void Log(string message) {
        try {
            string logPath = Path.Combine(Path.GetTempPath(),"SixM-setup.log");
            InstallStore.Plain(logPath);
            string safe = (message ?? "").Replace('\r', ' ').Replace('\n', ' ');
            if (safe.Length > 512) safe = safe.Substring(0, 512);
            File.AppendAllText(logPath, DateTime.UtcNow.ToString("s") + " " + safe + Environment.NewLine);
        }
        catch (IOException) {}
    }
    static int Run(bool selectOfficial) {
        var state = InstallStore.Read(Root);
        string slot = InstallStore.Slot(Root, state.active);
        if (selectOfficial && Version.Parse(InstallStore.VersionAt(slot)) < new Version(0,2,20)) {
            Log("The active launcher version cannot open official server links.");
            return 2;
        }
        if (selectOfficial) {
            using (var selected = Process.Start(new ProcessStartInfo(InstallStore.Member(slot,"sixm_launcher.exe"),"--select-official-online"){WorkingDirectory=slot,UseShellExecute=false})) {
                selected.WaitForExit(); return selected.ExitCode;
            }
        }
        var timer = Stopwatch.StartNew();
        Task<Downloaded> update = Task.Run(() => Download(state.highest));
        int code;
        using (var child = Process.Start(new ProcessStartInfo(InstallStore.Member(slot,"sixm_launcher.exe")){WorkingDirectory=slot,UseShellExecute=false})) {
            child.WaitForExit(); code=child.ExitCode;
        }
        if (code != 0 && timer.Elapsed.TotalSeconds < 12 && state.previous != null &&
            MessageBox.Show("The launcher closed during startup. Restore the previous installation?", "SixM",MessageBoxButtons.YesNo)==DialogResult.Yes) {
            Mutate(Root, () => InstallStore.Rollback(Root));
            return code;
        }
        var file = update.Result;
        if (file != null) ApplyUpdate(file,Root);
        return code;
    }
    internal static void ApplyUpdate(Downloaded file,string installRoot) {
            string dir = Path.GetDirectoryName(file.File);
            string cleanRoot = SafePath(installRoot);
            InstallStore.Plain(cleanRoot);
            try {
                InstallStore.Plain(file.File);
                using (var held = new FileStream(file.File,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    if (InstallStore.Hash(held) != file.Hash.ToUpperInvariant()) throw new InvalidDataException("Update changed.");
                    using (var installer = Process.Start(new ProcessStartInfo(file.File,"/S /D=" + cleanRoot){UseShellExecute=false})) {
                        installer.WaitForExit(); if (installer.ExitCode != 0) throw new IOException("Update setup exited " + installer.ExitCode);
                    }
                }
            } finally { CleanUpdate(dir); }
    }
    static void Mutate(string root, Action operation) {
        using (var sha = SHA256.Create())
        using (var mutex = new Mutex(false,"Local\\SixM-setup-" + InstallStore.Hex(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(root).TrimEnd('\\').ToUpperInvariant()))))) {
            bool owned;
            try { owned=mutex.WaitOne(0); } catch (AbandonedMutexException) { owned=true; }
            if (!owned) throw new IOException("Another installer is working on this installation.");
            try { operation(); } finally { mutex.ReleaseMutex(); }
        }
    }
    [STAThread] static int Main(string[] a) {
        try {
            bool browser = a.Length > 0 && a[0] == "--from-browser";
            if (browser && (a.Length != 2 || !String.Equals(a[1],"sixm://join/official-online",StringComparison.Ordinal))) return 2;
            if (a.Length == 0 || browser) {
                var state = InstallStore.Read(Root);
                var agent = InstallStore.Member(InstallStore.Slot(Root,state.active),"SixM.UpdateAgent.exe");
                if (browser && Version.Parse(InstallStore.VersionAt(Path.GetDirectoryName(agent))) < new Version(0,2,20)) return 2;
                Process.Start(new ProcessStartInfo(agent,(browser ? "select-official " : "run ") + Quote(Root)){UseShellExecute=false});
                return 0;
            }
            if (a.Length == 2 && (a[0]=="run" || a[0]=="select-official")) { Root=Path.GetFullPath(a[1]); return Run(a[0]=="select-official"); }
            if (a.Length == 5 && a[0]=="install") { Mutate(a[1],()=>InstallStore.Install(a[1],a[2],a[3],a[4],Self)); return 0; }
            if (a.Length == 2 && a[0]=="uninstall") { Mutate(a[1],()=>InstallStore.Remove(a[1])); return 0; }
            if (a.Length == 1 && (a[0]=="--rollback" || a[0]=="--rollback-ui")) {
                Mutate(Root,()=>InstallStore.Rollback(Root));
                if (a[0]=="--rollback-ui") MessageBox.Show("Previous launcher restored.","SixM Launcher");
                return 0;
            }
            if (a.Length == 1 && a[0]=="--verify") { InstallStore.Verify(InstallStore.Slot(Root,InstallStore.Read(Root).active)); return 0; }
            return 2;
        } catch (Exception e) {
            Log(e.Message);
            if (a.Length == 0 || (a.Length == 1 && a[0]=="--rollback-ui")) MessageBox.Show(e.Message,"SixM Launcher",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 1;
        }
    }
}
