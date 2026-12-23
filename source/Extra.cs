// Controllers that Windows' own Xbox interface (XInput) cannot show in full: their back buttons, and controllers that are not Xbox ones.
// SDL3 (libsdl.org, zlib license) reads most makers. GameSir is read here. Its Xbox mode (green light) reports the buttons really pressed as long as
// someone keeps saying it listens; that message and the report are described by github.com/broroeror/deadband (MIT) and checked on a G7 Pro 8K.
// Its own mode (yellow light) is read the way SDL's newer source does it, SDL_hidapi_gamesir.c. Neither changes anything stored in the controller.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

public static class Extra
{
    const string Lib = "SDL3.dll"; const CallingConvention C = CallingConvention.Cdecl;
    [DllImport(Lib, CallingConvention = C)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_SetHint(string name, string value);
    [DllImport(Lib, CallingConvention = C)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_Init(uint flags);
    [DllImport(Lib, CallingConvention = C)] static extern void SDL_Quit();
    [DllImport(Lib, CallingConvention = C)] static extern void SDL_free(IntPtr p);
    [DllImport(Lib, CallingConvention = C)] static extern void SDL_SetJoystickEventsEnabled([MarshalAs(UnmanagedType.I1)] bool on);
    [DllImport(Lib, CallingConvention = C)] static extern void SDL_SetGamepadEventsEnabled([MarshalAs(UnmanagedType.I1)] bool on);
    [DllImport(Lib, CallingConvention = C)] static extern void SDL_UpdateGamepads();
    [DllImport(Lib, CallingConvention = C)] static extern IntPtr SDL_GetGamepads(out int count);
    [DllImport(Lib, CallingConvention = C)] static extern IntPtr SDL_GetGamepadPathForID(int id);
    [DllImport(Lib, CallingConvention = C)] static extern IntPtr SDL_OpenGamepad(int id);
    [DllImport(Lib, CallingConvention = C)] static extern void SDL_CloseGamepad(IntPtr pad);
    [DllImport(Lib, CallingConvention = C)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_GamepadConnected(IntPtr pad);
    [DllImport(Lib, CallingConvention = C)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_GamepadHasButton(IntPtr pad, int button);
    [DllImport(Lib, CallingConvention = C)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_GetGamepadButton(IntPtr pad, int button);
    [DllImport(Lib, CallingConvention = C)] static extern short SDL_GetGamepadAxis(IntPtr pad, int axis);
    [DllImport(Lib, CallingConvention = C)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_RumbleGamepad(IntPtr pad, ushort low, ushort high, uint ms);
    [DllImport(Lib, CallingConvention = C)] static extern uint SDL_hid_device_change_count();
    [DllImport(Lib, CallingConvention = C)] static extern IntPtr SDL_hid_enumerate(ushort vendor, ushort product);
    [DllImport(Lib, CallingConvention = C)] static extern void SDL_hid_free_enumeration(IntPtr list);
    [DllImport(Lib, CallingConvention = C)] static extern IntPtr SDL_hid_open_path(IntPtr path);
    [DllImport(Lib, CallingConvention = C)] static extern int SDL_hid_close(IntPtr dev);
    [DllImport(Lib, CallingConvention = C)] static extern int SDL_hid_write(IntPtr dev, byte[] data, UIntPtr length);
    [DllImport(Lib, CallingConvention = C)] static extern int SDL_hid_read_timeout(IntPtr dev, byte[] data, UIntPtr length, int ms);

    // Our bit for each SDL button, in SDL's order. The home button is left to Windows and Steam.
    static readonly int[] Bits = { Pad.A, Pad.B, Pad.X, Pad.Y, Pad.View, 0, Pad.Menu, Pad.LS, Pad.RS, Pad.LB, Pad.RB, Pad.Up, Pad.Down, Pad.Left, Pad.Right,
        Pad.Share, Pad.R4, Pad.L4, Pad.R5, Pad.L5, Pad.Touch, Pad.E1, Pad.E2, Pad.E3, Pad.E4, Pad.E5 };

    static bool ready;
    static readonly Dictionary<int, IntPtr> pads = new Dictionary<int, IntPtr>();
    static long nextList;

    // All of this runs on the engine's thread only.
    public static void Start()
    {
        try
        {
            SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");   // this program never has the focus
            SDL_SetHint("SDL_HIDAPI_ENUMERATE_ONLY_CONTROLLERS", "0");  // otherwise it hides the channel GameSir reports its back buttons on
            ready = SDL_Init(0x2000);                                   // controllers only
            if (!ready) return;
            SDL_SetJoystickEventsEnabled(false); SDL_SetGamepadEventsEnabled(false);
        }
        catch (DllNotFoundException) { }        // without the library, Xbox controllers still work
        catch (BadImageFormatException) { }     // Windows on another processor type
    }
    public static void Stop() { if (!ready) return; CloseGameSir(); foreach (var p in pads.Values) SDL_CloseGamepad(p); pads.Clear(); SDL_Quit(); ready = false; }

    // want: someone needs the extra buttons now. Otherwise a GameSir is left alone, for example during a game.
    public static PadState Read(PadState s, long now, bool want)
    {
        s.Sent = s.Buttons; if (!ready) return s;
        SDL_UpdateGamepads();
        if (now >= nextList) { nextList = now + 1000; List(); }
        var g = GameSir(now, want); s = green && g.Connected ? Real(s, g) : Merge(s, g);
        foreach (var p in pads.Values) s = Merge(s, State(p));
        return s;
    }

    // The same controller seen twice: the buttons really pressed replace the ones it sends as Xbox, where a back button looks like the button it copies.
    // shortcut: with a second Xbox controller connected, that one's buttons are ignored meanwhile.
    public static PadState Real(PadState xbox, PadState g)
    {
        g.Sent = xbox.Sent; if (!xbox.Connected) return g;
        if ((g.Buttons & Pad.Extras) == 0) g.Buttons |= xbox.Buttons & (Pad.LT | Pad.RT);   // no back button is held, so the triggers are certainly real
        g.LX = xbox.LX; g.LY = xbox.LY; g.RX = xbox.RX; g.RY = xbox.RY; return g;
    }

    // One person, possibly one controller seen twice: any button counts, and the stick that is pushed further wins.
    public static PadState Merge(PadState a, PadState b)
    {
        if (!b.Connected) return a;
        a.Connected = true; a.Buttons |= b.Buttons; a.Extras |= b.Extras;
        if (Far(b.LX, b.LY) > Far(a.LX, a.LY)) { a.LX = b.LX; a.LY = b.LY; }
        if (Far(b.RX, b.RY) > Far(a.RX, a.RY)) { a.RX = b.RX; a.RY = b.RY; }
        return a;
    }
    static double Far(short x, short y) { return (double)x * x + (double)y * y; }

    static void List()
    {
        foreach (var gone in pads.Where(p => !SDL_GamepadConnected(p.Value)).ToArray()) { SDL_CloseGamepad(gone.Value); pads.Remove(gone.Key); }
        int n; IntPtr list = SDL_GetGamepads(out n); if (list == IntPtr.Zero) return;
        for (int i = 0; i < n; i++)
        {
            int id = Marshal.ReadInt32(list, i * 4); if (pads.ContainsKey(id)) continue;
            string path = Marshal.PtrToStringAnsi(SDL_GetGamepadPathForID(id)) ?? "";
            if (path.StartsWith("XInput")) continue;   // Pad reads these
            IntPtr pad = SDL_OpenGamepad(id); if (pad != IntPtr.Zero) pads[id] = pad;
        }
        SDL_free(list);
    }

    static PadState State(IntPtr p)
    {
        var s = new PadState { Connected = SDL_GamepadConnected(p) }; if (!s.Connected) return s;
        for (int i = 0; i < Bits.Length; i++)
        {
            if (SDL_GetGamepadButton(p, i)) s.Buttons |= Bits[i];
            if (i >= 15 && SDL_GamepadHasButton(p, i)) s.Extras |= Bits[i];
        }
        if (SDL_GetGamepadAxis(p, 4) > 30 * 128) s.Buttons |= Pad.LT;
        if (SDL_GetGamepadAxis(p, 5) > 30 * 128) s.Buttons |= Pad.RT;
        s.LX = SDL_GetGamepadAxis(p, 0); s.LY = Flip(SDL_GetGamepadAxis(p, 1)); s.RX = SDL_GetGamepadAxis(p, 2); s.RY = Flip(SDL_GetGamepadAxis(p, 3));
        return s;
    }
    static short Flip(short v) { return (short)Math.Min(32767, -v); }   // SDL counts down as positive

    // ---- GameSir ----
    static readonly int[] G7 = { 0x10B7, 0x10B9, 0x10C5, 0x10C6, 0x10C7, 0x10C8, 0x1032, 0x1033, 0x1034, 0x1035, 0x0913, 0x0914, 0x10C9, 0x10CA, 0x10CB, 0x10CC, 0x10CD, 0x10CE, 0x10FB, 0x10FC, 0x10FD, 0x10FE },   // G7 Pro 8K, all editions
        Tarantula = { 0x103D, 0x10FF }, Cyclone = { 0x100B, 0x1053, 0x101D, 0x102A }, Yellow = { 0x10B8, 0x103C };
    static IntPtr gs; static int gsProduct, skip, parts; static bool green;
    static uint seenChange = uint.MaxValue; static long scanUntil, nextScan, opened, lastPacket = -1, nextMessage, buzzEnds;
    static PadState gsState; static readonly byte[] packet = new byte[64];

    static bool Write(params byte[] start) { var b = new byte[64]; start.CopyTo(b, 0); return SDL_hid_write(gs, b, (UIntPtr)64) >= 0; }
    static bool FullMode() { return Write(0xA2, 0x01, 0x00); }   // yellow: asks for reports that include the back buttons
    static void CloseGameSir() { if (gs != IntPtr.Zero) { if (buzzEnds > 0) Write(0xA2, 0x03, 0, 0); SDL_hid_close(gs); } gs = IntPtr.Zero; gsState = new PadState(); lastPacket = -1; buzzEnds = 0; }

    static void FindGameSir()
    {
        IntPtr list = SDL_hid_enumerate(0x3537, 0); var found = new List<IntPtr>();
        for (IntPtr d = list; d != IntPtr.Zero; d = Marshal.ReadIntPtr(d, 72))   // SDL_hid_device_info.next
        {
            int product = (ushort)Marshal.ReadInt16(d, 10), page = (ushort)Marshal.ReadInt16(d, 48);
            if (Yellow.Contains(product) || page == 0xFFF0 && (G7.Contains(product) || Tarantula.Contains(product) || Cyclone.Contains(product))) found.Add(d);
        }
        parts = found.Count;
        for (int i = 0; i < parts && gs == IntPtr.Zero; i++)
        {
            IntPtr d = found[(i + skip) % parts]; gsProduct = (ushort)Marshal.ReadInt16(d, 10); green = !Yellow.Contains(gsProduct);
            gs = SDL_hid_open_path(Marshal.ReadIntPtr(d, 0));
            if (gs != IntPtr.Zero && !green && !FullMode()) CloseGameSir();   // Windows refuses the message on every part of the controller but the right one
        }
        SDL_hid_free_enumeration(list);
    }

    static PadState GameSir(long now, bool want)
    {
        if (IntPtr.Size != 8) return new PadState();
        uint change = SDL_hid_device_change_count(); if (change != seenChange) { seenChange = change; scanUntil = now + 6000; }
        if (gs == IntPtr.Zero)
        {
            if (now >= scanUntil || now < nextScan) return gsState;
            nextScan = now + 1000; FindGameSir(); if (gs == IntPtr.Zero) return gsState;
            opened = now; nextMessage = green ? 0 : now + 2000;
        }
        if (green && !want) { opened = now; nextMessage = 0; lastPacket = -1; return gsState = new PadState(); }
        int n; PadState s;
        while ((n = SDL_hid_read_timeout(gs, packet, (UIntPtr)64, 0)) > 0) if (green ? ParseGreen(packet, n, gsProduct, out s) : Parse(packet, n, out s)) { gsState = s; lastPacket = now; }
        if (n < 0) { CloseGameSir(); scanUntil = now + 6000; return gsState; }
        if (green)
        {
            if (now >= nextMessage) { nextMessage = now + 500; Write(0x0F, 0xF2, 0x00); }   // "still listening"
            if (lastPacket < 0 || now - lastPacket > 300) gsState = new PadState();          // silent: go by what it sends as Xbox
            if (parts > 1 && lastPacket < 0 && now - opened > 3000) { skip++; CloseGameSir(); scanUntil = now + 6000; }   // some models have a second, empty channel
            return gsState;
        }
        if (lastPacket < 0 || now - lastPacket > 2000)   // asleep, or it woke up in its simple mode
        {
            gsState = new PadState(); if (now >= nextMessage) { nextMessage = now + 2000; FullMode(); }
        }
        if (buzzEnds > 0 && now >= buzzEnds) { buzzEnds = 0; Write(0xA2, 0x03, 0, 0); }
        return gsState;
    }

    static readonly int[] Face = { Pad.X, Pad.A, Pad.B, Pad.Y }, Middle = { Pad.LB, Pad.RB, Pad.LT, Pad.RT, Pad.View, Pad.Menu, Pad.LS, Pad.RS }, More = { 0, Pad.Share, 0, Pad.L4, Pad.R4 }, Claw = { Pad.E1, Pad.E2, Pad.E3, Pad.E4, Pad.E5, Pad.E6, Pad.E7 };
    static int Pick(int value, int[] bits) { int r = 0; for (int i = 0; i < bits.Length; i++) if ((value >> i & 1) != 0) r |= bits[i]; return r; }
    // Bytes 54 to 63 are the controls as they are pressed, before the controller applies its own remapping.
    public static bool ParseGreen(byte[] b, int n, int product, out PadState s)
    {
        s = new PadState(); if (n < 64 || b[0] != 0x12 || (b[1] | b[2] | b[3] | b[4]) == 0) return false;   // all zero: nobody holds the controller
        bool claw = Tarantula.Contains(product), g7 = G7.Contains(product); int hat = b[58] & 15, lt = claw ? b[62] : b[61], rt = claw ? b[63] : b[62];
        s.Connected = true; s.Extras = Pad.Share | Pad.L4 | Pad.R4 | (g7 ? Pad.L5 | Pad.R5 : 0) | (claw ? Pick(0x7F, Claw) : 0);
        s.Buttons = (hat < 8 ? Hat[hat + 1] : 0) | Pick(b[58] >> 4, Face) | Pick(b[59], Middle) | Pick(b[60], More) | (lt > 30 ? Pad.LT : 0) | (rt > 30 ? Pad.RT : 0)
            | (g7 && (b[63] & 1) != 0 ? Pad.L5 : 0) | (g7 && (b[63] & 2) != 0 ? Pad.R5 : 0) | (claw ? Pick(b[61], Claw) : 0);
        s.LX = Stick(b[1]); s.LY = Flip(Stick(b[2])); s.RX = Stick(b[3]); s.RY = Flip(Stick(b[4]));
        return true;
    }
    static short Stick(byte v) { return (short)Math.Max(-32768, Math.Min(32767, (v - 128) * 258)); }

    static readonly int[] Hat = { 0, Pad.Up, Pad.Up | Pad.Right, Pad.Right, Pad.Down | Pad.Right, Pad.Down, Pad.Down | Pad.Left, Pad.Left, Pad.Up | Pad.Left };
    static readonly int[] First = { Pad.A, Pad.B, 0, Pad.X, Pad.Y, 0, Pad.LB, Pad.RB }, Second = { 0, 0, Pad.View, Pad.Menu, 0, Pad.LS, Pad.RS, Pad.Share };
    public static bool Parse(byte[] b, int n, out PadState s)
    {
        s = new PadState(); int o = n > 0 && b[0] == 0x43 ? 1 : 0;   // some connections put a report number first
        if (n < o + 16 || b[o] != 0xA1 || b[o + 1] != 0xC8) return false;
        o += 2; s.Connected = true; s.Extras = Pad.Share | Pad.L4 | Pad.R4 | Pad.L5 | Pad.R5;
        for (int i = 0; i < 8; i++) { if ((b[o] >> i & 1) != 0) s.Buttons |= First[i]; if ((b[o + 1] >> i & 1) != 0) s.Buttons |= Second[i]; }
        int hat = b[o + 2] & 15; if (hat < Hat.Length) s.Buttons |= Hat[hat];
        s.Buttons |= ((b[o + 2] & 0x40) != 0 ? Pad.L4 : 0) | ((b[o + 2] & 0x80) != 0 ? Pad.R4 : 0) | ((b[o + 3] & 1) != 0 ? Pad.L5 : 0) | ((b[o + 3] & 2) != 0 ? Pad.R5 : 0)
            | (b[o + 12] > 30 ? Pad.LT : 0) | (b[o + 13] > 30 ? Pad.RT : 0);
        s.LX = Big(b, o + 4); s.LY = Big(b, o + 6); s.RX = Big(b, o + 8); s.RY = Big(b, o + 10);
        return true;
    }
    static short Big(byte[] b, int i) { return (short)(b[i] << 8 | b[i + 1]); }

    public static void Buzz(ushort power, int ms, long now)
    {
        foreach (var p in pads.Values) SDL_RumbleGamepad(p, power, power, (uint)ms);
        if (gsState.Connected && !green) { Write(0xA2, 0x03, (byte)(power >> 8), (byte)(power >> 8)); buzzEnds = now + ms; }
    }
}
