using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KuniWhatsThisAsset.Core;
// Acknowledgements are independent of optional render photographs and existing preferences.
public sealed class RenderApprovalStore(string directory)
{
    private sealed record Entry(string Key, DateTimeOffset ApprovedAtUtc);
    private sealed record State(int Schema, Entry[] Entries);
    private readonly string file = Path.Combine(Path.GetFullPath(directory), "render-approvals.json");
    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Key(string contentKey, ModelStatistics stats)
    {
        if(!Regex.IsMatch(contentKey,@"\A[0-9a-f]{64}\z",RegexOptions.CultureInvariant))throw new ArgumentException("Invalid render approval content key");
        return Hash($"kwta-load-policy-v0.15.0-1:{ModelRenderPolicy.PolygonThreshold}:{ModelRenderPolicy.MaterialThreshold}:{contentKey}:{stats.VertexCount}:{stats.TriangleCount}:{stats.MaterialCount}:{stats.MeshCount}:{stats.BoneCount}:{stats.HasSkinning}");
    }
    private T Locked<T>(Func<T> action)
    {
        using var mutex = new Mutex(false,"KWTA.RenderApprovals."+Hash(file.ToUpperInvariant()));
        bool acquired; try{acquired=mutex.WaitOne(TimeSpan.FromSeconds(5));}catch(AbandonedMutexException){acquired=true;}
        if(!acquired)throw new IOException("描画承認記録を使用中です。");
        try{return action();}finally{mutex.ReleaseMutex();}
    }
    private Entry[] Read()
    {
        if(!File.Exists(file)||new FileInfo(file).Length>1024*1024)return [];
        var state=JsonSerializer.Deserialize<State>(File.ReadAllBytes(file));
        if(state==null||state.Schema!=1||state.Entries==null||state.Entries.Length>1000||state.Entries.Any(e=>e==null||e.Key==null||!Regex.IsMatch(e.Key,@"\A[0-9a-f]{64}\z",RegexOptions.CultureInvariant)||e.ApprovedAtUtc==default))return [];
        return state.Entries;
    }
    public bool IsApproved(string contentKey,ModelStatistics stats)
    {
        string key=Key(contentKey,stats);
        try{return Locked(()=>Read().Any(e=>e.Key==key));}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException){return false;}
    }
    // Called only after user approval and successful live scene creation.
    public void RecordSuccess(string contentKey,ModelStatistics stats)
    {
        if(!stats.RequiresLoadWarning)return;
        string key=Key(contentKey,stats);
        Locked(()=>
        {
            Entry[] previous;try{previous=Read();}catch(JsonException){previous=[];}
            var entries=new[]{new Entry(key,DateTimeOffset.UtcNow)}.Concat(previous.Where(e=>e.Key!=key).OrderByDescending(e=>e.ApprovedAtUtc)).Take(1000).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string temporary=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllBytes(temporary,JsonSerializer.SerializeToUtf8Bytes(new State(1,entries)));File.Move(temporary,file,true);}
            finally{if(File.Exists(temporary))File.Delete(temporary);}
            return true;
        });
    }
}
