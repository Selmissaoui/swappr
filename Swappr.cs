// Swappr: swap two windows in one move.
//  - Drag any window and drop it on the round badge shown over another window.
//  - Or click the small lip on the edge of the main screen: a glass map of all screens and their
//    windows opens, and windows can be dragged onto each other (swap) or onto a screen (move) there.
//  - Right-click the lip (or use the tray menu) to customize: theme, accent, lip style, size, side.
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
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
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
        public delegate IntPtr KeyboardProc(int code, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] public static extern IntPtr SetWindowsHookEx(int id, KeyboardProc proc, IntPtr hmod, uint tid);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetKeyNameText(int lp, StringBuilder sb, int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr wp, IntPtr lp, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pos, ref SIZE size, IntPtr src, ref POINT srcPos, int key, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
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

    // swappr.ini next to the exe: the look and where the lip sits.
    static class Settings
    {
        static readonly string path = Path.Combine(Application.StartupPath, "swappr.ini");
        public static float LipY = 0.35f;
        public static string Theme = "Glass";
        public static int Accent = 0;
        public static string LipStyle = "Island";
        public static int LipSize = 1;      // 0 small, 1 medium, 2 large
        public static bool RightSide = false;
        public static int BadgeSize = 3;    // 0 off (swap only from the map), 1 small, 2 medium, 3 large
        public static Shortcut KeyBack = Shortcut.DefaultBack;
        public static Shortcut KeyLast = Shortcut.DefaultLast;

        public static int BadgePixels { get { return BadgeSize == 1 ? 46 : (BadgeSize == 2 ? 64 : 84); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(path)) return;
                foreach (string line in File.ReadAllLines(path))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    float f; int i;
                    if (k == "lipY" && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) LipY = Math.Max(0f, Math.Min(1f, f));
                    else if (k == "theme") Theme = v;
                    else if (k == "accent" && int.TryParse(v, out i)) Accent = i;
                    else if (k == "lip") LipStyle = v;
                    else if (k == "size" && int.TryParse(v, out i)) LipSize = Math.Max(0, Math.Min(2, i));
                    else if (k == "side") RightSide = v == "right";
                    else if (k == "badge" && int.TryParse(v, out i)) BadgeSize = Math.Max(0, Math.Min(3, i));
                    else if (k == "keyBack") KeyBack = Shortcut.Parse(v, Shortcut.DefaultBack);
                    else if (k == "keyLast") KeyLast = Shortcut.Parse(v, Shortcut.DefaultLast);
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                File.WriteAllText(path,
                    "lipY=" + LipY.ToString("0.0000", CultureInfo.InvariantCulture) + Environment.NewLine +
                    "theme=" + Theme + Environment.NewLine +
                    "accent=" + Accent + Environment.NewLine +
                    "lip=" + LipStyle + Environment.NewLine +
                    "size=" + LipSize + Environment.NewLine +
                    "side=" + (RightSide ? "right" : "left") + Environment.NewLine +
                    "badge=" + BadgeSize + Environment.NewLine +
                    "keyBack=" + KeyBack + Environment.NewLine +
                    "keyLast=" + KeyLast + Environment.NewLine);
            }
            catch { }
        }
    }

    // A global shortcut. Mods are RegisterHotKey's flags: 1 Alt, 2 Ctrl, 4 Shift, 8 Win. Vk 0 = off.
    struct Shortcut
    {
        public int Mods, Vk;
        public Shortcut(int mods, int vk) { Mods = mods; Vk = vk; }

        public static readonly Shortcut DefaultBack = new Shortcut(3, 0x53); // Ctrl+Alt+S
        public static readonly Shortcut DefaultLast = new Shortcut(3, 0x58); // Ctrl+Alt+X
        public static readonly Shortcut None = new Shortcut(0, 0);

        public bool Off { get { return Vk == 0; } }
        public bool Same(Shortcut o) { return !Off && Mods == o.Mods && Vk == o.Vk; }
        public override string ToString() { return Mods + "," + Vk; }

        public static Shortcut Parse(string s, Shortcut def)
        {
            string[] p = s.Split(',');
            int m, v;
            if (p.Length == 2 && int.TryParse(p[0], out m) && int.TryParse(p[1], out v) && m >= 0 && m <= 15 && v >= 0 && v <= 255) return new Shortcut(m, v);
            return def;
        }

        public string[] Parts()
        {
            List<string> p = new List<string>();
            if ((Mods & 2) != 0) p.Add("Ctrl");
            if ((Mods & 1) != 0) p.Add("Alt");
            if ((Mods & 4) != 0) p.Add("Shift");
            if ((Mods & 8) != 0) p.Add("Win");
            p.Add(KeyName(Vk));
            return p.ToArray();
        }

        public string Name { get { return Off ? "" : string.Join("+", Parts()); } }

        public static string KeyName(int vk)
        {
            if ((vk >= 0x41 && vk <= 0x5A) || (vk >= 0x30 && vk <= 0x39)) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            switch (vk)
            {
                case 0x20: return "Space";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x21: return "PgUp";
                case 0x22: return "PgDn";
                case 0x24: return "Home";
                case 0x23: return "End";
                case 0x2D: return "Ins";
                case 0x2E: return "Del";
            }
            uint sc = Native.MapVirtualKey((uint)vk, 0);
            StringBuilder sb = new StringBuilder(32);
            if (sc != 0 && Native.GetKeyNameText((int)(sc << 16), sb, 32) > 0) return sb.ToString();
            return "Key " + vk;
        }

        static bool IsFKey(int vk) { return vk >= 0x70 && vk <= 0x87; }

        // A key alone is only allowed for F-keys; anything else needs Ctrl, Alt or Win.
        public bool Valid { get { return !Off && ((Mods & 11) != 0 || IsFKey(Vk)); } }
    }

    // The windows the user activated, most recent first.
    class FocusHistory
    {
        readonly List<IntPtr> recent = new List<IntPtr>();

        public void Note(IntPtr h, uint myPid)
        {
            if (h == IntPtr.Zero || !Win.IsCandidate(h, myPid)) return;
            recent.Remove(h);
            recent.Insert(0, h);
            if (recent.Count > 12) recent.RemoveAt(recent.Count - 1);
        }

        // The active window and the one used before it. Windows never seen active fill in by stacking order.
        public bool LastTwo(uint myPid, out IntPtr a, out IntPtr b)
        {
            recent.RemoveAll(delegate (IntPtr h) { return !Native.IsWindow(h) || !Win.IsCandidate(h, myPid); });
            List<IntPtr> pick = new List<IntPtr>(recent);
            foreach (IntPtr h in Win.All(myPid)) if (!pick.Contains(h)) pick.Add(h);
            a = pick.Count > 0 ? pick[0] : IntPtr.Zero;
            b = pick.Count > 1 ? pick[1] : IntPtr.Zero;
            return pick.Count >= 2;
        }
    }

    // Catches the next key combination anywhere, for setting a shortcut. Result: 0 cancelled, 1 set, 2 turned off.
    class KeyRecorder
    {
        readonly Native.KeyboardProc proc; // kept in a field so the GC never collects the hook callback
        readonly Control ui;
        IntPtr hook;
        Action<int, Shortcut> done;

        public KeyRecorder(Control ui) { this.ui = ui; proc = OnKey; }
        public bool Active { get { return hook != IntPtr.Zero; } }

        public bool Start(Action<int, Shortcut> onDone)
        {
            Stop();
            done = onDone;
            hook = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0); // WH_KEYBOARD_LL
            return hook != IntPtr.Zero;
        }

        public void Stop()
        {
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
            done = null;
        }

        static bool Down(int vk) { return (Native.GetAsyncKeyState(vk) & 0x8000) != 0; }

        static bool IsModifier(int vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 || (vk >= 0xA0 && vk <= 0xA5) || vk == 0x5B || vk == 0x5C;
        }

        IntPtr OnKey(int code, IntPtr wp, IntPtr lp)
        {
            if (code >= 0 && hook != IntPtr.Zero)
            {
                int msg = wp.ToInt32(), vk = Marshal.ReadInt32(lp);
                if (IsModifier(vk)) return Native.CallNextHookEx(hook, code, wp, lp);
                if (msg == 0x100 || msg == 0x104)
                {
                    int mods = (Down(0x12) ? 1 : 0) | (Down(0x11) ? 2 : 0) | (Down(0x10) ? 4 : 0) | (Down(0x5B) || Down(0x5C) ? 8 : 0);
                    Shortcut sc = new Shortcut(mods, vk);
                    int result = -1;
                    if (mods == 0 && vk == 0x1B) result = 0;
                    else if (mods == 0 && (vk == 0x08 || vk == 0x2E)) result = 2;
                    else if (sc.Valid) result = 1;
                    if (result >= 0)
                    {
                        Action<int, Shortcut> d = done;
                        bool masked = (mods & 9) != 0;
                        ui.BeginInvoke((MethodInvoker)delegate
                        {
                            Stop();
                            // A harmless key press, so releasing Win or Alt opens no Start menu or menu bar.
                            if (masked) { Native.keybd_event(0xFF, 0, 0, UIntPtr.Zero); Native.keybd_event(0xFF, 0, 2, UIntPtr.Zero); }
                            if (d != null) d(result, result == 1 ? sc : Shortcut.None);
                        });
                    }
                }
                return new IntPtr(1); // swallow it: the shortcut is for us, not the app in front
            }
            return Native.CallNextHookEx(hook, code, wp, lp);
        }
    }

    class Theme
    {
        public string Name;
        public Color Tint, Text, Sub, Tile, TileHot, Line, Stroke, Swatch;
        public int Hi;
        public bool Light, Aurora;
        public float Sat;
    }

    static class Look
    {
        public static readonly Theme[] Themes =
        {
            new Theme { Name = "Glass", Tint = Color.FromArgb(118, 18, 18, 26), Text = Color.FromArgb(246, 246, 250), Sub = Color.FromArgb(170, 174, 190),
                        Tile = Color.FromArgb(30, 255, 255, 255), TileHot = Color.FromArgb(58, 255, 255, 255), Line = Color.FromArgb(42, 255, 255, 255),
                        Stroke = Color.FromArgb(78, 255, 255, 255), Hi = 36, Sat = 1.55f, Swatch = Color.FromArgb(70, 74, 92) },
            new Theme { Name = "Frost", Tint = Color.FromArgb(150, 246, 247, 251), Text = Color.FromArgb(20, 20, 28), Sub = Color.FromArgb(92, 96, 112),
                        Tile = Color.FromArgb(110, 255, 255, 255), TileHot = Color.FromArgb(185, 255, 255, 255), Line = Color.FromArgb(34, 0, 0, 0),
                        Stroke = Color.FromArgb(160, 255, 255, 255), Hi = 80, Light = true, Sat = 1.35f, Swatch = Color.FromArgb(238, 240, 246) },
            new Theme { Name = "Midnight", Tint = Color.FromArgb(172, 10, 16, 40), Text = Color.FromArgb(236, 240, 255), Sub = Color.FromArgb(140, 154, 196),
                        Tile = Color.FromArgb(34, 140, 170, 255), TileHot = Color.FromArgb(62, 140, 170, 255), Line = Color.FromArgb(50, 150, 180, 255),
                        Stroke = Color.FromArgb(66, 150, 180, 255), Hi = 26, Sat = 1.45f, Swatch = Color.FromArgb(24, 36, 82) },
            new Theme { Name = "Obsidian", Tint = Color.FromArgb(236, 10, 10, 12), Text = Color.FromArgb(240, 240, 242), Sub = Color.FromArgb(140, 140, 150),
                        Tile = Color.FromArgb(22, 255, 255, 255), TileHot = Color.FromArgb(44, 255, 255, 255), Line = Color.FromArgb(30, 255, 255, 255),
                        Stroke = Color.FromArgb(44, 255, 255, 255), Hi = 14, Sat = 1f, Swatch = Color.FromArgb(10, 10, 12) },
            new Theme { Name = "Aurora", Tint = Color.FromArgb(124, 16, 14, 28), Text = Color.FromArgb(246, 246, 250), Sub = Color.FromArgb(176, 176, 196),
                        Tile = Color.FromArgb(30, 255, 255, 255), TileHot = Color.FromArgb(58, 255, 255, 255), Line = Color.FromArgb(44, 255, 255, 255),
                        Stroke = Color.FromArgb(82, 255, 255, 255), Hi = 34, Sat = 1.6f, Aurora = true, Swatch = Color.FromArgb(120, 84, 214) },
        };

        public static readonly string[] AccentNames = { "Coral", "Azure", "Violet", "Mint", "Amber", "Rose", "Pearl" };
        public static readonly Color[] Accents =
        {
            Color.FromArgb(232, 96, 82), Color.FromArgb(64, 136, 255), Color.FromArgb(146, 98, 255), Color.FromArgb(28, 196, 140),
            Color.FromArgb(247, 166, 30), Color.FromArgb(246, 70, 110), Color.FromArgb(228, 232, 240),
        };

        public static Theme Cur
        {
            get
            {
                foreach (Theme t in Themes) if (t.Name == Settings.Theme) return t;
                return Themes[0];
            }
        }

        public static Color Acc { get { return Accents[Settings.Accent >= 0 && Settings.Accent < Accents.Length ? Settings.Accent : 0]; } }

        public static Color OnAccent(Color c)
        {
            double l = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
            return l > 0.66 ? Color.FromArgb(22, 22, 28) : Color.White;
        }

        public static float SizeFactor { get { return Settings.LipSize == 0 ? 0.8f : (Settings.LipSize == 2 ? 1.3f : 1f); } }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
    }

    static class Fonts
    {
        static float cached = -1;
        public static Font Title, Body, Small, Label;

        public static void Ensure(float s)
        {
            if (Math.Abs(s - cached) < 0.01f) return;
            cached = s;
            Title = new Font("Segoe UI Semibold", 15f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            Body = new Font("Segoe UI", 12.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            Small = new Font("Segoe UI", 11.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            Label = new Font("Segoe UI Semibold", 10.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        }
    }

    static class Art
    {
        public static void Arrows(Graphics g, float x, float y, float size, Color c)
        {
            using (Pen p = new Pen(c, Math.Max(1.4f, size / 14f)))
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
                using (GraphicsPath p = Round(new RectangleF(1, 1, 30, 30), 9))
                using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, 32, 32), Color.FromArgb(60, 60, 74), Color.FromArgb(16, 16, 22), 90f))
                    g.FillPath(b, p);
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

        public static void Fill(Graphics g, RectangleF r, float rad, Color c)
        {
            using (GraphicsPath p = Round(r, rad)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void Stroke(Graphics g, RectangleF r, float rad, Color c, float w)
        {
            using (GraphicsPath p = Round(r, rad)) using (Pen pen = new Pen(c, w)) g.DrawPath(pen, p);
        }

        public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h)
        {
            using (SolidBrush b = new SolidBrush(c))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.Alignment = h;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(s, f, b, r, sf);
            }
        }
    }

    static class Icons
    {
        static Pen P(Color c, float w) { Pen p = new Pen(c, w); p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round; return p; }

        public static void Sliders(Graphics g, RectangleF r, Color c, float s)
        {
            float[] knob = { 0.64f, 0.36f, 0.56f };
            using (Pen p = P(c, 1.6f * s))
            using (SolidBrush b = new SolidBrush(c))
                for (int i = 0; i < 3; i++)
                {
                    float y = r.Y + r.Height * (0.31f + 0.19f * i);
                    g.DrawLine(p, r.X + r.Width * 0.24f, y, r.Right - r.Width * 0.24f, y);
                    float d = 5.2f * s, x = r.X + r.Width * knob[i];
                    g.FillEllipse(b, x - d / 2, y - d / 2, d, d);
                }
        }

        public static void Undo(Graphics g, RectangleF r, Color c, float s)
        {
            float rad = r.Width * 0.22f;
            RectangleF a = new RectangleF(r.X + r.Width / 2 - rad, r.Y + r.Height / 2 - rad, rad * 2, rad * 2);
            using (Pen p = P(c, 1.6f * s))
            {
                p.CustomStartCap = new AdjustableArrowCap(3.2f, 3.2f, true);
                g.DrawArc(p, a, 200, 280);
            }
        }

        public static void Chevron(Graphics g, RectangleF r, Color c, float s, bool left)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, d = r.Width * 0.14f;
            float dir = left ? 1 : -1;
            using (Pen p = P(c, 1.8f * s))
                g.DrawLines(p, new PointF[] { new PointF(cx + d * dir, cy - d * 1.8f), new PointF(cx - d * dir, cy), new PointF(cx + d * dir, cy + d * 1.8f) });
        }
    }

    // Frosted glass: a blurred copy of what is behind the window, tinted and lit.
    static class Glass
    {
        static Bitmap noise;

        public static Bitmap Capture(Rectangle r)
        {
            Bitmap b = new Bitmap(Math.Max(1, r.Width), Math.Max(1, r.Height), PixelFormat.Format32bppArgb);
            try { using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, b.Size); } catch { }
            return b;
        }

        // Shrink, then box-blur three times: a cheap, smooth, strong blur.
        public static Bitmap Blur(Bitmap raw)
        {
            int w = Math.Max(2, raw.Width / 8), h = Math.Max(2, raw.Height / 8);
            Bitmap small = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(small))
            using (ImageAttributes ia = new ImageAttributes())
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(raw, new Rectangle(0, 0, w, h), 0, 0, raw.Width, raw.Height, GraphicsUnit.Pixel, ia);
            }
            BoxBlur(small, 2, 3);
            return small;
        }

        public static Bitmap Upscale(Bitmap small, Size size, float sat)
        {
            Bitmap big = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(big))
            using (ImageAttributes ia = new ImageAttributes())
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                ia.SetWrapMode(WrapMode.TileFlipXY);
                ia.SetColorMatrix(Saturation(sat));
                g.DrawImage(small, new Rectangle(0, 0, big.Width, big.Height), 0, 0, small.Width, small.Height, GraphicsUnit.Pixel, ia);
            }
            return big;
        }

        static ColorMatrix Saturation(float s)
        {
            float sr = (1 - s) * 0.2126f, sg = (1 - s) * 0.7152f, sb = (1 - s) * 0.0722f;
            return new ColorMatrix(new float[][]
            {
                new float[] { sr + s, sr, sr, 0, 0 },
                new float[] { sg, sg + s, sg, 0, 0 },
                new float[] { sb, sb, sb + s, 0, 0 },
                new float[] { 0, 0, 0, 1, 0 },
                new float[] { 0, 0, 0, 0, 1 },
            });
        }

        public static void BoxBlur(Bitmap b, int r, int passes)
        {
            int w = b.Width, h = b.Height;
            BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int[] a = new int[w * h], t = new int[w * h];
            Marshal.Copy(d.Scan0, a, 0, a.Length);
            for (int p = 0; p < passes; p++) { Pass(a, t, w, h, r, true); Pass(t, a, w, h, r, false); }
            Marshal.Copy(a, 0, d.Scan0, a.Length);
            b.UnlockBits(d);
        }

        static void Pass(int[] src, int[] dst, int w, int h, int r, bool horiz)
        {
            int lines = horiz ? h : w, len = horiz ? w : h;
            for (int l = 0; l < lines; l++)
                for (int i = 0; i < len; i++)
                {
                    int sa = 0, sr = 0, sg = 0, sb = 0, n = 0;
                    for (int j = i - r; j <= i + r; j++)
                    {
                        int jj = j < 0 ? 0 : (j >= len ? len - 1 : j);
                        int c = horiz ? src[l * w + jj] : src[jj * w + l];
                        sa += (c >> 24) & 255; sr += (c >> 16) & 255; sg += (c >> 8) & 255; sb += c & 255; n++;
                    }
                    int v = ((sa / n) << 24) | ((sr / n) << 16) | ((sg / n) << 8) | (sb / n);
                    if (horiz) dst[l * w + i] = v; else dst[i * w + l] = v;
                }
        }

        static Bitmap Noise()
        {
            if (noise != null) return noise;
            noise = new Bitmap(96, 96, PixelFormat.Format32bppArgb);
            Random rnd = new Random(7);
            for (int y = 0; y < 96; y++)
                for (int x = 0; x < 96; x++)
                {
                    int v = rnd.Next(256);
                    noise.SetPixel(x, y, Color.FromArgb(rnd.Next(3, 10), v, v, v));
                }
            return noise;
        }

        // Paint the glass inside path. glass = the frosted backdrop, sized to r (null = solid fallback).
        public static void Fill(Graphics g, GraphicsPath path, RectangleF r, Bitmap glass, Theme t, Color acc)
        {
            if (glass != null)
                using (TextureBrush tb = new TextureBrush(glass, WrapMode.Clamp))
                {
                    tb.TranslateTransform(r.X, r.Y);
                    g.FillPath(tb, path);
                }
            Color tint = glass != null ? t.Tint : Color.FromArgb(Math.Max((int)t.Tint.A, 238), t.Tint);
            using (SolidBrush b = new SolidBrush(tint)) g.FillPath(b, path);
            if (t.Aurora)
            {
                using (LinearGradientBrush lg = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Color.FromArgb(120, acc), Color.FromArgb(0, acc), 40f))
                    g.FillPath(lg, path);
                Color second = Color.FromArgb(acc.B, acc.R, acc.G); // a rotated hue for the far corner
                using (LinearGradientBrush lg = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Color.FromArgb(0, second), Color.FromArgb(70, second), 40f))
                    g.FillPath(lg, path);
            }
            using (TextureBrush nb = new TextureBrush(Noise())) g.FillPath(nb, path);
            Region old = g.Clip;
            g.SetClip(new RectangleF(r.X, r.Y, r.Width, r.Height * 0.45f), CombineMode.Intersect);
            using (LinearGradientBrush hl = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height * 0.45f + 2),
                Color.FromArgb(t.Hi, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillPath(hl, path);
            g.Clip = old;
            using (Pen p = new Pen(t.Stroke, 1f)) g.DrawPath(p, path);
        }

        // Soft drop shadow around r, drawn into a bitmap the size of the whole window.
        public static Bitmap Shadow(Size size, RectangleF r, float radius, float spread, bool light)
        {
            Bitmap b = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int n = Math.Max(4, (int)spread);
                for (int i = n; i >= 1; i--)
                {
                    float f = 1f - (float)i / (n + 1);
                    int a = Math.Max(1, (int)(f * f * (light ? 14 : 24)));
                    RectangleF q = r;
                    q.Inflate(i, i);
                    q.Offset(0, spread * 0.25f);
                    using (GraphicsPath p = Art.Round(q, radius + i))
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(a, 0, 0, 0)))
                        g.FillPath(br, p);
                }
            }
            return b;
        }
    }

    // A borderless, never-activating, always-on-top window with per-pixel alpha (UpdateLayeredWindow).
    class LayerWindow : Form
    {
        Bitmap frame;
        byte alpha = 255;
        int fadeStep;
        System.Windows.Forms.Timer fade;
        public bool ExcludedFromCapture;

        public LayerWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x08000000 | 0x80 | 0x8; // LAYERED | NOACTIVATE | TOOLWINDOW | TOPMOST
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Leave this window out of screen captures, so the glass can re-read what is behind it.
            try { ExcludedFromCapture = Native.SetWindowDisplayAffinity(Handle, 0x11); } catch { ExcludedFromCapture = false; }
        }

        protected virtual void Render(Graphics g, Size size) { }

        public Bitmap RenderBitmap()
        {
            Bitmap b = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                Render(g, b.Size);
            }
            return b;
        }

        public void Redraw()
        {
            Bitmap b = RenderBitmap();
            if (frame != null) frame.Dispose();
            frame = b;
            Push();
        }

        void Push()
        {
            if (frame == null) return;
            IntPtr hwnd = Handle; // creates the handle if needed
            IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = frame.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(mem, hb);
                Native.SIZE sz; sz.cx = frame.Width; sz.cy = frame.Height;
                Native.POINT src; src.X = 0; src.Y = 0;
                Native.POINT dst; dst.X = Left; dst.Y = Top;
                Native.BLENDFUNCTION bf; bf.BlendOp = 0; bf.BlendFlags = 0; bf.SourceConstantAlpha = alpha; bf.AlphaFormat = 1;
                Native.UpdateLayeredWindow(hwnd, screen, ref dst, ref sz, mem, ref src, 0, ref bf, 2);
            }
            finally
            {
                if (old != IntPtr.Zero) Native.SelectObject(mem, old);
                if (hb != IntPtr.Zero) Native.DeleteObject(hb);
                Native.DeleteDC(mem);
                Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }

        public void FadeIn()
        {
            if (fade == null)
            {
                fade = new System.Windows.Forms.Timer();
                fade.Interval = 15;
                fade.Tick += delegate
                {
                    fadeStep++;
                    float t = Math.Min(1f, fadeStep / 9f);
                    t = 1 - (1 - t) * (1 - t) * (1 - t);
                    alpha = (byte)(255 * t);
                    Push();
                    if (fadeStep >= 9) fade.Stop();
                };
            }
            fadeStep = 0;
            alpha = 0;
            Push();
            fade.Start();
        }

        public void ShowQuiet()
        {
            if (frame == null) Redraw(); else Push();
            if (!Visible) Show();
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
    class Badge : LayerWindow
    {
        public readonly IntPtr Target;
        readonly int d, m;
        bool hot;
        Bitmap glass, shadow;

        public Badge(IntPtr target, Native.RECT f, int d)
        {
            Target = target;
            this.d = d;
            m = (int)(d * 0.24f);
            int size = d + 2 * m;
            Bounds = new Rectangle((f.L + f.R) / 2 - size / 2, (f.T + f.B) / 2 - size / 2, size, size);
        }

        public Rectangle Inner { get { return new Rectangle(Left + m, Top + m, d, d); } }

        public void Prepare()
        {
            using (Bitmap raw = Glass.Capture(Inner)) PrepareFrom(raw);
        }

        public void PrepareFrom(Bitmap raw)
        {
            using (Bitmap small = Glass.Blur(raw))
                glass = Glass.Upscale(small, new Size(d, d), Look.Cur.Sat);
            shadow = Glass.Shadow(Size, new RectangleF(m, m, d, d), d / 2f, m * 0.8f, Look.Cur.Light);
        }

        public bool Hot { set { hot = value; } }

        public bool Contains(Native.POINT pt)
        {
            Rectangle r = ScreenRect();
            int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2, rad = d / 2 + 6;
            long dx = pt.X - cx, dy = pt.Y - cy;
            return dx * dx + dy * dy <= (long)rad * rad;
        }

        public void SetHot(bool v)
        {
            if (v == hot) return;
            hot = v;
            Redraw();
        }

        protected override void Render(Graphics g, Size size)
        {
            Theme th = Look.Cur;
            Color acc = Look.Acc;
            if (shadow != null) g.DrawImageUnscaled(shadow, 0, 0);
            RectangleF r = new RectangleF(m, m, d, d);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(r);
                Glass.Fill(g, p, r, glass, th, acc);
                if (hot) using (SolidBrush b = new SolidBrush(Color.FromArgb(225, acc))) g.FillPath(b, p);
            }
            RectangleF ring = r;
            ring.Inflate(-d * 0.06f, -d * 0.06f);
            using (Pen p = new Pen(hot ? Color.FromArgb(200, 255, 255, 255) : th.Line, Math.Max(1f, d / 60f))) g.DrawEllipse(p, ring);
            Art.Arrows(g, r.X, r.Y, d, hot ? Look.OnAccent(acc) : th.Text);
        }
    }

    // The five lip shapes. edge = the screen edge x, cy = centre y, k = scale, t = 0 idle .. 1 hovered.
    static class LipArt
    {
        public static readonly string[] Styles = { "Island", "Pill", "Tab", "Dot", "Line" };

        static float L(float a, float b, float t) { return a + (b - a) * t; }

        public static SizeF MaxSize(string st, float k)
        {
            switch (st)
            {
                case "Island": return new SizeF(28 * k, 90 * k);
                case "Dot": return new SizeF(22 * k, 24 * k);
                case "Tab": return new SizeF(18 * k, 56 * k);
                case "Line": return new SizeF(8 * k, 100 * k);
                default: return new SizeF(11 * k, 72 * k);
            }
        }

        public static void Draw(Graphics g, string st, bool right, float edge, float cy, float k, float t, bool open, Theme th, Color acc)
        {
            float dir = right ? -1 : 1;
            Color onAcc = Look.OnAccent(acc);
            Color glassFill = th.Light ? Color.FromArgb(225, 250, 250, 253) : Color.FromArgb(220, 28, 28, 38);
            Color glassLine = th.Light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(70, 255, 255, 255);

            if (st == "Island")
            {
                // A detached black capsule with a small accent "camera" light, like a phone's island.
                float w = L(15, 22, t) * k, h = L(60, 86, t) * k, gap = L(3, 4, t) * k;
                float x = right ? edge - gap - w : edge + gap;
                RectangleF r = new RectangleF(x, cy - h / 2, w, h);
                if (open || t > 0.01f)
                {
                    RectangleF o = r;
                    o.Inflate(2.5f * k, 2.5f * k);
                    Art.Stroke(g, o, o.Width / 2, Color.FromArgb((int)((open ? 170 : 70) * Math.Max(t, open ? 1f : 0f)), acc), 1.5f * k);
                }
                using (GraphicsPath p = Art.Round(r, w / 2))
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Color.FromArgb(250, 22, 22, 28), Color.FromArgb(250, 4, 4, 6), 0f))
                {
                    g.FillPath(b, p);
                    using (Pen pen = new Pen(Color.FromArgb(46, 255, 255, 255), 1f)) g.DrawPath(pen, p);
                }
                float dd = 4.6f * k;
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)L(150, 255, Math.Max(t, open ? 1 : 0)), acc)))
                    g.FillEllipse(b, r.X + w / 2 - dd / 2, r.Y + w / 2 - dd / 2 + 1.5f * k, dd, dd);
                if (t > 0.05f && w >= 14)
                {
                    float sz = w * 0.95f;
                    Art.Arrows(g, r.X + w / 2 - sz / 2, cy - sz / 2 + 5 * k, sz, Color.FromArgb((int)(235 * t), 255, 255, 255));
                }
            }
            else if (st == "Dot")
            {
                float d = L(10, 15, t) * k, gap = 5 * k;
                float cx = edge + dir * (gap + d / 2);
                for (int i = 3; i >= 1; i--)
                {
                    float gd = d + i * 4.5f * k * (0.5f + t * 0.5f);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb((int)((10 + 22 * t) / i), acc))) g.FillEllipse(b, cx - gd / 2, cy - gd / 2, gd, gd);
                }
                using (SolidBrush b = new SolidBrush(acc)) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 255, 255, 255))) g.FillEllipse(b, cx - d * 0.28f, cy - d * 0.38f, d * 0.42f, d * 0.3f);
                if (open)
                {
                    float od = d + 6 * k;
                    using (Pen p = new Pen(Color.FromArgb(220, th.Light ? Color.FromArgb(30, 30, 40) : Color.White), 1.4f * k)) g.DrawEllipse(p, cx - od / 2, cy - od / 2, od, od);
                }
            }
            else if (st == "Tab")
            {
                float w = L(12, 16, t) * k, h = L(44, 54, t) * k, rad = 8 * k;
                RectangleF r = right ? new RectangleF(edge - w, cy - h / 2, w + rad, h) : new RectangleF(edge - rad, cy - h / 2, w + rad, h);
                Art.Fill(g, r, rad, open ? acc : glassFill);
                Art.Stroke(g, r, rad, open ? Color.FromArgb(90, 255, 255, 255) : glassLine, 1f);
                float cx = edge + dir * w / 2;
                bool pointLeft = right ^ open;
                Color c = open ? onAcc : Look.Mix(th.Light ? Color.FromArgb(110, 110, 125) : Color.FromArgb(170, 170, 185), acc, t);
                Icons.Chevron(g, new RectangleF(cx - 7 * k, cy - 7 * k, 14 * k, 14 * k), c, k, pointLeft);
            }
            else if (st == "Line")
            {
                float w = L(3, 4.5f, t) * k, h = L(80, 98, t) * k;
                RectangleF r = new RectangleF(edge - w, cy - h / 2, w * 2, h);
                if (t > 0.01f || open)
                {
                    RectangleF gl = r;
                    gl.Inflate(3.5f * k, 3 * k);
                    Art.Fill(g, gl, gl.Width / 2, Color.FromArgb((int)(70 * Math.Max(t, open ? 1 : 0)), acc));
                }
                Art.Fill(g, r, w, Color.FromArgb((int)L(190, 255, t), acc));
            }
            else // Pill
            {
                float w = L(5, 9, t) * k, h = L(56, 70, t) * k;
                RectangleF r = new RectangleF(edge - w, cy - h / 2, w * 2, h);
                Art.Fill(g, r, w, open ? acc : glassFill);
                Art.Stroke(g, r, w, open ? Color.FromArgb(90, 255, 255, 255) : glassLine, 1f);
                if (t > 0.05f)
                {
                    float x = edge + dir * w / 2;
                    using (Pen p = new Pen(Color.FromArgb((int)(255 * t), open ? onAcc : acc), Math.Max(1.5f, 2 * k)))
                    {
                        p.StartCap = p.EndCap = LineCap.Round;
                        g.DrawLine(p, x, cy - h * 0.16f, x, cy + h * 0.16f);
                    }
                }
            }
        }

        public static float LipHeight(string st, float k, float t)
        {
            switch (st)
            {
                case "Island": return L(60, 86, t) * k;
                case "Dot": return L(10, 15, t) * k;
                case "Tab": return L(44, 54, t) * k;
                case "Line": return L(80, 98, t) * k;
                default: return L(56, 70, t) * k;
            }
        }

        public static float ButtonHeight(string st, float k, float t)
        {
            switch (st)
            {
                case "Island": return L(15, 22, t) * k;
                case "Dot": return L(10, 15, t) * k;
                case "Tab": return L(20, 25, t) * k;
                default: return L(18, 23, t) * k;
            }
        }

        public const float ButtonGap = 5;

        // The centre of the button for a lip centred on cy: it always sits just above the lip, also while that grows.
        public static float ButtonCenter(string st, float cy, float k, float t, float bt)
        {
            return cy - LipHeight(st, k, t) / 2 - ButtonGap * k - ButtonHeight(st, k, bt) / 2;
        }

        // The swap button above the lip: a short piece of the same style, exactly as thick as the lip.
        public static void DrawButton(Graphics g, string st, bool right, float edge, float cy, float k, float t, Theme th, Color acc)
        {
            float dir = right ? -1 : 1;
            Color glassFill = th.Light ? Color.FromArgb(225, 250, 250, 253) : Color.FromArgb(220, 28, 28, 38);
            Color glassLine = th.Light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(70, 255, 255, 255);

            if (st == "Island")
            {
                float w = L(15, 22, t) * k, gap = L(3, 4, t) * k;
                RectangleF r = new RectangleF(right ? edge - gap - w : edge + gap, cy - w / 2, w, w);
                Art.Fill(g, r, w / 2, Color.FromArgb(250, 12, 12, 16));
                Art.Stroke(g, r, w / 2, t > 0.01f ? Look.Mix(Color.FromArgb(70, 70, 80), acc, t) : Color.FromArgb(46, 255, 255, 255), 1f);
                Art.Arrows(g, r.X, r.Y, w, Color.FromArgb((int)L(150, 240, t), 255, 255, 255));
            }
            else if (st == "Dot")
            {
                float d = L(10, 15, t) * k, cx = edge + dir * (5 * k + d / 2);
                RectangleF r = new RectangleF(cx - d / 2, cy - d / 2, d, d);
                Art.Fill(g, r, d / 2, Look.Mix(th.Light ? Color.FromArgb(250, 250, 253) : Color.FromArgb(28, 28, 38), acc, t));
                Art.Stroke(g, r, d / 2, acc, Math.Max(1f, 1.4f * k));
            }
            else if (st == "Tab")
            {
                float w = L(12, 16, t) * k, h = ButtonHeight(st, k, t), rad = 7 * k;
                RectangleF r = right ? new RectangleF(edge - w, cy - h / 2, w + rad, h) : new RectangleF(edge - rad, cy - h / 2, w + rad, h);
                Art.Fill(g, r, rad, glassFill);
                Art.Stroke(g, r, rad, glassLine, 1f);
                float cx = edge + dir * w / 2;
                Art.Arrows(g, cx - w / 2, cy - w / 2, w, Look.Mix(th.Light ? Color.FromArgb(110, 110, 125) : Color.FromArgb(170, 170, 185), acc, t));
            }
            else
            {
                bool line = st == "Line";
                float w = (line ? L(3, 4.5f, t) : L(5, 9, t)) * k, h = ButtonHeight(st, k, t);
                RectangleF r = new RectangleF(edge - w, cy - h / 2, w * 2, h);
                if (line && t > 0.01f)
                {
                    RectangleF gl = r;
                    gl.Inflate(3.5f * k, 2 * k);
                    Art.Fill(g, gl, gl.Width / 2, Color.FromArgb((int)(70 * t), acc));
                }
                Art.Fill(g, r, w, line ? Color.FromArgb((int)L(190, 255, t), acc) : (t > 0.01f ? Color.FromArgb((int)L(220, 255, t), Look.Mix(glassFill, acc, t)) : glassFill));
                if (!line) Art.Stroke(g, r, w, glassLine, 1f);
            }
        }
    }

    // The small handle on the edge of the main screen. Drag it up/down; click to open the map; right-click to customize.
    // The short button just above it swaps the last swapped pair again.
    class Lip : LayerWindow
    {
        readonly App app;
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
        float k, t, target;
        float bt, btarget;           // the swap button's own hover animation
        int extra;                   // height the button adds on top of the lip
        bool hover, down, dragging;
        bool overButton, buttonDown;
        int downY, downTop;
        public bool Open;
        public Action SwapClicked;

        public Lip(App app)
        {
            this.app = app;
            Cursor = Cursors.Hand;
            anim.Interval = 15;
            anim.Tick += delegate { Step(); };
        }

        public void Relayout()
        {
            Screen p = Screen.PrimaryScreen;
            k = Win.Scale(p.Bounds) * Look.SizeFactor;
            SizeF max = LipArt.MaxSize(Settings.LipStyle, k);
            float margin = 7 * k;
            extra = (int)Math.Ceiling(LipArt.ButtonHeight(Settings.LipStyle, k, 1f));
            int w = (int)Math.Ceiling(max.Width + margin), h = (int)Math.Ceiling(max.Height + 2 * margin);
            Rectangle wa = p.WorkingArea;
            int x = Settings.RightSide ? p.Bounds.Right - w : p.Bounds.Left;
            // LipY places the lip itself; the button goes on top, and the pair stays on the screen.
            int y = Math.Max(wa.Top + extra, wa.Top + (int)Math.Round((wa.Height - h) * Settings.LipY));
            Bounds = new Rectangle(x, y - extra, w, h + extra);
            Redraw();
        }

        // A closed lip must not animate: drawing it would ask for a window that is gone.
        protected override void Dispose(bool disposing)
        {
            if (disposing) anim.Dispose();
            base.Dispose(disposing);
        }

        // The lip without its button, on the screen.
        public Rectangle LipRect()
        {
            Rectangle r = ScreenRect();
            return new Rectangle(r.X, r.Y + extra, r.Width, r.Height - extra);
        }

        // The button, in this window's own coordinates.
        public Rectangle ButtonRect
        {
            get { return new Rectangle(0, 0, Width, (int)(LipCenter - LipArt.LipHeight(Settings.LipStyle, k, t) / 2 - LipArt.ButtonGap * k / 2)); }
        }

        float LipCenter { get { return extra + (Height - extra) / 2f; } }

        public void SetOpen(bool v) { Open = v; Kick(); }

        void Kick()
        {
            target = (hover && !overButton && !buttonDown) || Open || dragging || down ? 1f : 0f;
            btarget = buttonDown || (hover && overButton && !down) ? 1f : 0f;
            if (!anim.Enabled && !IsDisposed && !Disposing) anim.Start();
        }

        static float Ease(float v, float to) { return Math.Abs(to - v) < 0.02f ? to : v + (to - v) * 0.3f; }

        void Step()
        {
            t = Ease(t, target);
            bt = Ease(bt, btarget);
            if (t == target && bt == btarget) anim.Stop();
            Redraw();
        }

        protected override void Render(Graphics g, Size sz)
        {
            // Almost invisible fill: makes the whole small window clickable, not just the shape.
            using (SolidBrush b = new SolidBrush(Color.FromArgb(1, 0, 0, 0))) g.FillRectangle(b, 0, 0, sz.Width, sz.Height);
            LipArt.Draw(g, Settings.LipStyle, Settings.RightSide, Settings.RightSide ? sz.Width : 0, LipCenter, k, t, Open, Look.Cur, Look.Acc);
            LipArt.DrawButton(g, Settings.LipStyle, Settings.RightSide, Settings.RightSide ? sz.Width : 0, LipArt.ButtonCenter(Settings.LipStyle, LipCenter, k, t, bt), k, bt, Look.Cur, Look.Acc);
        }

        void Hover(bool inside, Point p)
        {
            bool over = inside && ButtonRect.Contains(p);
            if (inside == hover && over == overButton) return;
            hover = inside;
            overButton = over;
            Kick();
        }

        protected override void OnMouseEnter(EventArgs e) { Hover(true, PointToClient(Cursor.Position)); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover(false, Point.Empty); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && ButtonRect.Contains(e.Location)) { buttonDown = true; Kick(); }
            else if (e.Button == MouseButtons.Left) { down = true; dragging = false; downY = Cursor.Position.Y; downTop = Top; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (down)
            {
                int dy = Cursor.Position.Y - downY;
                if (!dragging && Math.Abs(dy) > 3 * k) { dragging = true; Kick(); }
                if (dragging)
                {
                    Rectangle w = Screen.PrimaryScreen.WorkingArea;
                    int top = Math.Max(w.Top, Math.Min(w.Bottom - Height, downTop + dy));
                    int room = w.Height - (Height - extra);
                    Settings.LipY = room > 0 ? (float)(top + extra - w.Top) / room : 0f;
                    Top = top;
                    if (app != null) app.LipMoved();
                }
            }
            else Hover(ClientRectangle.Contains(e.Location), e.Location);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && buttonDown)
            {
                buttonDown = false;
                if (ButtonRect.Contains(e.Location) && SwapClicked != null) SwapClicked();
                Kick();
            }
            else if (e.Button == MouseButtons.Left && down)
            {
                down = false;
                if (dragging) { dragging = false; Settings.Save(); }
                else if (app != null) app.TogglePanel();
                Kick();
            }
            else if (e.Button == MouseButtons.Right && app != null) app.OpenSettings();
            base.OnMouseUp(e);
        }
    }

    // The glass panel: a map of every screen with its windows, and the Customize view.
    class MapPanel : LayerWindow
    {
        class Mon { public Screen Screen; public Rectangle Bounds; public bool Primary; public RectangleF Map; }
        class Item { public IntPtr H; public string Title; public Rectangle Frame; public RectangleF Map; public Mon Mon; public Bitmap Icon; public bool Covers; }
        class Zone { public RectangleF R; public string Key; public Action Do; }

        readonly App app;
        readonly List<Mon> mons = new List<Mon>();
        readonly List<Item> items = new List<Item>(); // top-most first
        readonly List<Zone> zones = new List<Zone>();
        public bool SettingsView;

        float s, m, pad, headerH, footerH, k;
        PointF origin;
        Rectangle union;
        RectangleF content;
        Bitmap shadow, blurred, glass;
        string glassKey, shadowKey;

        Item press, hoverItem, targetItem;
        Mon targetMon;
        Point pressPt, mousePt;
        bool dragging;
        string hotKey, downKey;

        public bool Busy { get { return press != null; } }
        public int Off { get { return (int)m; } }

        public MapPanel(App app) { this.app = app; }

        // Demo = made-up screens and windows (for the README screenshots); ForceScale = fixed UI scale.
        public bool Demo;
        public float ForceScale;

        void LiveData(List<Mon> ms, List<Item> its)
        {
            foreach (Screen sc in Screen.AllScreens)
            {
                Mon mo = new Mon();
                mo.Screen = sc; mo.Bounds = sc.Bounds; mo.Primary = sc.Primary;
                ms.Add(mo);
            }
            foreach (IntPtr h in Win.All(app != null ? app.Pid : (uint)Process.GetCurrentProcess().Id))
            {
                Item it = new Item();
                it.H = h;
                it.Title = Plain(Win.Title(h));
                it.Frame = Native.Rc(Win.Frame(h));
                it.Icon = Win.Icon(h);
                its.Add(it);
            }
        }

        static readonly Dictionary<string, Bitmap> demoIcons = new Dictionary<string, Bitmap>();

        public static Bitmap DemoIcon(string glyph, Color c)
        {
            string key = glyph + c.ToArgb();
            Bitmap b;
            if (demoIcons.TryGetValue(key, out b)) return b;
            b = new Bitmap(64, 64, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            using (Font f = new Font("Segoe UI Semibold", 30f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (GraphicsPath p = Art.Round(new RectangleF(2, 2, 60, 60), 15))
                using (LinearGradientBrush br = new LinearGradientBrush(new Rectangle(0, 0, 64, 64), Look.Mix(c, Color.White, 0.25f), Look.Mix(c, Color.Black, 0.15f), 90f))
                    g.FillPath(br, p);
                Art.Text(g, glyph, f, Color.White, new RectangleF(0, 1, 64, 62), StringAlignment.Center);
            }
            demoIcons[key] = b;
            return b;
        }

        public static readonly string[][] DemoApps =
        {
            new string[] { "Notes", "N", "247,166,30" },
            new string[] { "Code — swappr", "C", "146,98,255" },
            new string[] { "Chat", "A", "28,196,140" },
            new string[] { "Music", "M", "246,70,110" },
            new string[] { "Browser — Reading list", "B", "64,136,255" },
        };

        static void DemoData(List<Mon> ms, List<Item> its)
        {
            Rectangle[] screens = { new Rectangle(-1920, 180, 1920, 1080), new Rectangle(0, 0, 2560, 1440), new Rectangle(2560, -240, 1080, 1920) };
            for (int i = 0; i < screens.Length; i++)
            {
                Mon mo = new Mon();
                mo.Bounds = screens[i]; mo.Primary = i == 1;
                ms.Add(mo);
            }
            Rectangle[] frames =
            {
                new Rectangle(-640, 180, 640, 1032), new Rectangle(-1920, 180, 1280, 1032),
                new Rectangle(2560, -240, 1080, 940), new Rectangle(2560, 700, 1080, 932),
                new Rectangle(0, 0, 2560, 1392),
            };
            for (int i = 0; i < DemoApps.Length; i++)
            {
                string[] c = DemoApps[i][2].Split(',');
                Item it = new Item();
                it.Title = DemoApps[i][0];
                it.Frame = frames[i];
                it.Icon = DemoIcon(DemoApps[i][1], Color.FromArgb(int.Parse(c[0]), int.Parse(c[1]), int.Parse(c[2])));
                its.Add(it);
            }
        }

        // For screenshots: show a window tile mid-drag on its way to another one.
        public void DemoDrag(string from, string to, float along)
        {
            Item a = null, b = null;
            foreach (Item it in items) { if (it.Title == from) a = it; if (it.Title == to) b = it; }
            if (a == null || b == null) return;
            press = a; targetItem = b; dragging = true;
            pressPt = new Point((int)(a.Map.X + a.Map.Width / 2), (int)(a.Map.Y + a.Map.Height / 2));
            float tx = b.Map.X + b.Map.Width / 2, ty = b.Map.Y + b.Map.Height / 2;
            mousePt = new Point((int)(pressPt.X + (tx - pressPt.X) * along), (int)(pressPt.Y + (ty - pressPt.Y) * along));
        }

        public void Reload()
        {
            Screen primary = Screen.PrimaryScreen;
            s = ForceScale > 0 ? ForceScale : Win.Scale(primary.Bounds);
            Fonts.Ensure(s);
            m = (float)Math.Round(26 * s);
            pad = (float)Math.Round(16 * s);
            headerH = (float)Math.Round(54 * s);
            footerH = (float)Math.Round(36 * s);

            List<Mon> ms = new List<Mon>();
            List<Item> its = new List<Item>();
            if (Demo) DemoData(ms, its); else LiveData(ms, its);

            union = Rectangle.Empty;
            foreach (Mon mo in ms) union = union.IsEmpty ? mo.Bounds : Rectangle.Union(union, mo.Bounds);
            k = Math.Min(500 * s / union.Width, 400 * s / union.Height);
            float mapW = union.Width * k, mapH = union.Height * k;
            float innerW = (float)Math.Ceiling(Math.Max(mapW, 470 * s));
            float bodyH = SettingsView ? DrawSettings(null, 0, 0, innerW) : mapH;
            content = new RectangleF(m, m, (float)Math.Ceiling(innerW + pad * 2), (float)Math.Ceiling(headerH + bodyH + footerH));
            origin = new PointF(m + pad + (innerW - mapW) / 2, m + headerH);

            mons.Clear();
            foreach (Mon mo in ms)
            {
                mo.Map = MapRect(mo.Bounds);
                mo.Map.Inflate(-3 * s, -3 * s);
                mons.Add(mo);
            }

            items.Clear();
            foreach (Item it in its)
            {
                it.Map = MapRect(it.Frame);
                it.Map.Inflate(-3f * s, -3f * s);
                long best = 0;
                foreach (Mon mo in mons)
                {
                    Rectangle x = Rectangle.Intersect(mo.Bounds, it.Frame);
                    long area = (long)x.Width * x.Height;
                    if (area > best) { best = area; it.Mon = mo; }
                }
                if (it.Mon == null) continue;
                RectangleF inner = it.Mon.Map;
                inner.Inflate(-2 * s, -2 * s);
                it.Map.Intersect(inner);
                if (it.Map.Width < 4 || it.Map.Height < 4) continue;
                items.Add(it);
            }
            for (int i = 0; i < items.Count; i++)
                for (int j = i + 1; j < items.Count && !items[i].Covers; j++)
                    if (items[i].Map.IntersectsWith(items[j].Map)) items[i].Covers = true;

            Size sz = new Size((int)(content.Width + 2 * m), (int)(content.Height + 2 * m));
            if (Size != sz) Size = sz;
            string sk = sz + "/" + Look.Cur.Light;
            if (shadow == null || shadowKey != sk)
            {
                if (shadow != null) shadow.Dispose();
                shadow = Glass.Shadow(sz, content, 18 * s, 20 * s, Look.Cur.Light);
                shadowKey = sk;
            }
        }

        // Drop emoji (Segoe UI draws them as empty boxes).
        static string Plain(string t)
        {
            StringBuilder sb = new StringBuilder(t.Length);
            foreach (char c in t)
                if (!char.IsSurrogate(c) && c != '\uFE0F' && c != '\u200D') sb.Append(c);
            return sb.ToString().Trim();
        }

        RectangleF MapRect(Rectangle r)
        {
            return new RectangleF(origin.X + (r.Left - union.Left) * k, origin.Y + (r.Top - union.Top) * k, r.Width * k, r.Height * k);
        }

        public Rectangle ContentAt(Point windowPos)
        {
            return new Rectangle(windowPos.X + (int)content.X, windowPos.Y + (int)content.Y, (int)content.Width, (int)content.Height);
        }

        // Read what is behind the glass. Skipped while visible if Windows can't leave us out of the capture.
        public void CaptureBackdrop()
        {
            if (Visible && !ExcludedFromCapture) return;
            using (Bitmap raw = Glass.Capture(ContentAt(Location))) SetBackdrop(raw);
        }

        public void SetBackdrop(Bitmap raw)
        {
            if (blurred != null) blurred.Dispose();
            blurred = Glass.Blur(raw);
            glassKey = null;
        }

        void EnsureGlass()
        {
            if (blurred == null) return;
            Size sz = new Size((int)Math.Ceiling(content.Width), (int)Math.Ceiling(content.Height));
            string key = sz + "/" + Look.Cur.Name;
            if (glass != null && glassKey == key) return;
            if (glass != null) glass.Dispose();
            glass = Glass.Upscale(blurred, sz, Look.Cur.Sat);
            glassKey = key;
        }

        // ---------- input ----------

        Item HitItem(PointF p, Item skip)
        {
            foreach (Item it in items)
                if (it != skip && it.Map.Contains(p)) return it;
            return null;
        }

        Mon HitMon(PointF p)
        {
            foreach (Mon mo in mons) if (mo.Map.Contains(p)) return mo;
            return null;
        }

        Zone ZoneAt(Point p)
        {
            for (int i = zones.Count - 1; i >= 0; i--) if (zones[i].R.Contains(p)) return zones[i];
            return null;
        }

        void AddZone(RectangleF r, string key, Action a)
        {
            Zone z = new Zone();
            z.R = r; z.Key = key; z.Do = a;
            zones.Add(z);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Zone z = ZoneAt(e.Location);
                downKey = z != null ? z.Key : null;
                if (z == null && !SettingsView)
                {
                    press = HitItem(e.Location, null);
                    pressPt = mousePt = e.Location;
                    dragging = false;
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            mousePt = e.Location;
            bool redraw = false;
            if (press != null)
            {
                if (!dragging && (Math.Abs(e.X - pressPt.X) > 4 * s || Math.Abs(e.Y - pressPt.Y) > 4 * s)) dragging = true;
                if (dragging)
                {
                    targetItem = HitItem(e.Location, press);
                    targetMon = targetItem == null ? HitMon(e.Location) : null;
                    if (targetMon == press.Mon) targetMon = null;
                    redraw = true;
                }
            }
            else
            {
                Zone z = ZoneAt(e.Location);
                string key = z != null ? z.Key : null;
                if (key != hotKey) { hotKey = key; redraw = true; }
                Item h = key == null && !SettingsView ? HitItem(e.Location, null) : null;
                if (h != hoverItem) { hoverItem = h; redraw = true; }
            }
            if (redraw) Redraw();
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (press == null && (hotKey != null || hoverItem != null)) { hotKey = null; hoverItem = null; Redraw(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (press != null)
                {
                    Item p = press, t = targetItem;
                    Mon mo = targetMon;
                    bool wasDrag = dragging;
                    press = targetItem = null;
                    targetMon = null;
                    dragging = false;
                    if (app != null)
                    {
                        if (!wasDrag) app.FocusWindow(p.H);
                        else if (t != null) app.SwapWindows(p.H, t.H);
                        else if (mo != null && mo.Screen != null) app.MoveToScreen(p.H, mo.Screen);
                    }
                    Redraw();
                }
                else
                {
                    Zone z = ZoneAt(e.Location);
                    string key = downKey;
                    downKey = null;
                    if (z != null && z.Key == key && z.Do != null) z.Do();
                }
            }
            base.OnMouseUp(e);
        }

        void SetView(bool settings)
        {
            SettingsView = settings;
            hotKey = null;
            hoverItem = null;
            if (app != null) app.RefreshPanel(); else { Reload(); Redraw(); }
        }

        void Changed()
        {
            Settings.Save();
            if (app != null) app.ApplySettings(); else { Reload(); Redraw(); }
        }

        // ---------- drawing ----------

        protected override void Render(Graphics g, Size size)
        {
            zones.Clear();
            Theme th = Look.Cur;
            Color acc = Look.Acc;
            EnsureGlass();
            if (shadow != null) g.DrawImageUnscaled(shadow, 0, 0);
            using (GraphicsPath p = Art.Round(content, 20 * s)) Glass.Fill(g, p, content, glass, th, acc);

            DrawHeader(g, th, acc);
            if (SettingsView) DrawSettings(g, content.X + pad, content.Y + headerH, content.Width - pad * 2);
            else DrawMap(g, th, acc);

            string hint;
            if (SettingsView && app != null && app.Recording != null) hint = "Press the new shortcut  ·  Esc cancels  ·  Backspace turns it off";
            else if (SettingsView) hint = "Saved as you go  ·  right-click the lip to come back here";
            else if (dragging) hint = targetItem != null ? "Drop to swap" : targetMon != null ? "Drop to move to this screen" : "Drop on a window or another screen";
            else hint = "Drag onto a window to swap  ·  onto a screen to move  ·  click to focus";
            Art.Text(g, hint, Fonts.Small, th.Sub, new RectangleF(content.X + pad, content.Bottom - footerH, content.Width - pad * 2, footerH - 6 * s), StringAlignment.Center);
        }

        void HeaderButton(Graphics g, RectangleF r, string key, Action a, Theme th)
        {
            if (key == hotKey) Art.Fill(g, r, 9 * s, th.TileHot);
            AddZone(r, key, a);
        }

        void DrawHeader(Graphics g, Theme th, Color acc)
        {
            float cy = content.Y + (headerH - 8 * s) / 2 + 2 * s;
            float bs = 32 * s;
            if (SettingsView)
            {
                RectangleF back = new RectangleF(content.X + pad - 6 * s, cy - bs / 2, bs, bs);
                HeaderButton(g, back, "back", delegate { SetView(false); }, th);
                Icons.Chevron(g, back, th.Text, s, true);
                Art.Text(g, "Customize", Fonts.Title, th.Text, new RectangleF(back.Right + 4 * s, cy - 14 * s, 220 * s, 28 * s), StringAlignment.Near);
            }
            else
            {
                float d = 24 * s;
                RectangleF mark = new RectangleF(content.X + pad, cy - d / 2, d, d);
                using (GraphicsPath p = Art.Round(mark, 7.5f * s))
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(mark.X - 1, mark.Y - 1, mark.Width + 2, mark.Height + 2), Look.Mix(acc, Color.White, 0.25f), acc, 90f))
                    g.FillPath(b, p);
                Art.Arrows(g, mark.X, mark.Y, d, Look.OnAccent(acc));
                Art.Text(g, "Swappr", Fonts.Title, th.Text, new RectangleF(mark.Right + 10 * s, cy - 14 * s, 160 * s, 28 * s), StringAlignment.Near);

                RectangleF gear = new RectangleF(content.Right - pad - bs + 6 * s, cy - bs / 2, bs, bs);
                HeaderButton(g, gear, "gear", delegate { SetView(true); }, th);
                Icons.Sliders(g, gear, th.Text, s);
                RectangleF undo = new RectangleF(gear.X - bs - 4 * s, cy - bs / 2, bs, bs);
                HeaderButton(g, undo, "undo", delegate { if (app != null) app.SwapBack(); }, th);
                Icons.Undo(g, undo, th.Text, s);
            }
            using (Pen p = new Pen(th.Line, 1f))
                g.DrawLine(p, content.X + pad, content.Y + headerH - 10 * s, content.Right - pad, content.Y + headerH - 10 * s);
        }

        void DrawMap(Graphics g, Theme th, Color acc)
        {
            foreach (Mon mo in mons)
            {
                bool hot = dragging && mo == targetMon;
                Art.Fill(g, mo.Map, 10 * s, hot ? Color.FromArgb(60, acc) : (th.Light ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(22, 255, 255, 255)));
                Art.Stroke(g, mo.Map, 10 * s, hot ? acc : th.Line, (hot ? 2f : 1f) * s);
                if (mo.Primary)
                {
                    float d = 5 * s;
                    using (SolidBrush b = new SolidBrush(acc)) g.FillEllipse(b, mo.Map.X + 8 * s, mo.Map.Y + 8 * s, d, d);
                }
            }

            for (int i = items.Count - 1; i >= 0; i--)
            {
                Item it = items[i];
                g.SetClip(it.Mon.Map);
                if (dragging && it == press)
                {
                    using (GraphicsPath path = Art.Round(it.Map, 7 * s))
                    using (Pen p = new Pen(th.Sub, 1.2f * s))
                    {
                        p.DashStyle = DashStyle.Dash;
                        g.DrawPath(p, path);
                    }
                }
                else DrawItem(g, it, it.Map, dragging && it == targetItem, !dragging && it == hoverItem, false, th, acc);
                g.ResetClip();
            }

            if (dragging && press != null)
            {
                RectangleF r = press.Map;
                r.Offset(mousePt.X - pressPt.X, mousePt.Y - pressPt.Y);
                RectangleF sh = r;
                sh.Offset(0, 4 * s);
                Art.Fill(g, sh, 8 * s, Color.FromArgb(60, 0, 0, 0));
                DrawItem(g, press, r, false, false, true, th, acc);
            }
        }

        void DrawItem(Graphics g, Item it, RectangleF r, bool target, bool hover, bool ghost, Theme th, Color acc)
        {
            float rad = 7 * s;
            // A window lying over another one gets a solid base, so the one below doesn't show through.
            if (!ghost && it.Covers)
                Art.Fill(g, r, rad, th.Light ? Color.FromArgb(240, 244, 245, 250) : Look.Mix(Color.FromArgb(242, th.Tint), Color.FromArgb(242, 40, 40, 52), 0.5f));
            Color fill = target ? Color.FromArgb(130, acc) : hover ? th.TileHot : ghost ? Look.Mix(th.Light ? Color.FromArgb(240, 255, 255, 255) : Color.FromArgb(240, 52, 52, 66), acc, 0.12f) : th.Tile;
            Art.Fill(g, r, rad, fill);
            Art.Stroke(g, r, rad, target || ghost ? acc : (hover ? th.Stroke : th.Line), (target || ghost ? 1.8f : 1f) * s);

            float icon = Math.Min(26 * s, Math.Min(r.Width, r.Height) * 0.5f);
            bool showText = r.Height >= icon + 24 * s && r.Width >= 50 * s;
            float blockH = icon + (showText ? 20 * s : 0);
            float iy = r.Y + (r.Height - blockH) / 2;
            if (it.Icon != null && icon >= 8) g.DrawImage(it.Icon, r.X + (r.Width - icon) / 2, iy, icon, icon);
            if (showText)
                Art.Text(g, it.Title, Fonts.Small, target ? Look.OnAccent(acc) : th.Text, new RectangleF(r.X + 5 * s, iy + icon + 3 * s, r.Width - 10 * s, 17 * s), StringAlignment.Center);
        }

        float Label(Graphics g, string text, float x, float y, float w, Theme th)
        {
            if (g != null) Art.Text(g, text.ToUpperInvariant(), Fonts.Label, th.Sub, new RectangleF(x, y, w, 18 * s), StringAlignment.Near);
            return y + 24 * s;
        }

        // Draws the Customize view (or only measures it when g is null). Returns its height.
        float DrawSettings(Graphics g, float x, float y, float w)
        {
            Theme th = Look.Cur;
            Color acc = Look.Acc;
            float y0 = y;
            y += 2 * s;

            // Theme chips
            y = Label(g, "Theme", x, y, w, th);
            float cx = x, chipH = 32 * s, gap = 8 * s;
            foreach (Theme t in Look.Themes)
            {
                float tw = TextRenderer.MeasureText(t.Name, Fonts.Body).Width + 36 * s;
                if (cx > x && cx + tw > x + w) { cx = x; y += chipH + gap; }
                RectangleF r = new RectangleF(cx, y, tw, chipH);
                if (g != null)
                {
                    string key = "theme:" + t.Name;
                    bool sel = t.Name == th.Name;
                    Art.Fill(g, r, chipH / 2, sel ? Color.FromArgb(th.Light ? 55 : 70, acc) : key == hotKey ? th.TileHot : th.Tile);
                    Art.Stroke(g, r, chipH / 2, sel ? acc : th.Line, (sel ? 1.6f : 1f) * s);
                    float d = 12 * s;
                    RectangleF sw = new RectangleF(r.X + 12 * s, r.Y + (chipH - d) / 2, d, d);
                    using (SolidBrush b = new SolidBrush(t.Swatch)) g.FillEllipse(b, sw);
                    using (Pen p = new Pen(Color.FromArgb(110, 140, 140, 150), 1f)) g.DrawEllipse(p, sw);
                    Art.Text(g, t.Name, Fonts.Body, th.Text, new RectangleF(sw.Right + 7 * s, r.Y, r.Width - 30 * s, chipH), StringAlignment.Near);
                    Theme pick = t;
                    AddZone(r, key, delegate { Settings.Theme = pick.Name; Changed(); });
                }
                cx += tw + gap;
            }
            y += chipH + 20 * s;

            // Accent swatches
            y = Label(g, "Accent", x, y, w, th);
            float ad = 26 * s;
            for (int i = 0; i < Look.Accents.Length; i++)
            {
                RectangleF r = new RectangleF(x + 4 * s + i * (ad + 14 * s), y + 4 * s, ad, ad);
                if (g == null) continue;
                string key = "accent:" + i;
                bool sel = i == Settings.Accent;
                if (sel || key == hotKey)
                {
                    RectangleF o = r;
                    o.Inflate(4 * s, 4 * s);
                    using (Pen p = new Pen(sel ? th.Text : th.Sub, (sel ? 2f : 1.2f) * s)) g.DrawEllipse(p, o);
                }
                using (SolidBrush b = new SolidBrush(Look.Accents[i])) g.FillEllipse(b, r);
                using (Pen p = new Pen(th.Light ? Color.FromArgb(50, 0, 0, 0) : Color.FromArgb(40, 255, 255, 255), 1f)) g.DrawEllipse(p, r);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillEllipse(b, r.X + ad * 0.22f, r.Y + ad * 0.12f, ad * 0.42f, ad * 0.28f);
                int pick = i;
                RectangleF hit = r;
                hit.Inflate(6 * s, 6 * s);
                AddZone(hit, key, delegate { Settings.Accent = pick; Changed(); });
            }
            y += ad + 8 * s + 20 * s;

            // Lip style tiles
            y = Label(g, "Lip", x, y, w, th);
            int n = LipArt.Styles.Length;
            float tg = 8 * s, tW = (w - tg * (n - 1)) / n, tH = 92 * s;
            for (int i = 0; i < n; i++)
            {
                if (g == null) break;
                string style = LipArt.Styles[i];
                string key = "lip:" + style;
                bool sel = style == Settings.LipStyle, hot = key == hotKey;
                RectangleF tile = new RectangleF(x + i * (tW + tg), y, tW, tH);
                Art.Fill(g, tile, 12 * s, hot ? th.TileHot : th.Tile);
                Art.Stroke(g, tile, 12 * s, sel ? acc : th.Line, (sel ? 1.6f : 1f) * s);
                RectangleF scr = new RectangleF(tile.X + 7 * s, tile.Y + 7 * s, tile.Width - 14 * s, tH - 34 * s);
                Art.Fill(g, scr, 7 * s, th.Light ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(80, 0, 0, 0));
                Region old = g.Clip;
                g.SetClip(scr, CombineMode.Intersect);
                LipArt.Draw(g, style, Settings.RightSide, Settings.RightSide ? scr.Right : scr.X, scr.Y + scr.Height / 2, s * 0.52f, 1f, false, th, acc);
                g.Clip = old;
                Art.Text(g, style, Fonts.Small, sel ? th.Text : th.Sub, new RectangleF(tile.X, scr.Bottom + 2 * s, tile.Width, tile.Bottom - scr.Bottom - 4 * s), StringAlignment.Center);
                string pick = style;
                AddZone(tile, key, delegate { Settings.LipStyle = pick; Changed(); });
            }
            y += tH + 20 * s;

            // Size and side, side by side
            float half = (w - 16 * s) / 2;
            Label(g, "Size", x, y, half, th);
            y = Label(g, "Side", x + half + 16 * s, y, half, th);
            Segments(g, new RectangleF(x, y, half, 32 * s), new string[] { "Small", "Medium", "Large" }, Settings.LipSize, "size",
                delegate (int v) { Settings.LipSize = v; Changed(); }, th, acc);
            Segments(g, new RectangleF(x + half + 16 * s, y, half, 32 * s), new string[] { "Left", "Right" }, Settings.RightSide ? 1 : 0, "side",
                delegate (int v) { Settings.RightSide = v == 1; Changed(); }, th, acc);
            y += 32 * s + 18 * s;

            // The round badge shown over windows while dragging one
            y = Label(g, "Swap badge on windows while dragging", x, y, w, th);
            Segments(g, new RectangleF(x, y, w, 32 * s), new string[] { "Off", "Small", "Medium", "Large" }, Settings.BadgeSize, "badge",
                delegate (int v) { Settings.BadgeSize = v; Changed(); }, th, acc);
            y += 32 * s + 18 * s;

            // Global shortcuts: click one, then press the new keys
            y = Label(g, "Shortcuts", x, y, w, th);
            y = ShortcutRow(g, "Swap the last two windows", "last", Settings.KeyLast, x, y, w, th, acc);
            y = ShortcutRow(g, "Swap back", "back", Settings.KeyBack, x, y, w, th, acc);
            y += 10 * s;

            // Start with Windows
            RectangleF row = new RectangleF(x, y, w, 34 * s);
            if (g != null)
            {
                bool on = App.IsAutostart();
                if (hotKey == "autostart") Art.Fill(g, new RectangleF(row.X - 8 * s, row.Y, row.Width + 16 * s, row.Height), 10 * s, th.Tile);
                Art.Text(g, "Start with Windows", Fonts.Body, th.Text, row, StringAlignment.Near);
                RectangleF sw = new RectangleF(row.Right - 44 * s, row.Y + (row.Height - 24 * s) / 2, 44 * s, 24 * s);
                Art.Fill(g, sw, sw.Height / 2, on ? acc : th.Tile);
                Art.Stroke(g, sw, sw.Height / 2, on ? Color.FromArgb(60, 255, 255, 255) : th.Line, 1f);
                float kd = 18 * s;
                RectangleF knob = new RectangleF(on ? sw.Right - 3 * s - kd : sw.X + 3 * s, sw.Y + 3 * s, kd, kd);
                using (SolidBrush b = new SolidBrush(on ? Look.OnAccent(acc) : (th.Light ? Color.White : Color.FromArgb(220, 220, 228)))) g.FillEllipse(b, knob);
                AddZone(row, "autostart", delegate { App.SetAutostart(!App.IsAutostart()); Redraw(); });
            }
            y += row.Height + 6 * s;
            return y - y0;
        }

        float ShortcutRow(Graphics g, string text, string which, Shortcut sc, float x, float y, float w, Theme th, Color acc)
        {
            RectangleF row = new RectangleF(x, y, w, 34 * s);
            if (g != null)
            {
                string key = "key:" + which;
                bool rec = app != null && app.Recording == which;
                bool ok = app == null || app.KeyOk(which);
                Art.Text(g, text, Fonts.Body, th.Text, row, StringAlignment.Near);
                float fw = 210 * s;
                RectangleF field = new RectangleF(row.Right - fw, row.Y + 1 * s, fw, row.Height - 2 * s);
                if (rec)
                {
                    Art.Fill(g, field, 9 * s, Color.FromArgb(th.Light ? 45 : 60, acc));
                    Art.Stroke(g, field, 9 * s, acc, 1.6f * s);
                    Art.Text(g, "Press keys…", Fonts.Small, th.Text, field, StringAlignment.Center);
                }
                else
                {
                    if (key == hotKey) Art.Fill(g, field, 9 * s, th.Tile);
                    if (sc.Off) Art.Text(g, "Off  ·  click to set  ", Fonts.Small, th.Sub, field, StringAlignment.Far);
                    else
                    {
                        Color warn = Color.FromArgb(240, 110, 90);
                        string[] parts = sc.Parts();
                        float cx = field.Right - 4 * s, ch = field.Height - 8 * s;
                        for (int i = parts.Length - 1; i >= 0; i--)
                        {
                            float tw = Math.Max(ch, TextRenderer.MeasureText(parts[i], Fonts.Small).Width + 8 * s);
                            RectangleF cap = new RectangleF(cx - tw, field.Y + 4 * s, tw, ch);
                            RectangleF under = cap;
                            under.Offset(0, 1.5f * s);
                            Art.Fill(g, under, 6 * s, th.Light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(90, 0, 0, 0));
                            Art.Fill(g, cap, 6 * s, th.Light ? Color.FromArgb(235, 255, 255, 255) : th.TileHot);
                            Art.Stroke(g, cap, 6 * s, ok ? th.Line : warn, (ok ? 1f : 1.4f) * s);
                            Art.Text(g, parts[i], Fonts.Small, th.Text, cap, StringAlignment.Center);
                            cx -= tw + 4 * s;
                        }
                        if (!ok) Art.Text(g, "in use", Fonts.Small, warn, new RectangleF(cx - 70 * s, field.Y, 64 * s, field.Height), StringAlignment.Far);
                    }
                }
                AddZone(field, key, delegate { if (app != null) app.StartRecording(which); });
            }
            return y + row.Height + 6 * s;
        }

        void Segments(Graphics g, RectangleF r, string[] labels, int sel, string key, Action<int> pick, Theme th, Color acc)
        {
            if (g == null) return;
            Art.Fill(g, r, r.Height / 2, th.Tile);
            Art.Stroke(g, r, r.Height / 2, th.Line, 1f);
            float sw = r.Width / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                RectangleF q = new RectangleF(r.X + i * sw, r.Y, sw, r.Height);
                RectangleF qi = q;
                qi.Inflate(-3 * s, -3 * s);
                string k2 = key + ":" + i;
                if (i == sel) Art.Fill(g, qi, qi.Height / 2, acc);
                else if (k2 == hotKey) Art.Fill(g, qi, qi.Height / 2, th.TileHot);
                Art.Text(g, labels[i], Fonts.Small, i == sel ? Look.OnAccent(acc) : th.Text, q, StringAlignment.Center);
                int v = i;
                AddZone(q, k2, delegate { pick(v); });
            }
        }

        // For the self-test: is each window drawn at the centre of its own map tile (when not covered)?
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

        public int ZoneCount { get { return zones.Count; } }
    }

    class HotkeyWindow : NativeWindow
    {
        readonly Action<int> onHotkey;
        public HotkeyWindow(Action<int> onHotkey) { this.onHotkey = onHotkey; CreateHandle(new CreateParams()); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312) onHotkey(m.WParam.ToInt32());
            base.WndProc(ref m);
        }
    }

    class App : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "Swappr";

        readonly Native.WinEventProc proc; // kept in a field so the GC never collects the hook callback
        readonly IntPtr hook, hookFocus;
        readonly FocusHistory focus = new FocusHistory();
        readonly KeyRecorder recorder;
        readonly Control ui = new Control();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly HotkeyWindow hotkeys;
        public bool BackOk = true, LastOk = true;
        public string Recording; // "back" or "last" while a new shortcut is being typed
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
            hookFocus = Native.SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, proc, 0, 0, 0x0002); // FOREGROUND
            focus.Note(Native.GetForegroundWindow(), Pid);
            recorder = new KeyRecorder(ui);

            tick.Interval = 30;
            tick.Tick += delegate { OnTick(); };

            hotkeys = new HotkeyWindow(delegate (int id) { if (id == 1) SwapBack(); else if (id == 2) SwapLastTwo(); });
            RegisterKeys();

            MigrateAutostart();
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Customize…", null, delegate { OpenSettings(); });
            ToolStripMenuItem last = new ToolStripMenuItem("Swap last two windows", null, delegate { SwapLastTwo(); });
            ToolStripMenuItem back = new ToolStripMenuItem("Swap back", null, delegate { SwapBack(); });
            menu.Items.Add(last);
            menu.Items.Add(back);
            ToolStripMenuItem auto = new ToolStripMenuItem("Start with Windows");
            auto.Checked = IsAutostart();
            auto.Click += delegate { SetAutostart(!auto.Checked); auto.Checked = IsAutostart(); };
            menu.Opening += delegate
            {
                auto.Checked = IsAutostart();
                last.ShortcutKeyDisplayString = LastOk ? Settings.KeyLast.Name : "";
                back.ShortcutKeyDisplayString = BackOk ? Settings.KeyBack.Name : "";
            };
            menu.Items.Add(auto);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { Quit(); });

            tray.Icon = Art.TrayIcon();
            tray.Text = "Swappr";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { SwapBack(); };
            tray.Visible = true;

            lip = new Lip(this);
            lip.SwapClicked = SwapBack;
            lip.Relayout();
            lip.ShowQuiet();
            panel = new MapPanel(this);

            watch.Interval = 40;
            watch.Tick += delegate { Watch(); };
            watch.Start();
            SystemEvents.DisplaySettingsChanged += delegate { ui.BeginInvoke((MethodInvoker)delegate { lip.Relayout(); ClosePanel(); }); };

            if (!quiet)
                tray.ShowBalloonTip(4000, "Swappr is running",
                    "Click the lip on the screen edge for the map, right-click it to customize." +
                    (LastOk && !Settings.KeyLast.Off ? " " + Settings.KeyLast.Name + " swaps your last two windows." : ""), ToolTipIcon.None);
        }

        // ---------- the lip and the panel ----------

        public void TogglePanel()
        {
            if (panel.Visible) ClosePanel(); else OpenPanel(false);
        }

        public void OpenSettings()
        {
            if (!panel.Visible) { OpenPanel(true); return; }
            if (!panel.SettingsView) { panel.SettingsView = true; RefreshPanel(); }
        }

        void OpenPanel(bool settings)
        {
            panel.SettingsView = settings;
            panel.Reload();
            PlacePanel();
            panel.CaptureBackdrop(); // still hidden here, so the capture is clean
            panel.Redraw();
            panel.FadeIn();
            panel.ShowQuiet();
            lip.SetOpen(true);
            refreshIn = 25;
        }

        void ClosePanel()
        {
            StopRecording();
            if (panel.Visible) panel.Hide();
            if (lip.Open) lip.SetOpen(false);
        }

        public void RefreshPanel()
        {
            if (!panel.Visible) return;
            Rectangle before = panel.Bounds;
            panel.Reload();
            PlacePanel();
            if (panel.Bounds != before) panel.CaptureBackdrop();
            panel.Redraw();
        }

        public void ApplySettings()
        {
            lip.Relayout();
            if (panel.Visible) RefreshPanel();
        }

        void PlacePanel()
        {
            Screen p = Screen.PrimaryScreen;
            Rectangle w = p.WorkingArea;
            float s = Win.Scale(p.Bounds);
            int off = panel.Off, cw = panel.Width - 2 * off, ch = panel.Height - 2 * off;
            int gap = lip.Width + (int)(10 * s);
            int x = Settings.RightSide ? p.Bounds.Right - gap - cw - off : p.Bounds.Left + gap - off;
            Rectangle l = lip.LipRect();
            int cy = l.Top + l.Height / 2 - ch / 2;
            cy = Math.Max(w.Top + (int)(10 * s), Math.Min(w.Bottom - ch - (int)(10 * s), cy));
            panel.Location = new Point(x, cy - off);
        }

        public void LipMoved()
        {
            if (!panel.Visible) return;
            PlacePanel();
            panel.CaptureBackdrop();
            panel.Redraw();
        }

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

        // Runs every 40 ms: closes the panel on an outside click, refreshes it, hides the lip over full-screen apps.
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
                    refreshIn = 25;
                    if (!panel.SettingsView)
                    {
                        Size before = panel.Size;
                        panel.Reload();
                        if (panel.Size != before) PlacePanel();
                    }
                    panel.CaptureBackdrop();
                    panel.Redraw();
                }
            }
            else mouseWasDown = false;

            if (watchCount % 12 == 0)
            {
                bool full = FullScreenOnMain();
                if (full && lip.Visible) { ClosePanel(); lip.Hide(); }
                else if (!full && !lip.Visible) lip.ShowQuiet();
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
            if (ev == 0x0003) { focus.Note(hwnd, Pid); return; }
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
            if (Settings.BadgeSize == 0 || IsResizeGrab(hwnd)) { dragged = IntPtr.Zero; return; }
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
                int size = (int)(Settings.BadgePixels * Win.MonitorDpi(f) / 96.0);
                Badge b = new Badge(t, f, size);
                b.Prepare();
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

        public void SwapBack()
        {
            if (lastA == IntPtr.Zero || !Native.IsWindow(lastA) || !Native.IsWindow(lastB)) return;
            Win.Swap(lastA, Win.Capture(lastA), lastB);
            refreshIn = 4;
        }

        // Swaps the active window with the one used before it. Pressing it again puts them back.
        public void SwapLastTwo()
        {
            IntPtr a, b;
            if (!focus.LastTwo(Pid, out a, out b)) return;
            DoSwap(a, Win.Capture(a), b);
            refreshIn = 4;
        }

        // ---------- shortcuts ----------

        public void RegisterKeys()
        {
            Native.UnregisterHotKey(hotkeys.Handle, 1);
            Native.UnregisterHotKey(hotkeys.Handle, 2);
            Shortcut kb = Settings.KeyBack, kl = Settings.KeyLast;
            BackOk = kb.Off || Native.RegisterHotKey(hotkeys.Handle, 1, (uint)kb.Mods | 0x4000, (uint)kb.Vk);
            LastOk = kl.Off || Native.RegisterHotKey(hotkeys.Handle, 2, (uint)kl.Mods | 0x4000, (uint)kl.Vk);
        }

        public bool KeyOk(string which) { return which == "back" ? BackOk : LastOk; }

        public void StartRecording(string which)
        {
            StopRecording();
            Native.UnregisterHotKey(hotkeys.Handle, 1); // so the current combination can be typed again
            Native.UnregisterHotKey(hotkeys.Handle, 2);
            Recording = which;
            bool ok = recorder.Start(delegate (int result, Shortcut sc)
            {
                if (result == 1)
                {
                    if (which == "back") { Settings.KeyBack = sc; if (sc.Same(Settings.KeyLast)) Settings.KeyLast = Shortcut.None; }
                    else { Settings.KeyLast = sc; if (sc.Same(Settings.KeyBack)) Settings.KeyBack = Shortcut.None; }
                }
                else if (result == 2)
                {
                    if (which == "back") Settings.KeyBack = Shortcut.None; else Settings.KeyLast = Shortcut.None;
                }
                if (result != 0) Settings.Save();
                Log.Write("shortcut " + which + ": " + (result == 0 ? "unchanged" : result == 2 ? "off" : sc.Name));
                StopRecording();
            });
            if (!ok) { Recording = null; RegisterKeys(); }
            if (panel.Visible) panel.Redraw();
        }

        public void StopRecording()
        {
            if (Recording == null) return;
            recorder.Stop();
            Recording = null;
            RegisterKeys();
            if (panel.Visible) panel.Redraw();
        }

        void CloseBadges()
        {
            foreach (Badge b in badges) { b.Close(); b.Dispose(); }
            badges.Clear();
            badgesShown = false;
        }

        // ---------- autostart ----------

        public static bool IsAutostart()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue(RunName) != null;
        }

        public static void SetAutostart(bool on)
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
            recorder.Stop();
            Native.UnhookWinEvent(hook);
            Native.UnhookWinEvent(hookFocus);
            Native.UnregisterHotKey(hotkeys.Handle, 1);
            Native.UnregisterHotKey(hotkeys.Handle, 2);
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
            {
                // Errors go to selftest.log as a crash instead of popping up a dialog.
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                return SelfTest.Run(Application.StartupPath);
            }
            if (args.Length > 0 && args[0] == "--screenshots")
                return Shots.Run(args.Length > 1 ? args[1] : Path.Combine(Application.StartupPath, "docs"));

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

    // Renders the README screenshots (docs/*.png) from made-up screens and windows: nobody's real desktop.
    static class Shots
    {
        static readonly Color[] Blobs =
        {
            Color.FromArgb(255, 122, 89), Color.FromArgb(64, 136, 255), Color.FromArgb(146, 98, 255),
            Color.FromArgb(28, 196, 140), Color.FromArgb(247, 166, 30), Color.FromArgb(246, 70, 110),
        };

        static Bitmap Wallpaper(int w, int h, int seed)
        {
            using (Bitmap raw = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(raw))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (LinearGradientBrush lg = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(16, 20, 50), Color.FromArgb(56, 18, 68), 35f))
                        g.FillRectangle(lg, 0, 0, w, h);
                    Random rnd = new Random(seed);
                    for (int i = 0; i < 9; i++)
                    {
                        int d = rnd.Next(h / 3, h);
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(225, Blobs[rnd.Next(Blobs.Length)])))
                            g.FillEllipse(b, rnd.Next(-d / 2, w - d / 2), rnd.Next(-d / 2, h - d / 2), d, d);
                    }
                }
                int sw = Math.Max(4, w / 24), sh = Math.Max(4, h / 24);
                using (Bitmap small = new Bitmap(sw, sh, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(raw, 0, 0, sw, sh);
                    }
                    Glass.BoxBlur(small, 3, 3);
                    return Glass.Upscale(small, new Size(w, h), 1.15f);
                }
            }
        }

        static Bitmap App(int i)
        {
            string[] c = MapPanel.DemoApps[i][2].Split(',');
            return MapPanel.DemoIcon(MapPanel.DemoApps[i][1], Color.FromArgb(int.Parse(c[0]), int.Parse(c[1]), int.Parse(c[2])));
        }

        static Color AppColor(int i)
        {
            string[] c = MapPanel.DemoApps[i][2].Split(',');
            return Color.FromArgb(int.Parse(c[0]), int.Parse(c[1]), int.Parse(c[2]));
        }

        // A made-up app window: title bar, icon, and a page of placeholder content.
        static void FakeWindow(Graphics g, Rectangle r, int app, bool dark)
        {
            for (int i = 14; i >= 1; i--)
            {
                RectangleF q = r;
                q.Inflate(i, i);
                q.Offset(0, 5);
                Art.Fill(g, q, 10 + i, Color.FromArgb(6, 0, 0, 0));
            }
            Color body = dark ? Color.FromArgb(30, 31, 38) : Color.FromArgb(250, 250, 252);
            Color bar = dark ? Color.FromArgb(42, 43, 52) : Color.FromArgb(236, 237, 242);
            Color ink = dark ? Color.FromArgb(225, 225, 232) : Color.FromArgb(40, 40, 48);
            Color line = dark ? Color.FromArgb(64, 66, 78) : Color.FromArgb(214, 216, 224);
            Art.Fill(g, r, 10, body);
            Region old = g.Clip;
            g.SetClip(new Rectangle(r.X, r.Y, r.Width, 40), CombineMode.Intersect);
            Art.Fill(g, r, 10, bar);
            g.Clip = old;
            g.DrawImage(App(app), r.X + 14, r.Y + 10, 20, 20);
            using (Font f = new Font("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel))
                Art.Text(g, MapPanel.DemoApps[app][0], f, ink, new RectangleF(r.X + 42, r.Y, r.Width - 160, 40), StringAlignment.Near);
            using (Pen p = new Pen(Look.Mix(ink, body, 0.35f), 1.4f))
            {
                float y = r.Y + 20, x = r.Right - 26;
                g.DrawLine(p, x - 5, y - 5, x + 5, y + 5); g.DrawLine(p, x + 5, y - 5, x - 5, y + 5);
                g.DrawRectangle(p, x - 50, y - 5, 10, 10);
                g.DrawLine(p, x - 96, y, x - 86, y);
            }
            Rectangle c = new Rectangle(r.X + 24, r.Y + 64, r.Width - 48, r.Height - 88);
            int banner = Math.Min(c.Height / 3, 180);
            using (LinearGradientBrush lg = new LinearGradientBrush(new Rectangle(c.X, c.Y, c.Width, banner + 1), Look.Mix(AppColor(app), Color.White, 0.2f), Look.Mix(AppColor(app), Color.Black, 0.25f), 20f))
            using (GraphicsPath p = Art.Round(new RectangleF(c.X, c.Y, c.Width, banner), 8))
                g.FillPath(lg, p);
            Random rnd = new Random(app * 31 + r.Width);
            for (int y = c.Y + banner + 24; y + 10 < c.Bottom; y += 22)
                Art.Fill(g, new RectangleF(c.X, y, c.Width * (0.45f + (float)rnd.NextDouble() * 0.5f), 9), 4.5f, line);
        }

        static void Desk(Graphics g, int w, int h, int seed)
        {
            Random rnd = new Random(seed);
            for (int i = 0; i < Math.Max(3, w * h / 260000); i++)
            {
                int ww = rnd.Next(380, 620), hh = rnd.Next(280, 440);
                FakeWindow(g, new Rectangle(rnd.Next(-120, w - ww + 120), rnd.Next(-80, h - hh + 80), ww, hh), rnd.Next(MapPanel.DemoApps.Length), rnd.Next(2) == 0);
            }
        }

        static MapPanel Panel(float scale, bool settings)
        {
            MapPanel p = new MapPanel(null);
            p.Demo = true;
            p.ForceScale = scale;
            p.SettingsView = settings;
            p.Reload();
            return p;
        }

        static void Put(Graphics g, Bitmap clean, MapPanel p, Point at)
        {
            p.Reload();
            Rectangle cr = Rectangle.Intersect(p.ContentAt(at), new Rectangle(0, 0, clean.Width, clean.Height));
            using (Bitmap crop = clean.Clone(cr, PixelFormat.Format32bppArgb)) p.SetBackdrop(crop);
            using (Bitmap img = p.RenderBitmap()) g.DrawImage(img, at.X, at.Y, img.Width, img.Height);
        }

        static Graphics G(Bitmap b)
        {
            Graphics g = Graphics.FromImage(b);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            return g;
        }

        static void Hero(string file)
        {
            const float S = 1.5f;
            Settings.Theme = "Glass"; Settings.Accent = 0; Settings.LipStyle = "Island";
            int W = 1600, H = 900;
            using (Bitmap img = Wallpaper(W, H, 5))
            using (Graphics g = G(img))
            {
                FakeWindow(g, new Rectangle(880, 70, 640, 760), 4, false);
                FakeWindow(g, new Rectangle(500, 560, 520, 300), 1, true);
                FakeWindow(g, new Rectangle(250, 40, 420, 300), 2, false);
                using (Bitmap clean = (Bitmap)img.Clone())
                {
                    MapPanel p = Panel(S, false);
                    float lipW = LipArt.MaxSize("Island", S).Width;
                    Put(g, clean, p, new Point((int)(lipW + 14 * S) - p.Off, H / 2 - p.Height / 2));
                    LipArt.Draw(g, "Island", false, 0, H / 2f, S, 1f, true, Look.Cur, Look.Acc);
                    p.Dispose();
                }
                img.Save(file, ImageFormat.Png);
            }
        }

        static void Themes(string file)
        {
            const float S = 1f;
            int[] accents = { 0, 1, 2, 3, 5 };
            MapPanel p = Panel(S, false);
            int cols = 3, label = 40, gap = 10, pw = p.Width, ph = p.Height + label;
            int rows = (Look.Themes.Length + cols - 1) / cols;
            int W = cols * pw + (cols + 1) * gap, H = rows * ph + 2 * gap;
            using (Bitmap img = Wallpaper(W, H, 11))
            using (Graphics g = G(img))
            using (Font f = new Font("Segoe UI Semibold", 16f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                Desk(g, W, H, 4);
                using (Bitmap clean = (Bitmap)img.Clone())
                    for (int i = 0; i < Look.Themes.Length; i++)
                    {
                        Settings.Theme = Look.Themes[i].Name;
                        Settings.Accent = accents[i];
                        int row = i / cols, inRow = Math.Min(cols, Look.Themes.Length - row * cols);
                        int x0 = (W - inRow * pw - (inRow - 1) * gap) / 2;
                        Point at = new Point(x0 + (i % cols) * (pw + gap), gap + row * ph);
                        Put(g, clean, p, at);
                        string name = Look.Themes[i].Name + "  ·  " + Look.AccentNames[accents[i]];
                        RectangleF lr = new RectangleF(at.X, at.Y + p.Height - 18, pw, 34);
                        float tw = g.MeasureString(name, f).Width + 28;
                        Art.Fill(g, new RectangleF(lr.X + (pw - tw) / 2, lr.Y + 2, tw, 30), 15, Color.FromArgb(150, 10, 10, 16));
                        Art.Text(g, name, f, Color.White, lr, StringAlignment.Center);
                    }
                img.Save(file, ImageFormat.Png);
            }
            p.Dispose();
        }

        static void Customize(string file)
        {
            const float S = 1.25f;
            string[] themes = { "Glass", "Frost" };
            int[] accents = { 0, 1 };
            MapPanel p = Panel(S, true);
            int gap = 10, W = 2 * p.Width + 3 * gap, H = p.Height + 2 * gap;
            using (Bitmap img = Wallpaper(W, H, 21))
            using (Graphics g = G(img))
            {
                Desk(g, W, H, 9);
                using (Bitmap clean = (Bitmap)img.Clone())
                    for (int i = 0; i < 2; i++)
                    {
                        Settings.Theme = themes[i];
                        Settings.Accent = accents[i];
                        Settings.LipStyle = i == 0 ? "Island" : "Tab";
                        Put(g, clean, p, new Point(gap + i * (p.Width + gap), gap));
                    }
                img.Save(file, ImageFormat.Png);
            }
            p.Dispose();
        }

        static void Lips(string file)
        {
            const float K = 2f;
            Settings.Theme = "Glass";
            string[] states = { "idle", "hover", "open" };
            int cw = 104, ch = 300, groupGap = 26, top = 46, n = LipArt.Styles.Length;
            int W = n * (3 * cw) + (n + 1) * groupGap, H = top + ch + 56;
            using (Bitmap img = Wallpaper(W, H, 33))
            using (Graphics g = G(img))
            using (Font head = new Font("Segoe UI Semibold", 17f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font small = new Font("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                for (int si = 0; si < n; si++)
                {
                    float gx = groupGap + si * (3 * cw + groupGap);
                    Art.Text(g, LipArt.Styles[si], head, Color.White, new RectangleF(gx, 8, 3 * cw, top - 12), StringAlignment.Center);
                    for (int st = 0; st < 3; st++)
                    {
                        RectangleF scr = new RectangleF(gx + st * cw + 4, top, cw - 8, ch);
                        Art.Fill(g, scr, 12, Color.FromArgb(90, 0, 0, 0));
                        Art.Stroke(g, scr, 12, Color.FromArgb(50, 255, 255, 255), 1f);
                        Region old = g.Clip;
                        g.SetClip(scr, CombineMode.Intersect);
                        LipArt.Draw(g, LipArt.Styles[si], false, scr.X, scr.Y + ch / 2f, K, st == 0 ? 0f : 1f, st == 2, Look.Cur, Look.Accents[si]);
                        g.Clip = old;
                        Art.Text(g, states[st], small, Color.FromArgb(210, 255, 255, 255), new RectangleF(scr.X, scr.Bottom + 8, scr.Width, 22), StringAlignment.Center);
                    }
                }
                img.Save(file, ImageFormat.Png);
            }
        }

        static void Drag(string file)
        {
            const float S = 1.5f;
            Settings.Theme = "Aurora"; Settings.Accent = 2;
            MapPanel p = Panel(S, false);
            int gap = 10, W = p.Width + 2 * gap, H = p.Height + 2 * gap;
            using (Bitmap img = Wallpaper(W, H, 47))
            using (Graphics g = G(img))
            {
                Desk(g, W, H, 2);
                using (Bitmap clean = (Bitmap)img.Clone())
                {
                    Point at = new Point(gap, gap);
                    p.Reload();
                    Rectangle cr = p.ContentAt(at);
                    using (Bitmap crop = clean.Clone(cr, PixelFormat.Format32bppArgb)) p.SetBackdrop(crop);
                    p.DemoDrag("Chat", "Browser — Reading list", 0.78f);
                    using (Bitmap pi = p.RenderBitmap()) g.DrawImage(pi, at.X, at.Y, pi.Width, pi.Height);
                }
                img.Save(file, ImageFormat.Png);
            }
            p.Dispose();
        }

        static void Cursor(Graphics g, float x, float y, float k)
        {
            PointF[] pts = { new PointF(0, 0), new PointF(0, 23), new PointF(6, 17.5f), new PointF(10, 27), new PointF(14, 25.5f), new PointF(10, 16.5f), new PointF(17.5f, 16.5f) };
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(x + pts[i].X * k, y + pts[i].Y * k);
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillPolygon(b, pts);
            using (Pen p = new Pen(Color.Black, 1.4f)) g.DrawPolygon(p, pts);
        }

        static void Badge(string file)
        {
            const float S = 1.5f;
            Settings.Theme = "Glass"; Settings.Accent = 0;
            int W = 1400, H = 760;
            using (Bitmap img = Wallpaper(W, H, 8))
            using (Graphics g = G(img))
            {
                Rectangle target = new Rectangle(140, 70, 820, 620);
                FakeWindow(g, target, 4, false);
                FakeWindow(g, new Rectangle(1010, 120, 340, 520), 3, true);
                using (Bitmap clean = (Bitmap)img.Clone())
                {
                    Point cur = new Point(target.X + target.Width / 2, target.Y + target.Height / 2);
                    FakeWindow(g, new Rectangle(cur.X - 150, cur.Y - 20, 500, 380), 2, true);
                    Badge b = new Badge(IntPtr.Zero, Native.R(target), (int)(84 * S));
                    using (Bitmap crop = clean.Clone(Rectangle.Intersect(b.Inner, new Rectangle(0, 0, W, H)), PixelFormat.Format32bppArgb)) b.PrepareFrom(crop);
                    b.Hot = true;
                    using (Bitmap bi = b.RenderBitmap()) g.DrawImage(bi, b.Left, b.Top, bi.Width, bi.Height);
                    b.Dispose();
                    Cursor(g, cur.X + 6, cur.Y + 4, 1.3f);
                }
                img.Save(file, ImageFormat.Png);
            }
        }

        public static int Run(string dir)
        {
            Directory.CreateDirectory(dir);
            string theme = Settings.Theme, lip = Settings.LipStyle;
            int accent = Settings.Accent, size = Settings.LipSize;
            bool right = Settings.RightSide;
            Settings.RightSide = false;
            Settings.LipSize = 1;
            try
            {
                Hero(Path.Combine(dir, "hero.png"));
                Themes(Path.Combine(dir, "themes.png"));
                Customize(Path.Combine(dir, "customize.png"));
                Lips(Path.Combine(dir, "lips.png"));
                Drag(Path.Combine(dir, "map-drag.png"));
                Badge(Path.Combine(dir, "badge.png"));
            }
            finally
            {
                Settings.Theme = theme; Settings.LipStyle = lip; Settings.Accent = accent; Settings.LipSize = size; Settings.RightSide = right;
            }
            return 0;
        }
    }

    // Opens throwaway windows on the side monitors (never the primary), runs the real swap code on them
    // and checks that frames and maximized state were exchanged. Also checks the lip and the glass, and
    // renders previews (preview-*.png). Writes selftest.log; exit code = number of failures.
    static class SelfTest
    {
        class TestForm : Form
        {
            public TestForm(string name) { Text = name; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Color.FromArgb(40, 40, 52); }
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        class Probe : LayerWindow
        {
            protected override void Render(Graphics g, Size size) { g.Clear(Color.FromArgb(255, 255, 0, 255)); }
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
            b.Prepare();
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

        static void GlassCase(Screen sc)
        {
            log.AppendLine("glass capture on " + sc.DeviceName);
            Probe w = new Probe();
            Rectangle r = Box(sc.WorkingArea, 0.3f, 0.3f, 0.25f, 0.12f);
            w.Bounds = r;
            w.ShowQuiet();
            Settle();
            Rectangle got = w.ScreenRect();
            int hits = 0, total = 0;
            using (Bitmap b = Glass.Capture(r))
                for (int y = 2; y < b.Height; y += 4)
                    for (int x = 2; x < b.Width; x += 4)
                    {
                        Color c = b.GetPixel(x, y);
                        total++;
                        if (c.R > 235 && c.G < 25 && c.B > 235) hits++;
                    }
            Check(got == r, "layered window sits where it was placed " + got);
            Check(hits * 20 < total, "the glass leaves its own pixels out of the backdrop (" + hits + "/" + total + " magenta, excluded=" + w.ExcludedFromCapture + ")");
            w.Close(); w.Dispose();
            Settle();
        }

        // A left click sent straight to one of our own windows; the real mouse stays put.
        static void Click(Form f, int x, int y)
        {
            IntPtr at = new IntPtr((y << 16) | x), res;
            Native.SendMessageTimeout(f.Handle, 0x0201, new IntPtr(1), at, 0, 500, out res);
            Native.SendMessageTimeout(f.Handle, 0x0202, IntPtr.Zero, at, 0, 500, out res);
        }

        static void LipCase()
        {
            foreach (string style in LipArt.Styles)
            {
                Settings.LipStyle = style;
                log.AppendLine("lip " + style + " on the main screen");
                IntPtr fg = Native.GetForegroundWindow();
                Lip lip = new Lip(null);
                lip.Relayout();
                lip.ShowQuiet();
                Settle();
                Rectangle r = lip.ScreenRect();
                Rectangle p = Screen.PrimaryScreen.Bounds, w = Screen.PrimaryScreen.WorkingArea;
                Check(Native.GetForegroundWindow() == fg, "showing the lip does not steal focus");
                Check(r.Left == p.Left && r.Width > 0 && r.Width < 50, "lip hugs the left edge " + r);
                Check(r.Top >= w.Top && r.Bottom <= w.Bottom, "lip inside the main screen's work area");
                Check((Native.GetWindowLong(lip.Handle, -20) & 0x80008) == 0x80008, "lip is layered and topmost");
                int clicks = 0;
                lip.SwapClicked = delegate { clicks++; };
                Rectangle br = lip.ButtonRect;
                Click(lip, br.Width / 2, br.Height / 2);
                Check(clicks == 1, "clicking the button above the lip swaps");
                Click(lip, br.Width / 2, br.Bottom + (r.Height - br.Height) / 2);
                Check(clicks == 1, "clicking the lip itself does not");
                lip.Close(); lip.Dispose();
                Settle();
            }
            Settings.LipStyle = "Island";
        }

        static void MapCase()
        {
            log.AppendLine("map panel");
            MapPanel map = new MapPanel(null);
            map.Reload();
            int n;
            int bad = map.CheckHits(out n);
            Check(n > 0 && bad == 0, "clicking a tile picks that window (" + n + " checked, " + bad + " wrong)");
            using (Bitmap b = map.RenderBitmap()) { }
            Check(map.ZoneCount == 2, "map header has the swap-back and customize buttons (" + map.ZoneCount + ")");
            map.SettingsView = true;
            map.Reload();
            using (Bitmap b = map.RenderBitmap()) { }
            int expected = Look.Themes.Length + Look.Accents.Length + LipArt.Styles.Length + 3 + 2 + 4 + 2 + 1 + 1;
            Check(map.ZoneCount == expected, "customize view has every option clickable (" + map.ZoneCount + "/" + expected + ")");
            map.Dispose();
        }

        // A colourful made-up desktop, so the previews show the glass without anyone's real screen.
        static Bitmap Backdrop(int w, int h)
        {
            Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (LinearGradientBrush lg = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(24, 34, 86), Color.FromArgb(112, 34, 96), 30f))
                    g.FillRectangle(lg, 0, 0, w, h);
                Random rnd = new Random(3);
                Color[] cs = { Color.FromArgb(240, 140, 60), Color.FromArgb(40, 190, 170), Color.FromArgb(90, 140, 255), Color.FromArgb(250, 210, 80) };
                for (int i = 0; i < w * h / 60000; i++)
                {
                    int d = rnd.Next(120, 340);
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(210, cs[i % 4]))) g.FillEllipse(br, rnd.Next(-100, w), rnd.Next(-100, h), d, d);
                }
                for (int i = 0; i < w * h / 120000; i++)
                {
                    Rectangle r = new Rectangle(rnd.Next(-50, w), rnd.Next(-50, h), rnd.Next(220, 420), rnd.Next(140, 300));
                    Art.Fill(g, r, 8, Color.FromArgb(235, 250, 250, 252));
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(150, 150, 160)))
                        for (int l = 0; l < 6; l++) g.FillRectangle(br, r.X + 16, r.Y + 22 + l * 18, r.Width / 2 + rnd.Next(r.Width / 3), 7);
                }
            }
            return b;
        }

        static void Sheet(string file, MapPanel map, bool settingsView, string[] themes, int cols)
        {
            map.SettingsView = settingsView;
            map.Reload();
            int pw = map.Width, ph = map.Height, rows = (themes.Length + cols - 1) / cols;
            using (Bitmap sheet = Backdrop(pw * cols, ph * rows))
            using (Bitmap clean = (Bitmap)sheet.Clone())
            using (Graphics g = Graphics.FromImage(sheet))
            {
                for (int i = 0; i < themes.Length; i++)
                {
                    Settings.Theme = themes[i];
                    Settings.Accent = i % Look.Accents.Length;
                    map.Reload();
                    Point at = new Point((i % cols) * pw, (i / cols) * ph);
                    using (Bitmap crop = clean.Clone(map.ContentAt(at), PixelFormat.Format32bppArgb)) map.SetBackdrop(crop);
                    using (Bitmap img = map.RenderBitmap()) g.DrawImage(img, at.X, at.Y, img.Width, img.Height);
                }
                sheet.Save(file, ImageFormat.Png);
            }
        }

        static void LipSheet(string file)
        {
            string[] themes = { "Glass", "Frost", "Obsidian" };
            float k = 1.6f;
            int cw = 64, chh = 260, cols = LipArt.Styles.Length * 3;
            using (Bitmap sheet = Backdrop(cw * cols, chh * themes.Length))
            using (Graphics g = Graphics.FromImage(sheet))
            using (Font f = new Font("Segoe UI", 10f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                for (int ti = 0; ti < themes.Length; ti++)
                {
                    Settings.Theme = themes[ti];
                    for (int si = 0; si < LipArt.Styles.Length; si++)
                        for (int st = 0; st < 3; st++)
                        {
                            RectangleF cell = new RectangleF((si * 3 + st) * cw, ti * chh, cw, chh);
                            Region old = g.Clip;
                            g.SetClip(cell, CombineMode.Intersect);
                            LipArt.Draw(g, LipArt.Styles[si], false, cell.X, cell.Y + chh / 2f, k, st == 0 ? 0f : 1f, st == 2, Look.Cur, Look.Accents[si]);
                            LipArt.DrawButton(g, LipArt.Styles[si], false, cell.X, LipArt.ButtonCenter(LipArt.Styles[si], cell.Y + chh / 2f, k, st == 0 ? 0f : 1f, st == 1 ? 1f : 0f), k, st == 1 ? 1f : 0f, Look.Cur, Look.Accents[si]);
                            g.Clip = old;
                            string label = (st == 0 ? "idle " : st == 1 ? "hover " : "open ") + LipArt.Styles[si];
                            Art.Text(g, label, f, Color.White, new RectangleF(cell.X + 2, cell.Bottom - 18, cell.Width - 2, 16), StringAlignment.Near);
                            using (Pen p = new Pen(Color.FromArgb(120, 255, 255, 255))) g.DrawLine(p, cell.X, cell.Y, cell.X, cell.Bottom);
                        }
                }
                sheet.Save(file, ImageFormat.Png);
            }
        }

        static void Previews(string dir)
        {
            string theme = Settings.Theme;
            int accent = Settings.Accent;
            MapPanel map = new MapPanel(null);
            string[] all = new string[Look.Themes.Length];
            for (int i = 0; i < all.Length; i++) all[i] = Look.Themes[i].Name;
            Sheet(Path.Combine(dir, "preview-map.png"), map, false, all, 3);
            Sheet(Path.Combine(dir, "preview-customize.png"), map, true, new string[] { "Glass", "Frost", "Aurora" }, 3);
            LipSheet(Path.Combine(dir, "preview-lips.png"));
            map.Dispose();
            Settings.Theme = theme;
            Settings.Accent = accent;
            log.AppendLine("previews written: preview-map.png, preview-customize.png, preview-lips.png");
        }

        static void ShortcutCase()
        {
            log.AppendLine("shortcuts");
            Check(Shortcut.DefaultBack.Name == "Ctrl+Alt+S", "swap back defaults to Ctrl+Alt+S (" + Shortcut.DefaultBack.Name + ")");
            Check(Shortcut.DefaultLast.Name == "Ctrl+Alt+X", "swap last two defaults to Ctrl+Alt+X (" + Shortcut.DefaultLast.Name + ")");
            Check(new Shortcut(12, 0x25).Name == "Shift+Win+Left", "names read naturally (" + new Shortcut(12, 0x25).Name + ")");
            Shortcut p = Shortcut.Parse(new Shortcut(6, 0x75).ToString(), Shortcut.None);
            Check(p.Mods == 6 && p.Vk == 0x75, "a shortcut survives the settings file");
            Check(Shortcut.Parse("nonsense", Shortcut.DefaultBack).Same(Shortcut.DefaultBack), "a broken setting falls back to the default");
            Check(!new Shortcut(4, 0x41).Valid && new Shortcut(0, 0x74).Valid && new Shortcut(2, 0x41).Valid, "Shift+letter is refused, F-keys alone and Ctrl+letter are fine");

            HotkeyWindow hw = new HotkeyWindow(delegate (int id) { });
            bool reg = Native.RegisterHotKey(hw.Handle, 7, 2 | 4 | 1 | 0x4000, 0x87); // Ctrl+Alt+Shift+F24, surely free
            Check(reg, "a global shortcut can be registered");
            Native.UnregisterHotKey(hw.Handle, 7);
            hw.DestroyHandle();

            // Record a shortcut through the real keyboard hook. F13 alone: no app reacts to it if it leaked.
            using (Control ui = new Control())
            {
                IntPtr force = ui.Handle;
                KeyRecorder rec = new KeyRecorder(ui);
                int result = -1;
                Shortcut got = Shortcut.None;
                bool started = rec.Start(delegate (int r, Shortcut sc) { result = r; got = sc; });
                Check(started, "the key recorder starts");
                Native.keybd_event(0x7C, 0, 0, UIntPtr.Zero);
                Native.keybd_event(0x7C, 0, 2, UIntPtr.Zero);
                Settle();
                Check(result == 1 && got.Vk == 0x7C && got.Mods == 0, "pressing a key records it (" + result + ", " + got.Name + ")");
                Check(!rec.Active, "the recorder lets go of the keyboard afterwards");
                rec.Stop();
            }
        }

        static void LastTwoCase(Screen sc)
        {
            log.AppendLine("swap the last two windows on " + sc.DeviceName);
            Rectangle w = sc.WorkingArea;
            uint me = (uint)Process.GetCurrentProcess().Id;
            // Taskbar windows, so they count as app windows like any other.
            TestForm f1 = new TestForm("last-two test 1"), f2 = new TestForm("last-two test 2");
            f1.ShowInTaskbar = f2.ShowInTaskbar = true;
            f1.Bounds = Box(w, 0.05f, 0.05f, 0.9f, 0.4f);
            f2.Bounds = Box(w, 0.1f, 0.5f, 0.6f, 0.45f);
            f1.Show(); f2.Show();
            Settle();
            FocusHistory h = new FocusHistory();
            // The test windows belong to this process, which the app skips, so pass another pid.
            h.Note(f1.Handle, 0);
            h.Note(f2.Handle, 0);
            IntPtr a, b;
            bool found = h.LastTwo(0, out a, out b);
            bool ours = a == f2.Handle && b == f1.Handle;
            Check(found && ours, "the most recent window comes first, the one before it second");
            if (ours) // never move anything but the test windows
            {
                Slot s1 = Win.Capture(f1.Handle), s2 = Win.Capture(f2.Handle);
                Win.Swap(a, Win.Capture(a), b);
                Settle();
                Check(Near(Win.Capture(f1.Handle).Frame, s2.Frame) && Near(Win.Capture(f2.Handle).Frame, s1.Frame), "the two trade places");
                found = h.LastTwo(0, out a, out b);
                Check(a == f2.Handle && b == f1.Handle, "the same pair is picked again");
                if (a == f2.Handle && b == f1.Handle)
                {
                    Win.Swap(a, Win.Capture(a), b);
                    Settle();
                    Check(Near(Win.Capture(f1.Handle).Frame, s1.Frame) && Near(Win.Capture(f2.Handle).Frame, s2.Frame), "pressing it again puts them back");
                }
            }
            f2.Close(); f2.Dispose();
            Settle();
            h.LastTwo(0, out a, out b);
            Check(a == f1.Handle, "a closed window drops out of the history");
            f1.Close(); f1.Dispose();
            Settle();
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
                MapCase();
                ShortcutCase();
                Previews(dir);

                if (side == null) { log.AppendLine("no non-primary monitor: window tests skipped"); fails++; }
                else
                {
                    Rectangle w = side.WorkingArea;
                    GlassCase(side);
                    BadgeCase(side);
                    if (other != null) BadgeCase(other);
                    LastTwoCase(side);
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
