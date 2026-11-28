namespace KuniWhatsThisAsset.Core;
public static class ModelRenderPolicy
{
    public const long PolygonThreshold = 100_000;
    public const int MaterialThreshold = 10;
    public const string PolygonLoadCode = "PREVIEW_POLYGON_LOAD";
    public const string MaterialLoadCode = "PREVIEW_MATERIAL_LOAD";
    public static IEnumerable<Finding> LoadFindings(string path,ModelStatistics stats)
    {
        if(stats.TriangleCount>=PolygonThreshold)yield return new(Severity.Warning,PolygonLoadCode,path,$"描画負荷：ポリゴン数 {stats.TriangleCount:N0}（三角形換算）が{PolygonThreshold:N0}以上です。");
        if(stats.MaterialCount>=MaterialThreshold)yield return new(Severity.Warning,MaterialLoadCode,path,$"描画負荷：依存マテリアル数 {stats.MaterialCount:N0} が{MaterialThreshold}以上です。");
    }
    public static bool Approve(ModelStatistics statistics, Func<ModelStatistics, bool> confirm) => !statistics.RequiresLoadWarning || confirm(statistics);
}
