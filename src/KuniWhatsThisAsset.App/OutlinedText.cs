using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace KuniWhatsThisAsset.App;
// Outline only the glyphs; never darken or mask the switch's background image.
public sealed class OutlinedText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty=DependencyProperty.Register(nameof(Text),typeof(string),typeof(OutlinedText),new FrameworkPropertyMetadata("",FrameworkPropertyMetadataOptions.AffectsMeasure|FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FontSizeProperty=DependencyProperty.Register(nameof(FontSize),typeof(double),typeof(OutlinedText),new FrameworkPropertyMetadata(24d,FrameworkPropertyMetadataOptions.AffectsMeasure|FrameworkPropertyMetadataOptions.AffectsRender));
    public string Text {get=>(string)GetValue(TextProperty);set=>SetValue(TextProperty,value);}
    public double FontSize {get=>(double)GetValue(FontSizeProperty);set=>SetValue(FontSizeProperty,value);}
    private FormattedText Format()=>new(Text??"",CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal),FontSize,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
    protected override Size MeasureOverride(Size availableSize)
    {
        var text=Format();return new Size(text.WidthIncludingTrailingWhitespace+6,text.Height+6);
    }
    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);if(string.IsNullOrEmpty(Text))return;
        var geometry=Format().BuildGeometry(new Point());var bounds=geometry.Bounds;
        context.PushTransform(new TranslateTransform((RenderSize.Width-bounds.Width)/2-bounds.X,(RenderSize.Height-bounds.Height)/2-bounds.Y));
        context.DrawGeometry(Brushes.White,new Pen(Brushes.Black,2.5){LineJoin=PenLineJoin.Round},geometry);context.Pop();
    }
}
