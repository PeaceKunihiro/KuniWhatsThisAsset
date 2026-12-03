using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Imaging;
using System.IO;
using KuniWhatsThisAsset.Core;

namespace KuniWhatsThisAsset.App;
public sealed class ModelViewport : Grid
{
    private readonly Viewport3D viewport = new() { ClipToBounds = true, IsHitTestVisible = false };
    private readonly PerspectiveCamera camera = new() { FieldOfView = 45 };
    private readonly TextBlock info = new() { Margin = new Thickness(10, 10, 10, 46), VerticalAlignment = VerticalAlignment.Bottom, TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false, Background = new SolidColorBrush(Color.FromArgb(220, 238, 223, 203)) };
    private readonly ToggleButton infoToggle = new() { Content = "〼", IsChecked = true, Width = 30, Height = 30, FontSize = 20, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10), Background = new SolidColorBrush(Color.FromRgb(230, 198, 162)), Foreground = new SolidColorBrush(Color.FromRgb(56, 41, 30)) };
    private readonly Button measurementDetails = new() { Content = "寸法・Scale詳細…", Height = 30, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(48,10,10,10), Padding = new Thickness(8,0,8,0), Background = new SolidColorBrush(Color.FromRgb(230,198,162)) };
    private ModelMeasurement? measurement;
    private ModelCapacity? capacity;
    private Point last;
    private double yaw = .5, pitch = .15, distance = 4;
    private Vector3D pan;
    private Model3DGroup? scene;
    private readonly DockPanel gallery = new() { Visibility = Visibility.Collapsed };
    private readonly Image cachedPicture = new() { Stretch = Stretch.Uniform, Margin = new Thickness(12, 4, 12, 90) };
    private readonly Button reset;
    private BitmapSource[] pictures = [];
    private Action? reopen;
    public ModelViewport()
    {
        Background = new SolidColorBrush(Color.FromRgb(238, 223, 203));
        viewport.Camera = camera; Children.Add(viewport); Children.Add(info);
        reset = new Button { Content = "全体表示・正面復帰", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8), Padding = new Thickness(8, 3, 8, 3) };
        reset.Click += (_, _) => Reset(); Children.Add(reset);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8) };
        foreach (var (label, index) in new[] { ("正面", 0), ("側面", 1), ("平面", 2) })
        {
            var button = new Button { Content = label, Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(3) }; button.Click += (_, _) => { if (pictures.Length == 3) cachedPicture.Source = pictures[index]; }; controls.Children.Add(button);
        }
        var open = new Button { Content = "3D表示", Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(12, 3, 3, 3) }; open.Click += (_, _) => reopen?.Invoke(); controls.Children.Add(open);
        DockPanel.SetDock(controls, Dock.Top); gallery.Children.Add(controls); gallery.Children.Add(cachedPicture); Children.Insert(1, gallery);
        infoToggle.Checked += (_, _) => UpdateInfoVisibility(); infoToggle.Unchecked += (_, _) => UpdateInfoVisibility();
        info.SizeChanged += (_, _) => UpdateInfoInset();
        Children.Add(infoToggle); UpdateInfoVisibility();
        measurementDetails.Content="モデル詳細…";
        measurementDetails.Click += (_,_) => { new ModelMeasurementWindow(measurement,capacity){Owner=Window.GetWindow(this)}.ShowDialog(); };
        Children.Add(measurementDetails); UpdateInfoVisibility();
        MouseDown += (_, e) => { last = e.GetPosition(this); CaptureMouse(); e.Handled = true; };
        MouseUp += (_, e) => { ReleaseMouseCapture(); e.Handled = true; };
        MouseMove += (_, e) =>
        {
            if (!IsMouseCaptured) return;
            Point point = e.GetPosition(this); Vector delta = point - last; last = point;
            if (e.RightButton == MouseButtonState.Pressed || e.MiddleButton == MouseButtonState.Pressed || (Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            {
                Vector3D forward = camera.LookDirection; forward.Normalize();
                Vector3D right = Vector3D.CrossProduct(forward, camera.UpDirection); right.Normalize();
                Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
                pan += (-right * delta.X + up * delta.Y) * distance / Math.Max(ActualHeight, 100);
            }
            else { yaw -= delta.X * .01; pitch = Math.Clamp(pitch + delta.Y * .01, -1.45, 1.45); }
            UpdateCamera(); e.Handled = true;
        };
        MouseWheel += (_, e) => { distance = Math.Clamp(distance * Math.Exp(-e.Delta / 1000d), .05, 100); UpdateCamera(); e.Handled = true; };
        SizeChanged += (_, _) => UpdateCamera();
    }
    private void UpdateInfoVisibility()
    {
        bool shown = infoToggle.IsChecked == true;
        info.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        measurementDetails.Visibility = shown && (measurement != null||capacity!=null) ? Visibility.Visible : Visibility.Collapsed;
        infoToggle.ToolTip = shown ? "プレビュー情報を隠す" : "プレビュー情報を表示";
        System.Windows.Automation.AutomationProperties.SetName(infoToggle, infoToggle.ToolTip.ToString());
        UpdateInfoInset();
    }
    private void UpdateInfoInset() => cachedPicture.Margin = new Thickness(12, 4, 12, info.Visibility == Visibility.Visible ? Math.Max(90, info.ActualHeight + 54) : 12);
    public void ClearModel() { viewport.Children.Clear(); scene = null; measurement=null;capacity=null; measurementDetails.Visibility=Visibility.Collapsed; info.Text = ""; cachedPicture.Source = null; pictures = []; reopen = null; gallery.Visibility = Visibility.Collapsed; viewport.Visibility = reset.Visibility = Visibility.Visible; }
    public void ShowCached(CachedRender cached, Action renderAgain)
    {
        ClearModel();
        pictures = cached.Pictures.Select(p => ImagePreviewDecoder.Decode(p, "cache.png")).ToArray(); cachedPicture.Source = pictures[0]; reopen = renderAgain;
        viewport.Visibility = reset.Visibility = Visibility.Collapsed; gallery.Visibility = Visibility.Visible;
        info.Inlines.Clear();info.Inlines.Add(new Run("レンダリングキャッシュ · "));AddLoadNumber(cached.Statistics.TriangleCount,cached.Statistics.TriangleCount>=ModelRenderPolicy.PolygonThreshold);info.Inlines.Add(new Run("ポリゴン（三角形） / 依存Material "));AddLoadNumber(cached.Statistics.MaterialCount,cached.Statistics.MaterialCount>=ModelRenderPolicy.MaterialThreshold);info.Inlines.Add(new Run("\n正面 / 側面 / 平面の透過写真。「3D表示」で再解析・描画します。"));
        capacity=cached.Capacity;measurement=cached.Measurement;AppendMeasurement();
    }
    public byte[][] CaptureViews()
    {
        if (scene == null) throw new InvalidOperationException("描画済みモデルがありません。");
        var output = new List<byte[]>();
        foreach (var (position, up) in new[] { (new Point3D(0, 0, 4), new Vector3D(0, 1, 0)), (new Point3D(4, 0, 0), new Vector3D(0, 1, 0)), (new Point3D(0, 4, 0), new Vector3D(0, 0, -1)) })
        {
            var view = new Viewport3D { Width = 1024, Height = 1024, ClipToBounds = true, Camera = new OrthographicCamera(position, new Vector3D(-position.X, -position.Y, -position.Z), up, 2.3) { NearPlaneDistance = .1, FarPlaneDistance = 100 } };
            view.Children.Add(new ModelVisual3D { Content = scene }); view.Measure(new Size(1024, 1024)); view.Arrange(new Rect(0, 0, 1024, 1024)); view.UpdateLayout();
            var image = new RenderTargetBitmap(1024, 1024, 96, 96, PixelFormats.Pbgra32); image.Render(view);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var stream = new MemoryStream(); encoder.Save(stream); output.Add(stream.ToArray());
            view.Children.Clear();
        }
        return output.ToArray();
    }
    public void SetModel(ModelPreviewData model, IReadOnlyDictionary<string, Material>? materials = null)
    {
        model.Validate();
        ClearModel();
        var content = new Model3DGroup();
        var bounds = Rect3D.Empty;
        foreach (var mesh in model.Meshes)
            for (int i = 0; i < mesh.Positions.Length; i += 3) bounds.Union(new Point3D(mesh.Positions[i], mesh.Positions[i + 1], mesh.Positions[i + 2]));
        double scale = Math.Max(bounds.SizeX, Math.Max(bounds.SizeY, bounds.SizeZ));
        if (scale <= 1e-12) scale = 1;
        var center = new Point3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
        foreach (var mesh in model.Meshes)
        {
            var points = new Point3DCollection(mesh.Positions.Length / 3);
            var normals = new Vector3DCollection(mesh.Normals.Length / 3);
            for (int i = 0; i < mesh.Positions.Length; i += 3)
            {
                points.Add(new((mesh.Positions[i] - center.X) / scale * 2, (mesh.Positions[i + 1] - center.Y) / scale * 2, (mesh.Positions[i + 2] - center.Z) / scale * 2));
                normals.Add(new(mesh.Normals[i], mesh.Normals[i + 1], mesh.Normals[i + 2]));
            }
            var geometry = new MeshGeometry3D { Positions = points, Normals = normals, TriangleIndices = new Int32Collection(mesh.Indices) };
            if (mesh.UV != null) for (int i = 0; i < mesh.UV.Length; i += 2) geometry.TextureCoordinates.Add(new Point(mesh.UV[i], mesh.UV[i + 1]));
            geometry.Freeze();
            Material material = materials != null && materials.TryGetValue(mesh.MaterialName, out var mapped) ? mapped : new DiffuseMaterial(new SolidColorBrush(Color.FromScRgb(1, mesh.Color[0], mesh.Color[1], mesh.Color[2]))); material.Freeze();
            var shape = new GeometryModel3D(geometry, material) { BackMaterial = material }; shape.Freeze(); content.Children.Add(shape);
        }
        content.Children.Add(new AmbientLight(Color.FromRgb(190, 190, 190)));
        content.Children.Add(new DirectionalLight(Color.FromRgb(45, 45, 45), new Vector3D(-1, -2, -3)));
        content.Freeze(); scene = content; viewport.Children.Add(new ModelVisual3D { Content = content });
        var s = model.Statistics;
        info.Inlines.Clear();info.Inlines.Add(new Run($"頂点 {s.VertexCount:N0} / ポリゴン（三角形） "));AddLoadNumber(s.TriangleCount,s.TriangleCount>=ModelRenderPolicy.PolygonThreshold);
        info.Inlines.Add(new Run($"\nMesh {s.MeshCount:N0} / 依存Material "));AddLoadNumber(s.MaterialCount,s.MaterialCount>=ModelRenderPolicy.MaterialThreshold);
        info.Inlines.Add(new Run($" / Bone {s.BoneCount:N0} / Skin {(s.HasSkinning ? "あり" : "なし")}\n左ドラッグ: 回転 · 右/中ドラッグ: 移動 · ホイール: ズーム"));
        capacity=model.Capacity;measurement=ModelMeasurements.Calculate(model);AppendMeasurement();
        Reset();
    }
    private void AppendMeasurement()
    {
        AppendCapacity();
        info.Inlines.Add(new Run(measurement==null?"\n推測寸法・Scale：未取得（3D表示で再解析）":"\n推測寸法："+ModelMeasurements.Size(measurement.Bounds)+"\nScale（ローカル）："+ModelMeasurements.ScaleSummary(measurement)));
        UpdateInfoVisibility();
    }
    public void SetCapacity(ModelCapacity value) { value.Validate();capacity=value;AppendCapacity();UpdateInfoVisibility(); }
    private void AppendCapacity()
    {
        if(capacity!=null)info.Inlines.Add(new Run($"\n容量目安（判明分）：テクスチャ {(!capacity.HasTextureEstimate?"未算出":ModelCapacity.Size(capacity.TextureBytes))} / メッシュ {ModelCapacity.Size(capacity.MeshBytes)} / 依存ファイル {ModelCapacity.Size(capacity.FileBytes)}。詳細で条件を確認。"));
    }
    private void AddLoadNumber(long value,bool high)
    {
        var run=new Run(value.ToString("N0"));
        if(high){run.Background=new SolidColorBrush(Color.FromRgb(255,242,168));run.Foreground=new SolidColorBrush(Color.FromRgb(56,41,30));run.FontWeight=FontWeights.SemiBold;}
        info.Inlines.Add(run);
    }
    private void Reset() { yaw = 0; pitch = 0; pan = new(); distance = 3.1; UpdateCamera(); }
    private void UpdateCamera()
    {
        double aspect = Math.Max(.1, ActualWidth / Math.Max(1, ActualHeight));
        double fitDistance = distance * Math.Max(1, aspect);
        var direction = new Vector3D(Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), Math.Cos(yaw) * Math.Cos(pitch));
        camera.Position = new Point3D(pan.X + direction.X * fitDistance, pan.Y + direction.Y * fitDistance, pan.Z + direction.Z * fitDistance);
        camera.LookDirection = -direction; camera.UpDirection = new(0, 1, 0);
        camera.NearPlaneDistance = .001; camera.FarPlaneDistance = 10000;
    }
}
