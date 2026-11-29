using System.IO;
using System.IO.Compression;
using System.Formats.Tar;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KuniWhatsThisAsset.App;
using KuniWhatsThisAsset.Core;

internal static class UsabilityChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static T Field<T>(object owner,string name)=>(T)owner.GetType().GetField(name,Flags)!.GetValue(owner)!;
    private static void Check(bool value,string message){if(!value)throw new Exception(message);}
    private static void Capture(FrameworkElement element,string name)
    {
        element.UpdateLayout();var bitmap=new RenderTargetBitmap((int)element.ActualWidth,(int)element.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(element);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create("artifacts/"+name+"-v0.15.0.png");encoder.Save(file);
    }
    private static bool DateShown(AboutWindow window,DateTimeOffset time) => ((TextBlock)window.FindName("LastUpdateCheck")).Text==time.ToLocalTime().ToString("yyMMdd",System.Globalization.CultureInfo.InvariantCulture) && ((Button)window.FindName("CheckUpdateButton")).ToolTip.ToString()!.Contains(time.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture));
    public static void Run(MainWindow main)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(main.Dispatcher));
        string directory=Path.GetFullPath("artifacts/usability-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        var now=new DateTimeOffset(2026,11,28,3,0,0,TimeSpan.Zero);var first=now;var store=new FileUpdateAttemptStore(Path.Combine(directory,"update-check.json"));store.TryReserve(first);int requests=0;bool fail=false;
        using var handler=new Handler(()=>{requests++;return new HttpResponseMessage(fail?HttpStatusCode.ServiceUnavailable:HttpStatusCode.OK){Content=new StringContent("[{\"type\":\"file\",\"name\":\"KuniWhatsThisAsset-v0.16.0-win-x64.zip\",\"download_url\":\"https://raw.githubusercontent.com/PeaceKunihiro/KuniWhatsThisAsset/master/Stable/KuniWhatsThisAsset-v0.16.0-win-x64.zip\"}]")};});using var client=new HttpClient(handler);
        var about=new AboutWindow(new(client,store,()=>now),new(0,15,0)){Owner=main};about.Show();FeatureChecks.Pump(Task.Delay(70));about.UpdateLayout();
        var date=(TextBlock)about.FindName("LastUpdateCheck");var button=(Button)about.FindName("CheckUpdateButton");double compactHeight=about.ActualHeight;
        Check(requests==0&&DateShown(about,first),"Stored/skipped timestamp missing");Check(about.ActualWidth<=440.1&&compactHeight<500,"About did not shrink");Capture(about,"about-compact");
        now=first.AddMinutes(1);button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));FeatureChecks.Pump(Task.Delay(80));about.UpdateLayout();Check(requests==1&&DateShown(about,now),"Manual timestamp missing");Check(about.ActualHeight>compactHeight&&about.ActualHeight<=about.MaxHeight+.1,"About update content not fitted");Capture(about,"about-update-compact");
        now=first.AddMinutes(2);fail=true;button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));FeatureChecks.Pump(Task.Delay(80));Check(DateShown(about,now),"Failed attempt timestamp missing");
        ((TextBlock)about.FindName("UpdateStatus")).Text=string.Join(' ',Enumerable.Repeat("長い更新エラーメッセージ",180));about.UpdateLayout();Check(about.ActualHeight<=about.MaxHeight+.1,"Long error exceeded work area");about.Close();
        var reopened=new AboutWindow(new(client,new FileUpdateAttemptStore(Path.Combine(directory,"update-check.json")),()=>now),new(0,15,0)){Owner=main};reopened.Show();FeatureChecks.Pump(Task.Delay(40));Check(DateShown(reopened,now)&&requests==2,"Reopened timestamp/daily guard failed");reopened.Close();
        Console.WriteLine("PASS About compact/dynamic sizing, long error bounds and persisted automatic/manual/failed timestamps");

        string profile=Path.Combine(directory,"profile"),path=Path.Combine(directory,"high.obj"),mtl=Path.Combine(directory,"mats.mtl");
        var obj=new StringBuilder("mtllib mats.mtl\nv 0 0 0\nv 1 0 0\nv 0 1 0\n");var materials=new StringBuilder();
        for(int i=0;i<10;i++){obj.Append($"usemtl m{i}\nf 1 2 3\n");materials.Append($"newmtl m{i}\nKd 1 0.5 0.5\n");}File.WriteAllText(path,obj.ToString());File.WriteAllText(mtl,materials.ToString());
        var modelWindow=new MainWindow(profile){Owner=main};modelWindow.Show();FeatureChecks.Pump(Task.Delay(30));
        Task Load(MainWindow window,Func<ModelStatistics,bool> confirm,bool cache=false)=>(Task)typeof(MainWindow).GetMethod("LoadLocalModelAsync",Flags)!.Invoke(window,[path,confirm,cache])!;
        int prompts=0;string approvalFile=Path.Combine(profile,"render-approvals.json");
        try
        {
            FeatureChecks.Pump(Load(modelWindow,_=>{prompts++;return false;}));Check(prompts==1&&!File.Exists(approvalFile),"Decline was remembered");
            FeatureChecks.Pump(Load(modelWindow,_=>{prompts++;return true;}));Check(prompts==2&&File.Exists(approvalFile),"Successful approval missing");
            var view=Field<ModelViewport>(modelWindow,"ModelView");Check(view.Visibility==Visibility.Visible,"High load render failed");
            var info=Field<TextBlock>(view,"info");Check(info.Inlines.OfType<Run>().Count(r=>r.Background is SolidColorBrush b&&b.Color==Color.FromRgb(255,242,168))==1,"Material value not highlighted separately");
            bool Never(ModelStatistics _)=>throw new Exception("Approved model prompted again");
            FeatureChecks.Pump(Load(modelWindow,Never));FeatureChecks.Pump(Load(modelWindow,Never,true));Check(Field<TextBlock>(modelWindow,"Status").Text.Contains("キャッシュ"),"Cache route not exercised");
            var fresh=new MainWindow(profile){Owner=main};fresh.Show();try{FeatureChecks.Pump(Load(fresh,Never));}finally{fresh.Close();}
            FeatureChecks.Pump(Load(modelWindow,Never));
            var stats=new ModelStatistics(3,100000,1,10,0,false);var photos=view.CaptureViews();view.ShowCached(new(stats,photos,[]),()=>{});
            typeof(MainWindow).GetMethod("SetModelPreviewNotes",Flags)!.Invoke(modelWindow,[new PackageItem("local",path,0,false,[],null),Array.Empty<string>(),stats]);
            Check(info.Inlines.OfType<Run>().Count(r=>r.Background is SolidColorBrush b&&b.Color==Color.FromRgb(255,242,168))==2,"Cached overload numbers not highlighted");
            var notice=Field<Expander>(modelWindow,"SecurityNotice");Check(notice.Visibility==Visibility.Visible&&!notice.IsExpanded,"Overload log auto-expanded");notice.IsExpanded=true;modelWindow.UpdateLayout();
            var grid=Field<DataGrid>(modelWindow,"FindingsGrid");Check(grid.Items.Count==2,"Structured overload log missing");FeatureChecks.Pump(Task.Delay(150));
            foreach(var item in grid.Items){grid.SelectedItem=item;grid.ScrollIntoView(item);grid.UpdateLayout();var row=(DataGridRow)grid.ItemContainerGenerator.ContainerFromItem(item);Check(((SolidColorBrush)row.Background).Color==Color.FromRgb(255,242,168),"Overload log not yellow");}
            Capture(modelWindow,"overload-highlight");
            typeof(MainWindow).GetMethod("DetachWarnings_Click",Flags)!.Invoke(modelWindow,[modelWindow,new RoutedEventArgs(Button.ClickEvent)]);var detached=Field<Window>(modelWindow,"warningWindow");detached.UpdateLayout();Check(((SolidColorBrush)((DataGridRow)grid.ItemContainerGenerator.ContainerFromItem(grid.Items[0])).Background).Color==Color.FromRgb(255,242,168),"Detached log lost yellow");detached.Close();
            File.AppendAllText(mtl,"\n# changed dependency\n");FeatureChecks.Pump(Load(modelWindow,_=>{prompts++;return false;}));FeatureChecks.Pump(Load(modelWindow,_=>{prompts++;return false;}));Check(prompts==4,"Changed dependency reused approval or decline persisted");
            FeatureChecks.Pump(Load(modelWindow,_=>true));File.WriteAllText(path+".meta","ModelImporter:\n  globalScale: 2\n");
            FeatureChecks.Pump(Load(modelWindow,_=>{prompts++;typeof(MainWindow).GetMethod("Cancel_Click",Flags)!.Invoke(modelWindow,[modelWindow,new RoutedEventArgs()]);return true;}));
            FeatureChecks.Pump(Load(modelWindow,_=>{prompts++;return false;}));Check(prompts==6,"Cancelled render remembered approval");
            string approvals=File.ReadAllText(approvalFile);File.WriteAllText(path,"invalid model");FeatureChecks.Pump(Load(modelWindow,_=>throw new Exception("Broken model prompted")));Check(File.ReadAllText(approvalFile)==approvals,"Failed load changed approval");

            string package=Path.Combine(directory,"high.unitypackage");
            void WritePackage(string mtlText)
            {
                typeof(MainWindow).GetMethod("StopModelPreview",Flags)!.Invoke(modelWindow,null);
                typeof(MainWindow).GetMethod("ClosePackageSession",Flags)!.Invoke(modelWindow,null);
                using var file=File.Create(package);using var zip=new GZipStream(file,CompressionLevel.Optimal);using var writer=new TarWriter(zip);
                void Add(string guid,string name,string data){using var bytes=new MemoryStream(Encoding.UTF8.GetBytes(data));writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile,guid+"/"+name){DataStream=bytes});}
                foreach(var (guid,name,data) in new[]{(new string('a',32),"Assets/high.obj",obj.ToString()),(new string('b',32),"Assets/mats.mtl",mtlText)}){Add(guid,"pathname",name);Add(guid,"asset",data);Add(guid,"asset.meta","fileFormatVersion: 2\nguid: "+guid+"\n");}
            }
            WritePackage(materials.ToString());var report=new PackageReader().Read(package);var modelItem=report.Items.Single(i=>i.Format==".obj");int packagePrompts=0;
            FeatureChecks.Pump((Task)typeof(MainWindow).GetMethod("LoadPackage",Flags)!.Invoke(modelWindow,[package])!);
            Task ShowPackage(Func<ModelStatistics,bool> confirm)=>(Task)typeof(MainWindow).GetMethod("ShowModelCoreAsync",Flags)!.Invoke(modelWindow,[modelItem,report,new ScanLimits(),confirm,false])!;
            FeatureChecks.Pump(ShowPackage(_=>{packagePrompts++;return false;}));FeatureChecks.Pump(ShowPackage(_=>{packagePrompts++;return true;}));Check(packagePrompts==2&&view.Visibility==Visibility.Visible,"Package approval flow failed");
            FeatureChecks.Pump(ShowPackage(Never));WritePackage(materials+"\n# package dependency changed\n");FeatureChecks.Pump(ShowPackage(_=>{packagePrompts++;return false;}));Check(packagePrompts==3,"Changed package reused approval");
        }
        finally{modelWindow.Close();}
        Console.WriteLine("PASS render approval across reload/cache/new window, changed dependencies/meta, decline/cancel/failure and yellow live/cached/detached diagnostics");
    }
    private sealed class Handler(Func<HttpResponseMessage> reply):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>Task.FromResult(reply());
    }
}
