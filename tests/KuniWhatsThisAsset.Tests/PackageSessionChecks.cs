using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using KuniWhatsThisAsset.Core;

internal static class PackageSessionChecks
{
    public static void Run(string output,Action<string,Action> test,Action<bool,string> check)
    {
        string a=new('a',32), b=new('b',32), c=new('c',32);
        string Make(string name,string text="abcdefgh")
        {
            string path=Path.Combine(output,name);
            using var file=File.Create(path);using var zip=new GZipStream(file,CompressionLevel.Fastest);using var tar=new TarWriter(zip,TarEntryFormat.Ustar);
            foreach(string guid in new[]{a,b,c})foreach(var (member,value) in new[]{("asset",text),("asset.meta","fileFormatVersion: 2\n"),("pathname","Assets/"+guid+".txt")})
            {using var stream=new MemoryStream(Encoding.UTF8.GetBytes(value));tar.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile,guid+"/"+member){DataStream=stream});}
            return path;
        }
        void Reject(Action action){bool refused=false;try{action();}catch(Exception e) when(e is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException){refused=true;}check(refused,"Expected refusal");}
        test("session hash matches existing cache keys and prevents writes/replacement until disposal",()=>
        {
            string file=Make("session-hash.unitypackage"), replacement=Make("session-replacement.unitypackage","changed!");string first;
            using(var session=new PackageSession(file))
            {
                first=session.RenderKeyAsync(a,default).GetAwaiter().GetResult();check(first==RenderCache.KeyAsync(file,a,default).GetAwaiter().GetResult(),"Incompatible cache key");
                check(first==session.RenderKeyAsync(a,default).GetAwaiter().GetResult(),"Repeated key differs");check(first!=session.RenderKeyAsync(b,default).GetAwaiter().GetResult(),"GUID omitted");
                Reject(()=>{using var writer=File.Open(file,FileMode.Open,FileAccess.Write,FileShare.ReadWrite);});Reject(()=>File.Move(replacement,file,true));
            }
            File.Move(replacement,file,true);using var next=new PackageSession(file);check(next.RenderKeyAsync(a,default).GetAwaiter().GetResult()!=first,"Replaced content reused hash");
        });
        test("batched asset/meta reads, isolated returned buffers and cached request budgets",()=>
        {
            string file=Make("session-batch.unitypackage");using var session=new PackageSession(file);var reader=new PackageReader(null,session);
            var pair=reader.ReadAssetAndMetaSet(file,[a,b]);check(pair.Assets.Count==2&&pair.Metadata.Count==2,"Missing grouped result");pair.Assets[a][0]=0;
            check(reader.ReadAssetBytes(file,a)[0]==(byte)'a',"Caller mutated cached bytes");var cached=reader.ReadAssetBytes(file,a);cached[0]=0;check(reader.ReadAssetBytes(file,a)[0]==(byte)'a',"Cache hit exposed mutable storage");
            Reject(()=>reader.ReadAssetSet(file,[a],maxFileBytes:1));Reject(()=>reader.ReadAssetSet(file,[a,b],maxTotalBytes:15));Reject(()=>reader.ReadAssetAndMetaSet(file,[a,b],maxMetaTotalBytes:1));
            using var canceled=new CancellationTokenSource();canceled.Cancel();bool stopped=false;try{reader.ReadAssetBytes(file,a,cancellationToken:canceled.Token);}catch(OperationCanceledException){stopped=true;}check(stopped,"Cached read ignored cancellation");
        });
        test("session cache is bounded and stricter scan limits revalidate cached inputs",()=>
        {
            string file=Make("session-bounded.unitypackage");using var session=new PackageSession(file,16);var reader=new PackageReader(null,session);
            foreach(string guid in new[]{a,b,c,a}){check(reader.ReadAssetBytes(file,guid).Length==8,"Evicted bytes not recovered");check(session.CachedBytes<=16,"Cache over budget");}
            Reject(()=>new PackageReader(new ScanLimits{MaxPackageBytes=1},session).ReadAssetBytes(file,a));
            var pair=reader.ReadAssetAndMetaSet(file,[a]);check(pair.Metadata.Count==1&&session.CachedBytes<=16,"Oversized metadata broke cache budget");
            session.Dispose();check(session.CachedBytes==0,"Disposed cache retained content");Reject(()=>reader.ReadAssetBytes(file,a));
        });
        test("corrupt trailer never commits a partial session capture",()=>
        {
            string file=Make("session-corrupt.unitypackage");var bytes=File.ReadAllBytes(file);bytes[^8]^=255;File.WriteAllBytes(file,bytes);
            using var session=new PackageSession(file);Reject(()=>new PackageReader(null,session).ReadAssetAndMetaSet(file,[a,b]));check(session.CachedBytes==0,"Unvalidated bytes cached");
        });
        test("concurrent session readers and canceled hash requests do not poison reuse",()=>
        {
            string file=Make("session-concurrent.unitypackage");using var session=new PackageSession(file);var reader=new PackageReader(null,session);
            using var canceled=new CancellationTokenSource();canceled.Cancel();bool stopped=false;try{session.RenderKeyAsync(a,canceled.Token).GetAwaiter().GetResult();}catch(OperationCanceledException){stopped=true;}check(stopped,"Hash ignored cancellation");
            var tasks=Enumerable.Range(0,8).Select(i=>Task.Run(()=>reader.ReadAssetAndMetaSet(file,[i%2==0?a:b]))).ToArray();Task.WaitAll(tasks);
            check(tasks.All(t=>t.Result.Assets.Count==1&&t.Result.Metadata.Count==1),"Concurrent capture lost results");
            check(session.RenderKeyAsync(a,default).GetAwaiter().GetResult()==RenderCache.KeyAsync(file,a,default).GetAwaiter().GetResult(),"Canceled hash poisoned retry");
            string other=Make("session-other.unitypackage");bool mismatch=false;try{reader.ReadAssetBytes(other,a);}catch(ArgumentException){mismatch=true;}check(mismatch,"Session accepted unrelated input");
        });
    }
}
