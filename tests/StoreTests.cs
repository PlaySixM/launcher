using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

internal static class StoreTests {
    static void Require(bool condition, string message) {
        if (!condition) throw new InvalidOperationException(message);
    }

    // The filenames form the production package contract. Fixture content is inert.
    static string Package(string directory, string version) {
        var files = new Dictionary<string,string>{
            {"sixm_launcher.exe", "inert test payload"},
            {"freeroam-version.json", InstallStore.Json.Serialize(new { launcherVersion=version })}
        };
        var inventory = new List<InstallStore.Row>();
        foreach (var pair in files) {
            using (var data = new MemoryStream(Encoding.UTF8.GetBytes(pair.Value)))
                inventory.Add(new InstallStore.Row { file=pair.Key, sha256=InstallStore.Hash(data) });
        }
        files.Add("manifest.json", InstallStore.Json.Serialize(inventory));
        string name = Path.Combine(directory, version + ".zip");
        using (var output = File.Create(name))
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create)) {
            foreach (var pair in files) {
                using (var entry = archive.CreateEntry(pair.Key).Open()) {
                    byte[] bytes = Encoding.UTF8.GetBytes(pair.Value);
                    entry.Write(bytes, 0, bytes.Length);
                }
            }
        }
        return name;
    }

    static void Main(string[] args) {
        string scratch = Path.GetFullPath(args[0]);
        string root = Path.Combine(scratch, "installed");
        string broker = Assembly.GetExecutingAssembly().Location;
        string a = Package(scratch,"0.1.0"), b = Package(scratch,"0.2.0");
        InstallStore.Install(root,a,InstallStore.Hash(a),"0.1.0",broker);
        string initial = InstallStore.Read(root).active;
        bool rejected = false;
        try { InstallStore.Install(root,b,new string('0',64),"0.2.0",broker); }
        catch (InvalidDataException) { rejected=true; }
        Require(rejected && InstallStore.Read(root).active==initial,"A damaged upgrade changed the active generation.");
        InstallStore.Install(root,b,InstallStore.Hash(b),"0.2.0",broker);
        var state = InstallStore.Read(root);
        Require(state.active != initial && state.previous == initial,"Upgrade failed to retain the original generation.");
        string slot = InstallStore.Slot(root,state.active);
        File.AppendAllText(Path.Combine(slot,"sixm_launcher.exe"), "changed");
        rejected = false;
        try { InstallStore.Verify(slot); } catch (InvalidDataException) { rejected=true; }
        Require(rejected,"File integrity check accepted modified content.");
        InstallStore.Install(root,b,InstallStore.Hash(b),"0.2.0",broker);
        InstallStore.Verify(InstallStore.Slot(root,InstallStore.Read(root).active));
        InstallStore.Rollback(root);
        Require(InstallStore.Read(root).active == initial,"Original generation unavailable after repair.");
        File.WriteAllText(Path.Combine(root,"user-owned.txt"),"retain");
        InstallStore.Remove(root);
        Require(File.Exists(Path.Combine(root,"user-owned.txt")) && !Directory.Exists(InstallStore.Slot(root,initial)),
                "Uninstall did not respect generation ownership.");

        // Security regressions: path traversal, device names, safe quoting, TLS 1.2+ enforcement.
        foreach (string bad in new[] { "../escape", "a/../b", "CON", "NUL.txt", "sub/trailing.", "a\\b" }) {
            bool threw = false;
            try { InstallStore.Member(root, bad); } catch (InvalidDataException) { threw = true; }
            Require(threw, "Unsafe package entry accepted: " + bad);
        }
        bool quoteThrew = false;
        try { SixM.Quote("C:\\bad\"path"); } catch (InvalidDataException) { quoteThrew = true; }
        Require(quoteThrew, "Embedded quote in path was not rejected.");
        Require(SixM.Quote("C:\\Program Files\\SixM\\") == "\"C:\\Program Files\\SixM\"", "Quote did not normalize path safely.");
        Require(((int)System.Net.ServicePointManager.SecurityProtocol & 3072) == 3072, "TLS 1.2 was not enabled.");

        Console.WriteLine("Clean install, update integrity, upgrade, repair, rollback, removal and security checks passed.");
    }
}
