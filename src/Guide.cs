using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace SkyBridge
{
    // One transparent, non-activating layer. No mouse or keyboard injection.
    internal sealed class Guide : Form
    {
        readonly Target target;
        readonly string title;
        readonly Rectangle original;
        readonly Timer lifetime = new Timer { Interval = 80 };
        readonly Stopwatch elapsed = Stopwatch.StartNew();

        internal static Guide Present(Target target, Size imageSize, Rectangle imageArea, string note,
            int durationMs = 9000, string theme = "blau")
        {
            if (target == null || target.Monitor != null || Native.GetForegroundWindow() != target.Handle ||
                !SpeechPlan.Suitable(target))
                throw new InvalidOperationException("Bitte zuerst das passende Fenster in den Vordergrund holen.");
            Rectangle bounds = target.Bounds();
            Rectangle mark = MapArea(imageSize, imageArea, bounds.Size);
            mark.Offset(bounds.Location);
            float scale = Math.Max(1f, Math.Min(3f, Native.GetDpiForWindow(target.Handle) / 96f));
            var center = new Point(mark.Left + mark.Width / 2, mark.Top + mark.Height / 2);
            Rectangle screen = Screen.FromPoint(center).Bounds;
            if (!screen.Contains(center))
                throw new InvalidOperationException("Die markierte Stelle liegt außerhalb der Anzeige.");

            // Keep the compositor surface small even on a large desktop.
            Rectangle part = Rectangle.Inflate(mark, (int)(378 * scale), (int)(152 * scale));
            part.Intersect(bounds);
            part.Intersect(screen);
            mark.Intersect(part);
            mark.Offset(-part.Left, -part.Top);
            var view = new Guide(target, bounds, part, Math.Max(500, Math.Min(30000, durationMs)));
            try
            {
                using (var picture = Render(part.Size, mark, note, scale, theme))
                {
                    if (!view.Current()) throw new InvalidOperationException("Das Fenster hat sich geändert.");
                    PaintLayer(view.Handle, picture, part.Location);
                }
                // Do not call Form.Show: WinForms may activate an owned tool window.
                // HWND_TOPMOST, SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOMOVE | SWP_NOSIZE
                bool shown = SetWindowPos(view.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x53);
                if (!shown || !view.Current())
                    throw new InvalidOperationException("Markierung konnte nicht eingeblendet werden.");
                view.lifetime.Start();
                return view;
            }
            catch { view.Dispose(); throw; }
        }

        Guide(Target item, Rectangle bounds, Rectangle surface, int duration)
        {
            target = item;
            original = bounds;
            title = SpeechPlan.TitleOf(item);
            Text = "SkyBridge · Hinweis";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            // Topmost is applied by SetWindowPos with SWP_NOACTIVATE after creation.
            ShowInTaskbar = false;
            Bounds = surface;
            lifetime.Tick += delegate { if (elapsed.ElapsedMilliseconds >= duration || !Current()) Close(); };
        }

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        internal bool OnScreen { get { return !IsDisposed && IsHandleCreated && Native.IsWindowVisible(Handle) && Current(); } }

        bool Current()
        {
            try
            {
                return Native.GetForegroundWindow() == target.Handle &&
                    target.Bounds() == original && title == SpeechPlan.TitleOf(target);
            }
            catch (InvalidOperationException) { return false; }
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT
                cp.ExStyle |= 0x08000000 | 0x80000 | 0x80 | 0x20;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; } // HTTRANSPARENT
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }  // MA_NOACTIVATE
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) lifetime.Dispose();
            base.Dispose(disposing);
        }

        internal static Rectangle MapArea(Size image, Rectangle area, Size client)
        {
            // Validate before reading Right/Bottom, which could overflow on bad input.
            if (image.Width <= 0 || image.Height <= 0 || client.Width <= 0 || client.Height <= 0 ||
                area.X < 0 || area.Y < 0 || area.Width <= 0 || area.Height <= 0 ||
                area.X > image.Width - area.Width || area.Y > image.Height - area.Height)
                throw new ArgumentException("Der Hinweis liegt außerhalb des Bilds.");
            if (area.Width == 1 && area.Height == 1)
                return new Rectangle(Frame.Map(area.Location, image, client), new Size(1, 1));
            return Rectangle.FromLTRB(
                (int)((long)area.Left * client.Width / image.Width),
                (int)((long)area.Top * client.Height / image.Height),
                (int)(((long)area.Right * client.Width + image.Width - 1) / image.Width),
                (int)(((long)area.Bottom * client.Height + image.Height - 1) / image.Height));
        }

        static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(2 * radius, Math.Min(r.Width, r.Height));
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        static float Fit(float value, float maximum) { return Math.Min(Math.Max(6, value), maximum); }

        internal static Bitmap Render(Size canvas, Rectangle localPixelArea, string note, float scale, string theme = "blau")
        {
            if (canvas.Width < 1 || canvas.Height < 1 || (long)canvas.Width * canvas.Height > 18000000 ||
                !(scale >= .5f && scale <= 4f)) throw new ArgumentException("Hinweisfläche nicht verfügbar.");
            var image = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppPArgb);
            try
            {
                using (var g = Graphics.FromImage(image))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.ScaleTransform(scale, scale);
                    float w = canvas.Width / scale, h = canvas.Height / scale;
                    var r = new RectangleF(localPixelArea.X / scale, localPixelArea.Y / scale,
                        localPixelArea.Width / scale, localPixelArea.Height / scale);
                    float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
                    bool point = Math.Max(r.Width, r.Height) <= 23;
                    r.Inflate(5, 5);
                    if (point) r = new RectangleF(cx - 19, cy - 19, 38, 38);
                    else
                    {
                        if (r.Width < 17) r.Inflate((17 - r.Width) / 2, 0);
                        if (r.Height < 17) r.Inflate(0, (17 - r.Height) / 2);
                        if (w >= 28 && h >= 28) r.Intersect(new RectangleF(5, 5, w - 10, h - 10));
                    }
                    Color accent = theme == "hell" ? Color.FromArgb(108, 222, 255) :
                        theme == "dunkel" ? Color.White : Color.FromArgb(83, 242, 222);
                    using (var path = Rounded(r, point ? 19 : 10))
                    using (var glow = new Pen(Color.FromArgb(75, 4, 115, 213), 13))
                    using (var border = new Pen(Color.FromArgb(215, 8, 24, 53), 6))
                    using (var line = new Pen(accent, 3))
                    {
                        g.DrawPath(glow, path);
                        g.DrawPath(border, path);
                        g.DrawPath(line, path);
                    }
                    string label = Regex.Replace(note ?? "", @"[\s\p{Cc}\p{Cf}]+", " ").Trim();
                    if (label.Length > 90) label = label.Substring(0, 89).TrimEnd() + "…";
                    DrawNote(g, w, h, r, label.Length == 0 ? "Hier" : label, accent, theme);
                }
                return image;
            }
            catch { image.Dispose(); throw; }
        }

        static void DrawNote(Graphics g, float w, float h, RectangleF r, string label, Color accent, string theme)
        {
            if (w < 82 || h < 54) return;
            using (var font = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmt = new StringFormat { LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.LineLimit })
            {
                float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
                float above = r.Top, below = h - r.Bottom, left = r.Left, right = w - r.Right;
                bool vertical = Math.Max(above, below) >= 89;
                float maxWidth = Math.Min(288, vertical ? w - 12 : Math.Max(left, right) - 48);
                if (maxWidth < 70) return;
                float bw = Math.Min(maxWidth, Math.Max(74, g.MeasureString(label, font).Width + 40));
                float bh = Math.Min(82, Math.Max(40, g.MeasureString(label, font, (int)(bw - 36)).Height + 20));
                bh = Math.Min(bh, vertical ? Math.Max(above, below) - 46 : h - 12);
                RectangleF box;
                PointF tip, tail;
                if (vertical)
                {
                    bool up = above > below;
                    float x = Fit(cx - (cx < w / 2 ? .3f : .7f) * bw, w - bw - 6);
                    box = new RectangleF(x, up ? r.Top - 39 - bh : r.Bottom + 39, bw, bh);
                    tip = new PointF(cx, up ? r.Top - 6 : r.Bottom + 6);
                    tail = new PointF(Math.Max(box.Left + 18, Math.Min(box.Right - 18, cx + (cx < w / 2 ? 18 : -18))),
                        up ? box.Bottom : box.Top);
                }
                else
                {
                    bool before = left > right;
                    box = new RectangleF(before ? r.Left - 39 - bw : r.Right + 39, Fit(cy - bh / 2, h - bh - 6), bw, bh);
                    tip = new PointF(before ? r.Left - 6 : r.Right + 6, cy);
                    tail = new PointF(before ? box.Right : box.Left, box.Top + bh / 2);
                }

                bool light = theme == "hell";
                Color baseColor = light ? Color.White : theme == "dunkel" ? Color.FromArgb(8, 10, 15) : Color.FromArgb(13, 55, 116);
                Color endColor = light ? Color.FromArgb(235, 248, 255) :
                    theme == "dunkel" ? Color.FromArgb(29, 34, 43) : Color.FromArgb(23, 115, 183);
                using (var edge = new Pen(Color.FromArgb(216, 8, 24, 53), 6))
                using (var shaft = new Pen(accent, 3))
                using (var tipEdge = new AdjustableArrowCap(3.2f, 3.2f))
                using (var arrow = new AdjustableArrowCap(4, 4))
                using (var path = Rounded(box, 12))
                using (var shadow = new Pen(Color.FromArgb(58, 8, 20, 42), 8))
                using (var bg = new LinearGradientBrush(box, baseColor, endColor, 18f))
                using (var rim = new Pen(light ? Color.FromArgb(23, 71, 116) : accent, 1.4f))
                using (var dot = new SolidBrush(light ? Color.FromArgb(7, 85, 154) : accent))
                using (var ink = new SolidBrush(light ? Color.FromArgb(7, 26, 47) : Color.White))
                {
                    edge.CustomEndCap = tipEdge;
                    shaft.CustomEndCap = arrow;
                    g.DrawLine(edge, tail, tip);
                    g.DrawLine(shaft, tail, tip);
                    g.DrawPath(shadow, path);
                    g.FillPath(bg, path);
                    g.DrawPath(rim, path);
                    g.FillEllipse(dot, box.Left + 11, box.Top + bh / 2 - 3.5f, 7, 7);
                    g.DrawString(label, font, ink, new RectangleF(box.X + 26, box.Y + 4, bw - 36, bh - 8), fmt);
                }
            }
        }

        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr window, IntPtr desktop,
            ref Point destination, ref Size size, IntPtr source, ref Point origin, uint key, ref uint blend, uint flags);

        static void PaintLayer(IntPtr handle, Bitmap picture, Point location)
        {
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero), bitmap = IntPtr.Zero, previous = IntPtr.Zero;
            if (dc == IntPtr.Zero) throw new InvalidOperationException("Hinweisfläche nicht verfügbar.");
            try
            {
                bitmap = picture.GetHbitmap(Color.FromArgb(0));
                previous = SelectObject(dc, bitmap);
                uint blend = 0x01ff0000;
                var origin = Point.Empty;
                Size size = picture.Size;
                if (previous == IntPtr.Zero || !UpdateLayeredWindow(handle, IntPtr.Zero, ref location, ref size,
                    dc, ref origin, 0, ref blend, 2)) throw new InvalidOperationException("Hinweis konnte nicht angezeigt werden.");
            }
            finally
            {
                if (previous != IntPtr.Zero) SelectObject(dc, previous);
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                DeleteDC(dc);
            }
        }

        internal static string SelfTest()
        {
            var size = new Size(400, 240);
            if (MapArea(new Size(200, 120), new Rectangle(2, 3, 10, 8), size) != new Rectangle(4, 6, 20, 16) ||
                MapArea(new Size(200, 120), new Rectangle(199, 119, 1, 1), size).Location != new Point(399, 239))
                throw new InvalidOperationException("Fehler in der Skalierung des Hinweises.");
            bool blocked = false;
            try { MapArea(size, new Rectangle(int.MaxValue, 0, 10, 2), size); }
            catch (ArgumentException) { blocked = true; }
            if (!blocked) throw new InvalidOperationException("Ungültige Koordinaten akzeptiert.");
            foreach (var theme in new[] { "blau", "hell", "dunkel" })
            {
                using (var image = Render(size, new Rectangle(150, 100, 100, 40), "Hier klicken", 1, theme))
                    if (image.GetPixel(200, 120).A != 0 || image.GetPixel(200, 95).A < 200)
                        throw new InvalidOperationException("Hinweis verdeckt das Ziel.");
                using (var image = Render(size, new Rectangle(200, 120, 1, 1), "Hier", 1, theme))
                    if (image.GetPixel(200, 120).A != 0 || image.GetPixel(219, 120).A < 200)
                        throw new InvalidOperationException("Markierung fehlt.");
            }
            return "Hinweisfläche, Fokuspunkt, Rahmen und drei Notizfarben";
        }
    }
}
