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
    internal class State { public string active; public string previous; public string highest; }
    internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    const string Pointer = "sixm-install.json";
    const string Owner = ".sixm-install-4ec2bd6b";
    const int MaxEntries = 20000;
    const long MaxEntryBytes = 512L * 1024 * 1024;
    const long MaxTotalBytes = 2L * 1024 * 1024 * 1024;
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
            s == "." || s == ".." || s.EndsWith(".") || s.EndsWith(" ") ||
            Regex.IsMatch(s, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase)))
            throw new InvalidDataException("Invalid file name in launcher package.");
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string path = Path.GetFullPath(Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Package entry escapes installation root.");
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
        if (state == null || state.active == null || state.highest == null)
            throw new InvalidDataException("Invalid installation state.");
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
        if (data == null || !data.ContainsKey("launcherVersion") || !(data["launcherVersion"] is string))
            throw new InvalidDataException("Invalid release version.");
        var value = (string)data["launcherVersion"];
        if (!Regex.IsMatch(value, @"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$")) throw new InvalidDataException("Invalid release version.");
        return value;
    }
    internal static void Install(string root, string archive, string pin, string expectedVersion, string broker) {
        Plain(root);
        Directory.CreateDirectory(root);
        var exists = File.Exists(Member(root, Pointer));
        string owner = Member(root, Owner);
        if (!File.Exists(owner)) {
            if (Directory.EnumerateFileSystemEntries(root).Any()) throw new IOException("Choose an empty folder for SixM.");
            File.WriteAllText(owner,"SixM setup generation store v1");
        } else if (File.ReadAllText(owner) != "SixM setup generation store v1") throw new IOException("Unexpected install marker.");
        State old = exists ? Read(root) : null;
        if (old != null && Version.Parse(expectedVersion) < Version.Parse(old.highest))
            throw new IOException("Use Roll back to restore the previous installation.");
        string id = "release-" + Guid.NewGuid().ToString("N"), slot = Slot(root, id);
        Directory.CreateDirectory(slot);
        bool activated = false;
        string previous = old == null ? null : old.active;
        if (old != null && old.previous != null && expectedVersion == old.highest)
            previous = old.previous;
        try {
            using (var f = File.OpenRead(archive)) {
                if (!String.Equals(Hash(f), pin, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Installer payload integrity check failed.");
                f.Position = 0;
                using (var z = new ZipArchive(f, ZipArchiveMode.Read)) {
                    if (z.Entries.Count == 0 || z.Entries.Count > MaxEntries) throw new InvalidDataException("Invalid package entry count.");
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    long totalBytes = 0;
                    var buffer = new byte[81920];
                    foreach (var e in z.Entries) {
                        if (!names.Add(e.FullName)) throw new InvalidDataException("Duplicate entry.");
                        if (e.Length > MaxEntryBytes) throw new InvalidDataException("Package entry exceeds size limit.");
                        string path = Member(slot, e.FullName);
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        Plain(path);
                        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        using (var input = e.Open()) {
                            long entryBytes = 0;
                            int n;
                            while ((n = input.Read(buffer, 0, buffer.Length)) > 0) {
                                entryBytes += n;
                                totalBytes += n;
                                if (entryBytes > MaxEntryBytes || totalBytes > MaxTotalBytes)
                                    throw new InvalidDataException("Package extraction exceeded size limit.");
                                output.Write(buffer, 0, n);
                            }
                        }
                    }
                    var rows = Rows(File.ReadAllText(Member(slot, "manifest.json")));
                    if (!names.SetEquals(rows.Select(r => r.file).Concat(new[]{"manifest.json"}))) throw new InvalidDataException("Inventory mismatch.");
                }
            }
            Verify(slot);
            if (VersionAt(slot) != expectedVersion || !File.Exists(Member(slot,"sixm_launcher.exe"))) throw new InvalidDataException("Unexpected launcher release.");
            File.Copy(broker, Member(slot, "SixM.UpdateAgent.exe"));
            string target = Member(root, "SixM.exe");
            if (!File.Exists(target)) File.Copy(broker, target);
            else if (Hash(broker) != Hash(target)) {
                string tmp = Member(root, "broker-" + Guid.NewGuid().ToString("N") + ".tmp");
                try { File.Copy(broker, tmp); File.Replace(tmp, target, null); } finally { File.Delete(tmp); }
            }
            Save(root, new State{active=id, previous=previous, highest=expectedVersion});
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
        string old=s.active; s.active=s.previous; s.previous=old; Save(root,s);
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
        File.Delete(Member(root, Pointer)); File.Delete(Member(root, Owner));
    }
}
