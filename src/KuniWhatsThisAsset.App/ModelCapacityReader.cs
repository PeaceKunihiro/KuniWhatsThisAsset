using System.IO;
using System.Text.RegularExpressions;
using KuniWhatsThisAsset.Core;

namespace KuniWhatsThisAsset.App;
public static class ModelCapacityReader
{
    private const string MeshNote="位置・法線・UV0をfloat32、三角形インデックスを32bitとして解析配列を積算。共有元メッシュは1回。接線・追加UV・頂点色・ウェイト・ボーン・BlendShape・Unity管理領域は未計上。";
    private static string Cut(string s,int max=4096)=>s.Length<=max?s:s[..max];
    private static bool Failure(Exception e)=>e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or RegexMatchTimeoutException;
    public static ModelCapacity Package(PackageReader reader,PackageReport report,PackageItem item,string materialMeta,ModelPreviewData model,IEnumerable<string> sourceGuids,CancellationToken token)
    {
        var items=report.Items.ToDictionary(i=>i.Guid,StringComparer.OrdinalIgnoreCase);var notes=new List<string>{MeshNote,"依存ファイルは選択モデル・解決済みPrefab/モデル・材質・画像・Shader・取得済みmetaの判明分。Script・Animation等の完全な依存閉包ではありません。"};
        var files=new Dictionary<string,CapacityFile>(StringComparer.OrdinalIgnoreCase);var textures=new List<CapacityTexture>();int unresolved=0;long imageTotal=0;
        var dependencies=sourceGuids.Append(item.Guid).ToHashSet(StringComparer.OrdinalIgnoreCase);
        void FileItem(string guid){if(items.TryGetValue(guid,out var file)&&!file.IsDirectory)files[guid+"/asset"]=new(guid+"/asset",file.Path,file.Size);else unresolved++;}
        try
        {
            var resolution=new MaterialResolver(reader,report,token).Resolve(item,materialMeta,model);unresolved+=resolution.Issues.Count;if(resolution.Issues.Count>0)notes.Add("未解決の材質があり、テクスチャ・依存ファイルの集計は不完全です。");
            var selected=resolution.Selected.Values.DistinctBy(m=>m.Guid).Take(513).ToArray();if(selected.Length>512)throw new InvalidDataException("容量解析の材質件数上限512件を超えています。");
            var mats=reader.ReadAssetSet(report.SourcePath,selected.Select(m=>m.Guid).ToArray(),maxFileBytes:2*1024*1024,maxTotalBytes:16L*1024*1024,cancellationToken:token);
            var references=new Dictionary<string,(UnityReference Ref,List<string> Uses)>(StringComparer.OrdinalIgnoreCase);
            foreach(var mat in selected)
            {
                token.ThrowIfCancellationRequested();dependencies.Add(mat.Guid);
                if(!mats.TryGetValue(mat.Guid,out var bytes)){unresolved++;continue;}string text=TextDecoder.Decode(bytes,false,out _);
                var slots=ModelCapacity.TextureSlots(text);
                if(!text.Contains("m_SavedProperties:",StringComparison.Ordinal)||slots.Length==0&&text.Contains("m_TexEnvs:",StringComparison.Ordinal)&&!text.Contains("m_TexEnvs: []",StringComparison.Ordinal)&&!Regex.IsMatch(text,@"m_Texture: \{fileID: 0\}",RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1)))
                {unresolved++;notes.Add("材質のテクスチャ欄に未解析の形式があります。合計は判明分です。");}
                foreach(var (slot,reference) in slots)
                {
                    string key=reference.Guid+":"+reference.FileId;
                    if(!references.TryGetValue(key,out var entry)){if(references.Count>=512)throw new InvalidDataException("テクスチャ参照は512件までです。");entry=(reference,[]);references.Add(key,entry);}
                    if(entry.Uses.Count<32)entry.Uses.Add(mat.Name+" / "+slot);
                }
                var shader=PrefabAnalysis.Reference(text,"m_Shader");if(items.ContainsKey(shader.Guid))dependencies.Add(shader.Guid);
            }
            // One bounded batch per four distinct files; inspect headers without decoding pixels.
            var images=new Dictionary<string,CapacityTexture>(StringComparer.OrdinalIgnoreCase);
            foreach(var batch in references.Values.Select(r=>r.Ref.Guid).Where(items.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase).Chunk(4))
            {
                token.ThrowIfCancellationRequested();
                foreach(string guid in batch)dependencies.Add(guid);
                try
                {
                    var (data,meta)=reader.ReadAssetAndMetaSet(report.SourcePath,batch,maxFileBytes:64*1024*1024,maxTotalBytes:Math.Max(0,256L*1024*1024-imageTotal),maxMetaBytes:2*1024*1024,maxMetaTotalBytes:8L*1024*1024,cancellationToken:token);
                    foreach(string guid in batch)
                    {
                        var image=items[guid];if(!data.TryGetValue(guid,out var bytes))continue;imageTotal+=bytes.Length;
                        string import=TextDecoder.Decode(meta.GetValueOrDefault(guid)??[],false,out _);if(meta.TryGetValue(guid,out var metadata))files[guid+"/asset.meta"]=new(guid+"/asset.meta",image.Path+".meta",metadata.Length);
                        var (w,h)=ModelCapacity.Dimensions(bytes,image.Path);images[guid]=ModelCapacity.Estimate(guid,image.Path,"",w,h,import);
                    }
                }
                catch(Exception e)when(Failure(e)){notes.Add(Cut("画像・metaの取得を省略："+e.Message));}
            }
            foreach(var (key,entry) in references)
            {
                string uses=Cut(string.Join("\n",entry.Uses));
                if(images.TryGetValue(entry.Ref.Guid,out var texture)&&entry.Ref.FileId=="2800000")textures.Add(texture with{Key=key,Uses=uses});
                else
                {
                    bool exists=items.TryGetValue(entry.Ref.Guid,out var image);unresolved++;
                    textures.Add(new(key,image?.Path??("GUID:"+entry.Ref.Guid),uses,0,0,null,"未算出",exists?"取得不可・サブアセット・内蔵/特殊テクスチャは未対応":"パッケージ内に参照先がありません"));
                }
            }
        }
        catch(Exception e)when(Failure(e)){unresolved++;notes.Add(Cut("容量解析は一部のみ："+e.Message));}
        foreach(string guid in dependencies)FileItem(guid);
        // Meta is counted by its actual captured length, never guessed from the model file size.
        foreach(var batch in dependencies.Where(items.ContainsKey).Where(g=>!files.ContainsKey(g+"/asset.meta")).Chunk(64))
        {
            try
            {
                var metas=reader.ReadAssetSet(report.SourcePath,batch,metadata:true,maxFileBytes:2*1024*1024,maxTotalBytes:16L*1024*1024,cancellationToken:token);
                foreach(var (guid,bytes) in metas)files[guid+"/asset.meta"]=new(guid+"/asset.meta",items[guid].Path+".meta",bytes.Length);
            }
            catch(Exception e)when(Failure(e)){unresolved++;notes.Add(Cut("meta容量は一部未算出："+e.Message));}
        }
        if(model.Notes.Any(n=>n.Contains("参照")||n.Contains("省略")))notes.Add("プレビューの参照不足・省略項目が容量集計にも影響する場合があります。");
        if(files.Count>2048){unresolved+=files.Count-2048;notes.Add("依存ファイル一覧は2048件までの判明分です。超過分は未計上。");}
        token.ThrowIfCancellationRequested();var result=new ModelCapacity(ModelCapacity.BasicMeshBytes(model),textures.ToArray(),files.Values.Take(2048).ToArray(),Math.Min(unresolved,100000),notes.Distinct().Take(32).ToArray());result.Validate();return result;
    }
    public static ModelCapacity Local(LocalModelDocument document,ModelPreviewData model,CancellationToken token)
    {
        var textures=new List<CapacityTexture>();int unknown=0;
        foreach(var group in document.CapacityReferences(model).GroupBy(r=>r.Key,StringComparer.OrdinalIgnoreCase).Take(512))
        {
            token.ThrowIfCancellationRequested();var reference=group.First();string uses=Cut(string.Join("\n",group.Select(r=>r.Material).Distinct().Take(32)));
            if(reference.Bytes!=null)
            {
                var (w,h)=reference.Width>0?(reference.Width,reference.Height):ModelCapacity.Dimensions(reference.Bytes,reference.Path);
                textures.Add(ModelCapacity.Estimate(group.Key,reference.Path,uses,w,h,reference.Metadata));
            }
            else {unknown++;textures.Add(new(group.Key,reference.Path,uses,0,0,null,"未算出","参照先が未解決・未取得"));}
        }
        var files=document.Files.Select(f=>new CapacityFile(f.Key,f.Key,f.Value.LongLength)).Take(2048).ToArray();
        var result=new ModelCapacity(ModelCapacity.BasicMeshBytes(model),textures.ToArray(),files,unknown,[MeshNote,"単体モデルは取得済みモデル/MTL/主画像/metaの判明分。埋め込み画像は元モデル容量に含まれます。追加の画像スロット・Shader等は未収集。meta不明の画像はRGBA32・全MipMap・最大2048を仮定。"]);result.Validate();return result;
    }
}
