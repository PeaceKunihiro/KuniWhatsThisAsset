using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using KuniWhatsThisAsset.Core;

namespace KuniWhatsThisAsset.App;
public sealed class ModelCapacityPanel : DockPanel
{
    private sealed record TextureRow(string Image,string Uses,string Dimensions,string Size,string Basis,string Issue);
    private sealed record FileRow(string Path,string Size);
    public ModelCapacityPanel(ModelCapacity? capacity)
    {
        Margin=new Thickness(12);
        if(capacity==null){Children.Add(new TextBlock{Text="容量目安は未解析です。3D表示で再解析すると確認できます。旧キャッシュの未記録項目は0容量として扱いません。",TextWrapping=TextWrapping.Wrap});return;}
        capacity.Validate();
        var heading=new StackPanel{Margin=new Thickness(0,0,0,10)};SetDock(heading,Dock.Top);Children.Add(heading);
        string texture=!capacity.HasTextureEstimate?"未算出":ModelCapacity.Size(capacity.TextureBytes)+"（判明分）";
        foreach(string line in new[]{"テクスチャメモリ概算："+texture,"メッシュ基本データ量："+ModelCapacity.Size(capacity.MeshBytes),"依存ファイル実容量："+ModelCapacity.Size(capacity.FileBytes)+"（判明分）"})heading.Children.Add(new TextBlock{Text=line,FontSize=17,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,3)});
        heading.Children.Add(new TextBlock{Text=$"参照テクスチャ {capacity.Textures.Length} 件 / 未算出 {capacity.UnknownTextures} 件 / 未解決・取得制限等 {capacity.UnresolvedReferences} 件",TextWrapping=TextWrapping.Wrap});
        heading.Children.Add(new TextBlock{Text=ModelCapacity.Disclaimer,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0)});
        var tabs=new TabControl();Children.Add(tabs);
        var textures=Grid(capacity.Textures.Select(t=>new TextureRow(t.Path,t.Uses.Replace("\n"," / "),t.Width>0?$"{t.Width} × {t.Height}":"不明",t.Bytes is {} bytes?ModelCapacity.Size(bytes):"未算出",t.Basis,t.Issue)),[("画像","Image",240),("用途・参照材質","Uses",240),("元解像度","Dimensions",115),("概算","Size",110),("算出条件","Basis",450),("未算出理由","Issue",300)]);
        tabs.Items.Add(new TabItem{Header="テクスチャ",Content=textures});
        tabs.Items.Add(new TabItem{Header="依存ファイル",Content=Grid(capacity.Files.Select(f=>new FileRow(f.Path,$"{ModelCapacity.Size(f.Bytes)} / {f.Bytes:N0} B")),[("取得ファイル","Path",680),("実容量","Size",200)])});
        var conditions=new StackPanel();foreach(string note in capacity.Notes)conditions.Children.Add(new TextBlock{Text=note,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8)});
        tabs.Items.Add(new TabItem{Header="算出条件・未計上",Content=new ScrollViewer{Content=conditions,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
    }
    private static DataGrid Grid<T>(IEnumerable<T> items,(string Title,string Property,int Width)[] columns)
    {
        var grid=new DataGrid{ItemsSource=items.ToArray(),AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,EnableRowVirtualization=true,EnableColumnVirtualization=true};
        foreach(var c in columns)
        {
            var text=new Style(typeof(TextBlock));text.Setters.Add(new Setter(ToolTipProperty,new Binding(c.Property)));
            grid.Columns.Add(new DataGridTextColumn{Header=c.Title,Binding=new Binding(c.Property),Width=c.Width,ElementStyle=text});
        }
        return grid;
    }
}
