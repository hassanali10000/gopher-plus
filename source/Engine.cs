// Controller input -> mouse and keyboard.
// Pointer and scroll curves are ported from Gopher360 by Tylemagne (GPL-3.0), github.com/Tylemagne/Gopher360.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Texts in both languages, side by side. Names of buttons and their jobs stay English in both, as printed on controllers and keyboards.
public static class Lang
{
    public static bool Arabic;
    public static string T(string en, string ar) { return Arabic ? ar : en; }
}

public class PadButton { public int Bit; public string Name; public bool Left; }   // Left: which side of the window it is listed on

public struct PadState { public bool Connected; public int Buttons, Extras, Sent; public short LX, LY, RX, RY; }   // Extras: which extra buttons this controller has. Sent: what it tells Windows, where a back button may copy another

public static class Pad
{
    [StructLayout(LayoutKind.Sequential)]
    struct State { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)]
    struct Vibration { public ushort Left, Right; }
    [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index, out State state);
    [DllImport("xinput1_4.dll")] static extern uint XInputSetState(uint index, ref Vibration v);

    public const int Up = 1, Down = 2, Left = 4, Right = 8, Menu = 0x10, View = 0x20, LS = 0x40, RS = 0x80, LB = 0x100, RB = 0x200,
        A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000, LT = 0x10000, RT = 0x20000;   // triggers are not XInput buttons: our own bits

    // Two keyboard keys that are part of the on/off pair: some makers' apps let a back button press a key.
    public const int Key1 = 0x40000, Key2 = 0x80000;

    // Buttons XInput does not have. Extra.cs reads them.
    public const int R4 = 1 << 20, L4 = 1 << 21, R5 = 1 << 22, L5 = 1 << 23, Share = 1 << 24, Touch = 1 << 25, E1 = 1 << 26, E2 = 1 << 27, E3 = 1 << 28, E4 = 1 << 29, E5 = 1 << 30, E6 = 0x400, E7 = 0x800,
        Extras = R4 | L4 | R5 | L5 | Share | Touch | E1 | E2 | E3 | E4 | E5 | E6 | E7;

    public static readonly PadButton[] All = {
        N(LT, "LT", true), N(LB, "LB", true), N(LS, "Left stick press", true), N(View, "View", true),
        N(Up, "D-pad up", true), N(Down, "D-pad down", true), N(Left, "D-pad left", true), N(Right, "D-pad right", true),
        N(L4, "L4", true), N(L5, "L5", true), N(Share, "Share", true), N(E1, "Extra 1", true), N(E3, "Extra 3", true), N(E5, "Extra 5", true), N(E7, "Extra 7", true),
        N(RT, "RT", false), N(RB, "RB", false), N(Y, "Y", false), N(X, "X", false), N(B, "B", false), N(A, "A", false),
        N(Menu, "Menu", false), N(RS, "Right stick press", false),
        N(R4, "R4", false), N(R5, "R5", false), N(Touch, "Touchpad press", false), N(E2, "Extra 2", false), N(E4, "Extra 4", false), N(E6, "Extra 6", false) };
    static PadButton N(int bit, string name, bool left) { return new PadButton { Bit = bit, Name = name, Left = left }; }

    static uint slot;

    public static PadState Read()
    {
        for (uint i = 0; i < 4; i++)   // the last working slot first, then the others
        {
            State s; uint index = (slot + i) % 4;
            if (XInputGetState(index, out s) != 0) continue;
            slot = index;
            return new PadState { Connected = true, Buttons = s.Buttons & 0xF3FF | (s.LT > 30 ? LT : 0) | (s.RT > 30 ? RT : 0), LX = s.LX, LY = s.LY, RX = s.RX, RY = s.RY };
        }
        return new PadState();
    }

    public static void Buzz(ushort power, int ms)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            var v = new Vibration { Left = power, Right = power };
            XInputSetState(slot, ref v);
            Thread.Sleep(ms);
            v = new Vibration();
            XInputSetState(slot, ref v);
        });
    }

    public static string Describe(int mask) { return string.Join(" + ", All.Where(n => (mask & n.Bit) != 0).Select(n => n.Name)); }
    public static int Count(int mask) { int n = 0; for (; mask != 0; mask &= mask - 1) n++; return n; }
}

// What the controller is doing now, shared with the settings window, so only the background program talks to controllers.
public static class Live
{
    static readonly MemoryMappedViewAccessor view = MemoryMappedFile.CreateOrOpen(@"Local\GopherPlus.Pad", 32).CreateViewAccessor();
    public static void Write(PadState p) { view.Write(0, Environment.TickCount); view.Write(4, p.Connected ? 1 : 0); view.Write(8, p.Buttons); view.Write(12, p.Extras); }
    static bool Recent(int at) { return unchecked(Environment.TickCount - view.ReadInt32(at)) < 2500; }
    public static bool Watched { get { return view.ReadInt32(20) == 1 && Recent(16); } }   // the settings window is open
    public static PadState Read()
    {
        view.Write(16, Environment.TickCount); view.Write(20, 1);
        if (view.ReadInt32(4) == 0 || !Recent(0)) return new PadState();   // old: the background program is gone
        return new PadState { Connected = true, Buttons = view.ReadInt32(8), Extras = view.ReadInt32(12) };
    }
}

public class Settings
{
    public int Chord = Pad.Y | Pad.RS, SpeedChord = Pad.LB | Pad.RB;
    public byte Key1, Key2;
    public int HoldMs = 0;
    public int Speed = 1;
    public bool Vibrate = true, AutoKeyboard = true, Arabic = false;
    public string LeftStick = "mouse", RightStick = "scroll";
    public Dictionary<int, string> Map = Defaults();

    public static Dictionary<int, string> Defaults()
    {
        var map = new Dictionary<int, string> {
            { Pad.A, "mouse:left" }, { Pad.X, "mouse:right" }, { Pad.LS, "mouse:middle" }, { Pad.B, "key:08" }, { Pad.Y, "keyboard" },
            { Pad.LB, "key:A6" }, { Pad.RB, "key:A7" }, { Pad.LT, "key:20" }, { Pad.RT, "key:0D" }, { Pad.View, "key:A8" }, { Pad.Menu, "key:5B" },
            { Pad.RS, "key:71" }, { Pad.Up, "key:26" }, { Pad.Down, "key:28" }, { Pad.Left, "key:25" }, { Pad.Right, "key:27" } };
        foreach (var b in Pad.All) if ((b.Bit & Pad.Extras) != 0) map[b.Bit] = "none";
        return map;
    }

    public Settings Copy() { var s = (Settings)MemberwiseClone(); s.Map = new Dictionary<int, string>(Map); return s; }

    public string Serialize()
    {
        var b = new StringBuilder();
        b.AppendLine("Version=2").AppendLine("Chord=" + Chord.ToString("X")).AppendLine("SpeedChord=" + SpeedChord.ToString("X")).AppendLine("Key1=" + Key1).AppendLine("Key2=" + Key2).AppendLine("Arabic=" + Arabic).AppendLine("HoldMs=" + HoldMs).AppendLine("Speed=" + Speed)
         .AppendLine("Vibrate=" + Vibrate).AppendLine("AutoKeyboard=" + AutoKeyboard).AppendLine("LeftStick=" + LeftStick).AppendLine("RightStick=" + RightStick);
        foreach (var m in Map) b.AppendLine("Map." + m.Key.ToString("X") + "=" + m.Value);
        return b.ToString();
    }

    // Anything missing or invalid keeps its default, so a damaged file never stops the program.
    public static Settings Parse(string text)
    {
        var s = new Settings();
        foreach (var line in text.Split('\n'))
        {
            int eq = line.IndexOf('='); if (eq < 0) continue;
            string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
            int n; bool f;
            if (k == "Chord") { if (Hex(v, out n) && Pad.Count(n) == 2) s.Chord = n; }
            else if (k == "SpeedChord") { if (Hex(v, out n) && Pad.Count(n) == 2 && (n & (Pad.Key1 | Pad.Key2)) == 0) s.SpeedChord = n; }
            else if (k == "Key1") byte.TryParse(v, out s.Key1);
            else if (k == "Key2") byte.TryParse(v, out s.Key2);
            else if (k == "Arabic") bool.TryParse(v, out s.Arabic);
            else if (k == "HoldMs") { if (int.TryParse(v, out n) && n >= 0 && n <= 3000) s.HoldMs = n; }
            else if (k == "Speed") { if (int.TryParse(v, out n) && n >= 0 && n <= 2) s.Speed = n; }
            else if (k == "Vibrate") { if (bool.TryParse(v, out f)) s.Vibrate = f; }
            else if (k == "AutoKeyboard") { if (bool.TryParse(v, out f)) s.AutoKeyboard = f; }
            else if (k == "LeftStick") { if (Stick(v)) s.LeftStick = v; }
            else if (k == "RightStick") { if (Stick(v)) s.RightStick = v; }
            else if (k.StartsWith("Map.")) { if (Hex(k.Substring(4), out n) && s.Map.ContainsKey(n) && Act.Valid(v)) s.Map[n] = v; }
        }
        if (!text.StartsWith("Version=2")) { s.Map[Pad.B] = "key:08"; s.Map[Pad.RT] = "key:0D"; }   // saved before B and RT got new first jobs
        if ((s.Chord & Pad.Key1) != 0 && s.Key1 < 8 || (s.Chord & Pad.Key2) != 0 && s.Key2 < 8) s.Chord = new Settings().Chord;
        return s;
    }
    public string ChordName { get { return string.Join(" + ", new[] { Pad.Describe(Chord), (Chord & Pad.Key1) != 0 ? Act.KeyName(Key1) : "", (Chord & Pad.Key2) != 0 ? Act.KeyName(Key2) : "" }.Where(n => n != "")); } }
    static bool Hex(string v, out int n) { return int.TryParse(v, NumberStyles.HexNumber, null, out n); }
    static bool Stick(string v) { return v == "mouse" || v == "scroll" || v == "none"; }

    public static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gopher plus");
    public static string FilePath { get { return Path.Combine(Folder, "settings.ini"); } }
    // The window and the background program share this file, so it is replaced in one step and never seen half written.
    public static Settings Load()
    {
        for (int i = 0; ; i++)
        {
            try { return Parse(File.ReadAllText(FilePath)); }
            catch (FileNotFoundException) { return new Settings(); }
            catch (DirectoryNotFoundException) { return new Settings(); }
            catch (IOException) { if (i == 20) throw; Thread.Sleep(20); }
        }
    }
    public void Save()
    {
        Directory.CreateDirectory(Folder); string temp = FilePath + "." + Process.GetCurrentProcess().Id;
        File.WriteAllText(temp, Serialize());
        for (int i = 0; ; i++)
        {
            try { if (File.Exists(FilePath)) File.Replace(temp, FilePath, null); else File.Move(temp, FilePath); return; }
            catch (IOException) { if (i == 20) throw; Thread.Sleep(20); }
        }
    }
    public static void Delete() { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
}

// Actions are text: "none", "mouse:left", "key:11+43" (hex key codes), "keyboard", "speed".
public static class Act
{
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    public static string KeyName(byte vk)
    {
        if (vk == 0x11) return "Ctrl"; if (vk == 0x12) return "Alt"; if (vk == 0x10) return "Shift"; if (vk == 0x5B) return "Win";
        char c = (char)(MapVirtualKey(vk, 2) & 0x7FFF);
        return c > ' ' ? c.ToString() : ((System.Windows.Forms.Keys)vk).ToString();
    }

    public static bool Valid(string a)
    {
        if (a == "none" || a == "keyboard" || a == "speed" || a == "mouse:left" || a == "mouse:right" || a == "mouse:middle" || a == "mouse:double") return true;
        return a.StartsWith("key:") && Keys(a) != null;
    }

    public static byte[] Keys(string a)
    {
        var parts = a.Substring(4).Split('+'); var keys = new byte[parts.Length];
        for (int i = 0; i < parts.Length; i++) if (!byte.TryParse(parts[i], NumberStyles.HexNumber, null, out keys[i]) || keys[i] < 8) return null;
        return keys;
    }
}

public static class Send
{
    [StructLayout(LayoutKind.Sequential)] struct MouseIn { public int X, Y; public int Data; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct KeyIn { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Explicit)] struct Union { [FieldOffset(0)] public MouseIn M; [FieldOffset(0)] public KeyIn K; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint Type; public Union U; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, Input[] inputs, int size);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    static readonly int Size = Marshal.SizeOf(typeof(Input));

    public static void Mouse(uint flags, int data) { var i = new Input(); i.U.M.Flags = flags; i.U.M.Data = data; SendInput(1, new[] { i }, Size); }

    public static void Key(byte vk, bool up)
    {
        var i = new Input { Type = 1 }; i.U.K.Vk = vk; i.U.K.Scan = (ushort)MapVirtualKey(vk, 0);
        bool extended = vk >= 0x21 && vk <= 0x28 || vk == 0x2D || vk == 0x2E || vk == 0x5B || vk == 0x5C || vk >= 0xA6 && vk <= 0xB7;
        i.U.K.Flags = (up ? 2u : 0) | (extended ? 1u : 0);
        SendInput(1, new[] { i }, Size);
    }

    public static void Text(string s)
    {
        foreach (char c in s)
        {
            var d = new Input { Type = 1 }; d.U.K.Scan = c; d.U.K.Flags = 4;
            var u = d; u.U.K.Flags = 6;
            SendInput(2, new[] { d, u }, Size);
        }
    }

    public static void Down(string a)
    {
        if (a == "mouse:left") Mouse(0x0002, 0);
        else if (a == "mouse:right") Mouse(0x0008, 0);
        else if (a == "mouse:middle") Mouse(0x0020, 0);
        else if (a == "mouse:double") { Mouse(2, 0); Mouse(4, 0); Mouse(2, 0); Mouse(4, 0); }
        else if (a.StartsWith("key:")) foreach (byte k in Act.Keys(a)) Key(k, false);
    }

    public static void Up(string a)
    {
        if (a == "mouse:left") Mouse(0x0004, 0);
        else if (a == "mouse:right") Mouse(0x0010, 0);
        else if (a == "mouse:middle") Mouse(0x0040, 0);
        else if (a.StartsWith("key:")) foreach (byte k in Act.Keys(a).Reverse()) Key(k, true);
    }
}

// Decides what each button press means. No Windows calls here, so it can be tested with made-up input.
public class Core
{
    const int WaitMs = 120;              // a button that belongs to a pair waits this long for its partner

    public Settings Set;
    public bool On { get; private set; }
    public Action<string> Down, Up;
    public Action<bool> Toggled;
    public Action NextSpeed;

    readonly Dictionary<int, long> waiting = new Dictionary<int, long>();
    readonly Dictionary<int, string> held = new Dictionary<int, string>();
    int ignore, reads;                   // ignore = buttons that do nothing until released
    long since = -1;
    bool fired = true;                   // true until the chord is seen released, so holding it at startup does nothing

    public Core(Settings s) { Set = s; }

    public void Step(int b, long now)
    {
        int chord = Set.Chord, speed = Set.SpeedChord;
        if ((b & chord) == chord)
        {
            if (since < 0) { since = now; reads = 0; }
            reads++; Ignore(chord);
            if (!fired && reads >= 2 && now - since >= Set.HoldMs) { fired = true; Toggle(b); }
        }
        else { since = -1; if ((b & chord) == 0) fired = false; }

        if (On && chord != speed && (b & speed) == speed && (ignore & speed) == 0) { Ignore(speed); NextSpeed(); }
        ignore &= b;
        if (!On) return;

        foreach (var n in Pad.All)
        {
            int bit = n.Bit; bool isHeld = held.ContainsKey(bit), isWaiting = waiting.ContainsKey(bit);
            if ((b & ~ignore & bit) != 0)
            {
                if (isHeld) continue;
                if (!isWaiting && ((chord | speed) & bit) != 0) waiting[bit] = now;
                else if (!isWaiting || now - waiting[bit] >= WaitMs) { waiting.Remove(bit); Press(bit); }
            }
            else if (isWaiting) { waiting.Remove(bit); Press(bit); Release(bit); }   // quick tap
            else if (isHeld) Release(bit);
        }
    }

    public void Toggle(int b)
    {
        if (On) ReleaseAll();
        On = !On; ignore = b;
        Toggled(On);
    }

    // Forget the present: used when the controller disconnects, or input was used for something else.
    public void Reset(int b) { ReleaseAll(); ignore = b; since = -1; fired = true; }

    void Ignore(int bits)
    {
        ignore |= bits;
        foreach (var n in Pad.All) if ((bits & n.Bit) != 0) { waiting.Remove(n.Bit); if (held.ContainsKey(n.Bit)) Release(n.Bit); }
    }
    void Press(int bit) { string a = Set.Map[bit]; held[bit] = a; Down(a); }
    void Release(int bit) { string a = held[bit]; held.Remove(bit); Up(a); }   // the action pressed, even if remapped meanwhile
    void ReleaseAll() { foreach (int bit in held.Keys.ToArray()) Release(bit); waiting.Clear(); }
}

public class Engine
{
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    static readonly float[] Speeds = { 0.011f, 0.041f, 0.061f };
    readonly Core core;
    readonly Stopwatch clock = Stopwatch.StartNew();
    double restX, restY, restScroll;
    string repeat; long repeatAt;
    int toggleRequest; long pausedUntil;

    public Action<bool> Toggled;
    public Action KeyboardPressed, SettingsChanged;
    public Action<string> SaveFailed;
    public Action<Point> Clicked;
    public bool On { get { return core.On; } }
    public Settings Set { get { return core.Set; } }

    public Engine(Settings s)
    {
        core = new Core(s);
        core.Down = a =>
        {
            if (a == "keyboard") KeyboardPressed();
            else if (a == "speed") NextSpeed();
            else if (a == "key:5B" && StartInFront()) { Send.Down(a); Send.Up(a); closedStart = true; }
            else Send.Down(a);
            // Only plain typing keys repeat: holding "browser back" must not leave ten pages.
            byte[] k = a.StartsWith("key:") ? Act.Keys(a) : null;
            if (k != null && k.Length == 1 && k[0] < 0x5B) { repeat = a; repeatAt = clock.ElapsedMilliseconds + 450; }
        };
        core.Up = a =>
        {
            if (a == "key:5B" && closedStart) closedStart = false; else Send.Up(a);
            if (a == repeat) repeat = null;
            if (a == "mouse:left") { Point p; GetCursorPos(out p); Clicked(p); }
        };
        core.Toggled = on =>
        {
            repeat = null; restX = restY = restScroll = 0;
            if (on) timeBeginPeriod(1); else timeEndPeriod(1);
            if (Set.Vibrate) Buzz(on ? (ushort)65000 : (ushort)20000, on ? 400 : 200);
            Toggled(on);
        };
        core.NextSpeed = NextSpeed;
    }

    // Windows reads the controller by itself inside Start: the Menu button opens Paste / Undo / Select all there.
    // So there the Windows key is sent whole at the press, which closes Start, instead of being finished at the release.
    bool closedStart;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint process);
    static bool StartInFront()
    {
        uint id; GetWindowThreadProcessId(GetForegroundWindow(), out id);
        try { using (var p = Process.GetProcessById((int)id)) return p.ProcessName == "StartMenuExperienceHost" || p.ProcessName == "SearchHost" || p.ProcessName == "SearchApp"; }
        catch (ArgumentException) { return false; }   // it closed meanwhile
        catch (InvalidOperationException) { return false; }
    }

    void Buzz(ushort power, int ms) { Pad.Buzz(power, ms); Extra.Buzz(power, ms, clock.ElapsedMilliseconds); }

    void NextSpeed()
    {
        Change(s => s.Speed = (s.Speed + 1) % 3);
        if (Set.Vibrate) Buzz(65000, 250);
        SettingsChanged();
    }

    // Settings are replaced, never edited in place: the input thread reads them all the time.
    public void Change(Action<Settings> edit) { lock (core) { var s = Set.Copy(); edit(s); core.Set = s;
            try { s.Save(); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; SaveFailed(e.Message); } } }
    public void Reload() { try { lock (core) core.Set = Settings.Load(); } catch (IOException) { } }   // unreadable now: keep the settings in use
    public void Pause(bool on) { Interlocked.Exchange(ref pausedUntil, on ? clock.ElapsedMilliseconds + 20000 : 0); }   // the window is recording buttons
    public void RequestToggle() { Interlocked.Exchange(ref toggleRequest, 1); wake.Set(); }

    Thread thread; volatile bool stopping; readonly AutoResetEvent wake = new AutoResetEvent(false);
    public void Start() { thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; thread.Start(); }
    public void Stop() { stopping = true; wake.Set(); thread.Join(1000); }   // lets go of any key still held down

    void Loop()
    {
        try { SetThreadDpiAwarenessContext((IntPtr)(-4)); } catch (EntryPointNotFoundException) { }   // Windows before 1703
        Extra.Start();
        long last = clock.ElapsedMilliseconds; bool wasPaused = false;
        while (!stopping)
        {
            long now = clock.ElapsedMilliseconds; var p = Extra.Read(Pad.Read(), now, core.On || ((Set.Chord | Set.SpeedChord) & Pad.Extras) != 0 || Live.Watched); Live.Write(p); double ms = Math.Min(now - last, 50); last = now;
            int b = p.Buttons, chord = Set.Chord;
            if ((p.Sent & chord) == chord && (b & chord) != chord) b = b & ~Pad.Extras | chord;   // back buttons that copy the pair still work as the pair
            if ((chord & Pad.Key1) != 0 && GetAsyncKeyState(Set.Key1) < 0) b |= Pad.Key1;
            if ((chord & Pad.Key2) != 0 && GetAsyncKeyState(Set.Key2) < 0) b |= Pad.Key2;
            if (Interlocked.Exchange(ref toggleRequest, 0) == 1) core.Toggle(b);
            if (!p.Connected) { core.Reset(0); wake.WaitOne(1500); continue; }
            if (now < Interlocked.Read(ref pausedUntil)) { core.Reset(b); wasPaused = true; Thread.Sleep(30); continue; }
            if (wasPaused) { core.Reset(b); wasPaused = false; }
            core.Step(b, now);
            if (core.On)
            {
                Stick(Set.LeftStick, p.LX, p.LY, ms); Stick(Set.RightStick, p.RX, p.RY, ms);
                if (repeat != null && now >= repeatAt) { Send.Key(Act.Keys(repeat).Last(), false); repeatAt = now + 40; }
            }
            Thread.Sleep(core.On ? 7 : 25);   // off: 30 to 40 short looks a second, too little to measure
        }
        core.Reset(0); Live.Write(new PadState()); Extra.Stop();
    }

    // Gopher's curve gives pixels per pass, and one of its passes takes about 15.6 ms.
    public static double Curve(double lengthSq, double dead)
    {
        double m = Math.Sqrt((lengthSq - dead * dead) / lengthSq) / 150;
        return m * m * m * m * 8000000;
    }

    void Stick(string role, short x, short y, double ms)
    {
        double sq = (double)x * x + (double)y * y, pass = ms / 15.6;
        if (role == "mouse" && sq > 4000.0 * 4000)
        {
            double k = Speeds[Set.Speed] * Curve(sq, 4000) * pass;
            restX += x * k; restY -= y * k;
            int dx = (int)restX, dy = (int)restY; restX -= dx; restY -= dy;
            Point c; if ((dx != 0 || dy != 0) && GetCursorPos(out c)) SetCursorPos(c.X + dx, c.Y + dy);
        }
        else if (role == "scroll" && Math.Abs((int)y) > 5000)
        {
            restScroll += y * Curve((double)y * y, 5000) * 0.33 * pass;
            int n = (int)restScroll; restScroll -= n;
            if (n != 0) Send.Mouse(0x0800, n);
        }
    }
}
