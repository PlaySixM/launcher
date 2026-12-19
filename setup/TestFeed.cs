// Feed verification (SixM.DownloadVerified) with a throwaway signer and a file-backed transport.
//   test.exe <test.pfx> <password> <file> [<install root>]
// Test-Setup.ps1 passes a real installer and an install root: the last step installs it silently. Test-Agent.ps1 passes
// any file and no root: only the feed checks run (nothing installed).
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

internal static class FeedTest {
    static void Require(bool value,string message) { if (!value) throw new Exception(message); }
    static byte[] Sign(SixM.Release doc,X509Certificate2 cert) {
        var cms=new SignedCms(new ContentInfo(Encoding.UTF8.GetBytes(InstallStore.Json.Serialize(doc))),false);
        var signer=new CmsSigner(cert);
        signer.DigestAlgorithm=new Oid("2.16.840.1.101.3.4.2.1");
        cms.ComputeSignature(signer); return cms.Encode();
    }
    static void Main(string[] a) {
        var cert=new X509Certificate2(a[0],a[1],X509KeyStorageFlags.EphemeralKeySet);
        var file=new FileInfo(a[2]); string ver=file.VersionInfo().ProductVersion;
        if (ver==null || !Regex.IsMatch(ver,InstallStore.BuildPattern)) ver="0.2.41";
        Func<string,SixM.Release> release=v=>new SixM.Release{schema=1,version=v,sha256=InstallStore.Hash(file.FullName),size=file.Length,url="https://downloads.sixm.win/releases/"+v+"/SixM%20Setup.exe"};
        var doc=release(ver);
        string pin; using (var sha=SHA256.Create()) pin=InstallStore.Hex(sha.ComputeHash(cert.RawData));
        var good=Sign(doc,cert); byte[] current=good; int transfer=0;
        Func<string,long,Stream,byte[]> fetch=(url,limit,output)=>{
            if (output==null) return current;
            using (var source=file.OpenRead()) {
                if (transfer==1) output.WriteByte(0);
                else {source.CopyTo(output); if (transfer==2) {output.Position=0; output.WriteByte(0);} }
            }
            return null;
        };
        Require(SixM.DownloadVerified(ver,pin,fetch)==null,"replayed/equal release");
        Require(SixM.DownloadVerified("0.0.0",new string('0',64),fetch)==null,"foreign signer");
        current=(byte[])good.Clone(); current[current.Length-1]^=1;
        Require(SixM.DownloadVerified("0.0.0",pin,fetch)==null,"tampered signature");
        doc.url="https://example.org/Setup.exe"; current=Sign(doc,cert);
        Require(SixM.DownloadVerified("0.0.0",pin,fetch)==null,"unexpected signed URL");
        current=good; transfer=1; Require(SixM.DownloadVerified("0.0.0",pin,fetch)==null,"truncated transfer");
        transfer=2; Require(SixM.DownloadVerified("0.0.0",pin,fetch)==null,"wrong digest");
        Require(SixM.LastCheckFailed,"a broken download is a failed check (tried again soon)");
        transfer=0; Require(SixM.DownloadVerified(ver,pin,fetch)==null && !SixM.LastCheckFailed,"nothing newer is not a failed check");
        Func<string,long,Stream,byte[]> offline=(url,limit,output)=>{throw new System.Net.WebException("offline");};
        Require(SixM.DownloadVerified("0.0.0",pin,offline)==null && SixM.LastCheckFailed,"no feed reachable is a failed check");
        Require(SixM.RetryAfter(0)==TimeSpan.FromMinutes(2) && SixM.RetryAfter(1)==TimeSpan.FromMinutes(5) && SixM.RetryAfter(2)==TimeSpan.FromMinutes(10) && SixM.RetryAfter(9)==TimeSpan.FromMinutes(30),"retry steps");
        transfer=0;

        // Hotfix builds: two feeds, latest-build.p7m (may name 0.2.41.N) and latest.p7m (visible versions only).
        var feeds=new Dictionary<string,byte[]>();
        Func<string,long,Stream,byte[]> two=(url,limit,output)=>{
            if (output!=null) return fetch(url,limit,output);
            byte[] bytes; if (!feeds.TryGetValue(url,out bytes)) throw new IOException("404 "+url);
            return bytes;
        };
        Func<string,byte[]> signed=v=>Sign(release(v),cert);
        feeds[SixM.BuildFeed]=signed("0.2.41.2"); feeds[SixM.ReleaseFeed]=signed("0.2.41");
        var got=SixM.DownloadVerified("0.2.41",pin,two);
        Require(got!=null && got.Version=="0.2.41.2" && got.Feed!=null && Convert.ToBase64String(got.Feed)==Convert.ToBase64String(feeds[SixM.BuildFeed]),"hotfix from the build feed, with its signed feed");
        Clean(got);
        got=SixM.DownloadVerified("0.2.40",pin,two);
        Require(got!=null && got.Version=="0.2.41.2","an older build takes the newest hotfix");
        Clean(got);
        Require(SixM.DownloadVerified("0.2.41.2",pin,two)==null,"same build ignored");
        Require(SixM.DownloadVerified("0.2.41.3",pin,two)==null,"lower hotfix ignored");
        Require(SixM.DownloadVerified("0.2.42",pin,two)==null,"hotfix of an older version ignored");
        feeds.Remove(SixM.BuildFeed); feeds[SixM.ReleaseFeed]=signed("0.2.42");
        got=SixM.DownloadVerified("0.2.41.2",pin,two);
        Require(got!=null && got.Version=="0.2.42","no build feed: the release feed still works");
        Clean(got);
        feeds[SixM.BuildFeed]=(byte[])feeds[SixM.ReleaseFeed].Clone(); feeds[SixM.BuildFeed][feeds[SixM.BuildFeed].Length-1]^=1;
        feeds[SixM.ReleaseFeed]=signed("0.2.41");
        got=SixM.DownloadVerified("0.2.40",pin,two);
        Require(got!=null && got.Version=="0.2.41","a broken build feed falls back to the release feed");
        Clean(got);
        feeds[SixM.BuildFeed]=signed("0.2.42.1"); feeds[SixM.ReleaseFeed]=signed("0.2.42");
        got=SixM.DownloadVerified("0.2.41",pin,two);
        Require(got!=null && got.Version=="0.2.42.1","the higher of both feeds");
        Clean(got);
        feeds.Clear(); feeds[SixM.BuildFeed]=signed("0.2.41.0");
        Require(SixM.DownloadVerified("0.2.40",pin,two)==null,"0.2.41.0 is not a build");
        var odd=release("0.2.41.1"); odd.url="https://downloads.sixm.win/releases/0.2.41/SixM%20Setup.exe"; feeds[SixM.BuildFeed]=Sign(odd,cert);
        Require(SixM.DownloadVerified("0.2.40",pin,two)==null,"a hotfix must name its own installer URL");
        Console.WriteLine("Validated hotfix builds: both feeds, highest valid wins, same/lower/old ignored, fallback when the build feed is missing or broken.");

        if (a.Length<4) { Console.WriteLine("Validated signature, origin, version and transfer integrity (no install: no install root given)."); return; }
        var download=SixM.DownloadVerified("0.0.0",pin,fetch);
        Require(download!=null,"valid signed update rejected");
        SixM.ApplyUpdate(download,a[3]);
        Console.WriteLine("Validated signature, origin, version, transfer integrity and actual silent upgrade.");
    }
    static void Clean(SixM.Downloaded d) { var dir=Path.GetDirectoryName(d.File); File.Delete(d.File); Directory.Delete(dir); }
    static System.Diagnostics.FileVersionInfo VersionInfo(this FileInfo f) {return System.Diagnostics.FileVersionInfo.GetVersionInfo(f.FullName);}
}
