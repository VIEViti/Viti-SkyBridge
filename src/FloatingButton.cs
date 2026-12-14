using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace SkyBridge
{

    // One top-level tool window. Clicking it must leave the receiving application in focus.
    internal sealed class FloatingButton : Form
    {
        readonly Dashboard dashboard;
        readonly Stopwatch clock = Stopwatch.StartNew();
        SphereSurface surface;
        Point down, start;
        bool held, moved, over;
        IntPtr foreground;
        double level, peak;
        long levelTime;
        internal int Painted { get; private set; }
        internal bool HonorsNoActivation { get { return ShowWithoutActivation && (CreateParams.ExStyle & 0x08000000) != 0; } }
        readonly ToolTip hint = new ToolTip { ShowAlways = true, InitialDelay = 400, ReshowDelay = 160, AutoPopDelay = 7000 };
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly Timer animation = new Timer { Interval = 90 };
        static readonly string PositionFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VitiSkyBridge", "position.txt");
        internal MicState State { get; private set; }
        bool shared, positioned, closed;
        bool savePosition;
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80 | 0x80000; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED
                return cp;
            }
        }

        internal FloatingButton(Dashboard host, bool rememberPosition = true)
        {
            dashboard = host;
            savePosition = rememberPosition;
            Text = "Viti SkyBridge";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(11, 25, 39);
            AccessibleRole = AccessibleRole.PushButton;
            Cursor = Cursors.Hand;
            animation.Tick += delegate { PaintSphere(); };
            menu.ShowImageMargin = true;
            menu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                dashboard.FillMenu(menu);
                e.Cancel = false;
            };
            ContextMenuStrip = menu;
            var work = Screen.FromPoint(Cursor.Position).WorkingArea;
            int edge = Math.Max(84, (int)Math.Round(106 * Native.GetDpiForSystem() / 96.0));
            ClientSize = new Size(edge, edge);
            Location = new Point(work.Right - edge - 24, work.Bottom - edge - 28);
            if (savePosition) RestoreLocation();
            FitToDesktop();
            positioned = true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            dashboard.Bind(this);
            ResizeToDpi();
            PaintSphere();
            animation.Start();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } // MA_NOACTIVATE
            base.WndProc(ref m);
            if (positioned && !closed && (m.Msg == 0x02E0 || m.Msg == 0x007E)) ResizeToDpi();
        }

        void ResizeToDpi()
        {
            int edge = Math.Max(84, (int)Math.Round(106 * Native.GetDpiForWindow(Handle) / 96.0));
            if (ClientSize.Width != edge) { ClientSize = new Size(edge, edge); }
            FitToDesktop();
        }

        internal void Level(double value)
        {
            peak = Math.Max(0, Math.Min(value, 1));
            levelTime = clock.ElapsedMilliseconds;
        }

        void PaintSphere()
        {
            if (closed || !Visible || !IsHandleCreated || ClientSize.Width < 30) return;
            if (surface == null || surface.Ball.Pixels.Length != ClientSize.Width * ClientSize.Width)
            {
                if (surface != null) surface.Dispose();
                surface = new SphereSurface(ClientSize.Width);
            }
            double seconds = clock.Elapsed.TotalSeconds;
            if (clock.ElapsedMilliseconds - levelTime > 200) peak = 0;
            double target = State == MicState.Speaking ? .39 + .25 * Math.Sin(seconds * 6.2) +
                .16 * Math.Sin(seconds * 14.6) : State == MicState.Listening ? peak : 0;
            level += (target - level) * (target > level ? .7 : .23);
            surface.Ball.Render(seconds, State, level, over, shared);
            if (surface.Paint(Handle, Location)) ++Painted;
        }

        internal static Point Clamp(Point pt, Size size, Rectangle work)
        {
            return new Point(Math.Max(work.Left, Math.Min(pt.X, work.Right - size.Width)),
                Math.Max(work.Top, Math.Min(pt.Y, work.Bottom - size.Height)));
        }

        void FitToDesktop()
        {
            Location = Clamp(Location, Size, Screen.FromRectangle(Bounds).WorkingArea);
        }

        void RestoreLocation()
        {
            try
            {
                if (!File.Exists(PositionFile)) return;
                string[] xy = File.ReadAllText(PositionFile).Split(',');
                int x, y;
                if (xy.Length == 2 && int.TryParse(xy[0], out x) && int.TryParse(xy[1], out y) &&
                    Math.Abs((long)x) < 100000 && Math.Abs((long)y) < 100000) Location = new Point(x, y);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void FinishDrag()
        {
            FitToDesktop();
            if (!savePosition) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PositionFile));
                File.WriteAllText(PositionFile, Left + "," + Top);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal void UpdateState(MicState value, string caption, bool sharing)
        {
            if (closed) return;
            State = value;
            shared = sharing;
            AccessibleName = caption;
            AccessibleDescription = "SkyBridge · Klicken startet oder stoppt. Rechtsklick öffnet Optionen.";
            animation.Interval = value == MicState.Idle || value == MicState.Locked ? 60 : 32;
            PaintSphere();
        }

        internal void Notice(string text)
        {
            if (closed || !Visible || !IsHandleCreated || String.IsNullOrEmpty(text)) return;
            hint.Hide(this);
            int y = Top - Screen.FromRectangle(Bounds).WorkingArea.Top < 100 ? Height + 8 : -52;
            hint.Show(text, this, new Point(Width / 2, y), 5300);
        }

        internal void InvokeButton(IntPtr foreground)
        {
            if (closed) return;
            hint.Hide(this);
            dashboard.ToggleFromButton(foreground);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closed = true;
            animation.Stop();
            dashboard.ShutDown();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                closed = true;
                animation.Dispose();
                if (surface != null) { surface.Dispose(); surface = null; }
                menu.Dispose();
                hint.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            foreground = Native.GetForegroundWindow();
            down = Cursor.Position;
            start = Location;
            held = true;
            moved = false;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!held || (e.Button & MouseButtons.Left) == 0) return;
            Point p = Cursor.Position;
            int dx = p.X - down.X, dy = p.Y - down.Y;
            if (!moved && Math.Abs(dx) <= SystemInformation.DragSize.Width && Math.Abs(dy) <= SystemInformation.DragSize.Height) return;
            moved = true;
            Location = new Point(start.X + dx, start.Y + dy);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !held) return;
            held = false;
            Capture = false;
            if (moved) FinishDrag();
            else if (ClientRectangle.Contains(e.Location)) InvokeButton(foreground);
            moved = false;
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new ActionObject(this); }

        sealed class ActionObject : ControlAccessibleObject
        {
            readonly FloatingButton button;
            internal ActionObject(FloatingButton b) : base(b) { button = b; }
            public override string DefaultAction { get { return "Gespräch umschalten"; } }
            public override void DoDefaultAction()
            {
                if (!button.IsDisposed && button.IsHandleCreated)
                    button.BeginInvoke((Action)delegate { button.InvokeButton(Native.GetForegroundWindow()); });
            }
        }
    }
}
