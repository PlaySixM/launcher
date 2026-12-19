using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// The only mutable pointer is a small atomically replaced file. Package generations
// are immutable and settings live in the launcher's existing per-user profile.
internal static class InstallStore {
    internal class Row { public string file; public string sha256; }
    // declined / declined_at (0.2.43): the build Roll back left and when (UTC, ISO 8601). That build is not offered again for
    // DeclineDays; it is never blocked for good (before, highest stayed at it and it was never offered again). Agents up to
    // 0.2.42 ignore the two fields (JavaScriptSerializer skips members a type does not have).
    internal class State { public string active; public string previous; public string highest; public string declined; public string declined_at; }
    internal const int DeclineDays = 3;
    // The build a rollback declined, while it still counts (null: none, expired, or an unreadable time).
    internal static string Declined(State state, DateTime utcNow) {
        if (state == null || String.IsNullOrEmpty(state.declined) || !Regex.IsMatch(state.declined, BuildPattern)) return null;
        DateTime at;
        if (!DateTime.TryParse(state.declined_at, System.Globalization.CultureInfo.InvariantCulture,
                               System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out at)) return null;
        if (at > utcNow.AddDays(1) || utcNow - at >= TimeSpan.FromDays(DeclineDays)) return null;  // a clock that went back: expired
        return state.declined;
    }
    // The build of the active generation, or the highest build when it cannot be read.
    internal static string ActiveBuild(string root, State state) {
        try { return BuildAt(Slot(root, state.active)); } catch (Exception) { return state.highest; }
    }
    // A rollback made by an agent up to 0.2.42 left highest above the active build and no declined record: that build
    // counts as declined from now (so it is offered again after DeclineDays, not never).
    internal static bool StampLegacyDecline(string root) {
        var state = Read(root);
        if (state.declined != null || Rank(state.highest) <= Rank(ActiveBuild(root, state))) return false;
        state.declined = state.highest;
        state.declined_at = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
        Save(root, state);
        return true;
    }
    internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    const string Pointer = "sixm-install.json";
    // A silent hotfix kept for the next start (SixM.cs): <install>\update-cache\{SixM Setup.exe,feed.p7m}.
    internal const string Cache = "update-cache";
    // The build a generation was installed as (0.2.41 or the hotfix build 0.2.41.1). Written by Install; the package's
    // freeroam-version.json keeps the visible launcher version (three parts) that older agents read.
    const string BuildMarker = "sixm-build.json";
    // A release build: the visible version, or the visible version and a hotfix number (1 or more; never ".0").
    internal const string BuildPattern = @"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(\.[1-9][0-9]*)?$";
    // Compared with the hotfix number as the fourth part and 0 for none: 0.2.41 < 0.2.41.1 < 0.2.41.2 < 0.2.42.
    // (Version.Parse alone would rank 0.2.41.0 above 0.2.41.)
    internal static Version Rank(string version) {
        var v = Version.Parse(version);
        return new Version(v.Major, v.Minor, v.Build < 0 ? 0 : v.Build, v.Revision < 0 ? 0 : v.Revision);
    }
    // Same visible version (major.minor.patch): only the hotfix number differs.
    internal static bool SameRelease(string a, string b) {
        Version x = Rank(a), y = Rank(b);
        return x.Major == y.Major && x.Minor == y.Minor && x.Build == y.Build;
    }
    internal static string Visible(string build) { var v = Rank(build); return v.Major + "." + v.Minor + "." + v.Build; }
    const string Owner = ".sixm-install-4ec2bd6b";
    internal static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-", ""); }
    internal static string Hash(Stream stream) { using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(stream)); }
    internal static string Hash(string path) { using (var f = File.OpenRead(path)) return Hash(f); }
    internal static void Plain(string path) {
        for (var p = new DirectoryInfo(Path.GetFullPath(path)); p != null; p = p.Parent)
            if ((Directory.Exists(p.FullName) || File.Exists(p.FullName)) &&
                (File.GetAttributes(p.FullName) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Redirected installation path: " + p.Name);
    }
    internal static string Member(string root, string name) {
        if (String.IsNullOrEmpty(name) || name.Split('/').Any(s => !Regex.IsMatch(s, @"^[A-Za-z0-9_. -]+$") ||
            s.EndsWith(".") || s.EndsWith(" ") || Regex.IsMatch(s, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase)))
            throw new InvalidDataException("Invalid file name in launcher package.");
        string path = Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar));
        Plain(path);
        return path;
    }
    internal static string Slot(string root, string id) {
        if (id == null || !Regex.IsMatch(id, @"^release-[a-f0-9]{32}$")) throw new InvalidDataException("Invalid installation generation.");
        return Member(root, id);
    }
    internal static State Read(string root) {
        string file = Member(root, Pointer);
        var state = Json.Deserialize<State>(File.ReadAllText(file));
        Slot(root, state.active);
        if (state.previous != null) Slot(root, state.previous);
        Version.Parse(state.highest);
        return state;
    }
    static void Save(string root, State state) {
        string target = Member(root, Pointer), tmp = Member(root, "state-" + Guid.NewGuid().ToString("N") + ".tmp");
        try {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                byte[] bytes = Encoding.UTF8.GetBytes(Json.Serialize(state));
                stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
            }
            if (File.Exists(target)) File.Replace(tmp, target, null); else File.Move(tmp, target);
        } finally { File.Delete(tmp); }
    }
    static void RemoveTree(string path) {
        Plain(path);
        if (!Directory.Exists(path)) return;
        foreach (var file in Directory.GetFiles(path)) { Plain(file); File.Delete(file); }
        foreach (var dir in Directory.GetDirectories(path)) RemoveTree(dir);
        Directory.Delete(path);
    }
    static Row[] Rows(string manifest) {
        var rows = Json.Deserialize<Row[]>(manifest);
        if (rows == null || rows.Length == 0 || rows.Length > 20000 ||
            rows.Any(r => r == null || !Regex.IsMatch(r.sha256 ?? "", "^[0-9a-fA-F]{64}$")) ||
            rows.Select(r => r.file).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Length)
            throw new InvalidDataException("Invalid package inventory.");
        return rows;
    }
    internal static void Verify(string path) {
        foreach (var row in Rows(File.ReadAllText(Member(path, "manifest.json"))))
            if (!String.Equals(Hash(Member(path, row.file)), row.sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Repair required: " + row.file);
    }
    internal static string VersionAt(string path) {
        var data = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Member(path, "freeroam-version.json")));
        var value = (string)data["launcherVersion"];
        if (!Regex.IsMatch(value, @"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$")) throw new InvalidDataException("Invalid release version.");
        return value;
    }
    // The build installed in a generation: its marker when it names this launcher version, otherwise the visible version
    // (generations installed before hotfixes existed have no marker).
    internal static string BuildAt(string path) {
        string visible = VersionAt(path);
        try {
            string marker = Member(path, BuildMarker);
            if (!File.Exists(marker)) return visible;
            var data = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(marker));
            var value = data["version"] as string;
            if (value != null && Regex.IsMatch(value, BuildPattern) && Visible(value) == visible) return value;
        } catch (Exception) { /* an unreadable marker: the visible version */ }
        return visible;
    }
    internal static void CheckDirectory(string root) {
        var dir = new DirectoryInfo(root);
        if (dir.Parent == null) throw new IOException("Choose a folder inside the drive for SixM.");
        Plain(root);
        if (File.Exists(root)) throw new IOException("Choose a folder for SixM. '" + dir.Name + "' is a file.");
        if (!dir.Exists) return;
        string owner = Member(root, Owner);
        if (File.Exists(owner)) {
            if (File.ReadAllText(owner) != "SixM setup generation store v1") throw new IOException("Unexpected install marker.");
            return;
        }
        // Never remove or modify shell metadata. Unknown hidden files, links and directories still block setup.
        foreach (var item in dir.EnumerateFileSystemInfos()) {
            if ((item.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0 &&
                Regex.IsMatch(item.Name, @"^(desktop\.ini|Thumbs\.db|\.DS_Store|\.odignore)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) continue;
            throw new IOException("This folder contains '" + item.Name + "'. Choose a new empty folder for SixM or select your existing SixM installation.");
        }
    }
    internal static void Install(string root, string archive, string pin, string expectedVersion, string broker) {
        if (!Regex.IsMatch(expectedVersion ?? "", BuildPattern)) throw new InvalidDataException("Invalid release version.");
        CheckDirectory(root);
        Directory.CreateDirectory(root);
        CheckDirectory(root);
        var exists = File.Exists(Member(root, Pointer));
        string owner = Member(root, Owner);
        if (!File.Exists(owner)) {
            using (var f = new StreamWriter(new FileStream(owner, FileMode.CreateNew))) f.Write("SixM setup generation store v1");
        } else if (File.ReadAllText(owner) != "SixM setup generation store v1") throw new IOException("Unexpected install marker.");
        State old = exists ? Read(root) : null;
        // Compared with the running (active) build, not the highest ever installed: after a Roll back the build above the
        // active one (the one rolled back from, a hotfix of it, the next version) can still be installed.
        string activeBuild = old == null ? null : ActiveBuild(root, old);
        if (old != null && Rank(expectedVersion) < Rank(activeBuild))
            throw new IOException("Use Roll back to restore the previous installation.");
        string id = "release-" + Guid.NewGuid().ToString("N"), slot = Slot(root, id);
        Directory.CreateDirectory(slot);
        bool activated = false;
        string previous = old == null ? null : old.active;
        // Reinstalling the running build (a repair) keeps the earlier previous generation.
        if (old != null && old.previous != null && Rank(expectedVersion) == Rank(activeBuild))
            previous = old.previous;
        try {
            using (var f = File.OpenRead(archive)) {
                if (!String.Equals(Hash(f), pin, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Installer payload integrity check failed.");
                f.Position = 0;
                using (var z = new ZipArchive(f, ZipArchiveMode.Read)) {
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var e in z.Entries) {
                        if (!names.Add(e.FullName)) throw new InvalidDataException("Duplicate entry.");
                        string path = Member(slot, e.FullName);
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        using (var output = new FileStream(path, FileMode.CreateNew))
                        using (var input = e.Open()) input.CopyTo(output);
                    }
                    var rows = Rows(File.ReadAllText(Member(slot, "manifest.json")));
                    if (!names.SetEquals(rows.Select(r => r.file).Concat(new[]{"manifest.json"}))) throw new InvalidDataException("Inventory mismatch.");
                }
            }
            Verify(slot);
            if (VersionAt(slot) != Visible(expectedVersion) || !File.Exists(Member(slot,"sixm_launcher.exe"))) throw new InvalidDataException("Unexpected launcher release.");
            File.WriteAllText(Member(slot, BuildMarker), "{\"schema\":1,\"version\":\"" + expectedVersion + "\"}");
            File.Copy(broker, Member(slot, "SixM.UpdateAgent.exe"));
            string target = Member(root, "SixM.exe");
            if (!File.Exists(target)) File.Copy(broker, target);
            else if (Hash(broker) != Hash(target)) {
                string tmp = Member(root, "broker-" + Guid.NewGuid().ToString("N") + ".tmp");
                try { File.Copy(broker, tmp); File.Replace(tmp, target, null); } finally { File.Delete(tmp); }
            }
            // A declined build stays declined unless this install is that build or above it.
            string declined = old == null ? null : old.declined, declinedAt = old == null ? null : old.declined_at;
            if (declined != null && (!Regex.IsMatch(declined, BuildPattern) || Rank(expectedVersion) >= Rank(declined))) { declined = null; declinedAt = null; }
            string highest = old != null && Rank(old.highest) > Rank(expectedVersion) ? old.highest : expectedVersion;
            Save(root, new State{active=id, previous=previous, highest=highest, declined=declined, declined_at=declinedAt});
            activated = true;
        } finally { if (!activated) RemoveTree(slot); }
        foreach (string candidate in Directory.GetDirectories(root,"release-*")) {
            string name=Path.GetFileName(candidate);
            if (name != id && name != previous && Regex.IsMatch(name, @"^release-[a-f0-9]{32}$")) {
                try { RemoveTree(Slot(root,name)); } catch (IOException) { /* an older launcher may still be using it */ }
            }
        }
    }
    internal static void Rollback(string root) {
        var s = Read(root);
        if (s.previous == null) throw new InvalidOperationException("No earlier installation is available.");
        Verify(Slot(root, s.previous));
        // The build rolled back from is declined for DeclineDays (not for good); rolling forward again clears it.
        string left = ActiveBuild(root, s);
        string old=s.active; s.active=s.previous; s.previous=old;
        if (Rank(left) > Rank(ActiveBuild(root, s))) {
            s.declined = left;
            s.declined_at = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
        } else { s.declined = null; s.declined_at = null; }
        Save(root,s);
        using (var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Build.Product,true)) {
            if (key != null && String.Equals(root,(string)key.GetValue("InstallLocation"),StringComparison.OrdinalIgnoreCase))
                key.SetValue("DisplayVersion",VersionAt(Slot(root,s.active)));
        }
    }
    static void CheckUnlocked(string path) {
        Plain(path);
        foreach (string file in Directory.GetFiles(path)) { Plain(file); using (File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {} }
        foreach (string dir in Directory.GetDirectories(path)) CheckUnlocked(dir);
    }
    internal static void Remove(string root) {
        Read(root);
        foreach (var path in Directory.GetDirectories(root,"release-*"))
            if (Regex.IsMatch(Path.GetFileName(path), @"^release-[a-f0-9]{32}$")) CheckUnlocked(path);
        foreach (var path in Directory.GetDirectories(root,"release-*")) {
            string name=Path.GetFileName(path);
            if (Regex.IsMatch(name, @"^release-[a-f0-9]{32}$")) RemoveTree(Slot(root,name));
        }
        RemoveTree(Member(root, Cache));
        foreach (var notice in new[] { "update-ready.json", "update-failed.json", "update-complete.json", "update-deferred.json", "repair-failed.json" })
            File.Delete(Member(root, notice));
        File.Delete(Member(root, Pointer)); File.Delete(Member(root, Owner));
        Autostart.Remove(root);
    }
}

// Start with Windows (on by default, Settings > Start with Windows): the launcher writes
//   HKCU\Software\Microsoft\Windows\CurrentVersion\Run  "SixM Launcher" = "<install>\sixm.exe" --background
// The stub is the same file for every generation, so updates and Roll back keep it working. Uninstalling removes it when
// it starts the installation being removed (another installation's entry stays).
internal static class Autostart {
    internal const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "SixM Launcher";
    internal static Func<Microsoft.Win32.RegistryKey> User = () => Microsoft.Win32.Registry.CurrentUser;  // TestAgent.cs: a private test hive
    // The program a Run command starts ("C:\x y\a.exe" --flag, or C:\x\a.exe --flag), or null.
    internal static string Target(string command) {
        command = (command ?? "").TrimStart(' ');
        if (command.Length == 0) return null;
        if (command[0] == '"') { int end = command.IndexOf('"', 1); return end < 0 ? null : command.Substring(1, end - 1); }
        int space = command.IndexOf(' ');
        return space < 0 ? command : command.Substring(0, space);
    }
    internal static bool Starts(string command, string root) {
        string target = Target(command);
        if (String.IsNullOrEmpty(target)) return false;
        try {
            return String.Equals(Path.GetFullPath(target), Path.GetFullPath(Path.Combine(root, "SixM.exe")), StringComparison.OrdinalIgnoreCase);
        } catch (Exception) { return false; }  // not a path
    }
    // Never fails an uninstall: an entry left behind starts nothing (its stub is gone).
    internal static void Remove(string root) {
        try {
            using (var key = User().OpenSubKey(RunKey, true)) {
                if (key == null) return;
                var command = key.GetValue(Name, null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                if (command != null && Starts(command, root)) key.DeleteValue(Name, false);
            }
        } catch (System.Security.SecurityException) {} catch (UnauthorizedAccessException) {} catch (IOException) {}
    }
}
