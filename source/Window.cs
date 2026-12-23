// The settings window. It runs as its own process, so all of this leaves memory when it is closed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

public class Choice { public string Action, Name; public override string ToString() { return Name; } }

public class SettingsWindow
{
    static Choice C(string action, string name) { return new Choice { Action = action, Name = name }; }
    static readonly Choice[] Choices = {
        C("mouse:left", "Left click"), C("mouse:right", "Right click"), C("mouse:middle", "Middle click"), C("mouse:double", "Double click"),
        C("keyboard", "On-screen keyboard"), C("speed", "Mouse speed"),
        C("key:0D", "Enter"), C("key:20", "Space"), C("key:08", "Backspace"), C("key:1B", "Esc"), C("key:09", "Tab"), C("key:2E", "Delete"),
        C("key:26", "Arrow up"), C("key:28", "Arrow down"), C("key:25", "Arrow left"), C("key:27", "Arrow right"),
        C("key:5B", "Windows key"), C("key:A6", "Browser back"), C("key:A7", "Browser forward"), C("key:A8", "Refresh page"),
        C("key:11+43", "Copy"), C("key:11+56", "Paste"), C("key:11+5A", "Undo"), C("key:71", "Rename (F2)"), C("key:7A", "Full screen (F11)"),
        C("key:12+09", "Switch window"), C("key:12+73", "Close window"), C("key:5B+44", "Show desktop"), C("key:5B+20", "Typing language"),
        C("key:B3", "Play / pause"), C("key:AF", "Volume up"), C("key:AE", "Volume down"), C("key:AD", "Mute"),
        C("none", "Nothing") };
    static readonly Choice Record = C(null, "Another key...");
    static readonly Choice[] Sticks = { C("mouse", "Move the mouse"), C("scroll", "Scroll"), C("none", "Nothing") };

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int FillRect(IntPtr dc, int[] leftTopRightBottom, IntPtr brush);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetSystemMetrics(int what);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(int bgr);

    public readonly Window W;
    public Settings Set;
    readonly Dictionary<int, TextBlock> names = new Dictionary<int, TextBlock>();
    readonly Dictionary<int, Border> tags = new Dictionary<int, Border>();
    readonly Dictionary<int, ComboBox> boxes = new Dictionary<int, ComboBox>();
    readonly Dictionary<int, Shape> shapes = new Dictionary<int, Shape>();
    readonly Dictionary<int, Grid> rows = new Dictionary<int, Grid>();
    readonly Dictionary<int, TextBlock> labels = new Dictionary<int, TextBlock>();
    TextBlock leftName, rightName; ComboBox left, right;
    readonly System.Windows.Shell.WindowChrome chrome = new System.Windows.Shell.WindowChrome { ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false };
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
    bool filling, asking, askSpeed;   // filling: the program is setting the controls, not the user. askSpeed: the pair asked for is the speed one
    int extras, shown = -1, steady;   // extra buttons seen so far, those with a row now, and how long the same buttons are down
    double natural;                   // height of the page at its normal width
    int recordBit, hover, last, ticks; byte lastModifier; DateTime askEnds, fileTime;
    readonly List<byte> pressed = new List<byte>(), down = new List<byte>();   // while recording: keyboard keys since everything was last let go, and those down now
    int since;                        // the same for the controller's buttons

    T F<T>(string name) where T : class { return (T)W.FindName(name); }
    void Text(string name, string en, string ar) { var o = W.FindName(name); if (o is TextBlock) ((TextBlock)o).Text = Lang.T(en, ar); else ((ContentControl)o).Content = Lang.T(en, ar); }

    void Tip(string name, string en, string ar) { var o = F<Button>(name); o.ToolTip = Lang.T(en, ar); System.Windows.Automation.AutomationProperties.SetName(o, Lang.T(en, ar)); }

    public static void Run()
    {
        var app = new Application(); app.DispatcherUnhandledException += (o, a) => { a.Handled = true; App.Error(a.Exception.Message); };
        app.Run(new SettingsWindow().W);
    }

    public SettingsWindow()
    {
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;   // measured: resizing is nearly twice as fast, because WPF rebuilds its graphics card surface for every size
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml")) W = (Window)XamlReader.Load(s);
        W.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(App.Self).Handle, Int32Rect.Empty, null);
        Set = Settings.Load(); Draw();

        // Sticks sit with the buttons of their own side, so each column follows its half of the controller.
        foreach (var b in Pad.All)
        {
            var panel = F<Panel>(b.Left ? "LeftMap" : "RightMap");
            if (b.Bit == Pad.LS) left = Row(panel, 0, out leftName); if (b.Bit == Pad.RS) right = Row(panel, 0, out rightName);
            TextBlock name; int bit = b.Bit; var box = Row(panel, bit, out name); names[bit] = name; boxes[bit] = box;
            box.SelectionChanged += delegate { if (!filling && box.SelectedItem != null) Pick(bit, (Choice)box.SelectedItem); };
        }
        left.SelectionChanged += delegate { if (!filling) Edit(s => s.LeftStick = Value(left)); };
        right.SelectionChanged += delegate { if (!filling) Edit(s => s.RightStick = Value(right)); };

        Click("Toggle", () => { App.Wake(); Signal.Toggle.Set(); }); Click("OpenKeyboard", () => { App.Wake(); Signal.Keyboard.Set(); }); Click("ChangeChord", () => AskChord(false)); Click("ChangeSpeedChord", () => AskChord(true)); Click("Cancel", EndAsk);
        Click("Defaults", () => { if (App.Confirm(Lang.T("Put every button back to its first job?", "هل تريد استعادة الوظائف الأصلية لكل الأزرار؟"))) { Edit(s => { var d = new Settings(); s.Map = d.Map; s.LeftStick = d.LeftStick; s.RightStick = d.RightStick; s.SpeedChord = d.SpeedChord; }); Refresh(); } });
        Click("Remove", () => { if (App.Confirm(Lang.T("Remove Gopher plus and its settings from this computer?", "هل تريد إزالة Gopher plus وإعداداته من هذا الجهاز؟"))) { App.Uninstall(); W.Close(); } });
        Radio("Hold0", s => s.HoldMs = 0); Radio("Hold2", s => s.HoldMs = 2000); Radio("Hold3", s => s.HoldMs = 3000);
        Radio("Speed0", s => s.Speed = 0); Radio("Speed1", s => s.Speed = 1); Radio("Speed2", s => s.Speed = 2);
        Click("Language", () => { Edit(s => s.Arabic = !s.Arabic); Refresh(); });
        Check("AutoKeyboard", (s, on) => s.AutoKeyboard = on); Check("Vibrate", (s, on) => s.Vibrate = on);
        F<CheckBox>("StartupBox").Click += delegate { Startup.On = F<CheckBox>("StartupBox").IsChecked == true; };

        W.PreviewKeyDown += (o, a) => { if (recordBit != 0 || asking) { a.Handled = true; if (!a.IsRepeat) KeyDown(a.Key == Key.System ? a.SystemKey : a.Key); }
            else if (a.Key == Key.F11 || a.Key == Key.Escape && W.WindowStyle == WindowStyle.None && !boxes.Values.Any(x => x.IsDropDownOpen)) { a.Handled = true; FullScreen(); } };
        W.PreviewKeyUp += (o, a) => { if (recordBit != 0 || asking) { a.Handled = true; KeyUp(a.Key == Key.System ? a.SystemKey : a.Key); } };
        W.Activated += delegate { Refresh(); };   // Task Manager may have changed the startup switch
        W.Deactivated += delegate { if (recordBit != 0 || asking) EndAsk(); };
        W.Closed += delegate { timer.Stop(); if (asking) Signal.PauseOff.Set(); };
        timer.Tick += delegate { Tick(Live.Read()); };
        Lang.Arabic = Set.Arabic; Tick(new PadState()); Refresh();   // all texts first: Refresh measures the page

        // Everything is on one page, and the page grows and shrinks with the window instead of scrolling.
        // It opens in the middle of the screen, smaller on a small one, always with some room around it.
        var area = SystemParameters.WorkArea; double size = Math.Min(1, Math.Min(area.Width * 0.93 / 1090, area.Height * 0.93 / 705)); W.Width = 1090 * size; W.Height = 705 * size;
        F<Grid>("Host").SizeChanged += delegate { Fit(); };

        // The window has no bar of its own from Windows: the black top of the page takes its place, buttons included.
        System.Windows.Shell.WindowChrome.SetWindowChrome(W, chrome); W.StateChanged += delegate { Shape(); }; Shape();
        F<Button>("Minimize").Content = Geometry.Parse("M0,0 H11"); F<Button>("Close").Content = Geometry.Parse("M0,0 L11,11 M11,0 L0,11");
        Click("Minimize", () => W.WindowState = WindowState.Minimized); Click("Close", W.Close);
        Click("Maximize", () => { if (W.WindowStyle == WindowStyle.None) FullScreen(); else W.WindowState = W.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; });
        // A new edge shows white for a moment, until the page gets there. Painting it at once in the page's own color hides that.
        W.SourceInitialized += delegate { ((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(W)).AddHook(PaintEdge); };
        timer.Start();
    }

    readonly IntPtr edge = CreateSolidBrush(0xF5F4F3); int wide, high;
    IntPtr PaintEdge(IntPtr window, int message, IntPtr kind, IntPtr size, ref bool handled)
    {
        if (message != 5) return IntPtr.Zero;   // WM_SIZE
        int w = (int)((long)size & 0xFFFF), h = (int)((long)size >> 16 & 0xFFFF); IntPtr dc = GetDC(window);
        if (w > wide) FillRect(dc, new[] { wide, 0, w, h }, edge);
        if (h > high) FillRect(dc, new[] { 0, high, w, h }, edge);
        ReleaseDC(window, dc); wide = w; high = h; return IntPtr.Zero;
    }

    void Shape()
    {
        bool big = W.WindowState == WindowState.Maximized, full = W.WindowStyle == WindowStyle.None;
        // Windows makes a maximized window larger than the screen by its invisible edges.
        double over = big && !full ? SystemParameters.WindowResizeBorderThickness.Left + GetSystemMetrics(92) / PresentationSource.FromVisual(W).CompositionTarget.TransformToDevice.M11 : 0;
        F<Grid>("Host").Margin = new Thickness(over);
        F<Button>("Maximize").Content = Geometry.Parse(big ? "M0,3 H8 V11 H0 Z M3,3 V0 H11 V8 H8" : "M0,0 H10 V10 H0 Z");
    }

    // Gives the page the same shape as the window, so it fills it: the extra room goes between the controls.
    void Fit()
    {
        var host = F<Grid>("Host"); var page = F<Grid>("Page"); double w = host.ActualWidth, h = host.ActualHeight; if (w < 1 || h < 1) return;
        double scale = Math.Min(w / 1080, h / natural);
        page.Width = w / scale; page.Height = h / scale;
        chrome.CaptionHeight = Math.Max(0, F<Border>("Top").DesiredSize.Height * scale - chrome.ResizeBorderThickness.Top);   // the black part moves the window
    }

    void FullScreen()
    {
        bool on = W.WindowStyle != WindowStyle.None;
        W.WindowState = WindowState.Normal;   // an already maximized window would keep the taskbar visible
        W.WindowStyle = on ? WindowStyle.None : WindowStyle.SingleBorderWindow; W.ResizeMode = on ? ResizeMode.NoResize : ResizeMode.CanResize;
        if (on) W.WindowState = WindowState.Maximized;
        Shape();
    }

    // A row, and a place on the drawing, only for extra buttons this controller has or that already have a job.
    void ShowExtras()
    {
        int now = extras | (Set.Chord | Set.SpeedChord) & Pad.Extras; foreach (var m in Set.Map) if ((m.Key & Pad.Extras) != 0 && m.Value != "none") now |= m.Key;
        if (now == shown) return; shown = now;
        foreach (var b in Pad.All) if ((b.Bit & Pad.Extras) != 0)
        {
            var v = (now & b.Bit) != 0 ? Visibility.Visible : Visibility.Collapsed; rows[b.Bit].Visibility = v;
            if (shapes.ContainsKey(b.Bit)) shapes[b.Bit].Visibility = labels[b.Bit].Visibility = v;
        }
        var left = F<System.Windows.Controls.Primitives.UniformGrid>("LeftMap"); var right = F<System.Windows.Controls.Primitives.UniformGrid>("RightMap");
        left.Rows = right.Rows = Math.Max(left.Children.Cast<UIElement>().Count(c => c.Visibility == Visibility.Visible), right.Children.Cast<UIElement>().Count(c => c.Visibility == Visibility.Visible));
        var page = F<Grid>("Page"); page.Width = 1080; page.Height = double.NaN; page.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); natural = page.DesiredSize.Height; Fit();
    }

    void Click(string name, Action a) { F<Button>(name).Click += delegate { a(); }; }
    void Radio(string name, Action<Settings> edit) { F<RadioButton>(name).Checked += delegate { if (!filling) { Edit(edit); Refresh(); } }; }
    void Check(string name, Action<Settings, bool> edit) { var c = F<CheckBox>(name); c.Click += delegate { Edit(s => edit(s, c.IsChecked == true)); }; }

    // The file may have been changed by the background program (mouse speed), so each edit starts from the file.
    void Edit(Action<Settings> edit)
    {
        var s = Settings.Load(); edit(s); s.Save(); Set = s; Lang.Arabic = s.Arabic; fileTime = File.GetLastWriteTimeUtc(Settings.FilePath); Signal.Reload.Set();
    }

    ComboBox Row(Panel panel, int bit, out TextBlock name)
    {
        var grid = new Grid { MinHeight = 44, Background = Brushes.Transparent }; if (bit != 0) rows[bit] = grid;
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(128) }); grid.ColumnDefinitions.Add(new ColumnDefinition());
        name = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var tag = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 0, 4, 0), Margin = new Thickness(-8, 5, 6, 5), MaxHeight = 40, Child = name }; if (bit != 0) tags[bit] = tag;
        var box = new ComboBox { VerticalAlignment = VerticalAlignment.Center };
        box.PreviewMouseWheel += (o, a) => { if (!box.IsDropDownOpen) a.Handled = true; };   // the right stick scrolls: never change a closed box
        grid.MouseEnter += delegate { hover = bit; }; grid.MouseLeave += delegate { hover = 0; };   // shows where this button is on the drawing
        Grid.SetColumn(box, 1); grid.Children.Add(tag); grid.Children.Add(box); panel.Children.Add(grid);
        return box;
    }

    // The controller, in the same coordinates as the drawing in the guide, moved 52 down for the shoulder buttons.
    void Draw()
    {
        var canvas = F<Canvas>("Pad"); var ink = W.Foreground;
        Action<Shape, double, double, int> put = (s, x, y, bit) => { s.Stroke = ink; s.StrokeThickness = 2.4; s.Fill = Brushes.White; Canvas.SetLeft(s, x); Canvas.SetTop(s, y + 52); canvas.Children.Add(s); if (bit != 0) shapes[bit] = s; };
        Action<double, double, double, int> circle = (x, y, r, bit) => put(new Ellipse { Width = 2 * r, Height = 2 * r }, x - r, y - r, bit);
        Action<double, double, double, double, double, int> box = (x, y, w, h, r, bit) => put(new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r }, x, y, bit);
        Func<string, double, double, TextBlock> text = (t, x, y) => { var l = new TextBlock { Text = t, FontSize = 15, FontWeight = FontWeights.SemiBold, Width = 60, TextAlignment = TextAlignment.Center, IsHitTestVisible = false }; Canvas.SetLeft(l, x - 30); Canvas.SetTop(l, y + 42); canvas.Children.Add(l); return l; };
        box(70, -50, 66, 26, 7, Pad.LT); box(70, -17, 80, 34, 7, Pad.LB); box(374, -50, 66, 26, 7, Pad.RT); box(364, -17, 76, 34, 7, Pad.RB);
        put(new Path { Data = Geometry.Parse("M70,40Q100,12 160,10H350Q410,12 440,40C480,120 510,220 510,300C510,345 470,360 440,330C415,300 405,255 350,255H160C105,255 95,300 70,330C40,360 0,345 0,300C0,220 30,120 70,40Z") }, 2, 0, 0);
        circle(125, 104, 40, 0); circle(125, 104, 24, Pad.LS); circle(322, 182, 40, 0); circle(322, 182, 24, Pad.RS); circle(187, 186, 42, 0);
        put(new Path { Data = Geometry.Parse("M178,156h18v21h21v18h-21v21h-18v-21h-21v-18h21z") }, 0, 0, 0);
        Action<string, int> arm = (d, bit) => { var p = new Path { Data = Geometry.Parse(d) }; put(p, 0, 0, bit); p.StrokeThickness = 0; };
        arm("M180,158h14v18h-14z", Pad.Up); arm("M180,196h14v18h-14z", Pad.Down); arm("M159,179h18v14h-18z", Pad.Left); arm("M197,179h18v14h-18z", Pad.Right);
        circle(194, 56, 12, Pad.View); circle(316, 56, 12, Pad.Menu); circle(255, 70, 20, 0);
        circle(385, 70, 17, Pad.Y); circle(351, 104, 17, Pad.X); circle(420, 104, 17, Pad.B); circle(385, 138, 17, Pad.A);
        text("LT", 103, -37); text("LB", 110, -5); text("RT", 407, -37); text("RB", 402, -5); text("Y", 385, 70); text("X", 351, 104); text("B", 420, 104); text("A", 385, 138);
        Action<string, double, double, int> back = (t, x, y, bit) => { box(x, y, 52, 27, 7, bit); labels[bit] = text(t, x + 26, y + 13); };
        back("L4", 142, 268, Pad.L4); back("L5", 142, 303, Pad.L5); back("R4", 320, 268, Pad.R4); back("R5", 320, 303, Pad.R5);
    }

    static string Value(ComboBox box) { return ((Choice)box.SelectedItem).Action; }
    static void Fill(ComboBox box, IEnumerable<Choice> items, string action) { box.Items.Clear(); foreach (var i in items) box.Items.Add(i); box.SelectedItem = box.Items.Cast<Choice>().First(c => c.Action == action); }

    public void Refresh()
    {
        if (filling) return;
        filling = true;
        var s = Set; Lang.Arabic = s.Arabic;
        // Arabic runs from right to left. The two halves of the controller keep their side, next to the drawing, and minimize, maximize and close stay on the right.
        foreach (var n in new[] { "Header", "LeftMap", "RightMap", "ChordCard", "Bottom", "Ask" }) F<FrameworkElement>(n).FlowDirection = s.Arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Text("ChordTitle", "Buttons that turn it on and off", "زرّا التشغيل والإيقاف"); Text("ChangeChord", "Change buttons", "تغيير الزرين"); Text("HoldTitle", "Hold for", "مدة الضغط");
        Text("Hold0", "No wait", "فوري"); Text("Hold2", "2 sec", "ثانيتان"); Text("Hold3", "3 sec", "3 ثوانٍ");
        Text("AutoKeyboard", "Show keyboard on text boxes", "إظهار لوحة المفاتيح عند الكتابة"); Text("Vibrate", "Vibration", "الاهتزاز"); Text("StartupBox", "Start with Windows", "التشغيل مع بدء Windows");
        Text("OpenKeyboard", "Open keyboard", "فتح لوحة المفاتيح"); Text("SpeedTitle", "Mouse speed", "سرعة الماوس"); Text("Speed0", "Slow", "بطيئة"); Text("Speed1", "Medium", "متوسطة"); Text("Speed2", "Fast", "سريعة");
        Text("Defaults", "Reset buttons", "استعادة وظائف الأزرار"); Text("Remove", "Uninstall", "إزالة البرنامج"); Text("Cancel", "Cancel", "إلغاء"); Tip("Minimize", "Minimize", "تصغير"); Tip("Maximize", "Maximize", "تكبير"); Tip("Close", "Close", "إغلاق"); Text("Language", "العربية", "English");
        Text("SpeedChordTitle", "Changed by", "يغيّرها"); Text("ChangeSpeedChord", "Change", "تغيير"); F<TextBlock>("SpeedChord").Text = Pad.Describe(s.SpeedChord);
        leftName.Text = "Left stick"; rightName.Text = "Right stick";
        foreach (var b in Pad.All)
        {
            string a = s.Map[b.Bit]; var list = Choices.ToList();
            if (list.All(c => c.Action != a)) { string keys = string.Join(" + ", Act.Keys(a).Select(Act.KeyName)); list.Add(C(a, keys)); }
            list.Add(Record); names[b.Bit].Text = b.Name; Fill(boxes[b.Bit], list, a);
            System.Windows.Automation.AutomationProperties.SetName(boxes[b.Bit], b.Name);
        }
        Fill(left, Sticks, s.LeftStick); Fill(right, Sticks, s.RightStick);
        F<TextBlock>("Chord").Text = s.ChordName;
        F<RadioButton>(s.HoldMs == 0 ? "Hold0" : s.HoldMs <= 2000 ? "Hold2" : "Hold3").IsChecked = true; F<RadioButton>("Speed" + s.Speed).IsChecked = true;
        F<CheckBox>("AutoKeyboard").IsChecked = s.AutoKeyboard; F<CheckBox>("Vibrate").IsChecked = s.Vibrate; F<CheckBox>("StartupBox").IsChecked = Startup.On;
        filling = false; ShowExtras();
    }

    public void Tick(PadState p)
    {
        int b = p.Buttons; if ((p.Extras & ~extras) != 0) { extras |= p.Extras; ShowExtras(); }
        bool on = Signal.IsOn; Brush accent = (Brush)W.FindResource("Accent");
        F<TextBlock>("State").Text = on ? Lang.T("Gopher plus is on", "Gopher plus يعمل") : Lang.T("Gopher plus is off", "Gopher plus متوقف");
        var toggle = F<Button>("Toggle"); toggle.Content = on ? Lang.T("Turn off", "إيقاف") : Lang.T("Turn on", "تفعيل"); toggle.Background = toggle.BorderBrush = (Brush)W.FindResource(on ? "Stop" : "Go");   // the color of what pressing it does
        F<TextBlock>("PadState").Text = !p.Connected ? Lang.T("No controller found", "لا توجد يد تحكم متصلة")
            : p.Extras == 0 ? Lang.T("Controller connected", "يد التحكم متصلة") : Lang.T("Controller connected. Extra buttons: ", "يد التحكم متصلة. الأزرار الإضافية: ") + Pad.Describe(p.Extras).Replace(" + ", ", ");
        foreach (var t in tags) { bool down = (b & t.Key) != 0; t.Value.Background = down ? accent : Brushes.Transparent; names[t.Key].Foreground = down ? Brushes.White : W.Foreground; }
        foreach (var s in shapes) s.Value.Fill = (b & s.Key) != 0 ? accent : s.Key == hover ? (Brush)W.FindResource("Line") : Brushes.White;

        if (asking)
        {
            // A back button may also send the button it was set to copy, so two extra buttons win over the rest.
            Func<int, int> pair = x => Pad.Count(x & Pad.Extras) == 2 ? x & Pad.Extras : x; Func<int, bool> two = x => Pad.Count(x) + pressed.Count == 2;
            steady = b == last ? steady + 1 : 0; since |= b; int tapped = pair(since);
            if (two(pair(b)) && steady >= 7) SaveChord(pair(b));
            else if (b == 0 && down.Count == 0) { if (two(tapped)) SaveChord(tapped); since = 0; pressed.Clear(); }   // a quick press counts once both are let go
            else if (DateTime.UtcNow > askEnds) EndAsk();
        }
        last = b;
        if (++ticks % 12 == 0 && !asking && recordBit == 0 && !boxes.Values.Any(x => x.IsDropDownOpen) && !left.IsDropDownOpen && !right.IsDropDownOpen)
        {
            var time = File.GetLastWriteTimeUtc(Settings.FilePath);   // the background program saved a new mouse speed
            if (time != fileTime) { fileTime = time; Set = Settings.Load(); Refresh(); }
        }
    }

    void Ask(string text, string hint) { F<TextBlock>("AskText").Text = text; F<TextBlock>("AskHint").Text = hint; F<Grid>("Ask").Visibility = Visibility.Visible; pressed.Clear(); down.Clear(); since = 0; }
    void EndAsk() { if (asking) Signal.PauseOff.Set(); asking = false; recordBit = 0; F<Grid>("Ask").Visibility = Visibility.Collapsed; Refresh(); }

    public void AskChord(bool speed)
    {
        askSpeed = speed; askEnds = DateTime.UtcNow.AddSeconds(20); last = -1; steady = 0; App.Wake(); Signal.PauseOn.Set();
        Ask(Lang.T("Press any two buttons together", "اضغط أي زرين معًا"),
            (speed ? Lang.T("They will change the mouse speed: slow, medium, fast.", "سيغيّران سرعة الماوس: بطيئة، ثم متوسطة، ثم سريعة.") : Lang.T("They will turn Gopher plus on and off. A keyboard key works too.", "سيشغّلان Gopher plus ويوقفانه. يمكن أيضًا استخدام زر من لوحة المفاتيح.")) + "\n\n" +
            ((extras & Pad.Extras) != 0 ? Lang.T("Extra buttons on this controller: ", "الأزرار الإضافية في يد التحكم هذه: ") + Pad.Describe(extras).Replace(" + ", ", ")
                : Lang.T("Back buttons (L4, R4, L5, R5) do nothing? The controller hides them in its present mode. Press Cancel and try its other mode, or use the maker's app to let a back button copy another button or a keyboard key.",
                    "ألا تستجيب الأزرار الخلفية (L4 وR4 وL5 وR5)؟ يد التحكم تخفيها في وضعها الحالي. اضغط إلغاء وجرّب وضعها الآخر، أو استخدم برنامج الشركة المصنّعة ليقلّد الزر الخلفي زرًا آخر.")));
        asking = true;
    }

    void SaveChord(int b)
    {
        var keys = pressed.ToArray();
        if (keys.Length == 0 && b == (askSpeed ? Set.Chord : Set.SpeedChord)) { F<TextBlock>("AskHint").Text = Lang.T("These two already have the other job. Press two different buttons.", "لهذين الزرين الوظيفة الأخرى. اضغط زرين مختلفين."); return; }
        if (askSpeed) Edit(s => s.SpeedChord = b);
        else Edit(s => { s.Key1 = keys.Length > 0 ? keys[0] : (byte)0; s.Key2 = keys.Length > 1 ? keys[1] : (byte)0; s.Chord = b | (keys.Length > 0 ? Pad.Key1 : 0) | (keys.Length > 1 ? Pad.Key2 : 0); });
        EndAsk();
    }

    void Pick(int bit, Choice c)
    {
        if (c != Record) { Edit(s => s.Map[bit] = c.Action); return; }
        lastModifier = 0; string name = Pad.Describe(bit);
        Ask(Lang.T("Press a key or shortcut on the keyboard", "اضغط زرًا أو اختصارًا على لوحة المفاتيح"), Lang.T("For example F5 or Ctrl + S. It will be the job of: ", "مثل F5 أو Ctrl + S. سيصبح وظيفة الزر: ") + name);
        recordBit = bit;
    }

    static byte Modifier(Key k) { return (byte)(k == Key.LeftCtrl || k == Key.RightCtrl ? 0x11 : k == Key.LeftAlt || k == Key.RightAlt ? 0x12 : k == Key.LeftShift || k == Key.RightShift ? 0x10 : k == Key.LWin || k == Key.RWin ? 0x5B : 0); }

    public void KeyDown(Key k)
    {
        byte vk = Modifier(k) != 0 ? Modifier(k) : (byte)KeyInterop.VirtualKeyFromKey(k); if (vk < 8) return;
        if (asking) { if (!askSpeed && !down.Contains(vk)) { down.Add(vk); if (!pressed.Contains(vk)) pressed.Add(vk); } return; }
        if (Modifier(k) != 0) { lastModifier = vk; return; }
        var m = Keyboard.Modifiers; string a = "key:";
        if ((m & ModifierKeys.Control) != 0) a += "11+"; if ((m & ModifierKeys.Alt) != 0) a += "12+"; if ((m & ModifierKeys.Shift) != 0) a += "10+"; if ((m & ModifierKeys.Windows) != 0) a += "5B+";
        Recorded(a + vk.ToString("X2"));
    }
    public void KeyUp(Key k)
    {
        down.Remove(Modifier(k) != 0 ? Modifier(k) : (byte)KeyInterop.VirtualKeyFromKey(k));
        if (recordBit != 0 && Modifier(k) != 0 && Modifier(k) == lastModifier) Recorded("key:" + lastModifier.ToString("X2"));   // Ctrl, Alt or Shift alone
    }
    void Recorded(string action) { int bit = recordBit; Edit(s => s.Map[bit] = action); EndAsk(); }
}
