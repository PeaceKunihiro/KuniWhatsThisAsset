namespace KuniWhatsThisAsset.Core;

public sealed record ModelStatistics(long VertexCount, long TriangleCount, int MeshCount, int MaterialCount, int BoneCount, bool HasSkinning)
{
    public bool RequiresLoadWarning => TriangleCount >= ModelRenderPolicy.PolygonThreshold || MaterialCount >= ModelRenderPolicy.MaterialThreshold;
}
public sealed record PreviewMesh(float[] Positions, float[] Normals, int[] Indices, float[] Color, float[]? UV = null, string MaterialName = "", string NodeName = "", string TexturePath = "", string NodePath = "", string MeshName = "", bool Skinned = false)
{
    public string SourceMeshKey { get; init; } = "";
    public MeshMeasurement? Measurement { get; init; }
}
public sealed record ModelPreviewData(ModelStatistics Statistics, PreviewMesh[] Meshes, string[] Notes)
{
    public ModelCapacity? Capacity { get; init; }
    public Dictionary<string, PreviewTexture> EmbeddedTextures { get; init; } = new(StringComparer.Ordinal);
    public string MeasurementNote { get; init; } = "";
    public void Validate()
    {
        Capacity?.Validate();
        if (EmbeddedTextures == null || EmbeddedTextures.Count > 128 || EmbeddedTextures.Any(p => p.Key.Length > 4096 || p.Value == null || p.Value.Bytes == null || p.Value.Bytes.Length > 32 * 1024 * 1024 || p.Value.Width < 0 || p.Value.Height < 0 || p.Value.Width > 8192 || p.Value.Height > 8192 || (p.Value.Width == 0 ? p.Value.Height != 0 : (long)p.Value.Width * p.Value.Height * 4 != p.Value.Bytes.Length)) || EmbeddedTextures.Sum(p => (long)p.Value.Bytes.Length) > 32 * 1024 * 1024) throw new InvalidDataException("埋め込みテクスチャの容量・寸法が不正です。");
        if (Meshes == null || Statistics == null || Notes == null || Meshes.Length > 10_000 || Notes.Length > 100 || Notes.Any(n => n == null || n.Length > 4096) || MeasurementNote == null || MeasurementNote.Length > 4096) throw new InvalidDataException("モデルデータの件数が不正です。");
        long vertices = 0, triangles = 0;
        foreach (var mesh in Meshes)
        {
            mesh?.Measurement?.Validate();
            if (mesh == null || mesh.Positions == null || mesh.Normals == null || mesh.Indices == null || mesh.Color == null || mesh.Positions.Length % 3 != 0 || mesh.Indices.Length % 3 != 0 || mesh.Normals.Length != mesh.Positions.Length || mesh.Color.Length != 4)
                throw new InvalidDataException("モデルの配列長が不正です。");
            if (mesh.UV != null && (mesh.UV.Length != mesh.Positions.Length / 3 * 2 || mesh.UV.Any(v => !float.IsFinite(v) || Math.Abs(v) > 1e6))) throw new InvalidDataException("UV座標が不正です。");
            if (mesh.MaterialName.Length > 4096 || mesh.NodeName.Length > 4096 || mesh.TexturePath.Length > 4096) throw new InvalidDataException("モデル名称が長すぎます。");
            if (mesh.NodePath == null || mesh.NodePath.Length > 16384 || mesh.MeshName == null || mesh.MeshName.Length > 4096 || mesh.SourceMeshKey==null||mesh.SourceMeshKey.Length>32700) throw new InvalidDataException("モデル階層名が不正です。");
            vertices += mesh.Positions.Length / 3; triangles += mesh.Indices.Length / 3;
            if (vertices > 2_000_000 || triangles > 2_000_000 || mesh.Positions.Any(v => !float.IsFinite(v) || Math.Abs(v) > 1e12f) || mesh.Normals.Any(v => !float.IsFinite(v)) || mesh.Color.Any(v => !float.IsFinite(v) || v < 0 || v > 1) || mesh.Indices.Any(i => i < 0 || i >= mesh.Positions.Length / 3))
                throw new InvalidDataException("モデルの値・索引・プレビュー容量が不正です。");
        }
        if (vertices != Statistics.VertexCount || triangles != Statistics.TriangleCount || triangles == 0 || Statistics.MeshCount < 1 || Statistics.MaterialCount is < 1 or > 10000 || Statistics.MeshCount > 10000 || Statistics.BoneCount is < 0 or > 2000000)
            throw new InvalidDataException("モデルの統計が不正です。");
    }
}
public sealed record PreviewTexture(int Width, int Height, byte[] Bytes);



