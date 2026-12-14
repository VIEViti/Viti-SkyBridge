using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SkyBridge
{
    internal sealed class Target
    {
        public IntPtr Handle;
        public uint Pid;
        public string Name;
        public string Monitor;
        public override string ToString() { return Name; }

        public Rectangle Bounds()
        {
            if (Monitor != null)
            {
                foreach (Screen s in Screen.AllScreens)
                    if (s.DeviceName == Monitor) return s.Bounds;
                throw new InvalidOperationException("Anzeige getrennt.");
            }
            uint pid;
            Native.GetWindowThreadProcessId(Handle, out pid);
            Native.Rect r;
            Point origin = Point.Empty;
            if (pid != Pid || pid == 0 || !Native.IsWindowVisible(Handle) ||
                Native.IsIconic(Handle) || !Native.GetClientRect(Handle, out r) ||
                !Native.ClientToScreen(Handle, ref origin) || r.Right <= 0 || r.Bottom <= 0)
                throw new InvalidOperationException("Fenster fehlt oder ist minimiert.");
            return new Rectangle(origin, new Size(r.Right, r.Bottom));
        }

        public static List<Target> List(IntPtr demo)
        {
            var result = new List<Target>();
            uint own = (uint)Process.GetCurrentProcess().Id;
            Native.EnumWindows(delegate(IntPtr h, IntPtr unused) {
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (pid == 0 || (pid == own && h != demo) || !Native.IsWindowVisible(h)) return true;
                int cloaked;
                if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                var title = new StringBuilder(240);
                if (Native.GetWindowText(h, title, title.Capacity) == 0) return true;
                string name = title.ToString().Trim();
                if (name == "" || name == "Program Manager") return true;
                result.Add(new Target { Handle = h, Name = name, Pid = pid });
                return true;
            }, IntPtr.Zero);
            int i = 0;
            foreach (Screen s in Screen.AllScreens)
                result.Add(new Target { Monitor = s.DeviceName, Name = "Anzeige " + (++i) +
                    "  ·  " + s.Bounds.Width + " × " + s.Bounds.Height + "  ·  nur ansehen" });
            return result;
        }
    }

    internal sealed class Frame : IDisposable
    {
        public readonly Bitmap Image;
        public readonly Size Original;
        public readonly int Signature;
        public readonly long Time;
        Frame(Bitmap image, Size size)
        {
            Image = image;
            Original = size;
            Time = Stopwatch.GetTimestamp();
            int hash = 17;
            for (int y = 0; y < image.Height; y += Math.Max(1, image.Height / 22))
                for (int x = 0; x < image.Width; x += Math.Max(1, image.Width / 40))
                    hash = unchecked(hash * 31 + image.GetPixel(x, y).ToArgb());
            Signature = hash;
        }
        public void Dispose() { Image.Dispose(); }

        public static Frame Capture(Target t)
        {
            Rectangle b = t.Bounds();
            if ((long)b.Width * b.Height > 18000000)
                throw new InvalidOperationException("Fenster für die Vorschau verkleinern.");
            var raw = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppRgb);
            try
            {
                using (Graphics g = Graphics.FromImage(raw))
                {
                    if (t.Monitor != null) g.CopyFromScreen(b.Location, Point.Empty, b.Size);
                    else
                    {
                        IntPtr dc = g.GetHdc();
                        try
                        {
                            // PW_CLIENTONLY | PW_RENDERFULLCONTENT. Never sample other windows as a fallback.
                            if (!Native.PrintWindow(t.Handle, dc, 3))
                                throw new InvalidOperationException("Fenster liefert kein Bild.");
                        }
                        finally { g.ReleaseHdc(dc); }
                    }
                }
                if (t.Bounds().Size != b.Size) throw new InvalidOperationException("Größe geändert. Bitte erneut starten.");
                double scale = Math.Min(1, Math.Min(1600.0 / b.Width, 1050.0 / b.Height));
                if (scale == 1)
                {
                    Frame direct = new Frame(raw, b.Size);
                    raw = null;
                    return direct;
                }
                var resized = new Bitmap(Math.Max(1, (int)(b.Width * scale)), Math.Max(1, (int)(b.Height * scale)), PixelFormat.Format32bppRgb);
                try
                {
                    using (Graphics g = Graphics.FromImage(resized))
                    {
                        g.InterpolationMode = InterpolationMode.Bilinear;
                        g.DrawImage(raw, 0, 0, resized.Width, resized.Height);
                    }
                    return new Frame(resized, b.Size);
                }
                catch { resized.Dispose(); throw; }
            }
            finally { if (raw != null) raw.Dispose(); }
        }

        public static Point Map(Point p, Size from, Size to)
        {
            if (!new Rectangle(Point.Empty, from).Contains(p)) throw new ArgumentException("Punkt außerhalb des Bilds.");
            return new Point((int)((p.X + 0.5) * to.Width / from.Width), (int)((p.Y + 0.5) * to.Height / from.Height));
        }
    }

    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr handle);
        [DllImport("user32.dll")] internal static extern uint GetDpiForSystem();
        internal delegate bool EnumProc(IntPtr h, IntPtr data);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc cb, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool ClientToScreen(IntPtr h, ref Point p);
        [DllImport("user32.dll")] internal static extern bool GetClientRect(IntPtr h, out Rect r);
        [DllImport("user32.dll")] internal static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point pt);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr h, uint kind);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] internal static extern bool GetLastInputInfo(ref LastInfo info);
        [StructLayout(LayoutKind.Sequential)] internal struct LastInfo { public uint Size, Time; }
        [DllImport("user32.dll")] internal static extern uint SendInput(uint count, Input[] events, int size);
        // x64 INPUT union starts after 8 bytes of type/padding.
        [StructLayout(LayoutKind.Explicit, Size = 40)]
        internal struct Input
        {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(8)] public ushort Key;
            [FieldOffset(10)] public ushort Code;
            [FieldOffset(12)] public uint KeyFlags;
            [FieldOffset(8)] public int X;
            [FieldOffset(12)] public int Y;
            [FieldOffset(16)] public int Data;
            [FieldOffset(20)] public uint MouseFlags;
        }
    }
}
