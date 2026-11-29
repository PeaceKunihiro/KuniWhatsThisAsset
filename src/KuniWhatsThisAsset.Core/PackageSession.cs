using System.Security.Cryptography;

namespace KuniWhatsThisAsset.Core;

// The open handle prevents writes/replacement for the entire lifetime of validated content.
public sealed class PackageSession : IDisposable
{
    public const long DefaultCacheBytes = 128L * 1024 * 1024;
    private readonly FileStream sourceLock;
    private readonly long capacity;
    private readonly object gate = new();
    private readonly Dictionary<string, (byte[] Bytes, LinkedListNode<string> Node)> entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<string> recent = new();
    private readonly SemaphoreSlim hashGate = new(1);
    private readonly SemaphoreSlim readGate = new(1);
    private ScanLimits? validationLimits;
    private string? digest;
    private long retained;
    private bool disposed;
    public string SourcePath { get; }
    public long CachedBytes { get { lock(gate) return retained; } }
    public PackageSession(string path, long cacheBytes = DefaultCacheBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cacheBytes);
        SourcePath = Path.GetFullPath(path); capacity = cacheBytes;
        sourceLock = new(SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
    }
    internal void Check(string path)
    {
        lock(gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!Path.GetFullPath(path).Equals(SourcePath, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("読み込みセッションと入力が異なります。");
        }
    }
    internal bool TryRead(string member, out byte[] bytes)
    {
        lock(gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!entries.TryGetValue(member, out var entry)) { bytes = []; return false; }
            recent.Remove(entry.Node); recent.AddFirst(entry.Node);
            bytes = entry.Bytes.ToArray(); return true;
        }
    }
    internal T UseReader<T>(string path, ScanLimits limits, Func<T> read, CancellationToken token)
    {
        readGate.Wait(token);
        try
        {
            Check(path); token.ThrowIfCancellationRequested();
            lock(gate)
            {
                if (validationLimits != limits) { entries.Clear(); recent.Clear(); retained = 0; validationLimits = limits; }
            }
            var result = read(); Check(path); token.ThrowIfCancellationRequested(); return result;
        }
        finally { readGate.Release(); }
    }
    internal void Remember(string member, byte[] bytes)
    {
        lock(gate)
        {
            if (disposed || bytes.LongLength > capacity || capacity == 0) return;
            if (entries.Remove(member, out var old)) { recent.Remove(old.Node); retained -= old.Bytes.LongLength; }
            while (recent.Last is { } last && (retained + bytes.LongLength > capacity || entries.Count >= 512))
            {
                retained -= entries[last.Value].Bytes.LongLength; entries.Remove(last.Value); recent.RemoveLast();
            }
            var node = recent.AddFirst(member); entries[member] = (bytes.ToArray(), node); retained += bytes.LongLength;
        }
    }
    public async Task<string> RenderKeyAsync(string assetGuid, CancellationToken token)
    {
        await hashGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            Check(SourcePath); token.ThrowIfCancellationRequested();
            string? currentDigest; lock(gate) currentDigest = digest;
            if (currentDigest == null)
            {
                await using var stream = File.OpenRead(SourcePath);
                string calculated = Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
                Check(SourcePath); token.ThrowIfCancellationRequested(); lock(gate) { Check(SourcePath); digest = currentDigest = calculated; }
            }
            Check(SourcePath);
            return RenderCache.KeyForDigest(currentDigest,assetGuid);
        }
        finally { hashGate.Release(); }
    }
    public void Dispose()
    {
        lock(gate)
        {
            if(disposed) return; disposed = true; entries.Clear(); recent.Clear(); retained = 0; digest = null;
            sourceLock.Dispose();
        }
    }
}
