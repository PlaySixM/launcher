using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;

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
        var doc=new SixM.Release{schema=1,version=ver,sha256=InstallStore.Hash(file.FullName),size=file.Length,url="https://downloads.sixm.win/releases/"+ver+"/SixM%20Setup.exe"};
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
        transfer=0; var download=SixM.DownloadVerified("0.0.0",pin,fetch);
        Require(download!=null,"valid signed update rejected");
        SixM.ApplyUpdate(download,a[3]);
        Console.WriteLine("Validated signature, origin, version, transfer integrity and actual silent upgrade.");
    }
    static System.Diagnostics.FileVersionInfo VersionInfo(this FileInfo f) {return System.Diagnostics.FileVersionInfo.GetVersionInfo(f.FullName);}
}
