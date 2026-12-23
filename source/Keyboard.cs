// The on-screen keyboard. Windows has its own, but it ignores clicks from programs without administrator rights.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

public class KeyboardForm : Form
{
    public class K { public string Text, Send; public byte Vk; public float X, Y, W; }

    // Rows of characters, normal then shifted; a space separates keys.
    static readonly string[][] English = {
        new[] { "1 2 3 4 5 6 7 8 9 0 -", "! @ # $ % ^ & * ( ) _" },
        new[] { "q w e r t y u i o p", "Q W E R T Y U I O P" },
        new[] { "a s d f g h j k l '", "A S D F G H J K L \"" },
        new[] { "z x c v b n m , . /", "Z X C V B N M ; : ?" } };
    static readonly string[][] ArabicRows = {
        new[] { "1 2 3 4 5 6 7 8 9 0 -", "! @ # $ % ^ & * ( ) _" },
        new[] { "ض ص ث ق ف غ ع ه خ ح ج د", "ذ ّ َ ً ُ ٌ ِ ٍ ْ ـ [ ]" },
        new[] { "ش س ي ب ل ا ت ن م ك ط", "أ إ آ ء ؤ ئ ى ة لا ؛ :" },
        new[] { "ذ ئ ء ؤ ر لا ى ة و ز ظ", "« » / \\ + = ، . ؟ \" '" } };

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int L, T, R, B; }
    readonly List<K> keys = new List<K>();
    bool shift, arabic; K hot, down;
    public volatile bool IsUp;

    public KeyboardForm()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "Gopher plus keyboard";
        DoubleBuffered = true; BackColor = Color.FromArgb(21, 23, 26);
        IntPtr h = Handle;   // made now, so other threads can call this window before it is first shown
    }
    // Never takes the focus: the text box being typed in keeps it. (Setting TopMost on the form would take it, so 0x8 is here instead.)
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x8; return p; } }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } base.WndProc(ref m); }

    public void Open(Point near)
    {
        arabic = Lang.Arabic; shift = false;
        var a = Screen.FromPoint(near).WorkingArea; int w = Math.Min(a.Width, Math.Max(a.Width * 6 / 10, 640)), h = Math.Min(w * 36 / 100, a.Height / 2);
        int top = a.Bottom - h - 8; if (near.Y > top - 20) top = a.Top + 8;   // not over the text box itself
        Bounds = new Rectangle(a.Left + (a.Width - w) / 2, top, w, h);
        Build(); Show(); IsUp = true;
    }
    public void Shut() { Hide(); IsUp = false; }

    void Build()
    {
        keys.Clear(); hot = down = null; var rows = arabic ? ArabicRows : English;
        for (int r = 0; r < 4; r++)
        {
            var row = new List<K>();
            if (r == 3) row.Add(new K { Text = "⇧", Send = "shift", W = 1.5f });
            foreach (var c in rows[r][shift ? 1 : 0].Split(' ')) row.Add(new K { Text = c.Length == 1 && c[0] >= 0x64B && c[0] <= 0x652 ? "ـ" + c : c, Send = c, W = 1 });
            if (r == 0) row.Add(new K { Text = "⌫", Vk = 0x08, W = 1.6f });
            if (r == 2) row.Add(new K { Text = "↵", Vk = 0x0D, W = 1.6f });
            Line(row, r);
        }
        Line(new List<K> { new K { Text = arabic ? "English" : "عربي", Send = "lang", W = 1.8f }, new K { Text = "@", Send = "@", W = 1 }, new K { Text = ".com", Send = ".com", W = 1.2f }, new K { Text = "", Vk = 0x20, W = 5 },
            new K { Text = "←", Vk = 0x25, W = 1 }, new K { Text = "→", Vk = 0x27, W = 1 }, new K { Text = "✕", Send = "hide", W = 1.2f } }, 4);
        Invalidate();
    }
    void Line(List<K> row, int r) { float sum = row.Sum(k => k.W), x = 0; foreach (var k in row) { k.X = x / sum; k.W /= sum; x += k.W * sum; k.Y = r / 5f; keys.Add(k); } }

    RectangleF Box(K k) { float g = Width * 0.004f; return new RectangleF(g + k.X * (Width - 2 * g) + g, g + k.Y * (Height - 2 * g) + g, k.W * (Width - 2 * g) - 2 * g, (Height - 2 * g) / 5 - 2 * g); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using (var font = new Font("Segoe UI", Height / 5f * 0.36f, FontStyle.Regular, GraphicsUnit.Pixel)) using (var small = new Font("Segoe UI", Height / 5f * 0.27f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            foreach (var k in keys)
            {
                var b = Box(k); bool lit = k == down || k.Send == "shift" && shift;
                using (var brush = new SolidBrush(lit ? Color.FromArgb(200, 65, 11) : k == hot ? Color.FromArgb(86, 92, 101) : k.Vk != 0 || k.Send == "shift" || k.Send == "lang" || k.Send == "hide" ? Color.FromArgb(38, 42, 47) : Color.FromArgb(56, 61, 68)))
                using (var p = Round(b, Height * 0.018f)) g.FillPath(brush, p);
                g.DrawString(k.Text, k.Text.Length > 2 ? small : font, Brushes.White, b, f);
            }
    }
    static GraphicsPath Round(RectangleF r, float d) { d *= 2; var p = new GraphicsPath(); p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p; }

    K At(Point p) { return keys.FirstOrDefault(k => { var b = Box(k); b.Inflate(Width * 0.004f, Width * 0.004f); return b.Contains(p); }); }
    protected override void OnMouseMove(MouseEventArgs e) { var k = At(e.Location); if (k != hot) { hot = k; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { hot = null; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { down = null; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = At(e.Location); Invalidate(); if (down != null) Press(down); } }

    void Press(K k)
    {
        if (k.Vk != 0) { global::Send.Key(k.Vk, false); global::Send.Key(k.Vk, true); return; }
        if (k.Send == "hide") { Shut(); return; }
        if (k.Send == "shift") { shift = !shift; Build(); return; }
        if (k.Send == "lang") { arabic = !arabic; shift = false; Build(); return; }
        global::Send.Text(k.Send);
        if (shift) { shift = false; Build(); }
    }
    public K Find(string send) { return keys.FirstOrDefault(k => k.Send == send); }
    public Point Middle(K k) { var b = Box(k); return new Point((int)(b.X + b.Width / 2), (int)(b.Y + b.Height / 2)); }
}

// Finds out whether a click landed in a place to type, through Windows' accessibility interface.
public static class TextBoxes
{
    [ComImport, Guid("ff48dba4-60ef-4201-aa87-54103eef594e")] class Automation { }
    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAutomation { void _1(); void _2(); void _3(); IElement ElementFromHandle(IntPtr window); void _5(); IElement GetFocusedElement(); }
    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IElement
    {
        void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7();
        [return: MarshalAs(UnmanagedType.Struct)] object GetCurrentPropertyValue(int property);
        void _9(); void _10(); void _11(); void _12(); void _13();
        [return: MarshalAs(UnmanagedType.IUnknown)] object GetCurrentPattern(int pattern);
    }
    [ComImport, Guid("32eba289-3583-42c9-9c59-3b6d9a1e9b6a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITextPattern { void _1(); void _2(); void _3(); void _4(); IRange DocumentRange(); }
    [ComImport, Guid("a543cc6a-f4ae-494b-8239-c814481187a8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRange { void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); [return: MarshalAs(UnmanagedType.Struct)] object GetAttributeValue(int attribute); }

    [StructLayout(LayoutKind.Sequential)] struct GuiInfo { public int Size, Flags; public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret; public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);

    static IAutomation automation;

    // Is the focus now in a place to type, under this point?
    public static bool At(int x, int y)
    {
        try
        {
            if (automation == null) automation = (IAutomation)new Automation();
            var e = automation.GetFocusedElement(); if (e == null) return false;
            var r = e.GetCurrentPropertyValue(30001) as double[];
            return r != null && x >= r[0] && x < r[0] + r[2] && y >= r[1] && y < r[1] + r[3] && IsText(e);
        }
        catch (Exception) { return false; }   // the other program may close or hang at any point in here
    }
    public static bool Focused() { if (automation == null) automation = (IAutomation)new Automation(); return IsText(automation.GetFocusedElement()); }

    static bool IsText(IElement e)
    {
        int type = (int)e.GetCurrentPropertyValue(30003); bool hasText = (bool)e.GetCurrentPropertyValue(30040);
        const int Edit = 50004, Document = 50030, ComboBox = 50003, Group = 50026;
        if (type == Edit || type == Document || (type == ComboBox || type == Group) && hasText)
        {
            if (!(bool)e.GetCurrentPropertyValue(30010)) return false;
            if ((bool)e.GetCurrentPropertyValue(30043)) return !(bool)e.GetCurrentPropertyValue(30046);
            if (hasText) { var readOnly = ((ITextPattern)e.GetCurrentPattern(10014)).DocumentRange().GetAttributeValue(40015); return readOnly is bool ? !(bool)readOnly : type == Edit; }
            return type == Edit;
        }
        var g = new GuiInfo(); g.Size = Marshal.SizeOf(typeof(GuiInfo));   // older programs: is there a typing caret?
        return GetGUIThreadInfo(0, ref g) && g.Caret != IntPtr.Zero;
    }
}
