// Swappr: swap two windows in one move.
//  - Drag any window and drop it on the round badge shown over another window.
//  - Or click the small lip on the left edge of the main screen: a map of all screens and their
//    windows opens, and windows can be dragged onto each other (swap) or onto a screen (move) there.
//  - Ctrl+Alt+S (or double-click the tray icon) swaps the last pair back.
// C# 5 on purpose: builds with the csc.exe that ships with Windows (see build.bat).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Swappr
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        public delegate bool EnumProc(IntPtr hwnd, IntPtr lp);

        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint evMin, uint evMax, IntPtr hmod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, IntPtr lp);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] static extern IntPtr GetClassLongPtr64(IntPtr h, int idx);
        [DllImport("user32.dll", EntryPoint = "GetClassLongW")] static extern uint GetClassLong32(IntPtr h, int idx);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromRect(ref RECT r, uint flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr wp, IntPtr lp, uint flags, uint timeout, out IntPtr result);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr mon, int type, out uint dpiX, out uint dpiY);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);

        public static IntPtr GetClassLongPtr(IntPtr h, int idx)
        {
            return IntPtr.Size == 8 ? GetClassLongPtr64(h, idx) : new IntPtr(unchecked((int)GetClassLong32(h, idx)));
        }

        public static RECT R(Rectangle r) { RECT x; x.L = r.Left; x.T = r.Top; x.R = r.Right; x.B = r.Bottom; return x; }
        public static Rectangle Rc(RECT r) { return Rectangle.FromLTRB(r.L, r.T, r.R, r.B); }

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
    }

    // Where a window sits: its visible frame, its monitor, and whether it is maximized.
    struct Slot
    {
        public Native.RECT Frame;
        public Native.RECT Work;
        public Native.RECT Mon;
        public IntPtr Monitor;
        public bool Max;
    }

    static class Win
    {
        // Visible frame (without the invisible resize borders), so Chrome/Electron and classic windows line up.
        public static Native.RECT Frame(IntPtr h)
        {
            Native.RECT r;
            if (Native.DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(Native.RECT))) == 0 && r.R > r.L && r.B > r.T)
                return r;
            Native.GetWindowRect(h, out r);
            return r;
        }

        public static Slot Capture(IntPtr h)
        {
            Slot s = new Slot();
            s.Frame = Frame(h);
            s.Max = Native.IsZoomed(h);
            s.Monitor = Native.MonitorFromRect(ref s.Frame, 2);
            Native.MONITORINFO mi = new Native.MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
            Native.GetMonitorInfo(s.Monitor, ref mi);
            s.Work = mi.rcWork;
            s.Mon = mi.rcMonitor;
            return s;
        }

        // A maximized slot on the given screen.
        public static Slot ScreenSlot(Screen sc)
        {
            Slot s = new Slot();
            s.Max = true;
            s.Work = Native.R(sc.WorkingArea);
            s.Mon = Native.R(sc.Bounds);
            s.Frame = s.Work;
            s.Monitor = Native.MonitorFromRect(ref s.Frame, 2);
            return s;
        }

        public static uint MonitorDpi(Native.RECT r)
        {
            uint x = 96, y = 96;
            try { Native.GetDpiForMonitor(Native.MonitorFromRect(ref r, 2), 0, out x, out y); } catch { }
            return x == 0 ? 96 : x;
        }

        public static float Scale(Rectangle r) { return MonitorDpi(Native.R(r)) / 96f; }

        static void PlaceFrame(IntPtr h, Native.RECT f)
        {
            // Twice: moving onto a monitor with another DPI makes the app rescale itself after the first move.
            for (int i = 0; i < 2; i++)
            {
                Native.RECT wr;
                Native.GetWindowRect(h, out wr);
                Native.RECT fb = Frame(h);
                int dl = Clamp(fb.L - wr.L), dt = Clamp(fb.T - wr.T), dr = Clamp(wr.R - fb.R), db = Clamp(wr.B - fb.B);
                Native.SetWindowPos(h, IntPtr.Zero, f.L - dl, f.T - dt, (f.R - f.L) + dl + dr, (f.B - f.T) + dt + db,
                    Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
            }
        }

        static int Clamp(int v) { return v < 0 ? 0 : (v > 64 ? 64 : v); }

        public static void Apply(IntPtr h, Slot s)
        {
            if (Native.IsIconic(h) || Native.IsZoomed(h)) Native.ShowWindow(h, 9); // SW_RESTORE
            if (s.Max)
            {
                // Park a restored-size frame on the target monitor first, then maximize there.
                Native.RECT w = s.Work;
                int iw = (w.R - w.L) * 3 / 4, ih = (w.B - w.T) * 3 / 4;
                Native.RECT t;
                t.L = w.L + (w.R - w.L - iw) / 2; t.T = w.T + (w.B - w.T - ih) / 2;
                t.R = t.L + iw; t.B = t.T + ih;
                PlaceFrame(h, t);
                Native.ShowWindow(h, 3); // SW_MAXIMIZE
            }
            else PlaceFrame(h, s.Frame);
        }

        public static void Raise(IntPtr h)
        {
            Native.SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        // a = the window that was dragged, slotA = where it was before the drag, b = the drop target.
        public static bool Swap(IntPtr a, Slot slotA, IntPtr b)
        {
            if (a == b || !Native.IsWindow(a) || !Native.IsWindow(b)) return false;
            Slot slotB = Capture(b);
            Apply(b, slotA);
            Apply(a, slotB);
            Raise(b);
            Raise(a);
            return true;
        }

        public static void Activate(IntPtr h)
        {
            if (Native.IsIconic(h)) Native.ShowWindow(h, 9);
            Native.SetForegroundWindow(h);
        }

        static readonly string[] ShellClasses = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow" };

        public static bool IsShell(IntPtr h)
        {
            StringBuilder cls = new StringBuilder(256);
            Native.GetClassName(h, cls, 256);
            return Array.IndexOf(ShellClasses, cls.ToString()) >= 0;
        }

        public static uint Pid(IntPtr h)
        {
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            return pid;
        }

        public static bool IsCandidate(IntPtr h, uint myPid)
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return false;
            int cloaked;
            if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return false;
            int ex = Native.GetWindowLong(h, -20);
            bool appWin = (ex & 0x40000) != 0;
            if ((ex & 0x80) != 0 && !appWin) return false;           // tool window
            if ((ex & 0x08000000) != 0) return false;                  // no-activate overlay
            if (Native.GetWindow(h, 4) != IntPtr.Zero && !appWin) return false; // owned popup/dialog
            if (Native.GetWindowTextLength(h) == 0) return false;
            if (IsShell(h)) return false;
            if (Pid(h) == myPid) return false;
            Native.RECT f = Frame(h);
            return (f.R - f.L) >= 160 && (f.B - f.T) >= 120;
        }

        // All normal app windows, top-most first.
        public static List<IntPtr> All(uint myPid)
        {
            List<IntPtr> res = new List<IntPtr>();
            Native.EnumWindows(delegate (IntPtr h, IntPtr lp)
            {
                if (IsCandidate(h, myPid)) res.Add(h);
                return true;
            }, IntPtr.Zero);
            return res;
        }

        // Windows the user can see right now (centre not covered by a window above), top-most first.
        public static List<IntPtr> Targets(IntPtr exclude, uint myPid)
        {
            List<IntPtr> res = new List<IntPtr>();
            List<Native.RECT> cover = new List<Native.RECT>();
            foreach (IntPtr h in All(myPid))
            {
                if (h == exclude) continue;
                Native.RECT f = Frame(h);
                int cx = (f.L + f.R) / 2, cy = (f.T + f.B) / 2;
                bool covered = false;
                foreach (Native.RECT c in cover)
                    if (cx >= c.L && cx < c.R && cy >= c.T && cy < c.B) { covered = true; break; }
                cover.Add(f);
                if (!covered) res.Add(h);
            }
            return res;
        }

        public static string Title(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(256);
            Native.GetWindowText(h, sb, 256);
            return sb.ToString();
        }

        static readonly Dictionary<IntPtr, Bitmap> icons = new Dictionary<IntPtr, Bitmap>();

        public static Bitmap Icon(IntPtr h)
        {
            Bitmap bmp;
            if (icons.TryGetValue(h, out bmp)) return bmp;
            if (icons.Count > 300) icons.Clear();
            bmp = null;
            try
            {
                IntPtr hi = IntPtr.Zero, res;
                int[] kinds = { 1, 2, 0 }; // ICON_BIG, ICON_SMALL2, ICON_SMALL
                foreach (int k in kinds)
                {
                    if (Native.SendMessageTimeout(h, 0x7F, new IntPtr(k), IntPtr.Zero, 0x2, 40, out res) != IntPtr.Zero && res != IntPtr.Zero) { hi = res; break; }
                }
                if (hi == IntPtr.Zero) hi = Native.GetClassLongPtr(h, -14);
                if (hi == IntPtr.Zero) hi = Native.GetClassLongPtr(h, -34);
                if (hi != IntPtr.Zero)
                {
                    using (Icon ic = System.Drawing.Icon.FromHandle(hi)) bmp = new Bitmap(ic.ToBitmap());
                }
                else
                {
                    string exe = ExePath(Pid(h));
                    if (exe != null)
                        using (Icon ic = System.Drawing.Icon.ExtractAssociatedIcon(exe)) bmp = ic.ToBitmap();
                }
            }
            catch { bmp = null; }
            icons[h] = bmp;
            return bmp;
        }

        static string ExePath(uint pid)
        {
            IntPtr p = Native.OpenProcess(0x1000, false, pid);
            if (p == IntPtr.Zero) return null;
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                int n = sb.Capacity;
                return Native.QueryFullProcessImageName(p, 0, sb, ref n) ? sb.ToString() : null;
            }
            finally { Native.CloseHandle(p); }
        }
    }

    // Small rolling log next to the exe (swappr.log), so a bad swap can be diagnosed afterwards.
    static class Log
    {
        static readonly string path = Path.Combine(Application.StartupPath, "swappr.log");

        public static void Write(string line)
        {
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length > 200000) File.Delete(path);
                File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff ") + line + Environment.NewLine);
            }
            catch { }
        }

        public static string Describe(IntPtr h, Slot s)
        {
            string t = Win.Title(h);
            if (t.Length > 40) t = t.Substring(0, 40) + "...";
            return string.Format("\"{0}\" [{1},{2} {3}x{4}]{5}", t, s.Frame.L, s.Frame.T, s.Frame.R - s.Frame.L, s.Frame.B - s.Frame.T, s.Max ? " max" : "");
        }
    }

    // swappr.ini next to the exe: only remembers where the lip sits.
    static class Settings
    {
        static readonly string path = Path.Combine(Application.StartupPath, "swappr.ini");
        public static float LipY = 0.35f;

        public static void Load()
        {
            try
            {
                if (!File.Exists(path)) return;
                foreach (string line in File.ReadAllLines(path))
                {
                    string[] kv = line.Split('=');
                    float f;
                    if (kv.Length == 2 && kv[0].Trim() == "lipY" && float.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f))
                        LipY = Math.Max(0f, Math.Min(1f, f));
                }
            }
            catch { }
        }

        public static void Save()
        {
            try { File.WriteAllText(path, "lipY=" + LipY.ToString("0.0000", CultureInfo.InvariantCulture) + Environment.NewLine); } catch { }
        }
    }

    static class Art
    {
        public static readonly Color Accent = Color.FromArgb(226, 93, 80);
        public static readonly Color Ink = Color.FromArgb(24, 24, 31);

        public static void Arrows(Graphics g, float x, float y, float size, Color c)
        {
            using (Pen p = new Pen(c, Math.Max(1.6f, size / 14f)))
            {
                p.StartCap = LineCap.Round;
                p.CustomEndCap = new AdjustableArrowCap(2.6f, 2.6f, true);
                float x1 = x + size * 0.26f, x2 = x + size * 0.74f, y1 = y + size * 0.39f, y2 = y + size * 0.61f;
                g.DrawLine(p, x1, y1, x2, y1);
                g.DrawLine(p, x2, y2, x1, y2);
            }
        }

        public static Icon TrayIcon()
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(Accent)) g.FillEllipse(b, 1, 1, 30, 30);
                Arrows(g, 0, 0, 32, Color.White);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Max(0.1f, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // A borderless, never-activating, always-on-top window.
    class Floating : Form
    {
        public Floating()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false; // topmost comes from WS_EX_TOPMOST; TopMost=true would activate the window
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80 | 0x8; // NOACTIVATE | TOOLWINDOW | TOPMOST
                return cp;
            }
        }

        public void ShowQuiet()
        {
            if (!Visible) { Show(); }
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        public Rectangle ScreenRect()
        {
            Native.RECT r;
            Native.GetWindowRect(Handle, out r);
            return Native.Rc(r);
        }
    }

    // The round drop target drawn in the middle of each other visible window while a drag is going on.
    class Badge : Floating
    {
        public readonly IntPtr Target;
        bool hot;

        public Badge(IntPtr target, Native.RECT f, int size)
        {
            Target = target;
            BackColor = Art.Ink;
            Bounds = new Rectangle((f.L + f.R) / 2 - size / 2, (f.T + f.B) / 2 - size / 2, size, size);
            GraphicsPath p = new GraphicsPath();
            p.AddEllipse(0, 0, size, size);
            Region = new Region(p);
        }

        public bool Contains(Native.POINT pt)
        {
            Rectangle r = ScreenRect();
            int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2, rad = r.Width / 2 + 6;
            long dx = pt.X - cx, dy = pt.Y - cy;
            return dx * dx + dy * dy <= (long)rad * rad;
        }

        public void SetHot(bool v)
        {
            if (v == hot) return;
            hot = v;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int s = Width;
            float ring = Math.Max(2f, s / 36f);
            using (SolidBrush b = new SolidBrush(hot ? Art.Accent : Art.Ink))
                g.FillEllipse(b, 0, 0, s, s);
            using (Pen p = new Pen(hot ? Color.White : Color.FromArgb(150, 255, 255, 255), ring))
                g.DrawEllipse(p, ring / 2 + 1, ring / 2 + 1, s - ring - 2, s - ring - 2);
            Art.Arrows(g, 0, 0, s, Color.White);
        }
    }

    // The small pill on the left edge of the main screen. Drag it up/down; click it to open the map.
    class Lip : Floating
    {
        readonly App app;
        float s;
        bool hover, down, dragging;
        int downY, downTop;
        public bool Open;

        public Lip(App app)
        {
            this.app = app;
            Cursor = Cursors.Hand;
            Place();
        }

        int W { get { return (int)Math.Round((hover || Open || dragging ? 11 : 6) * s); } }
        int H { get { return (int)Math.Round(64 * s); } }

        public void Place()
        {
            Screen p = Screen.PrimaryScreen;
            s = Win.Scale(p.Bounds);
            Rectangle w = p.WorkingArea;
            int top = w.Top + (int)Math.Round((w.Height - H) * Settings.LipY);
            Bounds = new Rectangle(p.Bounds.Left, top, W, H);
            Region = new Region(Art.Round(new RectangleF(-W, 0, W * 2, H), W));
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Place(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; if (!down) Place(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { down = true; dragging = false; downY = Cursor.Position.Y; downTop = Top; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (down)
            {
                int dy = Cursor.Position.Y - downY;
                if (!dragging && Math.Abs(dy) > 3 * s) dragging = true;
                if (dragging)
                {
                    Rectangle w = Screen.PrimaryScreen.WorkingArea;
                    int top = Math.Max(w.Top, Math.Min(w.Bottom - H, downTop + dy));
                    Settings.LipY = w.Height > H ? (float)(top - w.Top) / (w.Height - H) : 0f;
                    Place();
                    if (app != null) app.LipMoved();
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && down)
            {
                down = false;
                if (dragging) { dragging = false; Settings.Save(); Place(); }
                else if (app != null) app.TogglePanel();
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Open ? Art.Accent : (hover || dragging ? Color.FromArgb(62, 62, 76) : Color.FromArgb(40, 40, 50)));
            using (Pen p = new Pen(Color.FromArgb(Open ? 160 : 90, 255, 255, 255), Math.Max(1f, s)))
                g.DrawPath(p, Art.Round(new RectangleF(-W, 0.5f, W * 2 - 0.5f, H - 1f), W));
            if (hover || Open || dragging)
            {
                float x = W / 2f - 0.5f;
                using (Pen p = new Pen(Color.FromArgb(200, 255, 255, 255), Math.Max(1.5f, 2 * s)))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    g.DrawLine(p, x, H * 0.36f, x, H * 0.64f);
                }
            }
        }
    }

    // The mini map: every screen with the windows on it, in the same layout as the real desk.
    class MapPanel : Floating
    {
        class Mon { public Screen Screen; public RectangleF Map; }
        class Item { public IntPtr H; public string Title; public RectangleF Map; public Mon Mon; public Bitmap Icon; }

        readonly App app;
        readonly List<Mon> mons = new List<Mon>();
        readonly List<Item> items = new List<Item>(); // top-most first
        float s, pad, hintH;
        Font font, hintFont;

        Item press, hoverItem, targetItem;
        Mon targetMon;
        Point pressPt, mousePt;
        bool dragging;

        public bool Busy { get { return press != null; } }

        public MapPanel(App app)
        {
            this.app = app;
            BackColor = Art.Ink;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int round = 2; // DWMWCP_ROUND (Windows 11)
            try { Native.DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
        }

        public void Reload()
        {
            Screen primary = Screen.PrimaryScreen;
            float ns = Win.Scale(primary.Bounds);
            if (font == null || Math.Abs(ns - s) > 0.01f)
            {
                s = ns;
                font = new Font("Segoe UI", 12f * s, FontStyle.Regular, GraphicsUnit.Pixel);
                hintFont = new Font("Segoe UI", 11f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            }
            pad = 14 * s;
            hintH = 24 * s;

            Rectangle u = Rectangle.Empty;
            foreach (Screen sc in Screen.AllScreens) u = u.IsEmpty ? sc.Bounds : Rectangle.Union(u, sc.Bounds);
            float maxW = 520 * s, maxH = 420 * s;
            float k = Math.Min(maxW / u.Width, maxH / u.Height);

            mons.Clear();
            foreach (Screen sc in Screen.AllScreens)
            {
                Mon m = new Mon();
                m.Screen = sc;
                m.Map = MapRect(sc.Bounds, u, k);
                m.Map.Inflate(-3 * s, -3 * s);
                mons.Add(m);
            }

            items.Clear();
            foreach (IntPtr h in Win.All(app != null ? app.Pid : (uint)Process.GetCurrentProcess().Id))
            {
                Rectangle f = Native.Rc(Win.Frame(h));
                Item it = new Item();
                it.H = h;
                it.Title = Plain(Win.Title(h));
                it.Map = MapRect(f, u, k);
                it.Map.Inflate(-2.5f * s, -2.5f * s);
                Screen sc = Screen.FromRectangle(f);
                foreach (Mon m in mons) if (m.Screen.DeviceName == sc.DeviceName) it.Mon = m;
                if (it.Mon == null) continue;
                it.Map.Intersect(it.Mon.Map);
                if (it.Map.Width < 4 || it.Map.Height < 4) continue;
                it.Icon = Win.Icon(h);
                items.Add(it);
            }

            Size = new Size((int)Math.Ceiling(u.Width * k + pad * 2), (int)Math.Ceiling(u.Height * k + pad * 2 + hintH));
            Invalidate();
        }

        // Drop emoji (Segoe UI draws them as empty boxes).
        static string Plain(string t)
        {
            StringBuilder sb = new StringBuilder(t.Length);
            foreach (char c in t)
                if (!char.IsSurrogate(c) && c != '\uFE0F' && c != '\u200D') sb.Append(c);
            return sb.ToString().Trim();
        }

        RectangleF MapRect(Rectangle r, Rectangle u, float k)
        {
            return new RectangleF(pad + (r.Left - u.Left) * k, pad + (r.Top - u.Top) * k, r.Width * k, r.Height * k);
        }

        Item HitItem(PointF p, Item skip)
        {
            foreach (Item it in items)
                if (it != skip && it.Map.Contains(p)) return it;
            return null;
        }

        Mon HitMon(PointF p)
        {
            foreach (Mon m in mons) if (m.Map.Contains(p)) return m;
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                press = HitItem(e.Location, null);
                pressPt = mousePt = e.Location;
                dragging = false;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            mousePt = e.Location;
            if (press != null)
            {
                if (!dragging && (Math.Abs(e.X - pressPt.X) > 4 * s || Math.Abs(e.Y - pressPt.Y) > 4 * s)) dragging = true;
                if (dragging)
                {
                    targetItem = HitItem(e.Location, press);
                    targetMon = targetItem == null ? HitMon(e.Location) : null;
                    if (targetMon == press.Mon) targetMon = null;
                }
            }
            else hoverItem = HitItem(e.Location, null);
            Invalidate();
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hoverItem = null;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && press != null)
            {
                Item p = press, t = targetItem;
                Mon m = targetMon;
                bool wasDrag = dragging;
                press = targetItem = null;
                targetMon = null;
                dragging = false;
                if (app != null)
                {
                    if (!wasDrag) app.FocusWindow(p.H);
                    else if (t != null) app.SwapWindows(p.H, t.H);
                    else if (m != null) app.MoveToScreen(p.H, m.Screen);
                }
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e) { Draw(e.Graphics); }

        public void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Art.Ink);

            foreach (Mon m in mons)
            {
                bool hot = dragging && m == targetMon;
                using (GraphicsPath path = Art.Round(m.Map, 7 * s))
                {
                    using (SolidBrush b = new SolidBrush(hot ? Color.FromArgb(70, Art.Accent) : Color.FromArgb(34, 34, 44))) g.FillPath(b, path);
                    using (Pen p = new Pen(hot ? Art.Accent : (m.Screen.Primary ? Color.FromArgb(110, 110, 130) : Color.FromArgb(62, 62, 76)), (hot ? 2f : 1.2f) * s)) g.DrawPath(p, path);
                }
            }

            for (int i = items.Count - 1; i >= 0; i--)
            {
                Item it = items[i];
                g.SetClip(it.Mon.Map);
                if (dragging && it == press)
                {
                    using (GraphicsPath path = Art.Round(it.Map, 5 * s))
                    using (Pen p = new Pen(Color.FromArgb(110, 255, 255, 255), 1.2f * s))
                    {
                        p.DashStyle = DashStyle.Dash;
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(28, 28, 36))) g.FillPath(b, path);
                        g.DrawPath(p, path);
                    }
                }
                else DrawItem(g, it, it.Map, dragging && it == targetItem, !dragging && it == hoverItem, false);
                g.ResetClip();
            }

            if (dragging && press != null)
            {
                RectangleF r = press.Map;
                r.Offset(mousePt.X - pressPt.X, mousePt.Y - pressPt.Y);
                DrawItem(g, press, r, false, false, true);
            }

            string hint = dragging ? (targetItem != null ? "drop to swap" : targetMon != null ? "drop to move to this screen" : "drop on a window or another screen")
                                   : "drag a window onto another to swap  ·  click to focus";
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 150, 165)))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(hint, hintFont, b, new RectangleF(0, Height - hintH - pad * 0.5f, Width, hintH), sf);
            }
        }

        void DrawItem(Graphics g, Item it, RectangleF r, bool target, bool hover, bool ghost)
        {
            using (GraphicsPath path = Art.Round(r, 5 * s))
            {
                Color fill = target ? Color.FromArgb(120, Art.Accent) : hover ? Color.FromArgb(70, 70, 88) : ghost ? Color.FromArgb(230, 66, 66, 84) : Color.FromArgb(52, 52, 66);
                Color line = target || ghost ? Art.Accent : hover ? Color.FromArgb(200, 200, 215) : Color.FromArgb(105, 105, 125);
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                using (Pen p = new Pen(line, (target || ghost ? 2f : 1.1f) * s)) g.DrawPath(p, path);
            }

            float icon = Math.Min(26 * s, Math.Min(r.Width, r.Height) * 0.5f);
            bool showText = r.Height >= icon + 22 * s && r.Width >= 48 * s;
            float blockH = icon + (showText ? 18 * s : 0);
            float iy = r.Y + (r.Height - blockH) / 2;
            if (it.Icon != null && icon >= 8)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(it.Icon, r.X + (r.Width - icon) / 2, iy, icon, icon);
            }
            if (showText)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(225, 225, 235)))
                using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    g.DrawString(it.Title, font, b, new RectangleF(r.X + 4 * s, iy + icon + 3 * s, r.Width - 8 * s, 16 * s), sf);
                }
            }
        }

        // For the self-test: is the window drawn at the centre of its own map tile (when not covered)?
        public int CheckHits(out int checkedCount)
        {
            int bad = 0;
            checkedCount = 0;
            for (int i = 0; i < items.Count; i++)
            {
                PointF c = new PointF(items[i].Map.X + items[i].Map.Width / 2, items[i].Map.Y + items[i].Map.Height / 2);
                bool covered = false;
                for (int j = 0; j < i; j++) if (items[j].Map.Contains(c)) covered = true;
                if (covered) continue;
                checkedCount++;
                if (HitItem(c, null) != items[i]) bad++;
            }
            return bad;
        }
    }

    class HotkeyWindow : NativeWindow
    {
        readonly Action onHotkey;
        public HotkeyWindow(Action onHotkey) { this.onHotkey = onHotkey; CreateHandle(new CreateParams()); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312) onHotkey();
            base.WndProc(ref m);
        }
    }

    class App : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "Swappr";

        readonly Native.WinEventProc proc; // kept in a field so the GC never collects the hook callback
        readonly IntPtr hook;
        readonly Control ui = new Control();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly HotkeyWindow hotkeys;
        readonly bool hotkeyOk;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();  // drag tracking
        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer(); // lip / panel upkeep
        readonly List<Badge> badges = new List<Badge>();
        readonly Lip lip;
        readonly MapPanel panel;
        public readonly uint Pid = (uint)Process.GetCurrentProcess().Id;

        IntPtr dragged;
        Slot dragSlot;
        bool badgesShown, mouseWasDown;
        int watchCount, refreshIn;
        IntPtr lastA, lastB;

        public App(bool quiet)
        {
            IntPtr force = ui.Handle; // create the handle so BeginInvoke works
            Settings.Load();

            proc = OnWinEvent;
            hook = Native.SetWinEventHook(0x000A, 0x000B, IntPtr.Zero, proc, 0, 0, 0x0002); // MOVESIZESTART..END, skip own process

            tick.Interval = 30;
            tick.Tick += delegate { OnTick(); };

            hotkeys = new HotkeyWindow(SwapBack);
            hotkeyOk = Native.RegisterHotKey(hotkeys.Handle, 1, 0x0001 | 0x0002 | 0x4000, 0x53); // Ctrl+Alt+S, no repeat

            MigrateAutostart();
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Swap back" + (hotkeyOk ? "   Ctrl+Alt+S" : ""), null, delegate { SwapBack(); });
            ToolStripMenuItem auto = new ToolStripMenuItem("Start with Windows");
            auto.Checked = IsAutostart();
            auto.Click += delegate { SetAutostart(!auto.Checked); auto.Checked = IsAutostart(); };
            menu.Items.Add(auto);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { Quit(); });

            tray.Icon = Art.TrayIcon();
            tray.Text = "Swappr";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { SwapBack(); };
            tray.Visible = true;

            lip = new Lip(this);
            lip.ShowQuiet();
            panel = new MapPanel(this);

            watch.Interval = 40;
            watch.Tick += delegate { Watch(); };
            watch.Start();
            SystemEvents.DisplaySettingsChanged += delegate { ui.BeginInvoke((MethodInvoker)delegate { lip.Place(); ClosePanel(); }); };

            if (!quiet)
                tray.ShowBalloonTip(4000, "Swappr is running",
                    "Drag a window onto the round badge over another window, or click the lip on the left edge." +
                    (hotkeyOk ? " Ctrl+Alt+S swaps back." : ""), ToolTipIcon.None);
        }

        // ---------- the lip and the map ----------

        public void TogglePanel()
        {
            if (panel.Visible) ClosePanel(); else OpenPanel();
        }

        void OpenPanel()
        {
            panel.Reload();
            PlacePanel();
            panel.ShowQuiet();
            lip.Open = true;
            lip.Place();
            refreshIn = 25;
        }

        void ClosePanel()
        {
            if (panel.Visible) panel.Hide();
            if (lip.Open) { lip.Open = false; lip.Place(); }
        }

        void PlacePanel()
        {
            Rectangle l = lip.ScreenRect();
            Rectangle w = Screen.PrimaryScreen.WorkingArea;
            float s = Win.Scale(Screen.PrimaryScreen.Bounds);
            int x = Screen.PrimaryScreen.Bounds.Left + (int)(20 * s);
            int y = l.Top + l.Height / 2 - panel.Height / 2;
            y = Math.Max(w.Top + (int)(8 * s), Math.Min(w.Bottom - panel.Height - (int)(8 * s), y));
            panel.Location = new Point(x, y);
        }

        public void LipMoved() { if (panel.Visible) PlacePanel(); }

        public void SwapWindows(IntPtr a, IntPtr b)
        {
            Slot sa = Win.Capture(a);
            if (Win.Swap(a, sa, b)) { lastA = a; lastB = b; }
            Log.Write("map swap: A " + Log.Describe(a, Win.Capture(a)) + " | B " + Log.Describe(b, Win.Capture(b)));
            refreshIn = 4;
        }

        public void MoveToScreen(IntPtr h, Screen sc)
        {
            if (!Native.IsWindow(h)) return;
            Win.Apply(h, Win.ScreenSlot(sc));
            Win.Raise(h);
            Log.Write("map move: " + Log.Describe(h, Win.Capture(h)) + " -> " + sc.DeviceName);
            refreshIn = 4;
        }

        public void FocusWindow(IntPtr h)
        {
            if (!Native.IsWindow(h)) return;
            Win.Activate(h);
            refreshIn = 4;
        }

        // Runs every 40 ms: closes the map on an outside click, refreshes it, hides the lip over full-screen apps.
        void Watch()
        {
            watchCount++;
            if (panel.Visible)
            {
                bool downNow = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0 || (Native.GetAsyncKeyState(0x02) & 0x8000) != 0;
                if (downNow && !mouseWasDown)
                {
                    Point c = Cursor.Position;
                    if (!panel.ScreenRect().Contains(c) && !lip.ScreenRect().Contains(c)) ClosePanel();
                }
                mouseWasDown = downNow;
                if (panel.Visible && !panel.Busy && --refreshIn <= 0)
                {
                    Size before = panel.Size;
                    panel.Reload();
                    if (panel.Size != before) PlacePanel();
                    refreshIn = 25;
                }
            }
            else mouseWasDown = false;

            if (watchCount % 12 == 0)
            {
                bool full = FullScreenOnMain();
                if (full && lip.Visible) { ClosePanel(); lip.Hide(); }
                else if (!full) lip.ShowQuiet();
            }
        }

        // A game or video that covers the whole main screen (not just maximized) hides the lip.
        bool FullScreenOnMain()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || Native.IsZoomed(fg) || Win.IsShell(fg) || Win.Pid(fg) == Pid) return false;
            Native.RECT f = Win.Frame(fg);
            Rectangle m = Screen.PrimaryScreen.Bounds;
            return f.L <= m.Left && f.T <= m.Top && f.R >= m.Right && f.B >= m.Bottom;
        }

        // ---------- drag a real window onto a badge ----------

        void OnWinEvent(IntPtr h, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || hwnd == IntPtr.Zero) return;
            if (ev == 0x000A) BeginDrag(hwnd);
            else if (ev == 0x000B) EndDrag(hwnd);
        }

        // True when the drag started on a resize border rather than the title bar.
        static bool IsResizeGrab(IntPtr hwnd)
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            int lp = unchecked((int)((((uint)p.Y & 0xFFFF) << 16) | ((uint)p.X & 0xFFFF)));
            IntPtr res;
            if (Native.SendMessageTimeout(hwnd, 0x0084, IntPtr.Zero, new IntPtr(lp), 0x0002, 150, out res) == IntPtr.Zero) return false;
            long ht = res.ToInt64();
            return ht == 4 || (ht >= 10 && ht <= 17);
        }

        void BeginDrag(IntPtr hwnd)
        {
            CloseBadges();
            if (IsResizeGrab(hwnd)) { dragged = IntPtr.Zero; return; }
            dragged = hwnd;
            dragSlot = Win.Capture(hwnd);
            badgesShown = false;
            Log.Write("drag start: " + Log.Describe(hwnd, dragSlot));
            tick.Start();
        }

        void OnTick()
        {
            if (dragged == IntPtr.Zero) { tick.Stop(); return; }
            if (!badgesShown)
            {
                // Wait until the window really moves, so a plain click on a title bar shows nothing.
                Native.RECT now = Win.Frame(dragged);
                Native.RECT was = dragSlot.Frame;
                if (now.L == was.L && now.T == was.T && now.R == was.R && now.B == was.B) return;
                ShowBadges();
            }
            Native.POINT p;
            Native.GetCursorPos(out p);
            foreach (Badge b in badges) b.SetHot(b.Contains(p));
        }

        void ShowBadges()
        {
            badgesShown = true;
            foreach (IntPtr t in Win.Targets(dragged, Pid))
            {
                Native.RECT f = Win.Frame(t);
                int size = (int)(84 * Win.MonitorDpi(f) / 96.0);
                Badge b = new Badge(t, f, size);
                b.ShowQuiet();
                badges.Add(b);
            }
        }

        void EndDrag(IntPtr hwnd)
        {
            if (hwnd != dragged) return;
            tick.Stop();
            IntPtr target = IntPtr.Zero;
            Native.POINT p;
            Native.GetCursorPos(out p);
            foreach (Badge b in badges) if (b.Contains(p)) { target = b.Target; break; }
            CloseBadges();
            IntPtr a = dragged;
            Slot s = dragSlot;
            dragged = IntPtr.Zero;
            Log.Write("drag end: " + (target == IntPtr.Zero ? "no badge" : "dropped on " + Log.Describe(target, Win.Capture(target))));
            if (target != IntPtr.Zero)
                ui.BeginInvoke((MethodInvoker)delegate { DoSwap(a, s, target); });
            refreshIn = 4;
        }

        void DoSwap(IntPtr a, Slot slotA, IntPtr b)
        {
            if (Win.Swap(a, slotA, b)) { lastA = a; lastB = b; }
            Log.Write("after swap: A " + Log.Describe(a, Win.Capture(a)) + " | B " + Log.Describe(b, Win.Capture(b)));
        }

        void SwapBack()
        {
            if (lastA == IntPtr.Zero || !Native.IsWindow(lastA) || !Native.IsWindow(lastB)) return;
            Win.Swap(lastA, Win.Capture(lastA), lastB);
            refreshIn = 4;
        }

        void CloseBadges()
        {
            foreach (Badge b in badges) { b.Close(); b.Dispose(); }
            badges.Clear();
            badgesShown = false;
        }

        // ---------- tray ----------

        static bool IsAutostart()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue(RunName) != null;
        }

        static void SetAutostart(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --autostart");
                else k.DeleteValue(RunName, false);
            }
        }

        // The first build was called WindowSwapper: carry its autostart entry over.
        static void MigrateAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null || k.GetValue("WindowSwapper") == null) return;
                    k.DeleteValue("WindowSwapper", false);
                }
                SetAutostart(true);
            }
            catch { }
        }

        void Quit()
        {
            CloseBadges();
            ClosePanel();
            watch.Stop();
            Native.UnhookWinEvent(hook);
            if (hotkeyOk) Native.UnregisterHotKey(hotkeys.Handle, 1);
            hotkeys.DestroyHandle();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { } // per-monitor v2: real pixels everywhere
            Application.EnableVisualStyles();

            if (args.Length > 0 && args[0] == "--selftest")
                return SelfTest.Run(Application.StartupPath);

            bool created;
            using (Mutex m = new Mutex(true, @"Local\SwapprSingleton", out created))
            {
                if (!created) return 0;
                bool quiet = args.Length > 0 && args[0] == "--autostart";
                Application.Run(new App(quiet));
            }
            return 0;
        }
    }

    // Opens throwaway windows on the side monitors (never the primary), runs the real swap code on them
    // and checks that frames and maximized state were exchanged. Also checks the lip and renders the map
    // to map-preview.png. Writes selftest.log; exit code = number of failures.
    static class SelfTest
    {
        class TestForm : Form
        {
            public TestForm(string name) { Text = name; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Color.FromArgb(40, 40, 52); }
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        static StringBuilder log = new StringBuilder();
        static int fails;

        static void Settle() { for (int i = 0; i < 12; i++) { Application.DoEvents(); Thread.Sleep(25); } }

        static string S(Native.RECT r) { return string.Format("[{0},{1} {2}x{3}]", r.L, r.T, r.R - r.L, r.B - r.T); }

        static bool Near(Native.RECT a, Native.RECT b)
        {
            return Math.Abs(a.L - b.L) <= 2 && Math.Abs(a.T - b.T) <= 2 && Math.Abs(a.R - b.R) <= 2 && Math.Abs(a.B - b.B) <= 2;
        }

        static void Check(bool ok, string what)
        {
            log.AppendLine((ok ? "  PASS " : "  FAIL ") + what);
            if (!ok) fails++;
        }

        static TestForm Open(string name, Rectangle r, bool max)
        {
            TestForm f = new TestForm(name);
            f.Bounds = r;
            f.Show();
            Settle();
            if (max) { Native.ShowWindow(f.Handle, 3); Settle(); }
            return f;
        }

        static Rectangle Box(Rectangle w, float fx, float fy, float fw, float fh)
        {
            return new Rectangle(w.X + (int)(w.Width * fx), w.Y + (int)(w.Height * fy), (int)(w.Width * fw), (int)(w.Height * fh));
        }

        static void Case(string title, Rectangle r1, bool max1, Rectangle r2, bool max2)
        {
            log.AppendLine(title);
            TestForm f1 = Open("swap test 1", r1, max1), f2 = Open("swap test 2", r2, max2);
            IntPtr a = f1.Handle, b = f2.Handle;
            Slot s1 = Win.Capture(a), s2 = Win.Capture(b);
            log.AppendLine("  before: A " + S(s1.Frame) + (s1.Max ? " max" : "") + "  B " + S(s2.Frame) + (s2.Max ? " max" : ""));

            Win.Swap(a, s1, b);
            Settle();
            Slot n1 = Win.Capture(a), n2 = Win.Capture(b);
            log.AppendLine("  after:  A " + S(n1.Frame) + (n1.Max ? " max" : "") + "  B " + S(n2.Frame) + (n2.Max ? " max" : ""));
            Check(n1.Max == s2.Max && n2.Max == s1.Max, "maximized state exchanged");
            Check(n1.Monitor == s2.Monitor && n2.Monitor == s1.Monitor, "monitors exchanged");
            if (!s1.Max) Check(Near(n2.Frame, s1.Frame), "B took A's frame");
            if (!s2.Max) Check(Near(n1.Frame, s2.Frame), "A took B's frame");

            Win.Swap(a, Win.Capture(a), b); // swap back, as Ctrl+Alt+S does
            Settle();
            Slot r1n = Win.Capture(a), r2n = Win.Capture(b);
            Check(r1n.Max == s1.Max && r2n.Max == s2.Max && r1n.Monitor == s1.Monitor && r2n.Monitor == s2.Monitor, "swap back restores state and monitors");
            if (!s1.Max) Check(Near(r1n.Frame, s1.Frame), "swap back restores A's frame");
            if (!s2.Max) Check(Near(r2n.Frame, s2.Frame), "swap back restores B's frame");

            f1.Close(); f2.Close(); f1.Dispose(); f2.Dispose();
            Settle();
        }

        static void MoveCase(Screen from, Screen to)
        {
            log.AppendLine("move to screen: " + from.DeviceName + " -> " + to.DeviceName);
            TestForm f = Open("move test", Box(from.WorkingArea, 0.2f, 0.2f, 0.5f, 0.4f), false);
            Win.Apply(f.Handle, Win.ScreenSlot(to));
            Settle();
            Slot n = Win.Capture(f.Handle);
            Check(n.Max && Native.Rc(n.Mon) == to.Bounds, "window maximized on the target screen");
            f.Close(); f.Dispose();
            Settle();
        }

        static void BadgeCase(Screen sc)
        {
            log.AppendLine("badge on " + sc.DeviceName);
            TestForm f = Open("badge test", Box(sc.WorkingArea, 0.2f, 0.2f, 0.6f, 0.5f), false);
            IntPtr fg = Native.GetForegroundWindow();
            Native.RECT fr = Win.Frame(f.Handle);
            Badge b = new Badge(f.Handle, fr, (int)(84 * Win.MonitorDpi(fr) / 96.0));
            b.ShowQuiet();
            Settle();
            Native.RECT br;
            Native.GetWindowRect(b.Handle, out br);
            Check(Native.GetForegroundWindow() == fg, "showing the badge does not steal focus");
            Check(Math.Abs((br.L + br.R) / 2 - (fr.L + fr.R) / 2) <= 2 && Math.Abs((br.T + br.B) / 2 - (fr.T + fr.B) / 2) <= 2,
                "badge centred on window " + S(br) + " over " + S(fr));
            Check((Native.GetWindowLong(b.Handle, -20) & 0x8) != 0, "badge is topmost");
            Native.POINT c; c.X = (br.L + br.R) / 2; c.Y = (br.T + br.B) / 2;
            Check(b.Contains(c), "drop hit-test finds the badge centre");
            b.Close(); b.Dispose(); f.Close(); f.Dispose();
            Settle();
        }

        static void LipCase()
        {
            log.AppendLine("lip on the main screen");
            IntPtr fg = Native.GetForegroundWindow();
            Lip lip = new Lip(null);
            lip.ShowQuiet();
            Settle();
            Rectangle r = lip.ScreenRect();
            Rectangle p = Screen.PrimaryScreen.Bounds, w = Screen.PrimaryScreen.WorkingArea;
            Check(Native.GetForegroundWindow() == fg, "showing the lip does not steal focus");
            Check(r.Left == p.Left && r.Width > 0 && r.Width < 20, "lip hugs the left edge " + r);
            Check(r.Top >= w.Top && r.Bottom <= w.Bottom, "lip inside the main screen's work area");
            Check((Native.GetWindowLong(lip.Handle, -20) & 0x8) != 0, "lip is topmost");
            lip.Close(); lip.Dispose();
            Settle();
        }

        static void MapCase(string dir)
        {
            log.AppendLine("map panel");
            MapPanel map = new MapPanel(null);
            map.Reload();
            int n;
            int bad = map.CheckHits(out n);
            Check(n > 0 && bad == 0, "clicking a tile picks that window (" + n + " checked, " + bad + " wrong)");
            using (Bitmap bmp = new Bitmap(map.Width, map.Height))
            {
                using (Graphics g = Graphics.FromImage(bmp)) map.Draw(g);
                bmp.Save(Path.Combine(dir, "map-preview.png"), ImageFormat.Png);
            }
            log.AppendLine("  map size " + map.Size + ", preview in map-preview.png");
            map.Dispose();
        }

        public static int Run(string dir)
        {
            try
            {
                Screen side = null, other = null;
                foreach (Screen sc in Screen.AllScreens)
                {
                    log.AppendLine(string.Format("monitor {0} primary={1} bounds={2} work={3} dpi={4}", sc.DeviceName, sc.Primary, sc.Bounds, sc.WorkingArea, Win.MonitorDpi(Native.R(sc.Bounds))));
                    if (sc.Primary) continue;
                    if (side == null || (sc.Bounds.Height > sc.Bounds.Width && side.Bounds.Height <= side.Bounds.Width)) { if (side != null) other = side; side = sc; }
                    else if (other == null) other = sc;
                }

                LipCase();
                MapCase(dir);

                if (side == null) { log.AppendLine("no non-primary monitor: window tests skipped"); fails++; }
                else
                {
                    Rectangle w = side.WorkingArea;
                    BadgeCase(side);
                    if (other != null) BadgeCase(other);
                    Case("case 1: same monitor, normal <-> maximized", Box(w, 0.05f, 0.05f, 0.9f, 0.4f), false, Box(w, 0.1f, 0.55f, 0.8f, 0.4f), true);
                    Case("case 2: same monitor, two normal halves", Box(w, 0f, 0f, 1f, 0.5f), false, Box(w, 0f, 0.5f, 1f, 0.5f), false);
                    if (other != null)
                    {
                        Rectangle o = other.WorkingArea;
                        Case("case 3: across monitors, normal <-> maximized", Box(w, 0f, 0.5f, 1f, 0.5f), false, Box(o, 0.2f, 0.2f, 0.5f, 0.5f), true);
                        Case("case 4: across monitors, normal <-> normal", Box(w, 0.05f, 0.1f, 0.9f, 0.35f), false, Box(o, 0.3f, 0.25f, 0.4f, 0.5f), false);
                        MoveCase(side, other);
                    }
                    else log.AppendLine("only one non-primary monitor: cross-monitor cases skipped");
                }
            }
            catch (Exception ex) { log.AppendLine("CRASH " + ex); fails++; }
            log.AppendLine(fails == 0 ? "ALL PASS" : fails + " FAILED");
            File.WriteAllText(Path.Combine(dir, "selftest.log"), log.ToString());
            return fails;
        }
    }
}
