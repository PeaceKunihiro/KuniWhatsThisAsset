using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KuniWhatsThisAsset.App;
using KuniWhatsThisAsset.Core;
internal static class CapacityChecks
{
    public static void Run(MainWindow main)
    {
        void Check(bool value,string why){if(!value)throw new Exception(why);}
        string source=new('a',32),mat=new('b',32),tex=new('c',32),missing=new('d',32);string file=Path.GetFullPath("artifacts/test-packages/capacity.unitypackage");
        var pixels=new byte[4*4*4];Array.Fill(pixels,(byte)255);var bitmap=BitmapSource.Create(4,4,96,96,PixelFormats.Bgra32,null,pixels,16);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var png=new MemoryStream();encoder.Save(png);
        using(var stream=File.Create(file))using(var zip=new GZipStream(stream,CompressionLevel.Fastest))using(var tar=new TarWriter(zip))
        {
            void Add(string guid,string path,byte[] data,string meta="fileFormatVersion: 2\n"){foreach(var (member,bytes) in new[]{("pathname",Encoding.UTF8.GetBytes(path)),("asset",data),("asset.meta",Encoding.UTF8.GetBytes(meta))}){using var b=new MemoryStream(bytes);tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile,guid+"/"+member){DataStream=b});}}
            Add(source,"Assets/model.obj",Encoding.UTF8.GetBytes("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n"));
            string Slot(string name,string guid)=>$"    - {name}:\n        m_Texture: {{fileID: 2800000, guid: {guid}, type: 3}}\n";
            Add(mat,"Assets/main.mat",Encoding.UTF8.GetBytes("Material:\n  m_SavedProperties:\n    m_TexEnvs:\n"+Slot("_MainTex",tex)+Slot("_BumpMap",tex)+Slot("_EmissionMap",missing)+"    m_Floats: []\n"));
            Add(tex,"Assets/texture.png",png.ToArray(),"TextureImporter:\n  mipmaps:\n    enableMipMap: 1\n  maxTextureSize: 2048\n");
        }
        var reader=new PackageReader();var report=reader.Read(file);var item=report.Items.Single(i=>i.Guid==source);var mesh=new PreviewMesh([0,0,0,1,0,0,0,1,0],[0,0,1,0,0,1,0,0,1],[0,1,2],[1,1,1,1],MaterialName:"m");var model=new ModelPreviewData(new(3,1,1,1,0,false),[mesh],[]);
        string mapping=$"ModelImporter:\n  externalObjects:\n  - first:\n      name: m\n    second: {{fileID: 2100000, guid: {mat}, type: 2}}\n";
        var capacity=ModelCapacityReader.Package(reader,report,item,mapping,model,[source],default);
        Check(capacity.Textures.Length==2&&capacity.UnknownTextures==1&&capacity.UnresolvedReferences==1,"Texture refs missing/dedup failed");Check(capacity.TextureBytes==84&&capacity.Textures.Single(t=>t.Bytes!=null).Uses.Contains("_BumpMap"),"Non-main texture omitted");Check(capacity.Files.Length==6&&capacity.Files.Select(f=>f.Key).Distinct().Count()==6,"Dependency size duplicate/meta omission");
        string corrupt=Path.GetFullPath("artifacts/test-packages/capacity-invalid.unitypackage");File.WriteAllText(corrupt,"not gzip");var partial=ModelCapacityReader.Package(reader,report with{SourcePath=corrupt},item,mapping,model,[source],default);Check(partial.UnresolvedReferences>0&&!partial.HasTextureEstimate,"Capacity failure escaped instead of remaining uncalculated");
        var view=(ModelViewport)typeof(MainWindow).GetField("ModelView",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(main)!;view.SetModel(model with{Capacity=capacity});
        var toggle=(ToggleButton)typeof(ModelViewport).GetField("infoToggle",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(view)!;toggle.IsChecked=false;Check(((Button)typeof(ModelViewport).GetField("measurementDetails",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(view)!).Visibility==Visibility.Collapsed,"Hide ignored capacity details");toggle.IsChecked=true;
        var window=new ModelMeasurementWindow(ModelMeasurements.Calculate(model),capacity){Owner=main};window.Show();var tabs=((DockPanel)window.Content).Children.OfType<TabControl>().Single();tabs.SelectedIndex=1;window.UpdateLayout();FeatureChecks.Pump(Task.Delay(80));
        var image=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);image.Render(window);var outPng=new PngBitmapEncoder();outPng.Frames.Add(BitmapFrame.Create(image));using(var output=File.Create("artifacts/model-capacity-v0.16.0.png"))outPng.Save(output);window.Close();
        var old=new ModelMeasurementWindow(ModelMeasurements.Calculate(model),null){Owner=main};old.Show();((DockPanel)old.Content).Children.OfType<TabControl>().Single().SelectedIndex=1;old.UpdateLayout();old.Close();
        Console.WriteLine("PASS capacity all slots/shared image/missing reference/meta sizes, details UI and hide/show with legacy fallback");
    }
}
