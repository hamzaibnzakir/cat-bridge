using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DynamicIsland.Taskbar;

/// <summary>
/// Cat Bridge's own taskbar: a floating, frosted glass dock at the bottom of the screen, in place of the Windows
/// taskbar. Start, search, your pinned and open apps (with live previews), quick settings, notifications and the
/// clock. It reserves its space like a taskbar, so maximised windows stop above it, and hides for full-screen apps.
/// </summary>
public sealed class GlassDock : Window
{
    const double BarH = 56, Gap = 8, Cell = 46, Radius = 18, Shadow = 14;

    readonly IslandWindow _island;
    readonly AppSettings _s;
    readonly StackPanel _apps = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _time = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right };
    readonly TextBlock _date = new() { FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), HorizontalAlignment = HorizontalAlignment.Right };
    readonly Border _plate;
    readonly Grid _glassLayer = new() { IsHitTestVisible = false };
    readonly Canvas _frost = new() { IsHitTestVisible = false, ClipToBounds = true };
    readonly Image _wall = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    string _wallPath = "";
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Dictionary<string, (Grid cell, Border dot)> _cells = new();
    PreviewWindow? _preview;
    IntPtr _hwnd;
    uint _abMsg;
    bool _appbar;
    string _layoutKey = "";

    static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public GlassDock(IslandWindow island, AppSettings s)
    {
        _island = island; _s = s;
        Title = "Cat Bridge dock";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        // a see-through window drawn by us: its glass is the wallpaper behind it, frosted, so it looks the same
        // whatever Windows' own transparency settings are (and stays frosted when the dock isn't active)
        AllowsTransparency = true;
        Height = BarH + Shadow * 2;
        SizeToContent = SizeToContent.Width;
        Background = Brushes.Transparent;
        UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

        var row = new DockPanel { LastChildFill = true, Margin = new Thickness(8, 0, 12, 0) };

        // left: Start and search
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Tool(StartLogo(), "Start", WindowList.Start));
        left.Children.Add(Tool(Glyph(""), "Search", WindowList.Search));
        left.Children.Add(Tool(Glyph(""), "Task view", WindowList.TaskView));
        left.Children.Add(Divider());
        DockPanel.SetDock(left, Dock.Left);
        row.Children.Add(left);

        // right: tray, quick settings, notifications, clock
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(Divider());
        right.Children.Add(Tool(Glyph("", 12), "Show tray icons", () => TaskbarHider.Peek(10)));
        var quick = new StackPanel { Orientation = Orientation.Horizontal };
        quick.Children.Add(Glyph("", 14));
        { var g2 = Glyph("", 14); g2.Margin = new Thickness(9, 0, 0, 0); quick.Children.Add(g2); }
        { var g2 = Glyph("", 14); g2.Margin = new Thickness(9, 0, 0, 0); quick.Children.Add(g2); }
        right.Children.Add(Tool(quick, "Wi-Fi, sound and battery", WindowList.QuickSettings, wide: true));
        var clock = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 2, 0) };
        clock.Children.Add(_time);
        clock.Children.Add(_date);
        right.Children.Add(Tool(clock, "Notifications and calendar", WindowList.NotificationCenter, wide: true));
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);

        row.Children.Add(_apps);

        // layers, bottom to top: frosted wallpaper, a dark tint, light pooling at the top, the rim, the content
        _frost.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 38, KernelType = System.Windows.Media.Effects.KernelType.Gaussian, RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality };
        _frost.Children.Add(_wall);
        _glassLayer.Children.Add(_frost);
        _glassLayer.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x70, 0x10, 0x10, 0x16)) });
        _glassLayer.Children.Add(new Border { Background = Glass.Pane(0x22, 0x04) });
        var inner = new Grid();
        inner.Children.Add(_glassLayer);
        inner.Children.Add(row);
        _plate = new Border
        {
            Child = inner, CornerRadius = new CornerRadius(Radius), BorderThickness = new Thickness(1), BorderBrush = Glass.Rim(0x80),
            Margin = new Thickness(Shadow), Height = BarH,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = 0.45, Color = Colors.Black },
        };
        inner.SizeChanged += (_, _) => inner.Clip = new RectangleGeometry(new Rect(0, 0, inner.ActualWidth, inner.ActualHeight), Radius - 1, Radius - 1);
        Content = _plate;

        int ticks = 0;
        _tick.Tick += (_, _) => { Clock(); Indicators(); if (++ticks % 5 == 0) Frost(); };
        Clock();

        SourceInitialized += (_, _) => Setup();
        Loaded += (_, _) => { Rebuild(); Place(); _tick.Start(); };
        SizeChanged += (_, _) => { Place(); Frost(); };
        Closed += (_, _) =>
        {
            _tick.Stop();
            _island.WindowsChanged -= OnWindows;
            AppCatalog.PinsChanged -= OnPins;
            RemoveAppBar();
            _preview?.Close();
        };
        _island.WindowsChanged += OnWindows;
        AppCatalog.PinsChanged += OnPins;
    }

    void OnWindows() => Dispatcher.InvokeAsync(Rebuild);
    void OnPins() => Dispatcher.InvokeAsync(() => { _layoutKey = ""; Rebuild(); });

    // ───────── window setup ─────────

    void Setup()
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        var ex = (long)W.GetWindowLongPtr(_hwnd, W.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_hwnd, W.GWL_EXSTYLE, new IntPtr(ex | W.WS_EX_TOOLWINDOW | W.WS_EX_NOACTIVATE));
        HwndSource.FromHwnd(_hwnd)?.AddHook(Hook);
        AddAppBar();
    }

    /// The frosted part of the glass: the desktop wallpaper exactly as it sits behind the dock, blurred.
    void Frost()
    {
        try
        {
            var path = CurrentWallpaper();
            if (path != _wallPath)
            {
                _wallPath = path;
                _wall.Source = null;
                if (path.Length > 0 && System.IO.File.Exists(path))
                {
                    var img = new System.Windows.Media.Imaging.BitmapImage();
                    img.BeginInit();
                    img.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    img.UriSource = new Uri(path);
                    img.DecodePixelWidth = 1920;
                    img.EndInit();
                    img.Freeze();
                    _wall.Source = img;
                }
            }
            if (_wall.Source is not System.Windows.Media.Imaging.BitmapSource bmp) { _frost.Visibility = Visibility.Collapsed; return; }
            _frost.Visibility = Visibility.Visible;
            // "Fill": scaled to cover the screen, centred
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            double scale = Math.Max(sw / bmp.Width, sh / bmp.Height);
            double dw = bmp.Width * scale, dh = bmp.Height * scale;
            double ox = (sw - dw) / 2, oy = (sh - dh) / 2;
            _wall.Width = dw; _wall.Height = dh;
            Canvas.SetLeft(_wall, ox - (Left + Shadow + 1));
            Canvas.SetTop(_wall, oy - (Top + Shadow + 1));
        }
        catch (Exception ex) { App.Log(ex); _frost.Visibility = Visibility.Collapsed; }
    }

    static string CurrentWallpaper()
    {
        var sb = new System.Text.StringBuilder(1024);
        return SystemParametersInfo(0x0073, (uint)sb.Capacity, sb, 0) ? sb.ToString() : "";
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint action, uint param, System.Text.StringBuilder vParam, uint winIni);

    /// Bottom centre of the main screen, floating a little above the edge.
    void Place()
    {
        double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
        double w = Math.Min(ActualWidth > 0 ? ActualWidth : 600, sw - 24 + Shadow * 2);
        if (ActualWidth > sw - 24 + Shadow * 2) Width = sw - 24 + Shadow * 2;
        Left = Math.Round((sw - w) / 2);
        Top = Math.Round(sh - BarH - Gap - Shadow);
        Frost();
    }

    // ───────── reserve space like a taskbar (AppBar) ─────────

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
    [StructLayout(LayoutKind.Sequential)] struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }
    [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
    const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3, ABE_BOTTOM = 3, ABN_POSCHANGED = 1, ABN_FULLSCREENAPP = 2;

    void AddAppBar()
    {
        try
        {
            _abMsg = W.RegisterWindowMessage("CatBridgeDockAppBar");
            var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = _hwnd, uCallbackMessage = _abMsg };
            SHAppBarMessage(ABM_NEW, ref d);
            _appbar = true;
            Reserve();
        }
        catch (Exception ex) { App.Log(ex); }
    }

    void Reserve()
    {
        if (!_appbar) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        int sw = (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpi.DpiScaleX), sh = (int)Math.Round(SystemParameters.PrimaryScreenHeight * dpi.DpiScaleY);
        int h = (int)Math.Ceiling((BarH + Gap * 2) * dpi.DpiScaleY);
        var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = _hwnd, uEdge = ABE_BOTTOM, rc = new RECT { l = 0, r = sw, t = sh - h, b = sh } };
        SHAppBarMessage(ABM_QUERYPOS, ref d);
        d.rc.t = d.rc.b - h;
        SHAppBarMessage(ABM_SETPOS, ref d);
    }

    void RemoveAppBar()
    {
        if (!_appbar) return;
        _appbar = false;
        var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = _hwnd };
        SHAppBarMessage(ABM_REMOVE, ref d);
    }

    IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (_abMsg != 0 && msg == (int)_abMsg)
        {
            switch ((uint)w.ToInt64())
            {
                case ABN_POSCHANGED: Reserve(); break;
                case ABN_FULLSCREENAPP: Visibility = l != IntPtr.Zero ? Visibility.Hidden : Visibility.Visible; break;
            }
        }
        return IntPtr.Zero;
    }

    // ───────── apps ─────────

    /// Pinned apps first (in your order), then everything else that's open.
    List<(string id, string name, string icon, string launch, List<AppWindow> wins)> Groups()
    {
        var open = _island.OpenWindows;
        var res = new List<(string, string, string, string, List<AppWindow>)>();
        foreach (var p in AppCatalog.Pinned)
            res.Add((p.Id, p.Name, p.IconPath, p.Launch, open.Where(o => o.AppId == p.Id).ToList()));
        foreach (var g in open.Where(o => !AppCatalog.IsPinned(o.AppId)).GroupBy(o => o.AppId))
        {
            var first = g.First();
            res.Add((g.Key, first.AppName, first.IconPath, first.Launch, g.ToList()));
        }
        return res;
    }

    void Rebuild()
    {
        var groups = Groups();
        var key = string.Join("|", groups.Select(g => g.id));
        if (key == _layoutKey) { Indicators(); return; }
        _layoutKey = key;
        _apps.Children.Clear();
        _cells.Clear();
        foreach (var g in groups)
        {
            var id = g.id;
            var img = new Image { Source = ShellIcons.Get(g.icon, 48), Width = 30, Height = 30, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var dot = new Border { Height = 3, Width = 5, CornerRadius = new CornerRadius(1.5), Background = Brushes.White, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 3), Opacity = 0 };
            var face = new Border { Width = Cell - 6, Height = Cell - 6, CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Child = img };
            var cell = new Grid { Width = Cell, Height = BarH, Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = g.name };
            cell.Children.Add(face);
            cell.Children.Add(dot);
            var scale = new ScaleTransform(1, 1);
            face.RenderTransformOrigin = new Point(0.5, 0.75);
            face.RenderTransform = scale;
            cell.MouseEnter += (_, _) =>
            {
                Spring(scale, 1.16);
                face.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
                ShowPreview(id, cell);
            };
            cell.MouseLeave += (_, _) => { Spring(scale, 1.0); face.Background = Brushes.Transparent; _preview?.HidePreview(); };
            cell.MouseLeftButtonUp += (_, e) => { e.Handled = true; _preview?.HidePreview(); Click(id); };
            cell.MouseRightButtonUp += (_, e) => { e.Handled = true; _preview?.HidePreview(); Menu(id, cell); };
            _apps.Children.Add(cell);
            _cells[id] = (cell, dot);
        }
        Indicators();
    }

    /// Open apps get a dot; the one you're using gets a wider, brighter bar.
    void Indicators()
    {
        var fg = W.GetForegroundWindow();
        foreach (var g in Groups())
        {
            if (!_cells.TryGetValue(g.id, out var c)) continue;
            bool open = g.wins.Count > 0, active = g.wins.Any(w => w.Hwnd == fg);
            c.dot.Opacity = open ? (active ? 1 : 0.6) : 0;
            c.dot.Width = active ? 16 : 5;
            c.dot.Background = active ? (_island.Resources["Accent"] as Brush ?? Brushes.White) : Brushes.White;
        }
    }

    void Click(string id)
    {
        var g = Groups().FirstOrDefault(x => x.id == id);
        if (g.id == null) return;
        if (g.wins.Count == 0) { if (g.launch.Length > 0) WindowList.Launch(g.launch); return; }
        var fg = W.GetForegroundWindow();
        if (g.wins.Count == 1) { WindowList.Toggle(g.wins[0].Hwnd); return; }
        // several windows: bring the next one forward
        int i = g.wins.FindIndex(w => w.Hwnd == fg);
        WindowList.Activate(g.wins[(i + 1) % g.wins.Count].Hwnd);
    }

    void Menu(string id, FrameworkElement at)
    {
        var g = Groups().FirstOrDefault(x => x.id == id);
        if (g.id == null) return;
        var menu = new ContextMenu();
        void Item(string text, Action a) { var mi = new MenuItem { Header = text }; mi.Click += (_, _) => a(); menu.Items.Add(mi); }
        if (g.launch.Length > 0) Item(g.wins.Count > 0 ? "New window" : "Open", () => WindowList.Launch(g.launch));
        if (AppCatalog.IsPinned(id)) Item("Unpin from the dock", () => AppCatalog.Unpin(id));
        else if (g.wins.Count > 0) Item("Pin to the dock", () => AppCatalog.Pin(AppCatalog.From(g.wins[0])));
        if (g.wins.Count > 0) Item(g.wins.Count > 1 ? "Close all windows" : "Close window", () => { foreach (var w in g.wins) WindowList.Close(w.Hwnd); });
        menu.PlacementTarget = at;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        menu.IsOpen = true;
    }

    void ShowPreview(string id, FrameworkElement cell)
    {
        if (!_s.DockPreviews) return;
        var g = Groups().FirstOrDefault(x => x.id == id);
        if (g.id == null || g.wins.Count == 0) return;
        _preview ??= new PreviewWindow();
        var p = cell.PointToScreen(new Point(cell.ActualWidth / 2, 0));
        var dpi = VisualTreeHelper.GetDpi(this);
        _preview.ShowAbove(g.wins[0], new Point(p.X / dpi.DpiScaleX, p.Y / dpi.DpiScaleY));
    }

    // ───────── bits ─────────

    void Clock()
    {
        var now = DateTime.Now;
        _time.Text = now.ToString("t");
        _date.Text = now.ToString("ddd d MMM");
    }

    static void Spring(ScaleTransform s, double to)
    {
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(320)) { EasingFunction = new ElasticEase { Oscillations = 1, Springiness = 6, EasingMode = EasingMode.EaseOut } };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    static TextBlock Glyph(string g, double size = 16) => new()
    {
        Text = g, FontFamily = Icons, FontSize = size, Foreground = Brushes.White,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
    };

    /// Four soft glass tiles: the Start button.
    static UIElement StartLogo()
    {
        var g = new Grid { Width = 18, Height = 18 };
        var brush = new LinearGradientBrush(Color.FromRgb(0x7F, 0xD4, 0xFF), Color.FromRgb(0x4A, 0x7B, 0xFF), new Point(0, 0), new Point(1, 1));
        brush.Freeze();
        for (int i = 0; i < 4; i++)
            g.Children.Add(new Rectangle
            {
                Width = 8, Height = 8, RadiusX = 1.8, RadiusY = 1.8, Fill = brush,
                HorizontalAlignment = i % 2 == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                VerticalAlignment = i < 2 ? VerticalAlignment.Top : VerticalAlignment.Bottom,
            });
        return g;
    }

    static Border Divider() => new()
    {
        Width = 1, Height = 26, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
        Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
    };

    static Border Tool(UIElement content, string tip, Action act, bool wide = false)
    {
        var b = new Border
        {
            MinWidth = wide ? 0 : 40, Height = 40, Padding = new Thickness(wide ? 10 : 0, 0, wide ? 10 : 0, 0), Margin = new Thickness(2, 0, 2, 0),
            CornerRadius = new CornerRadius(11), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip, Child = content,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (content is FrameworkElement fe) { fe.HorizontalAlignment = HorizontalAlignment.Center; fe.VerticalAlignment = VerticalAlignment.Center; }
        b.MouseEnter += (_, _) => b.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; try { act(); } catch (Exception ex) { App.Log(ex); } };
        return b;
    }
}
