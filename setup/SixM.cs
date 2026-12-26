// Modified by Controlled Chaos: manual package management only.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class SixM {
    internal static string Root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    static readonly string Self = System.Reflection.Assembly.GetExecutingAssembly().Location;
    static void Log(string message) {
        try { File.AppendAllText(Path.Combine(Path.GetTempPath(),"SixM-setup.log"), DateTime.UtcNow.ToString("s") + " " + message + Environment.NewLine); }
        catch (IOException) {}
    }
    internal const int HandedOver = 4, RestartToUpdate = 75, InstallInTray = 76, RepairFiles = 77;
    internal static bool Crashed(int code) { return unchecked((uint)code) >= 0xC0000000u || unchecked((uint)code) == 0x80000003u; }
    internal static Func<string,bool> Ask = question => MessageBox.Show(question, "SixM", MessageBoxButtons.YesNo) == DialogResult.Yes;

    static int Launch(ProcessStartInfo start) {
        using (var child = Process.Start(start)) {
            child.WaitForExit();
            return child.ExitCode;
        }
    }

    // Keep the root manager in charge even after rollback to a slot containing an older update agent.
    internal static int RunManual(bool selectOfficial, bool background, Func<ProcessStartInfo,int> launch) {
        var state = InstallStore.Read(Root);
        string slot = InstallStore.Slot(Root, state.active);
        if (selectOfficial && Version.Parse(InstallStore.VersionAt(slot)) < new Version(0,2,20)) return 2;
        if (background && Version.Parse(InstallStore.VersionAt(slot)) < new Version(0,2,39)) return 2;
        string arguments = selectOfficial ? "--select-official-online" : background ? "--background" : "";
        var timer = Stopwatch.StartNew();
        int code = launch(new ProcessStartInfo(InstallStore.Member(slot,"sixm_launcher.exe"), arguments) {
            WorkingDirectory = slot, UseShellExecute = false
        });
        if (code == HandedOver) return 0;
        if (code == RestartToUpdate || code == InstallInTray || code == RepairFiles) {
            const string reason = "Automatic updates and online repair are disabled. Use an approved manual installer.";
            Log(reason);
            if (!background && code != InstallInTray)
                MessageBox.Show(reason, "Controlled Chaos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return code;
        }
        if (Crashed(code) && timer.Elapsed.TotalSeconds < 12 && state.previous != null && !background &&
            Ask("The launcher closed during startup. Restore the previous installation?"))
            Mutate(Root, () => InstallStore.Rollback(Root));
        return code;
    }

#if FEED_TEST
    // Upstream signed-feed test harness only. No update transport or installer in the production agent.
    internal class Release { public int schema; public string version; public string url; public string sha256; public long size; }
    const string Origin = "https://sixm.win";
    // Cancelled when the launcher hands over to one that already runs: that one's agent installs updates, so this
    // agent's download is stopped instead of finished just to be deleted.
    internal static CancellationTokenSource Abandon = new CancellationTokenSource();
    // Two signed feeds beside the installers. latest.p7m only ever names a visible version (0.2.41): agents up to 0.2.40
    // read it and refuse anything else. latest-build.p7m also names hotfix builds (0.2.41.1); only agents from 0.2.41
    // read it. This agent reads both and takes the higher valid one, so either feed missing or broken changes nothing.
    internal const string BuildFeed = "https://downloads.sixm.win/releases/windows-x64/latest-build.p7m";
    internal const string ReleaseFeed = "https://downloads.sixm.win/releases/windows-x64/latest.p7m";
    internal static string FeedPin = Build.FeedPin;  // TestAgent.cs sets a test signer
    internal static int Poll = 15000;               // how often the agent looks at the running launcher (ms)
    static byte[] Fetch(string url, long limit, Stream destination) {
        // 0.2.41.1: csc.exe builds without a target framework attribute, so .NET defaults to SSL 3 / TLS 1.0 only and
        // downloads.sixm.win (TLS 1.2+) refused every update check ("Could not create SSL/TLS secure channel").
        // 0.2.43 (real-PC audit): the fixed "TLS 1.2 | 1.3" broke every check on .NET 4.7.x (its setter refuses the
        // unknown 1.3 value with NotSupportedException) and can fail the handshake where Windows has no TLS 1.3. So: let
        // Windows choose (SystemDefault, .NET 4.7+: TLS 1.3 on Windows 11, 1.2 on Windows 10), and when that handshake
        // fails or the runtime has no SystemDefault, TLS 1.2 alone, which every supported Windows has. Never SSL 3 / TLS 1.0.
        for (int attempt = 0; ; attempt++) {
            bool system = attempt == 0 && Enum.IsDefined(typeof(SecurityProtocolType), 0);
            try {
                ServicePointManager.SecurityProtocol = system ? (SecurityProtocolType)0 : SecurityProtocolType.Tls12;
                return FetchOnce(url, limit, destination);
            } catch (NotSupportedException) {
                if (!system) throw;
            } catch (WebException e) {
                // Only a failed handshake (nothing received yet) is tried again.
                if (!system || e.Status != WebExceptionStatus.SecureChannelFailure || (destination != null && destination.Length != 0)) throw;
                Log(url + ": Windows' default TLS settings failed (" + e.Message + "); trying TLS 1.2.");
            }
        }
    }
    static byte[] FetchOnce(string url, long limit, Stream destination) {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.AllowAutoRedirect = false; request.Timeout = 12000; request.ReadWriteTimeout = 20000;
        using (Abandon.Token.Register(request.Abort))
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
        cms.CheckSignature(true);
        var release = InstallStore.Json.Deserialize<Release>(System.Text.Encoding.UTF8.GetString(cms.ContentInfo.Content));
        if (release == null || release.schema != 1 || !Regex.IsMatch(release.version ?? "",InstallStore.BuildPattern) ||
            (release.url != Origin + "/releases/" + release.version + "/SixM%20Setup.exe" &&
             release.url != "https://downloads.sixm.win/releases/" + release.version + "/SixM%20Setup.exe") ||
            !Regex.IsMatch(release.sha256 ?? "","^[a-fA-F0-9]{64}$") || release.size <= 0 || release.size > 2147483647)
            throw new InvalidDataException("Invalid signed release metadata.");
        return release;
    }
    // Feed: the signed feed that named it, kept with a silent hotfix so the next start can check it again.
    internal sealed class Downloaded { public string File; public string Hash; public string Version; public byte[] Feed; }
    // floor: the running (active) build; an update must be above it. Skip: a build the player rolled back from in the last
    // three days (InstallStore.Declined), never offered again in that time.
    internal static string SkipBuild;
    static Downloaded Download(string floor) { return DownloadVerified(floor, FeedPin, Fetch, SkipBuild, false); }
    internal static Func<string,Downloaded> Downloader = Download;  // TestAgent.cs replaces it
    // Repair (launcher exit 77): the same signed feeds, but the running build itself also qualifies (reinstalled).
    static Downloaded RepairDownload(string floor) { return DownloadVerified(floor, FeedPin, Fetch, SkipBuild, true); }
    // Only an explicit repair retries. Restart a partial installer from byte zero.
    // Keep feed inspection and checksum validation outside the retry boundary.
    static byte[] FetchRepair(Func<string,long,Stream,byte[]> fetch, string url, long limit, Stream output) {
        try { return fetch(url, limit, output); }
        catch (Exception e) {
            WebException web = e as WebException ?? e.InnerException as WebException;
            if (!(e is EndOfStreamException) && (web == null ||
                (web.Status != WebExceptionStatus.Timeout && web.Status != WebExceptionStatus.ConnectFailure &&
                 web.Status != WebExceptionStatus.ReceiveFailure && web.Status != WebExceptionStatus.ConnectionClosed &&
                 web.Status != WebExceptionStatus.KeepAliveFailure))) throw;
            if (Abandon.IsCancellationRequested) throw;
            if (output != null) { output.SetLength(0); output.Position = 0; }
            Log("Repair download interrupted. Retrying once.");
            if (Abandon.Token.WaitHandle.WaitOne(500)) throw;
            return fetch(url, limit, output);
        }
    }
    internal static Func<string,Downloaded> Repairer = RepairDownload;  // TestAgent.cs replaces it
    internal static Downloaded DownloadVerified(string floor,string pin,Func<string,long,Stream,byte[]> fetch) {
        return DownloadVerified(floor, pin, fetch, null, false);
    }
    // 0.2.43.3 (support 12-18: "I can't even download the newest update"): whether the last check failed (no feed could
    // be read, or the installer download broke off) rather than found nothing newer. A failed check is tried again soon
    // (RetryAfter), not after six hours: a launcher started with Windows checks before the network is up.
    internal static volatile bool LastCheckFailed;
    internal static TimeSpan RetryAfter(int failures) {
        int[] minutes = {2, 5, 10, 30};
        return TimeSpan.FromMinutes(minutes[Math.Min(Math.Max(failures, 0), minutes.Length - 1)]);
    }
    internal static Downloaded DownloadVerified(string floor,string pin,Func<string,long,Stream,byte[]> fetch,string skip,bool orEqual) {
        LastCheckFailed = false;
        if (pin.Length == 0) return null;
        string directory = null;
        try {
            int unread = 0;
            // The signed feed sits beside the installers on the download host: one upload publishes a release.
            Release r = null; byte[] envelope = null;
            foreach (var feed in new[]{BuildFeed, ReleaseFeed}) {
                try {
                    var bytes = orEqual ? FetchRepair(fetch, feed, 65536, null) : fetch(feed, 65536, null);
                    var candidate = Inspect(bytes, pin);
                    if (skip != null && InstallStore.Rank(candidate.version) == InstallStore.Rank(skip)) {
                        Log(feed + ": " + candidate.version + " was rolled back recently; not offered yet.");
                        continue;
                    }
                    if (r == null || InstallStore.Rank(candidate.version) > InstallStore.Rank(r.version)) { r = candidate; envelope = bytes; }
                } catch (Exception e) { Log(feed + ": " + e.Message); ++unread; }
            }
            if (r == null) { LastCheckFailed = unread == 2; return null; }
            int order = InstallStore.Rank(r.version).CompareTo(InstallStore.Rank(floor));
            if (order < 0 || (order == 0 && !orEqual)) return null;
            directory = Path.Combine(Path.GetTempPath(),"SixM-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string file = Path.Combine(directory, "SixM Setup.exe");
            using (var output = new FileStream(file, FileMode.CreateNew)) {
                if (orEqual) FetchRepair(fetch, r.url, r.size, output);
                else fetch(r.url, r.size, output);
                if (output.Length != r.size) throw new EndOfStreamException();
            }
            if (!String.Equals(InstallStore.Hash(file), r.sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Update checksum mismatch.");
            // Retain the authenticated digest in memory until the installer starts.
            return new Downloaded {File=file, Hash=r.sha256, Version=r.version, Feed=envelope};
        } catch (Exception e) {
            Log(e.Message);
            LastCheckFailed = true;
            if (directory != null) CleanUpdate(directory);
            return null;
        }
    }
    static void CleanUpdate(string dir) {
        try {
            File.Delete(Path.Combine(dir,"SixM Setup.exe"));
            File.Delete(Path.Combine(dir,"feed.p7m"));
            foreach (var tmp in Directory.GetFiles(dir,"*.tmp")) File.Delete(tmp);
            Directory.Delete(dir);
        } catch (IOException) {} catch (UnauthorizedAccessException) {}
    }
    // Silent hotfixes. A hotfix is a build that differs from the running one only in its fourth part (0.2.41 ->
    // 0.2.41.1): no banner and no "Restart to update". It is downloaded while the launcher runs, kept in
    // <install>\update-cache with its signed feed, and installed when the launcher closes or, if SixM stays open until the
    // PC shuts down, at the next start before the launcher opens. Never while anything of this installation still runs.
    // Its update-ready.json says "silent":true: the launcher shows nothing for it, but a launcher hidden in the tray with
    // nothing running installs it like any update (exit code 76).
    static string CacheDir { get { return InstallStore.Member(Root, InstallStore.Cache); } }
    internal static bool Silent(Downloaded file, string current) {
        return file != null && current != null && InstallStore.SameRelease(file.Version, current) &&
               InstallStore.Rank(file.Version) > InstallStore.Rank(current);
    }
    static bool Cached(Downloaded file) {
        try { return String.Equals(Path.GetDirectoryName(file.File), CacheDir, StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; }
    }
    static void Keep(Downloaded file) {
        if (file.Feed == null || Cached(file)) return;
        string dir = null, tmp = null;
        try {
            dir = CacheDir;
            Directory.CreateDirectory(dir);
            string exe = Path.Combine(dir, "SixM Setup.exe"), feed = Path.Combine(dir, "feed.p7m");
            tmp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
            File.Copy(file.File, tmp);
            if (InstallStore.Hash(tmp) != file.Hash.ToUpperInvariant()) throw new InvalidDataException("Update changed.");
            File.Delete(feed);  // first: a start uses the cache only with both files
            File.Delete(exe);
            File.Move(tmp, exe); tmp = null;
            string feedTmp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllBytes(feedTmp, file.Feed); File.Move(feedTmp, feed);
            CleanUpdate(Path.GetDirectoryName(file.File));
            file.File = exe;
        } catch (Exception e) {
            Log("Could not keep hotfix " + file.Version + " for the next start: " + e.Message);
            try { if (tmp != null) File.Delete(tmp); } catch (Exception) {}
        }
    }
    // Anything started from this installation still runs (a launcher in the tray, the game client, an installer or the
    // uninstaller), or a game in one of the launcher's prepared copies (<hosts>\install-N\Larp\bin\larp.exe or vodka.exe:
    // it outlives the launcher after Leave Online, and an update under it made the next Join fail with "Wrong host module",
    // 0.2.43 audit); the stub and update agents (this one included) do not count.
    internal static Func<bool> Busy = InstallationRunning;
    static readonly Regex PreparedGamePath = new Regex(@"\\install-[0-9]+\\Larp\\bin\\(larp|vodka)\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static bool PreparedGame(string path) { return path != null && PreparedGamePath.IsMatch(path); }
    internal static int IdleWait = 5000;  // at close: how long helpers of the closed launcher may take to end (ms)
    static bool Idle() {
        for (var t = Stopwatch.StartNew(); Busy(); Thread.Sleep(250)) if (t.ElapsedMilliseconds >= IdleWait) return false;
        return true;
    }
    [DllImport("kernel32.dll", SetLastError=true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, System.Text.StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    internal static bool InstallationRunning() {
        string root = Path.GetFullPath(Root).TrimEnd('\\') + "\\";
        int self = Process.GetCurrentProcess().Id;
        foreach (var p in Process.GetProcesses()) {
            using (p) {
                if (p.Id == self) continue;
                IntPtr h = OpenProcess(0x1000, false, p.Id);  // PROCESS_QUERY_LIMITED_INFORMATION
                if (h == IntPtr.Zero) continue;
                try {
                    var name = new System.Text.StringBuilder(1024); int size = name.Capacity;
                    if (!QueryFullProcessImageName(h, 0, name, ref size)) continue;
                    string path = name.ToString(), file = Path.GetFileName(path);
                    if (PreparedGame(path)) return true;
                    if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    if (String.Equals(file,"SixM.exe",StringComparison.OrdinalIgnoreCase) ||
                        String.Equals(file,"SixM.UpdateAgent.exe",StringComparison.OrdinalIgnoreCase)) continue;
                    return true;
                } finally { CloseHandle(h); }
            }
        }
        return false;
    }
    // At start: a hotfix kept by an earlier run is checked again (signature, pin, version, size, digest) and installed
    // before the launcher opens; SixM then starts again from the updated installation. True: this start is handled.
    static bool InstallKept(InstallStore.State state, string current, bool selectOfficial, bool background) {
        string dir = CacheDir;
        if (!Directory.Exists(dir)) return false;
        using (var gate = new Mutex(false, "Local\\SixM-hotfix-" + RootKey(Root))) {
            bool owned;
            try { owned = gate.WaitOne(0); } catch (AbandonedMutexException) { owned = true; }
            if (!owned) return true;  // another start installs it and opens SixM afterwards
            try {
                Downloaded file;
                try {
                    string exe = Path.Combine(dir, "SixM Setup.exe"), feed = Path.Combine(dir, "feed.p7m");
                    if (!File.Exists(exe) || !File.Exists(feed)) throw new FileNotFoundException("Incomplete kept hotfix.");
                    var r = Inspect(File.ReadAllBytes(feed), FeedPin);
                    file = new Downloaded {File=exe, Hash=r.sha256, Version=r.version};
                    // Above the running build (Silent), and not a build the player rolled back from recently.
                    string declined = InstallStore.Declined(state, DateTime.UtcNow);
                    if ((declined != null && InstallStore.Rank(r.version) == InstallStore.Rank(declined)) || !Silent(file, current))
                        throw new InvalidDataException("Kept hotfix " + r.version + " no longer applies.");
                    if (new FileInfo(exe).Length != r.size) throw new InvalidDataException("Kept hotfix is incomplete.");
                } catch (Exception e) {
                    Log(e.Message);
                    CleanUpdate(dir);
                    return false;
                }
                if (Busy()) { Log("Hotfix " + file.Version + " waits: SixM is still running."); return false; }
                try { ApplyUpdate(file, Root); }  // deletes the kept files either way
                catch (Exception e) { Log("Installing hotfix " + file.Version + " failed: " + e.Message); return false; }
                Log("Installed hotfix " + file.Version + " before start.");
                var self = Path.Combine(Root, "sixm.exe");
                if (!File.Exists(self)) return false;
                Process.Start(new ProcessStartInfo(self, selectOfficial ? "--from-browser sixm://join/official-online" : background ? "--background" : ""){UseShellExecute=false});
                return true;
            } finally { gate.ReleaseMutex(); }
        }
    }
    // The launcher's exit codes the agent acts on: 4 = another launcher already runs (it was shown instead), 75 = the
    // player chose "Restart to update" in the launcher's notification, 76 = the launcher sat hidden in the tray (started
    // with --background or closed to the tray) with an update downloaded (update-ready.json) and nothing running (no game,
    // local server or Prepare): install it now and start SixM again in the tray (owner decision, 0.2.43).
    // 77 = Repair SixM's files (0.2.43): a file of this release is missing or changed (antivirus quarantine); the player
    // chose Repair. The agent reinstalls the running build (or a newer one) from the signed feeds, and starts SixM again in
    // the mode it had; if it cannot, it writes repair-failed.json ({"schema":1,"reason":"..."}) for the launcher to show.
    // How SixM starts again after the launcher exited with `code`: the arguments for sixm.exe, or null for no restart.
    // 76 always goes back to the tray; 75 and 77 keep the mode the launcher had.
    internal static string RestartArguments(int code, bool background) {
        if (code == InstallInTray) return "--background";
        if (code == RestartToUpdate || code == RepairFiles) return background ? "--background" : "";
        return null;
    }
    // A real crash of the launcher (an unhandled exception, a fail-fast or a breakpoint: NTSTATUS error codes), not one of
    // its own exits (2 bad arguments, 3 the window could not start and said why, 4, 75, 76, 77).
    static string RepairFailedNotice { get { return Path.Combine(Root, "repair-failed.json"); } }
    internal static string RepairFailedText(string reason) {
        return "{\"schema\":1,\"reason\":" + InstallStore.Json.Serialize(reason) + "}";
    }
    static string ReadyNotice { get { return Path.Combine(Root, "update-ready.json"); } }
    // Written when installing a downloaded update failed: the (old) launcher reads it, tells the player and deletes it.
    static string FailedNotice { get { return Path.Combine(Root, "update-failed.json"); } }
    static string CompleteNotice { get { return Path.Combine(Root, "update-complete.json"); } }
    // A 76 that installed nothing (the installer failed, or something of this installation still ran) names its version
    // here; that version's update-ready.json then says "tray_install":false, so the tray launcher does not exit 76 for it
    // again (a loop of restarts and downloads). It still installs when the launcher closes, which removes this file.
    static string DeferredNotice { get { return Path.Combine(Root, "update-deferred.json"); } }
    internal static string NoticeText(string version, bool silent, bool trayInstall) {
        return "{\"schema\":1,\"version\":\"" + version + "\"" + (silent ? ",\"silent\":true" : "") + (trayInstall ? "" : ",\"tray_install\":false") + "}";
    }
    static bool Deferred(string version) {
        try { return File.Exists(DeferredNotice) && File.ReadAllText(DeferredNotice) == NoticeText(version, false, true); }
        catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
    }
    // The launcher shows a Windows notification and a banner for it, but none for a silent hotfix (version only; the file
    // stays with the agent).
    static void Notice(Downloaded file, bool silent) { Write(ReadyNotice, NoticeText(file.Version, silent, !Deferred(file.Version))); }
    static void Notice(string path, string version) { Write(path, NoticeText(version, false, true)); }
    static void Write(string path, string text) {
        try { File.WriteAllText(path, text); } catch (IOException) {} catch (UnauthorizedAccessException) {}
    }
    static void Forget(string path) {
        try { File.Delete(path); } catch (IOException) {} catch (UnauthorizedAccessException) {}
    }
    static int Run(bool selectOfficial) { return Run(selectOfficial, false); }
    internal static int Run(bool selectOfficial, bool background) {
        var state = InstallStore.Read(Root);
        // A rollback by an agent up to 0.2.42 (no declined record): its build counts as declined from now, not for ever.
        try {
            bool stamped = false;
            if (InstallStore.Rank(state.highest) > InstallStore.Rank(InstallStore.ActiveBuild(Root, state)) && state.declined == null)
                Mutate(Root, () => { stamped = InstallStore.StampLegacyDecline(Root); });
            if (stamped) state = InstallStore.Read(Root);
        }
        catch (Exception e) { Log("Could not record the earlier rollback: " + e.Message); }
        SkipBuild = InstallStore.Declined(state, DateTime.UtcNow);
        string slot = InstallStore.Slot(Root, state.active);
        if (selectOfficial && Version.Parse(InstallStore.VersionAt(slot)) < new Version(0,2,20)) {
            Log("The active launcher version cannot open official server links.");
            return 2;
        }
        // A launcher opened from the website (select-official) is watched like any other: it may stay in the tray for
        // hours, so it gets update notices and the update installs when it closes. When SixM already runs, the new
        // launcher hands over (exit 4) and nothing is installed under the running one.
        string current = null;  // the running build; unknown: every update is announced as before
        try { current = InstallStore.BuildAt(slot); } catch (Exception e) { Log(e.Message); }
        // Updates must be above the running build (after a Roll back that is below the highest ever installed).
        string floor = current ?? state.highest;
        try { if (current != null && InstallKept(state, current, selectOfficial, background)) return 0; }
        catch (Exception e) { Log("Kept hotfix: " + e.Message); }
        var timer = Stopwatch.StartNew();
        Abandon = new CancellationTokenSource();
        Task<Downloaded> update = Task.Run(() => Downloader(floor));
        Downloaded file = null;
        int code;
        string arguments = selectOfficial ? "--select-official-online" : background ? "--background" : "";
        using (var child = Process.Start(new ProcessStartInfo(InstallStore.Member(slot,"sixm_launcher.exe"), arguments){WorkingDirectory=slot,UseShellExecute=false})) {
            // A launcher that stays open (in the tray) gets a notification when an update is ready, and the feed is checked
            // again every six hours while it runs, until one is found. The update is installed once it closes, or at once
            // when the launcher exits 76 from the tray. A silent hotfix gets a notice too (kept first, then "silent":true).
            // A failed check (LastCheckFailed) is tried again after 2, 5, 10, then every 30 minutes.
            var nextCheck = DateTime.UtcNow.AddHours(6);
            bool scheduled = false; int failures = 0;
            while (!child.WaitForExit(Poll)) {
                if (file == null && update.IsCompleted) {
                    file = update.Result;
                    if (Silent(file, current)) { Keep(file); Notice(file, true); } else if (file != null) Notice(file, false);
                    if (file == null && !scheduled) {
                        scheduled = true;
                        if (LastCheckFailed) { nextCheck = DateTime.UtcNow + RetryAfter(failures++); Log("Update check failed; trying again at " + nextCheck.ToString("s") + " UTC."); }
                        else { failures = 0; nextCheck = DateTime.UtcNow.AddHours(6); }
                    }
                }
                if (file == null && update.IsCompleted && DateTime.UtcNow >= nextCheck) {
                    nextCheck = DateTime.UtcNow.AddHours(6);
                    scheduled = false;
                    update = Task.Run(() => Downloader(floor));
                }
            }
            code=child.ExitCode;
        }
        if (code == HandedOver) {  // another launcher runs (and was shown): its own agent installs updates
            Abandon.Cancel();      // stop this agent's download rather than finish it (the task then ends at once)
            Downloaded pending = file;
            try { if (pending == null) pending = update.Result; } catch (AggregateException) {}
            if (pending != null && !Cached(pending)) CleanUpdate(Path.GetDirectoryName(pending.File));
            return 0;
        }
        // Only a real crash early in a start offers Roll back (any non-zero exit did, 0.2.43 audit); the build left is
        // declined for a few days, not for good (InstallStore.Rollback).
        if (Crashed(code) && timer.Elapsed.TotalSeconds < 12 && state.previous != null && !background &&
            Ask("The launcher closed during startup. Restore the previous installation?")) {
            Mutate(Root, () => InstallStore.Rollback(Root));
            return code;
        }
        if (code == RepairFiles) return Repair(file, update, floor, background);
        if (file == null) { file = update.Result; if (Silent(file, current)) Keep(file); }
        string attempted = file != null ? file.Version : null;
        if (code == RestartToUpdate && file == null) {
            Log("The requested update is no longer available or did not finish downloading.");
            Notice(FailedNotice, "");
        }
        bool silent = Silent(file, current);
        if (file != null && !Idle()) {
            // Something of this installation, or a game in one of its prepared copies, still runs: the update waits. A
            // hotfix stays kept for the next start (or close); a full update is downloaded and offered again by the next run.
            Log((silent ? "Hotfix " : "Update ") + file.Version + " waits: SixM or its game is still running.");
            if (code == RestartToUpdate) Notice(FailedNotice, file.Version);
            if (!Cached(file)) CleanUpdate(Path.GetDirectoryName(file.File));
            file = null;
        }
        bool failed = false, installed = false;
        if (file != null) {
            try {
                ApplyUpdate(file,Root);
                installed = true;
                Forget(FailedNotice);
                Forget(DeferredNotice);
                if (code == RestartToUpdate) Notice(CompleteNotice, file.Version);
            } catch (Exception e) {
                // The installer failed (another installer holds the installation, the disk is full, antivirus...): the
                // old launcher stays. Never leave the player with nothing: say so and start it again below. A failed
                // automatic hotfix is only logged. An explicit update from the tray always reports failure.
                failed = true;
                Log("Installing SixM " + file.Version + " failed: " + e.Message);
                if (!silent || code == RestartToUpdate) Notice(FailedNotice, file.Version);
            }
        }
        Forget(ReadyNotice);  // downloaded again (and offered again) by the next run when it was not installed
        if (code == InstallInTray && !installed && attempted != null) Write(DeferredNotice, NoticeText(attempted, false, true));
        // 75: the player asked for it; 76: the tray launcher did. Start the (updated, or after a failure the same) launcher
        // again: for 75 in the same mode, for 76 in the tray.
        string restart = RestartArguments(code, background);
        if (restart != null) {
            var self = Path.Combine(Root, "sixm.exe");
            if (File.Exists(self)) Process.Start(new ProcessStartInfo(self, restart){UseShellExecute=false});
            return failed ? 1 : 0;
        }
        return failed && code == 0 ? 1 : code;
    }
    // Launcher exit 77: reinstall SixM's files from the signed release (the pending update, or the running build again).
    static int Repair(Downloaded file, Task<Downloaded> update, string floor, bool background) {
        string reason = null;
        try { if (file == null) file = update.Result; } catch (AggregateException) {}
        if (file == null) file = Repairer(floor);
        if (file == null) reason = "SixM could not download its files again. Check your internet connection and retry, or install SixM again from sixm.win.";
        else if (!Idle()) {
            reason = "Close the game and every SixM window, then choose Repair again.";
            if (!Cached(file)) CleanUpdate(Path.GetDirectoryName(file.File));
        } else {
            try {
                ApplyUpdate(file, Root);
                Forget(FailedNotice); Forget(DeferredNotice); Forget(ReadyNotice);
                Log("Repaired SixM with " + file.Version + ".");
            } catch (Exception e) {
                Log("Repairing SixM with " + file.Version + " failed: " + e.Message);
                reason = "The SixM installer could not repair its files. Allow SixM in your antivirus, then choose Repair again.";
            }
        }
        if (reason != null) Write(RepairFailedNotice, RepairFailedText(reason)); else Forget(RepairFailedNotice);
        var self = Path.Combine(Root, "sixm.exe");
        if (File.Exists(self)) Process.Start(new ProcessStartInfo(self, RestartArguments(RepairFiles, background)){UseShellExecute=false});
        return reason == null ? 0 : 1;
    }
    internal static void ApplyUpdate(Downloaded file,string installRoot) {
            string dir = Path.GetDirectoryName(file.File);
            try {
                using (var held = new FileStream(file.File,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    if (InstallStore.Hash(held) != file.Hash.ToUpperInvariant()) throw new InvalidDataException("Update changed.");
                    using (var installer = Process.Start(new ProcessStartInfo(file.File,"/S /D=" + installRoot){UseShellExecute=false})) {
                        installer.WaitForExit(); if (installer.ExitCode != 0) throw new IOException("Update setup exited " + installer.ExitCode);
                    }
                }
            } finally { CleanUpdate(dir); }
    }
#endif
    static string RootKey(string root) {
        using (var sha = SHA256.Create())
            return InstallStore.Hex(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(root).TrimEnd('\\').ToUpperInvariant())));
    }
    static void Mutate(string root, Action operation) {
        using (var mutex = new Mutex(false,"Local\\SixM-setup-" + RootKey(root))) {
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
            // --background: Windows starts SixM at sign-in (HKCU Run, set by the launcher): the launcher opens in the tray.
            bool quiet = a.Length == 1 && a[0] == "--background";
            if (a.Length == 0 || browser || quiet) return RunManual(browser, quiet, Launch);
            if (a.Length == 2 && (a[0]=="run" || a[0]=="select-official" || a[0]=="run-background")) {
                Root=Path.GetFullPath(a[1]);
                return RunManual(a[0]=="select-official", a[0]=="run-background", Launch);
            }
            if (a.Length == 2 && a[0]=="check-folder") { InstallStore.CheckDirectory(a[1]); return 0; }
            if (a.Length == 5 && (a[0]=="install" || a[0]=="install-ui")) { Mutate(a[1],()=>InstallStore.Install(a[1],a[2],a[3],a[4],Self)); return 0; }
            if (a.Length == 2 && a[0]=="uninstall") { Mutate(a[1],()=>InstallStore.Remove(a[1])); return 0; }
            if (a.Length == 1 && (a[0]=="--rollback" || a[0]=="--rollback-ui")) {
                Mutate(Root,()=>InstallStore.Rollback(Root));
                if (a[0]=="--rollback-ui") MessageBox.Show("Previous launcher restored.","SixM Launcher");
                return 0;
            }
            if (a.Length == 1 && a[0]=="--verify") { InstallStore.Verify(InstallStore.Slot(Root,InstallStore.Read(Root).active)); return 0; }
            return 2;
        } catch (Exception e) {
            if (a.Length >= 1 && (a[0]=="check-folder" || a[0]=="install-ui" || a[0]=="install")) {
                string reason = e.Message;
                if (a[0] != "check-folder" && (e is FileNotFoundException || e is DirectoryNotFoundException))
                    reason += "\n\nSecurity software may have removed a setup file. Check protection history and verify the download from sixm.win before restoring any quarantined file. Then run Setup again.";
                Log(reason);
                if (a[0] == "install") return 1;
                MessageBox.Show(reason + "\n\nLog: " + Path.Combine(Path.GetTempPath(), "SixM-setup.log"), "SixM Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 10; // Already explained to the player. NSIS keeps silent installs noninteractive.
            }
            Log(e.Message);
            if (a.Length == 0 || (a.Length == 1 && a[0]=="--rollback-ui")) MessageBox.Show(e.Message,"SixM Launcher",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 1;
        }
    }
}
