using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Threading; using System.Windows; using System.Windows.Controls; using System.Windows.Input; using System.Windows.Media; using System.Windows.Media.Imaging; using System.Windows.Threading;
static class Tests
{
    static int bad; static void Check(bool ok, string n) { Console.WriteLine((ok ? "PASS " : "FAIL ") + n); if (!ok) bad++; }
    static List<string> log; static long now; static Core core;
    static void New(Settings s) { log = new List<string>(); now = 1000; core = new Core(s) { Down = a => log.Add("+" + a), Up = a => log.Add("-" + a), Toggled = o => log.Add(o ? "ON" : "OFF"), NextSpeed = () => log.Add("SPEED") }; Run(0, 30); }
    static void Run(int b, int ms) { for (int t = 0; t < ms; t += 8) { core.Step(b, now); now += 8; } }
    static bool Log(string want) { string got = string.Join(" ", log); log.Clear(); if (got != want) Console.WriteLine("   got: " + got); return got == want; }
    static ComboBox boxOf(SettingsWindow w, string n) { return Find<ComboBox>(w.W).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == n); }
    static void Pump(int ms) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    static void Shot(Window w, string file) { Shot((FrameworkElement)w.Content, file); }
    static void Shot(FrameworkElement c, string file) { Pump(150); var b = new RenderTargetBitmap((int)c.ActualWidth, (int)c.ActualHeight, 96, 96, PixelFormats.Pbgra32); var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.DrawRectangle(Brushes.White, null, new Rect(0, 0, c.ActualWidth, c.ActualHeight)); } using (var d = v.RenderOpen()) { d.DrawRectangle(Brushes.White, null, new Rect(0, 0, c.ActualWidth, c.ActualHeight)); d.DrawRectangle(new VisualBrush(c) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, c.ActualWidth, c.ActualHeight) }, null, new Rect(0, 0, c.ActualWidth, c.ActualHeight)); } b.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (var s = File.Create(file)) e.Save(s); }

    [STAThread] static int Main(string[] a)
    {
        int L = Pad.Y, R = Pad.RS, LR = L | R;
        New(new Settings()); core = null; New(new Settings());
        Run(Pad.A, 200); Run(0, 50); Check(Log(""), "off: buttons do nothing");
        Run(L, 40); Run(LR, 300); Check(Log("ON"), "chord turns on once, no stray action"); Run(0, 50); Check(Log(""), "release after chord is silent");
        Run(Pad.A, 100); Check(Log("+mouse:left"), "A holds left click"); Run(0, 20); Check(Log("-mouse:left"), "A releases");
        Run(L, 40); Run(0, 20); Check(Log("+keyboard -keyboard"), "quick tap on a chord button still acts");
        Run(R, 200); Check(Log("+key:71"), "long press on a chord button acts after the wait"); Run(0, 20); log.Clear();
        Run(Pad.LB, 30); Run(Pad.LB | Pad.RB, 100); Run(0, 30); Check(Log("SPEED"), "LB + RB changes speed only");
        Run(Pad.A, 50); Run(Pad.A | LR, 50); Check(Log("+mouse:left -mouse:left OFF"), "turning off releases what is held"); Run(0, 50);
        core.Step(LR, now); core.Step(0, now + 8); Check(Log(""), "one-read glitch ignored");
        New(new Settings { HoldMs = 2000 }); Run(LR, 1900); Check(Log(""), "2 s: not before 2 s"); Run(LR, 200); Check(Log("ON"), "2 s: fires"); Run(LR, 4000); Check(Log(""), "2 s: once per press");
        Run(0, 50); Run(LR, 1000); Run(0, 50); Run(LR, 1500); Check(Log(""), "2 s: broken hold does not add up");
        New(new Settings { HoldMs = 3000, Chord = Pad.LT | Pad.RT }); Run(Pad.LT | Pad.RT, 2900); Check(Log(""), "3 s on triggers: not yet"); Run(Pad.LT | Pad.RT, 200); Check(Log("ON"), "3 s on triggers: fires");
        New(new Settings { Chord = Pad.LB | Pad.RB }); Run(Pad.LB | Pad.RB, 100); Check(Log("ON"), "LB + RB can be the chord");
        New(new Settings { SpeedChord = Pad.L4 | Pad.R4 }); Run(LR, 50); Run(0, 50); log.Clear(); Run(Pad.L4 | Pad.R4, 100); Run(0, 30); Check(Log("SPEED"), "speed pair can be any two, also back buttons");
        Run(Pad.LB, 100); Check(Log("+key:A6"), "LB is free again when the speed pair moves"); Run(0, 20); log.Clear();
        core = new Core(new Settings()) { Down = x => { }, Up = x => { }, Toggled = o => log.Add("ON") }; log.Clear(); Run(LR, 500); Check(Log(""), "held at startup does not fire");

        var s = new Settings { Chord = Pad.A | Pad.Key1, Key1 = 0x7C, HoldMs = 3000, Speed = 2, SpeedChord = Pad.L5 | Pad.View, Vibrate = false, AutoKeyboard = false, Arabic = true, LeftStick = "scroll" }; s.Map[Pad.X] = "key:11+53";
        Check(Settings.Parse(s.Serialize()).Serialize() == s.Serialize(), "settings survive save and load"); Check(s.ChordName == "A + F13", "a keyboard key can be half of the pair");
        Check(Settings.Parse("Chord=41000\nKey1=0\nHoldMs=x\nSpeed=9\nLeftStick=rm\nMap.4000=key:zz\nMap.1=run:calc\njunk").Serialize() == new Settings().Serialize(), "damaged settings fall back to defaults");
        New(new Settings { Chord = Pad.A | Pad.Key1, Key1 = 0x7C }); Run(Pad.A | Pad.Key1, 100); Check(Log("ON"), "button + key turns on");
        Check(Startup.IsOn(null) && !Startup.IsOn(new byte[] { 3, 0 }) && Startup.IsOn(Startup.State(true, DateTime.Now)) && !Startup.IsOn(Startup.State(false, DateTime.Now)), "startup state bytes");

        var d0 = new Settings(); Check(d0.Map[Pad.B] == "key:08" && d0.Map[Pad.RT] == "key:0D", "first jobs: B Backspace, RT Enter");
        var old = Settings.Parse("Chord=30000\nHoldMs=2000\nMap.2000=key:0D\nMap.20000=key:20\nMap.4000=key:1B"); Check(old.Map[Pad.B] == "key:08" && old.Map[Pad.RT] == "key:0D" && old.Map[Pad.X] == "key:1B" && old.Chord == (Pad.LT | Pad.RT), "older settings get the new B and RT, the rest stays");
        PadState g; var pk = new byte[64]; pk[0] = 0x43; pk[1] = 0xA1; pk[2] = 0xC8; pk[3] = 0x11; pk[4] = 0x40; pk[5] = 0x42; pk[6] = 2; pk[7] = 0x7F; pk[8] = 0xFF; pk[9] = 0x80; pk[15] = 200;
        Check(Extra.Parse(pk, 64, out g) && g.Buttons == (Pad.A | Pad.Y | Pad.RS | Pad.Up | Pad.Right | Pad.L4 | Pad.R5 | Pad.LT) && g.LX == 32767 && g.LY == -32768, "GameSir packet is read, back buttons included");
        Check(!Extra.Parse(new byte[] { 0xA1, 0xC8, 1 }, 3, out g) && !Extra.Parse(new byte[64], 64, out g), "short or foreign packets are ignored");
        // Real reports of a G7 Pro 8K in Xbox mode, recorded 2026-12-23: L4, then R4 and L5 set to copy Y, then R5 set to copy the right stick press.
        Func<string, int> green = tail => { var q = new byte[64]; q[0] = 0x12; q[1] = q[2] = q[3] = q[4] = 128; tail.Split('-').Select(x => Convert.ToByte(x, 16)).ToArray().CopyTo(q, 54); return Extra.ParseGreen(q, 64, 0x10B9, out g) ? g.Buttons : -1; };
        Check(green("87-7D-7E-83-0F-00-08-00-00-00") == Pad.L4 && green("87-7D-7E-83-0F-00-10-00-00-00") == Pad.R4 && green("87-7D-7E-83-0F-00-00-00-00-01") == Pad.L5 && green("87-7D-7E-83-0F-00-00-00-00-02") == Pad.R5 && green("87-7D-7E-83-0F-00-00-00-00-00") == 0, "L4, R4, L5, R5 are read as themselves in Xbox mode");
        Check(green("87-7D-7E-83-21-C1-00-FF-00-00") == (Pad.Up | Pad.Right | Pad.A | Pad.LB | Pad.LS | Pad.RS | Pad.LT) && !Extra.ParseGreen(new byte[64], 64, 0x10B9, out g), "the other buttons too, and an empty report is ignored");
        var real = Extra.Real(new PadState { Connected = true, Buttons = Pad.Y, Sent = Pad.Y, LX = 5000 }, new PadState { Connected = true, Buttons = Pad.L5, Extras = Pad.L5 }); Check(real.Buttons == Pad.L5 && real.Sent == Pad.Y && real.LX == 5000, "the copied Y disappears, the sticks stay");
        var m = Extra.Merge(new PadState { Connected = true, Buttons = Pad.A, LX = 100 }, new PadState { Connected = true, Buttons = Pad.L4, Extras = Pad.L4, LX = -9000 }); Check(m.Buttons == (Pad.A | Pad.L4) && m.LX == -9000 && m.Extras == Pad.L4, "two views of one controller are joined");

        string dir = a[0]; Settings.Folder = Path.Combine(dir, "settings"); if (Directory.Exists(Settings.Folder)) Directory.Delete(Settings.Folder, true);
        Startup.Base = @"Software\GopherPlusTest\"; Startup.On = false; bool off = !Startup.On; Startup.On = true; Check(off && Startup.On, "startup switch is written and read back"); 
        new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int wakes = 0; App.Wake = () => wakes++;   // the real one would start the installed copy
        var w = new SettingsWindow(); w.W.WindowStartupLocation = WindowStartupLocation.Manual; w.W.Left = -4000; w.W.Top = 0; w.W.ShowInTaskbar = false; w.W.ShowActivated = false; w.W.Show();
        Console.WriteLine("   page " + w.W.ActualWidth + " x " + w.W.ActualHeight + ", scroll bars: " + Find<System.Windows.Controls.Primitives.ScrollBar>(w.W).Count());
        Check(Math.Abs(w.W.ActualWidth / w.W.ActualHeight - 1.546) < 0.02 && w.W.ActualHeight < SystemParameters.WorkArea.Height && w.W.ActualWidth < SystemParameters.WorkArea.Width, "it opens as a rectangle that fits the screen");
        Click(w, "Maximize"); bool big = w.W.WindowState == WindowState.Maximized; Click(w, "Maximize"); bool back = w.W.WindowState == WindowState.Normal; Click(w, "Minimize"); bool small = w.W.WindowState == WindowState.Minimized; w.W.WindowState = WindowState.Normal; Pump(200); Check(big && back && small, "the header's own buttons maximize, restore and minimize");
        // "On" is shared with a copy that may be running, so it is put back at once.
        var toggle = (Button)w.W.FindName("Toggle"); var state = (TextBlock)w.W.FindName("State"); bool was = Signal.IsOn; Func<bool, string> look = on => { if (on) Signal.On.Set(); else Signal.On.Reset(); w.Tick(new PadState()); return state.Text + ", " + toggle.Content + " " + toggle.Background; };
        string red = look(true), green0 = look(false); if (was) Signal.On.Set();
        Check(!w.Set.Arabic && red == "Gopher plus is on, Turn off #FFC62828" && green0 == "Gopher plus is off, Turn on #FF1B7F3B", "English first; the button is red while on and green while off");
        Shot(w.W, Path.Combine(dir, "en.png")); Check(((Button)w.W.FindName("Toggle")).ActualHeight > 24, "the on/off button has its text from the start"); w.AskChord(false); Check(wakes == 1, "a button that needs the working part starts it first"); T(w, 0); Shot(w.W, Path.Combine(dir, "ask.png"));
        Hold(w, Pad.A); Check(Settings.Load().Chord == (Pad.Y | Pad.RS), "one button is not accepted as the pair");
        Hold(w, Pad.LB | Pad.X); Check(Settings.Load().Chord == (Pad.LB | Pad.X), "any two buttons are recorded and saved");
        w.AskChord(false); w.KeyDown(Key.F13); w.KeyDown(Key.F14); Hold(w, 0); Check(Settings.Load().ChordName == "F13 + F14", "two keyboard keys are recorded"); 
        w.AskChord(true); Hold(w, Pad.LT | Pad.B); Check(Settings.Load().SpeedChord == (Pad.LT | Pad.B) && Settings.Load().ChordName == "F13 + F14", "speed pair is recorded on its own");
        w.AskChord(false); Hold(w, Pad.LT | Pad.B); Check(Settings.Load().ChordName == "F13 + F14", "one pair cannot have both jobs");
        Hold(w, Pad.Y | Pad.RS | Pad.L5 | Pad.R5, Pad.L4 | Pad.R4 | Pad.L5 | Pad.R5); Check(Settings.Load().ChordName == "L5 + R5", "back buttons are recorded as themselves, even when they also copy others");
        w.AskChord(false); T(w, Pad.A); T(w, Pad.A | Pad.B); T(w, Pad.B); T(w, 0); Check(Settings.Load().Chord == (Pad.A | Pad.B), "a quick press of two buttons is recorded when they are let go");
        w.AskChord(false); T(w, Pad.X); T(w, 0); T(w, Pad.Y); T(w, 0); T(w, Pad.X | Pad.Y | Pad.LB); T(w, Pad.X | Pad.Y); T(w, 0); Check(Settings.Load().Chord == (Pad.A | Pad.B), "one button after another, or three together, are not a pair");
        w.KeyDown(Key.F15); w.KeyUp(Key.F15); T(w, 0); w.KeyDown(Key.F13); w.KeyDown(Key.F14); w.KeyUp(Key.F13); w.KeyUp(Key.F14); T(w, 0); Check(Settings.Load().ChordName == "F13 + F14", "two keyboard keys pressed quickly are recorded, one alone is not");
        w.AskChord(true); T(w, Pad.X | Pad.Y); T(w, 0); Check(Settings.Load().SpeedChord == (Pad.X | Pad.Y), "a quick press works for the speed pair too");
        int ex = Pad.L4 | Pad.R4 | Pad.L5 | Pad.R5; w.AskChord(false); T(w, Pad.L5 | Pad.Y, ex); T(w, Pad.L5 | Pad.R5 | Pad.Y | Pad.RS, ex); T(w, 0, ex); Check(Settings.Load().ChordName == "L5 + R5", "quick back buttons are recorded as themselves too");
        var rowL4 = boxOf(w, "L4"); Pump(100); Check(rowL4.IsVisible && !boxOf(w, "Extra 1").IsVisible, "rows appear only for the extra buttons this controller has");
        var box = Find<ComboBox>(w.W).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "A");
        box.SelectedItem = box.Items.Cast<Choice>().Last(); w.KeyDown(Key.F5); Check(Settings.Load().Map[Pad.A] == "key:74" && box.SelectedItem.ToString() == "F5", "custom key recorded and shown");
        ((RadioButton)w.W.FindName("Hold2")).IsChecked = true; Check(Settings.Load().HoldMs == 2000, "hold time saved");
        var other = Settings.Load(); other.Speed = 2; Thread.Sleep(20); other.Save(); for (int i = 0; i < 13; i++) T(w, 0); Check(((RadioButton)w.W.FindName("Speed2")).IsChecked == true, "a speed changed by the controller shows up");
        ((Button)w.W.FindName("Language")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Check(Settings.Load().Arabic && ((Button)w.W.FindName("ChangeChord")).Content.ToString() == "تغيير الزرين", "switches to Arabic");
        Check(box.FlowDirection == FlowDirection.RightToLeft && ((FrameworkElement)w.W.FindName("Pad")).FlowDirection == FlowDirection.LeftToRight && box.Items[0].ToString() == "Left click", "Arabic runs right to left, the drawing is not mirrored, the jobs stay English");
        Func<string, double> at = n => ((FrameworkElement)w.W.FindName(n)).TranslatePoint(new Point(0, 0), w.W).X; Pump(200); Check(at("Minimize") < at("Maximize") && at("Maximize") < at("Close") && at("Close") > w.W.ActualWidth * 0.9 && at("Toggle") < at("Minimize") && at("Toggle") > w.W.ActualWidth / 2, "in Arabic the window's buttons stay on the right, the on/off button next to them");
        Live.Write(new PadState { Connected = true, Buttons = Pad.Y | Pad.LT | Pad.L4, Extras = Pad.L4 | Pad.R4 | Pad.L5 | Pad.R5 | Pad.Share }); Shot(w.W, Path.Combine(dir, "ar.png")); w.AskChord(false); Shot(w.W, Path.Combine(dir, "ask_ar.png")); Live.Write(new PadState()); ((Button)w.W.FindName("Cancel")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        foreach (var size in new[] { new Size(700, 460), new Size(1600, 1000), new Size(960, 1040) })
        {
            w.W.Width = size.Width; w.W.Height = size.Height; Pump(350); var page = (FrameworkElement)w.W.FindName("Page"); var c = (FrameworkElement)w.W.Content; var r = page.TransformToAncestor(c).TransformBounds(new Rect(0, 0, page.ActualWidth, page.ActualHeight));
            Check(Math.Abs(r.Width - c.ActualWidth) < 2 && Math.Abs(r.Height - c.ActualHeight) < 2, "page fills " + size + " with nothing cut"); Shot(w.W, Path.Combine(dir, "size" + size.Width + ".png"));
        }
var list = Find<ComboBox>(w.W).First(); list.IsDropDownOpen = true; Pump(300); var lastItem = (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1); DependencyObject up = lastItem; while (!(up is ScrollViewer)) up = VisualTreeHelper.GetParent(up);
        var scroll = (ScrollViewer)up; scroll.ScrollToEnd(); Pump(200); double gap = scroll.ViewportHeight - lastItem.TransformToAncestor(scroll).Transform(new Point(0, lastItem.ActualHeight)).Y; Shot((FrameworkElement)PresentationSource.FromVisual(scroll).RootVisual, Path.Combine(dir, "list.png")); list.IsDropDownOpen = false; Check(Math.Abs(gap) < 2, "the list ends with its last job, gap " + gap);
        Func<bool> pressed = () => { keybd_event(0xD1, 0, 0, UIntPtr.Zero); Pump(80); bool r = GetAsyncKeyState(0xD1) < 0; keybd_event(0xD1, 0, 2, UIntPtr.Zero); Pump(80); return r; };   // the left stick press, as Windows sends it
        if (Signal.IsOn) Console.WriteLine("NOT TESTED a running copy is on and holds the controller keys already"); else { bool before = pressed(); PadKeys.Hold(true); bool during = pressed(); PadKeys.Hold(false); Check(before && !during && pressed(), "Windows' own controller keys are held back only while on"); }
        Press(w, Key.F11); Check(w.W.WindowStyle == WindowStyle.None && w.W.WindowState == WindowState.Maximized, "F11: full screen on"); Press(w, Key.Escape); Check(w.W.WindowStyle == WindowStyle.SingleBorderWindow && w.W.WindowState == WindowState.Normal, "Esc: full screen off"); w.W.Close();
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\GopherPlusTest", false);
        Console.WriteLine(bad == 0 ? "ALL PASS" : bad + " FAILED"); return bad;
    }
    static void Click(SettingsWindow w, string name) { ((Button)w.W.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(250); }
    static void Press(SettingsWindow w, Key k) { w.W.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w.W), 0, k) { RoutedEvent = UIElement.PreviewKeyDownEvent }); Pump(250); }
    static void T(SettingsWindow w, int b, int extras = 0) { w.Tick(new PadState { Connected = true, Buttons = b, Extras = extras }); }
    static void Hold(SettingsWindow w, int b, int extras = 0) { for (int i = 0; i < 10; i++) T(w, b, extras); }
    static IEnumerable<T> Find<T>(DependencyObject o) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if (c is T) yield return (T)c; foreach (var x in Find<T>(c)) yield return x; } }
}
