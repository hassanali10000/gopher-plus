// Gopher plus: mouse and keyboard from a controller. Based on Gopher360 by Tylemagne (GPL-3.0), github.com/Tylemagne/Gopher360.
//
// One file, two jobs. "Gopher plus.exe background" does the work and stays in memory, so it is kept small.
// "Gopher plus.exe" is the settings window: it changes the settings file, tells the background program, and leaves
// memory when closed. Everything belongs to the current user, so nothing here needs administrator rights.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Gopher plus")]
[assembly: AssemblyProduct("Gopher plus")]
[assembly: AssemblyVersion("3.9.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

// How the window and the background program talk to each other.
public static class Signal
{
    public static readonly EventWaitHandle Toggle = Make("Toggle", false), Reload = Make("Reload", false), Keyboard = Make("Keyboard", false), Quit = Make("Quit", false),
        PauseOn = Make("PauseOn", false), PauseOff = Make("PauseOff", false), On = Make("On", true);
    static EventWaitHandle Make(string name, bool stays) { return new EventWaitHandle(false, stays ? EventResetMode.ManualReset : EventResetMode.AutoReset, @"Local\GopherPlus." + name); }
    public static bool IsOn { get { return On.WaitOne(0); } }
    public static bool Running { get { Mutex m; if (!Mutex.TryOpenExisting(@"Local\GopherPlus.Background", out m)) return false; m.Dispose(); return true; } }
}

// The entry Task Manager shows under "Startup apps", and its on/off state, which Task Manager keeps in StartupApproved.
public static class Startup
{
    public static string Base = @"Software\Microsoft\Windows\CurrentVersion\";
    const string Name = "Gopher plus";
    static RegistryKey Key(string sub) { return Registry.CurrentUser.CreateSubKey(Base + sub); }

    public static void Ensure() { using (var k = Key("Run")) if (k.GetValue(Name) == null) k.SetValue(Name, "\"" + App.Exe + "\" background"); }
    public static bool IsOn(byte[] state) { return state == null || state.Length == 0 || (state[0] & 1) == 0; }
    public static byte[] State(bool on, DateTime now)
    {
        var b = new byte[12]; b[0] = (byte)(on ? 2 : 3);
        if (!on) BitConverter.GetBytes(now.ToFileTimeUtc()).CopyTo(b, 4);
        return b;
    }
    public static bool On
    {
        get { using (var k = Key(@"Explorer\StartupApproved\Run")) return IsOn(k.GetValue(Name) as byte[]); }
        set { Ensure(); using (var k = Key(@"Explorer\StartupApproved\Run")) k.SetValue(Name, State(value, DateTime.UtcNow), RegistryValueKind.Binary); }
    }
    public static void Remove(string name)
    {
        using (var k = Key("Run")) k.DeleteValue(name, false);
        using (var k = Key(@"Explorer\StartupApproved\Run")) k.DeleteValue(name, false);
    }
}

// The first versions of this tool lived in Program Files and ran as administrator. They would answer the same buttons.
public static class Old
{
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Gopher360");
    public static bool Exists { get { return File.Exists(Path.Combine(Dir, "Gopher360.exe")) || File.Exists(Path.Combine(Dir, "GopherSwitch.exe")); } }

    // Runs elevated.
    public static void Remove()
    {
        foreach (var task in new[] { "Gopher360", "Gopher360 Switch" })
            using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), "/delete /f /tn \"" + task + "\"") { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit();
        foreach (var name in new[] { "GopherSwitch", "Gopher360", "Gopher" })
            foreach (var p in Process.GetProcessesByName(name))
                if (p.MainModule.FileName.StartsWith(Dir + "\\", StringComparison.OrdinalIgnoreCase)) { try { p.Kill(); } catch (InvalidOperationException) { } p.WaitForExit(5000); }
        File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Gopher360.lnk"));
        foreach (var f in new[] { "Gopher360.exe", "GopherSwitch.exe", "Gopher.exe", "config.ini", "task.xml" }) File.Delete(Path.Combine(Dir, f));
        if (!Directory.EnumerateFileSystemEntries(Dir).Any()) Directory.Delete(Dir);
    }

    public static void Offer()
    {
        if (!Exists || !App.Confirm(Lang.T("The old version (Gopher360) is still on this computer and would answer the same buttons.\n\nRemove it? Windows will ask for permission this one time, because the old version was installed as administrator.",
            "النسخة القديمة (Gopher360) ما زالت على هذا الجهاز وتستجيب للأزرار نفسها.\n\nهل تريد إزالتها؟ سيطلب Windows الإذن هذه المرة فقط، لأن النسخة القديمة ثُبّتت بصلاحية المسؤول."))) return;
        try
        {
            using (var p = Process.Start(new ProcessStartInfo(App.Self, "remove-old") { UseShellExecute = true, Verb = "runas" })) p.WaitForExit();
            if (Exists) return;
            Startup.Remove("Gopher360");
            string settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gopher360"); if (Directory.Exists(settings)) Directory.Delete(settings, true);
        }
        catch (Win32Exception e) { if (e.NativeErrorCode != 1223) throw; }   // the user said no
    }
}

public static class App
{
    public static readonly string Self = Assembly.GetExecutingAssembly().Location;
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Gopher plus");
    public static readonly string Exe = Path.Combine(Dir, "Gopher plus.exe"), Sdl = Path.Combine(Dir, "SDL3.dll");
    static string Shortcut { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Gopher plus.lnk"); } }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int how);

    static MessageBoxOptions Side { get { return Lang.Arabic ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0; } }
    public static void Error(string text) { MessageBox.Show(text, "Gopher plus", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, Side); }
    public static bool Confirm(string text) { return MessageBox.Show(text, "Gopher plus", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1, Side) == DialogResult.Yes; }

#if !TEST
    [STAThread]
    static int Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0] : "";
        try
        {
            Application.EnableVisualStyles();
            Lang.Arabic = Settings.Load().Arabic;
            if (mode == "background") Background.Run();
            else if (mode == "remove-old") Old.Remove();
            else if (!string.Equals(Self, Exe, StringComparison.OrdinalIgnoreCase)) Install();
            else OpenWindow();
            return 0;
        }
        catch (Exception e) { Error(e.Message); return 1; }
    }
#endif

    // Opened from anywhere else: put this copy in the user's own programs folder and continue from there.
    static void Install()
    {
        Old.Offer();
        if (!File.Exists(Exe) || !File.Exists(Sdl) || !File.ReadAllBytes(Exe).SequenceEqual(File.ReadAllBytes(Self)))
        {
            if (Signal.Running) Signal.Quit.Set();
            for (int i = 0; i < 30 && Signal.Running; i++) Thread.Sleep(100);
            foreach (var p in Process.GetProcessesByName("Gopher plus")) if (p.MainModule.FileName.Equals(Exe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); }
            Directory.CreateDirectory(Dir); File.Copy(Self, Exe, true);
            using (var from = Assembly.GetExecutingAssembly().GetManifestResourceStream("SDL3.dll")) using (var to = File.Create(Sdl)) from.CopyTo(to);   // carried inside this file
        }
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link = shell.CreateShortcut(Shortcut); link.TargetPath = Exe; link.Save();
        Startup.Ensure();
        Process.Start(Exe);
    }

    // Starts the working part if it is not there. "Exit" beside the clock ends it while the window may still be open.
    public static Action Wake = () => { if (!Signal.Running) Process.Start(Exe, "background"); };

    static void OpenWindow()
    {
        Wake();
        bool first; using (new Mutex(false, @"Local\GopherPlus.Window", out first))
        {
            if (first) Window(); else { IntPtr w = FindWindow(null, "Gopher plus"); ShowWindow(w, 9); SetForegroundWindow(w); }
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static void Window() { SettingsWindow.Run(); }   // its libraries load only here

    public static void Uninstall()
    {
        Signal.Quit.Set(); Startup.Remove("Gopher plus"); File.Delete(Shortcut);
        for (int i = 0; i < 30 && Signal.Running; i++) Thread.Sleep(100);
        Settings.Delete();
        // This very file is inside the folder, so the folder goes a moment after this process ends.
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c ping -n 3 127.0.0.1 >nul & rd /s /q \"" + Dir + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory });
    }
}

// Start, Settings and other Windows apps also listen to the controller by themselves: the stick moves a white frame there while it moves the mouse here.
// Windows does that with key codes of its own, VK_GAMEPAD_A to the last stick direction. They are held back while Gopher plus is on, so only one control is left.
// Every other key passes untouched; nothing is stored. Games are not affected: they do not read the controller this way.
public static class PadKeys
{
    delegate IntPtr Proc(int code, IntPtr message, IntPtr key);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int kind, Proc p, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    static readonly Proc proc = See;   // kept here, or it would be collected while Windows still calls it
    static IntPtr hook;

    static IntPtr See(int code, IntPtr message, IntPtr key)
    {
        if (code >= 0) { int vk = Marshal.ReadInt32(key); if (vk >= 0xC3 && vk <= 0xDA) return (IntPtr)1; }
        return CallNextHookEx(IntPtr.Zero, code, message, key);
    }

    // Call it from a thread that has a message loop, always the same one.
    public static void Hold(bool on)
    {
        if (on && hook == IntPtr.Zero) hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);
        else if (!on && hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
    }
}

public static class Background
{
    static KeyboardForm keyboard; static Engine engine;
    static bool auto;   // the keyboard was opened by a click on a text box, so a click elsewhere closes it again
    static int checking;

    static void Ui(Action a) { keyboard.BeginInvoke(a); }
    static void On(WaitHandle signal, Action a) { ThreadPool.RegisterWaitForSingleObject(signal, delegate { a(); }, null, -1, false); }

    static void ToggleKeyboard() { Ui(() => { auto = false; if (keyboard.IsUp) keyboard.Shut(); else keyboard.Open(Cursor.Position); }); }

    static void Clicked(Engine.Point p)
    {
        if (!engine.Set.AutoKeyboard || keyboard.IsUp && keyboard.Bounds.Contains(p.X, p.Y)) return;
        if (Interlocked.Exchange(ref checking, 1) == 1) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                // The clicked program needs a moment to move the focus, and a browser longer the first time it is asked.
                bool text = false;
                for (int i = 0; i < 3 && !text; i++) { Thread.Sleep(150 + 100 * i); text = TextBoxes.At(p.X, p.Y); }
                Ui(() =>
                {
                    if (text && !keyboard.IsUp) { keyboard.Open(new Point(p.X, p.Y)); auto = true; }
                    else if (!text && auto) { keyboard.Shut(); auto = false; }
                });
            }
            finally { checking = 0; }
        });
    }

    public static void Run()
    {
        bool first; using (new Mutex(false, @"Local\GopherPlus.Background", out first))
        {
            if (!first) return;
            Signal.On.Reset(); keyboard = new KeyboardForm(); engine = new Engine(Settings.Load());
            var tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(App.Self), Visible = true };
            var menu = new ContextMenuStrip(); ToolStripItem open = menu.Items.Add("", null, delegate { Process.Start(App.Self); }), exit = menu.Items.Add("", null, delegate { Application.Exit(); });
            tray.ContextMenuStrip = menu; tray.MouseClick += (o, a) => { if (a.Button == MouseButtons.Left) Process.Start(App.Self); };
            Action texts = () =>
            {
                tray.Text = "Gopher plus: " + (engine.On ? Lang.T("on", "يعمل") : Lang.T("off", "متوقف"));
                open.Text = Lang.T("Settings", "الإعدادات"); exit.Text = Lang.T("Exit", "خروج"); menu.RightToLeft = Lang.Arabic ? RightToLeft.Yes : RightToLeft.No;
            };
            texts();
            engine.Toggled = on => { if (on) Signal.On.Set(); else Signal.On.Reset(); Ui(() => { PadKeys.Hold(engine.On); if (!on && auto) { keyboard.Shut(); auto = false; } texts(); }); };
            engine.KeyboardPressed = ToggleKeyboard; engine.Clicked = Clicked;
            engine.SettingsChanged = () => { }; engine.SaveFailed = m => Ui(() => App.Error(m));
            On(Signal.Toggle, engine.RequestToggle); On(Signal.Keyboard, ToggleKeyboard); On(Signal.Quit, () => Ui(Application.Exit));
            On(Signal.PauseOn, () => engine.Pause(true)); On(Signal.PauseOff, () => engine.Pause(false));
            On(Signal.Reload, () => { engine.Reload(); Ui(() => { Lang.Arabic = engine.Set.Arabic; texts(); }); });
            engine.Start();
            Application.Run();
            PadKeys.Hold(false); engine.Stop(); Signal.On.Reset(); tray.Dispose();
        }
    }
}
