using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using KuniWhatsThisAsset.App;
using KuniWhatsThisAsset.Core;

internal static class KorrySwitchChecks
{
    public static void Run(MainWindow main)
    {
        void Check(bool value,string why){if(!value)throw new Exception(why);}
        var reply=new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);int requests=0;
        using var handler=new DelayedHandler(reply,()=>requests++);using var client=new HttpClient(handler);
        var now=new DateTimeOffset(2026,11,28,3,4,5,TimeSpan.Zero);var about=new AboutWindow(new(client,new NeverAutoStore(),()=>now),new(0,15,2)){Owner=main};about.Show();FeatureChecks.Pump(Task.Delay(60));about.UpdateLayout();
        var button=(Button)about.FindName("CheckUpdateButton");var version=(TextBlock)about.FindName("CurrentVersion");var date=(TextBlock)about.FindName("LastUpdateCheck");var caption=(TextBlock)about.FindName("UpdateSwitchCaption");
        button.ApplyTemplate();var icon=(Image)button.Template.FindName("SwitchIcon",button);var frame=(Border)button.Template.FindName("SwitchFrame",button);
        void Unfiltered()
        {
            Check(icon.Source!=null&&icon.Stretch==Stretch.Uniform,"Original aspect-ratio background missing");
            for(DependencyObject? node=icon;node!=null;node=VisualTreeHelper.GetParent(node)){if(node is UIElement element)Check(element.Opacity==1&&element.Effect==null&&element.OpacityMask==null,"Background was dimmed/masked/effected");if(node==button)break;}
        }
        void Capture(string state)
        {
            about.UpdateLayout();var image=new System.Windows.Media.Imaging.RenderTargetBitmap((int)about.ActualWidth,(int)about.ActualHeight,96,96,PixelFormats.Pbgra32);image.Render(about);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));using var file=System.IO.File.Create("artifacts/korry-"+state+"-v0.15.2.png");png.Save(file);
        }
        Check(requests==0&&version.Text=="v0.15.2"&&date.Text=="------","Switch version/unknown-date format wrong");Check(button.ActualWidth==180&&button.ActualHeight==228&&about.ActualHeight<500,"Switch/dialog oversized");Check(AutomationProperties.GetName(button).Contains("未確認"),"Accessible unknown state missing");Unfiltered();Capture("unknown");
        var iconTop=icon.TransformToAncestor(button).Transform(new Point());var versionTop=version.TransformToAncestor(button).Transform(new Point());var dateTop=date.TransformToAncestor(button).Transform(new Point());Check(versionTop.Y+version.ActualHeight<=iconTop.Y&&dateTop.Y>=iconTop.Y+icon.ActualHeight,"Text obstructs icon");
        System.Windows.Input.Keyboard.Focus(button);FeatureChecks.Pump(Task.Delay(30));Check(button.IsKeyboardFocused&&((SolidColorBrush)frame.BorderBrush).Color==Color.FromRgb(129,113,176),"Keyboard focus indication missing");
        var peer=new ButtonAutomationPeer(button);((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();FeatureChecks.Pump(Task.Delay(50));
        Check(requests==1&&!button.IsEnabled&&caption.Text=="確認中…","Momentary switch did not start guarded check");Check(((SolidColorBrush)frame.BorderBrush).Color==Color.FromRgb(71,119,165),"Busy border missing");Unfiltered();Capture("busy");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));FeatureChecks.Pump(Task.Delay(20));Check(requests==1,"Busy switch sent duplicate request");
        reply.SetResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("[]")});FeatureChecks.Pump(Task.Delay(100));about.UpdateLayout();
        Check(button.IsEnabled&&caption.Text=="更新確認"&&date.Text==now.ToLocalTime().ToString("yyMMdd",System.Globalization.CultureInfo.InvariantCulture),"Switch did not return after check");Check(button.ToolTip.ToString()!.Contains(now.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture)),"Full timestamp tooltip missing");Check(AutomationProperties.GetName(button).Contains("v0.15.2"),"Accessible version missing");Unfiltered();Capture("checked");
        var escape=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,PresentationSource.FromVisual(about),0,System.Windows.Input.Key.Escape){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent};about.RaiseEvent(escape);Check(escape.Handled&&!about.IsVisible,"Escape did not close simplified dialog");
        Console.WriteLine("PASS unobstructed Korry bands and Escape dismissal, unfiltered normal/busy image, keyboard focus, invoke, duplicate guard and timestamp tooltip");
    }
    private sealed class NeverAutoStore:IUpdateAttemptStore{public bool TryReserve(DateTimeOffset now)=>false;}
    private sealed class DelayedHandler(TaskCompletionSource<HttpResponseMessage> completion,Action request):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken token){request();return completion.Task.WaitAsync(token);}
    }
}
