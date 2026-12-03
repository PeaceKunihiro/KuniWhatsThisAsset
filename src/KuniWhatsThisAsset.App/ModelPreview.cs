using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using KuniWhatsThisAsset.Core;

namespace KuniWhatsThisAsset.App;
public partial class MainWindow
{
    private CancellationTokenSource? modelCancellation;
    private void StopModelPreview()
    {
        modelCancellation?.Cancel(); modelCancellation = null;
        ModelView.ClearModel(); ModelView.Visibility = Visibility.Collapsed;
    }
    private Task ShowModelAsync(PackageItem item, PackageReport source, ScanLimits limits, Func<ModelStatistics, bool>? confirm = null) => ShowModelCoreAsync(item, source, limits, confirm, true);
    private async Task ShowModelCoreAsync(PackageItem item, PackageReport source, ScanLimits limits, Func<ModelStatistics, bool>? confirm, bool useCache)
    {
        ClearPreviewFindings();
        using var cts = new CancellationTokenSource(); modelCancellation = cts;
        PreviewHint.Text = "モデルを解析中…";
        try
        {
            using var sourceLock=new FileStream(source.SourcePath,FileMode.Open,FileAccess.Read,FileShare.Read);
            var session = SessionFor(source);
            var packageReader = new PackageReader(limits,session);
            var cache = new RenderCache(Path.Combine(preferenceStore.DirectoryPath, "RenderCache"));
            string cacheKey = await session.RenderKeyAsync(item.Guid, cts.Token);
            if (useCache)
            {
                try
                {
                    var cached = await Task.Run(() => cache.Read(cacheKey), cts.Token);
                    cts.Token.ThrowIfCancellationRequested();
                    if (cached != null)
                    {
                        ModelView.ShowCached(cached, () => { StopModelPreview(); _ = ShowModelCoreAsync(item, source, limits, confirm, false); });
                        SetModelPreviewNotes(item, cached.Notes, cached.Statistics);
                        ModelView.Visibility = Visibility.Visible; PreviewHint.Text = ""; Status.Text = item.Name + " · レンダリングキャッシュ"; return;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException) { ModelView.ClearModel(); }
            }
            string metadataText = "";
            ModelPreviewData model;
            string[] capacitySources=[item.Guid];
            if (item.Format == ".prefab")
            {
                var prefab = await PrefabPreviewBuilder.BuildAsync(packageReader, source, item, cts.Token);
                model = prefab.Model; metadataText = prefab.MaterialMetadata;
                capacitySources=prefab.DependencyGuids;
            }
            else
            {
            var input = await Task.Run(() =>
            {
                var reader = packageReader;
                var inputSet = reader.ReadAssetAndMetaSet(source.SourcePath,[item.Guid],cancellationToken:cts.Token);
                byte[] bytes = inputSet.Assets.GetValueOrDefault(item.Guid) ?? throw new InvalidDataException("依存モデルが見つかりません。");
                var dependencies = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                if (item.Format == ".obj")
                {
                    string text = TextDecoder.Decode(bytes, false, out _);
                    string directory = item.Path.Contains('/') ? item.Path[..item.Path.LastIndexOf('/')] : "";
                    long total = 0;
                    foreach (Match match in Regex.Matches(text, @"(?m)^\s*mtllib\s+([^\r\n]+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
                    {
                        string reference = match.Groups[1].Value.Trim();
                        var references = new[] { reference }.Concat(reference.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                        foreach (string name in references.Distinct())
                        {
                            string? path = VirtualModelIO.Resolve(directory, name);
                            if (path == null || dependencies.ContainsKey(path)) continue;
                            var dependency = source.Items.FirstOrDefault(i => !i.IsDirectory && i.Path.Equals(path, StringComparison.OrdinalIgnoreCase) && i.Format == ".mtl");
                            if (dependency == null) continue;
                            if (dependencies.Count >= 32) throw new InvalidDataException("MTLファイルが多すぎます。");
                            byte[] content = reader.ReadAssetBytes(source.SourcePath, dependency.Guid, 4 * 1024 * 1024, cts.Token);
                            total += content.Length; if (total > 32 * 1024 * 1024) throw new InvalidDataException("MTLの総サイズが大きすぎます。");
                            dependencies[path] = content;
                        }
                    }
                }
                int referencedMaterialCount = 0;
                if (!item.Findings.Any(f => f.Code == "META_MISSING"))
                {
                    var metadata = inputSet.Metadata.GetValueOrDefault(item.Guid) ?? [];
                    var text = TextDecoder.Decode(metadata, false, out _);
                    metadataText = text;
                    var materialGuids = source.Items.Where(i => i.Format == ".mat").Select(i => i.Guid).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var resolvedGuids = Regex.Matches(text, @"\bguid:\s*([0-9a-fA-F]{32})\b", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))
                                                .Select(m => m.Groups[1].Value).Where(materialGuids.Contains);
                    var declaredGuids = Regex.Matches(text, @"\bfileID:\s*2100000\s*,\s*guid:\s*([0-9a-fA-F]{32})\b", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)).Select(m => m.Groups[1].Value);
                    referencedMaterialCount = resolvedGuids.Concat(declaredGuids).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                }
                return new ModelInput(item.Path, bytes, dependencies, referencedMaterialCount);
            }, cts.Token);
            model = await ModelWorker.ImportAsync(input, cts.Token);
            model = ModelMeasurements.ApplyImportSettings(model, metadataText);
            }
            cts.Token.ThrowIfCancellationRequested();
            var stats = model.Statistics;
            SetModelPreviewNotes(item,model.Notes,stats);
            var approvals=new RenderApprovalStore(preferenceStore.DirectoryPath);
            bool previouslyApproved=stats.RequiresLoadWarning && await Task.Run(()=>approvals.IsApproved(cacheKey,stats),cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            bool approved = previouslyApproved || ModelRenderPolicy.Approve(stats, confirm ?? (s => MessageBox.Show(this,
                $"このモデルのレンダリングは高負荷になる可能性があります。\n\nポリゴン数（三角形換算）: {s.TriangleCount:N0}\n依存マテリアル数: {s.MaterialCount:N0}\n\n警告条件：{ModelRenderPolicy.PolygonThreshold:N0}ポリゴン以上、またはマテリアル{ModelRenderPolicy.MaterialThreshold}以上。\nレンダリングを開始しますか？",
                "モデル描画の負荷確認", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes));
            cts.Token.ThrowIfCancellationRequested();
            if (!approved) { PreviewHint.Text = "モデルのレンダリングを中止しました。"; return; }
            // No WPF mesh or scene is created until the load warning has been approved.
            PreviewHint.Text = "テクスチャを読み込み中…";
            var materialResult = await Task.Run(() => ModelMaterials.LoadDetailed(packageReader, source, item, metadataText, model, cts.Token), cts.Token);
            model = model with { Notes = model.Notes.Concat(materialResult.Notes).Distinct().Take(100).ToArray() };
            cts.Token.ThrowIfCancellationRequested();
            ModelView.SetModel(model, materialResult.Materials); ModelView.Visibility = Visibility.Visible; PreviewHint.Text = "";
            SetModelPreviewNotes(item, model.Notes, stats);
            Status.Text = $"{item.Name} · {stats.TriangleCount:N0}ポリゴン（三角形） · Material {stats.MaterialCount:N0}";
            await RememberRenderApprovalAsync(approvals,cacheKey,stats,previouslyApproved,item,cts.Token);
            Status.Text += " · 容量目安を解析中…";
            model = model with { Capacity = await Task.Run(()=>ModelCapacityReader.Package(packageReader,source,item,metadataText,model,capacitySources,cts.Token),cts.Token) };
            cts.Token.ThrowIfCancellationRequested(); ModelView.SetCapacity(model.Capacity!);
            Status.Text=$"{item.Name} · {stats.TriangleCount:N0}ポリゴン（三角形） · Material {stats.MaterialCount:N0}";
            cts.Token.ThrowIfCancellationRequested();
            try
            {
                var pictures = ModelView.CaptureViews();
                var entry = new CachedRender(stats, pictures, model.Notes) { Measurement = ModelMeasurements.Calculate(model), Capacity=model.Capacity };
                bool saved = await Task.Run(() => { cts.Token.ThrowIfCancellationRequested(); return cache.Write(cacheKey, entry, preferences); }, cts.Token);
                if (!cts.IsCancellationRequested && !saved) AddPreviewFailure(item, "PREVIEW_CACHE", "写真一式がキャッシュ容量の上限を超えるため、保存を省略しました。");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            { if (!cts.IsCancellationRequested) AddPreviewFailure(item, "PREVIEW_CACHE", "レンダリングキャッシュを保存できません: " + ex.Message); }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or System.Text.Json.JsonException or System.ComponentModel.Win32Exception or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            if (!cts.IsCancellationRequested)
            {
                AddPreviewFailure(item, "PREVIEW_MODEL_FAILED", ex.Message);
                PreviewHint.Text = "モデルを表示できません。警告欄を確認してください。";
            }
        }
        finally { if (ReferenceEquals(modelCancellation, cts)) modelCancellation = null; }
    }
}


