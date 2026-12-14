using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SkyBridge
{
    internal static class Program
    {
        [STAThread] static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--speech-worker") { Voice.Worker(); return; }
            if (args.Length == 1 && args[0] == "--speak-worker") { Speaker.Worker(); return; }
            Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool owner;
            using (var single = new Mutex(true, @"Local\Viti.SkyBridge.Desktop", out owner))
            {
                if (!owner) return;
                using (var form = new Dashboard())
                using (var button = new FloatingButton(form))
                    Application.Run(button);
            }
        }
    }

    internal sealed class Preview : Control
    {
        public Bitmap Image;
        Point? pin;
        public Point? End;
        public Point? Pin
        {
            get { return pin; }
            set { pin = value; End = null; }
        }
        public Rectangle ImageBox
        {
            get
            {
                if (Image == null) return Rectangle.Empty;
                double ratio = Math.Min((double)Width / Image.Width, (double)Height / Image.Height);
                var w = (int)(ratio * Image.Width);
                var h = (int)(ratio * Image.Height);
                return new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
            }
        }

        public Preview()
        {
            DoubleBuffered = true;
            BackColor = Color.FromArgb(11, 23, 36);
            ForeColor = Color.White;
            AccessibleName = "Fenstervorschau";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Image != null)
            {
                Rectangle rect = ImageBox;
                g.DrawImage(Image, rect);
                if (Pin.HasValue && rect.Width > 0 && rect.Height > 0)
                {
                    Point p = Frame.Map(Pin.Value, Image.Size, rect.Size);
                    p.Offset(rect.Location);
                    using (var dark = new Pen(Color.Black, 5))
                    using (var mint = new Pen(Dashboard.Mint, 3))
                    {
                        g.DrawEllipse(dark, p.X - 10, p.Y - 10, 20, 20);
                        g.DrawEllipse(mint, p.X - 10, p.Y - 10, 20, 20);
                        if (End.HasValue)
                        {
                            Point q = Frame.Map(End.Value, Image.Size, rect.Size);
                            q.Offset(rect.Location);
                            mint.EndCap = LineCap.ArrowAnchor;
                            g.DrawLine(dark, p, q);
                            g.DrawLine(mint, p, q);
                            g.DrawEllipse(mint, q.X - 9, q.Y - 9, 18, 18);
                        }
                    }
                }
                return;
            }
            int cx = Width / 2, cy = Height / 2;
            using (var dots = new SolidBrush(Color.FromArgb(34, 54, 72)))
                for (int x = cx % 22; x < Width; x += 22)
                    for (int y = cy % 22; y < Height; y += 22)
                        g.FillEllipse(dots, x, y, 2, 2);
            float scale = Math.Max(0.65f, Math.Min(1.7f, Height / 300f));
            var state = g.Save();
            g.TranslateTransform(cx, cy - 36 * scale);
            g.ScaleTransform(scale, scale);
            using (var pen = new Pen(Dashboard.Mint, 3))
            using (var side = new Pen(Color.FromArgb(74, 141, 185), 2))
            {
                g.DrawLine(side, -90, 19, 90, 19);
                g.DrawLine(side, -47, -29, -47, 28);
                g.DrawLine(side, 47, -29, 47, 28);
                g.DrawBezier(pen, -47, -24, -23, 19, 23, 19, 47, -24);
                g.DrawBezier(pen, -88, 14, -66, 10, -54, -10, -47, -24);
                g.DrawBezier(pen, 88, 14, 66, 10, 54, -10, 47, -24);
                foreach (int x in new[] { -30, -15, 0, 15, 30 })
                    g.DrawLine(side, x, 9 - x * x / 75, x, 19);
            }
            g.Restore(state);
            using (var bold = new Font("Segoe UI", 13, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, "Noch kein Livebild", bold,
                    new Rectangle(0, cy, Width, (int)(42 * scale)), ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, "Fenster auswählen oder den Übungsraum öffnen", Font,
                    new Rectangle(10, cy + (int)(42 * scale), Width - 20, (int)(45 * scale)), Dashboard.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
            }
        }
    }

    internal sealed class ToolButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled) { base.OnPaint(e); return; }
            e.Graphics.Clear(Color.FromArgb(31, 49, 66));
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Color.FromArgb(132, 154, 174),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    internal sealed class OptionBox : CheckBox
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled) { base.OnPaint(e); return; }
            e.Graphics.Clear(Parent.BackColor);
            int side = (int)(e.Graphics.DpiX * 0.13);
            int top = (Height - side) / 2;
            if (Checked)
            {
                using (var active = new SolidBrush(Dashboard.Mint))
                    e.Graphics.FillRectangle(active, 1, top, side, side);
                using (var p = new Pen(Color.FromArgb(13, 26, 40), 2))
                    e.Graphics.DrawLines(p, new[] { new Point(3, top + side / 2), new Point(side / 2, top + side - 3),
                        new Point(side - 1, top + 2) });
            }
            else using (var p = new Pen(Color.FromArgb(115, 137, 156)))
                e.Graphics.DrawRectangle(p, 1, top, side, side);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(side + 6, 0, Width - side - 6, Height),
                Checked ? Dashboard.Mint : Color.FromArgb(139, 158, 177), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    internal sealed partial class Dashboard : Form
    {
        internal static readonly Color Mint = Color.FromArgb(84, 226, 195);
        internal static readonly Color Muted = Color.FromArgb(161, 185, 206);
        static readonly Color Ink = Color.FromArgb(13, 26, 40);
        static readonly Color Card = Color.FromArgb(23, 40, 58);
        static readonly Color Field = Color.FromArgb(33, 54, 75);
        static readonly Color Coral = Color.FromArgb(255, 108, 111);

        readonly ComboBox targets = new ComboBox();
        readonly Preview preview = new Preview();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Panel left = new Panel(), right = new Panel(), bottom = new Panel();
        Label logo, mode, state, caption, info, source, advisorTitle, actionsTitle, help, ocrTitle;
        Button pause, panic, demo, refresh, live, mic, read, ask, use, arm, run, guide;
        CheckBox attach, auto;
        TextBox script, query, result, ocr;
        Practice practice;
        Target target;
        Frame frame;
        Voice voice;
        CancellationTokenSource session = new CancellationTokenSource();
        bool capturing, streaming, reading, asking, executing, armed, stopped, hotkeys, ending, refreshing;
        int still;
        long lastRead, lastActivity;
        string proposed;
        Size proposedSize, actionSize;
        bool ready;
        long Now { get { return Stopwatch.GetTimestamp() / (Stopwatch.Frequency / 1000); } }

        readonly bool receiveLiveSpeech;
        public Dashboard(bool allowLiveSpeech = true)
        {
            receiveLiveSpeech = allowLiveSpeech;
            Text = "Viti SkyBridge";
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Ink;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10);
            DoubleBuffered = true;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            logo = LabelOn(this, "Viti  /  SkyBridge", 16, true, Color.White);
            mode = LabelOn(this, "", 10, true, Mint);
            pause = ButtonOn(this, "Übernehmen · Ctrl+Alt+F9", () => Stop(false));
            panic = ButtonOn(this, "NOT-AUS   Ctrl+Alt+F10", Panic, Coral);
            Controls.AddRange(new Control[] { left, right, bottom });
            left.BackColor = right.BackColor = bottom.BackColor = Card;
            source = LabelOn(left, "01    BILDQUELLE", 9, true, Mint);
            info = LabelOn(left, "", 9, false, Muted);
            info.TextAlign = ContentAlignment.MiddleRight;
            left.Controls.Add(targets);
            targets.DropDownStyle = ComboBoxStyle.DropDownList;
            targets.FlatStyle = FlatStyle.Flat;
            targets.BackColor = Field;
            targets.ForeColor = Color.White;
            targets.AccessibleName = "Zielfenster oder Anzeige";
            targets.SelectedIndexChanged += delegate { if (!refreshing) Choose(targets.SelectedItem as Target); };
            refresh = ButtonOn(left, "Aktualisieren", () => Reload(IntPtr.Zero));
            demo = ButtonOn(left, "Übungsraum", OpenPractice);
            left.Controls.Add(preview);
            preview.MouseClick += Mark;
            live = ButtonOn(left, "Live starten", ToggleLive);
            read = ButtonOn(left, "Text lesen", () => Read(true));
            auto = Option(left, "Auto-OCR");
            auto.CheckedChanged += delegate { if (auto.Checked) Read(false); };
            mic = ButtonOn(left, "Gespräch", VoiceMenu, Mint);
            ocrTitle = LabelOn(left, "ERKANNTER TEXT   /   LOKAL", 9, true, Muted);
            ocr = Box(left, true, "Lokale Texterkennung");

            advisorTitle = LabelOn(right, "02    GPT VIA CODEX", 9, true, Mint);
            query = Box(right, false, "Frage an Codex");
            query.MaxLength = 4000;
            attach = Option(right, "Dieses Bild mitsenden");
            attach.CheckedChanged += delegate {
                if (talk != null)
                {
                    talk.SharedTitle = attach.Checked ? SpeechPlan.TitleOf(target) : null;
                    if (!changingTarget) Message(attach.Checked ? "Gespräch mit Bild. Pro Schritt wird ein Fensterbild geteilt." : "Gespräch ohne Bild. Nur Text geht an Codex.");
                    Sync();
                    return;
                }
                if (attach.Checked)
                {
                    armed = false;
                    Message("Vorschau eingefroren. Nur dieses Bild wird beim Senden an Codex übertragen.");
                }
                else if (streaming) Message("Livebild wieder aktiv.");
                Sync();
            };
            ask = ButtonOn(right, "Frage senden", Ask, Mint);
            result = Box(right, true, "Antwort von Codex");
            result.Text = "Wähle „Gespräch“, um frei zu sprechen. Oder gib oben eine Frage ein und sende sie an Codex. Bilder sind optional.";
            use = ButtonOn(right, "Vorschlag übernehmen", Suggest);
            actionsTitle = LabelOn(bottom, "03    FENSTER STEUERN", 9, true, Mint);
            guide = ButtonOn(bottom, "Befehle", Help);
            help = LabelOn(bottom, "Ein Klick ins Livebild trägt die Position ein.", 9, false, Muted);
            script = Box(bottom, false, "Aktionen, eine pro Zeile");
            script.MaxLength = 4096;
            script.TextChanged += delegate {
                actionSize = frame == null ? Size.Empty : frame.Original;
                preview.Pin = null; preview.Invalidate();
            };
            arm = ButtonOn(bottom, "Freigeben", Arm);
            run = ButtonOn(bottom, "Ausführen", () => Execute(script.Text, false), Mint);
            state = LabelOn(this, "", 10, false, Muted);
            caption = LabelOn(this, "VITI    /    1.2", 9, true, Muted);
            caption.TextAlign = ContentAlignment.MiddleRight;
            timer.Interval = 330;
            timer.Tick += delegate { CaptureNext(); };
            ready = true;
            var work = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(U(1110), work.Width - 48), Math.Min(U(752), work.Height - 90));
            MinimumSize = new Size(Math.Min(U(940), work.Width - 20), Math.Min(U(640), work.Height - 20));
            LayoutControls();
            Shown += delegate { InitializeControls(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (floating != null && !ending && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Stop(false);
                    Hide();
                    return;
                }
                ShutDown();
            };
        }

        bool initialized;
        internal void InitializeControls()
        {
                if (initialized) return;
                initialized = true;
                bool takeover = Native.RegisterHotKey(Handle, 51, 0x4003, (uint)Keys.F9);
                bool emergency = Native.RegisterHotKey(Handle, 52, 0x4003, (uint)Keys.F10);
                hotkeys = takeover && emergency;
                Reload(IntPtr.Zero);
                Message(hotkeys ? "Bereit. Für den ersten Versuch „Übungsraum“ wählen." :
                    "Globale Tasten belegt. Eingaben gesperrt. Konflikt beheben und neu starten.");
                Sync();
        }

        internal void ShutDown()
        {
                if (ending) return;
                ending = true;
                Stop(true);
                if (practice != null && !practice.IsDisposed) practice.Close();
                Native.UnregisterHotKey(Handle, 51);
                Native.UnregisterHotKey(Handle, 52);
                Native.UnregisterHotKey(Handle, 53);
                Native.UnregisterHotKey(Handle, 54);
                escapeTimer.Dispose();
                timer.Dispose();
                session.Dispose();
        }

        Label LabelOn(Control parent, string text, float size, bool bold, Color color)
        {
            var c = new Label { Text = text, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = color };
            parent.Controls.Add(c);
            return c;
        }
        Button ButtonOn(Control parent, string label, Action click, Color? color = null)
        {
            var b = new ToolButton { Text = label, BackColor = color ?? Field, ForeColor = color.HasValue ? Ink : Color.White,
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = new Font("Segoe UI", 9.0f, FontStyle.Bold) };
            b.FlatAppearance.BorderSize = 0;
            b.Click += delegate { click(); };
            parent.Controls.Add(b);
            return b;
        }
        CheckBox Option(Control p, string text)
        {
            var c = new OptionBox { Text = text, ForeColor = Color.White, Font = new Font("Segoe UI", 9.5f), Cursor = Cursors.Hand };
            p.Controls.Add(c);
            return c;
        }
        TextBox Box(Control parent, bool output, string name)
        {
            var b = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, BorderStyle = BorderStyle.None,
                ReadOnly = output, AccessibleName = name, BackColor = output ? Ink : Field, ForeColor = Color.White,
                Font = new Font("Segoe UI", 10), AcceptsReturn = true };
            parent.Controls.Add(b);
            return b;
        }

        int U(int n) { return (int)Math.Round(n * (IsHandleCreated ? Native.GetDpiForWindow(Handle) : Native.GetDpiForSystem()) / 96.0); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (ready) LayoutControls(); }
        void LayoutControls()
        {
            if (WindowState == FormWindowState.Minimized) return;
            int w = ClientSize.Width, h = ClientSize.Height, x = U(20), gap = U(14), pad = U(16), bh = U(35);
            logo.SetBounds(x, U(8), U(211), U(52));
            mode.SetBounds(x + U(220), U(12), w - U(680), U(42));
            pause.SetBounds(w - x - U(415), U(14), U(206), U(40));
            panic.SetBounds(w - x - U(199), U(14), U(199), U(40));
            int rw = Math.Max(U(360), (int)(w * 0.365)), lw = w - x * 2 - gap - rw;
            int paneH = h - U(112), upper = (int)(paneH * .57);
            left.SetBounds(x, U(68), lw, paneH);
            right.SetBounds(x + lw + gap, U(68), rw, upper);
            bottom.SetBounds(x + lw + gap, U(68) + upper + gap, rw, paneH - upper - gap);
            int l = lw - 2 * pad, r = rw - 2 * pad, low = bottom.Height;
            source.SetBounds(pad, U(8), U(140), U(27));
            info.SetBounds(pad + U(140), U(8), l - U(140), U(27));
            targets.SetBounds(pad, U(45), l - U(247), bh);
            refresh.SetBounds(pad + l - U(237), U(41), U(112), bh);
            demo.SetBounds(pad + l - U(117), U(41), U(117), bh);
            int line = paneH - Math.Max(U(155), paneH / 4);
            preview.SetBounds(pad, U(87), l, line - U(98));
            int quarter = (l - U(24)) / 4;
            live.SetBounds(pad, line, quarter, bh);
            read.SetBounds(pad + quarter + U(8), line, quarter, bh);
            auto.SetBounds(pad + (quarter + U(8)) * 2 + U(4), line, quarter, bh);
            mic.SetBounds(pad + (quarter + U(8)) * 3, line, quarter, bh);
            ocrTitle.SetBounds(pad, line + U(43), l, U(24));
            ocr.SetBounds(pad, line + U(71), l, paneH - line - U(87));
            advisorTitle.SetBounds(pad, U(8), r, U(27));
            query.SetBounds(pad, U(41), r, U(57));
            attach.SetBounds(pad, U(107), r - U(126), bh);
            ask.SetBounds(pad + r - U(125), U(107), U(125), bh);
            result.SetBounds(pad, U(152), r, upper - U(207));
            use.SetBounds(pad, upper - U(46), r, U(32));
            actionsTitle.SetBounds(pad, U(8), r - U(91), U(29));
            guide.SetBounds(pad + r - U(86), U(8), U(86), U(29));
            help.SetBounds(pad, U(38), r, U(26));
            script.SetBounds(pad, U(68), r, low - U(130));
            arm.SetBounds(pad, low - U(50), (r - U(10)) / 2, bh);
            run.SetBounds(pad + (r + U(10)) / 2, low - U(50), (r - U(10)) / 2, bh);
            state.SetBounds(x, h - U(41), w - 2*x - U(105), U(36));
            caption.SetBounds(w - x - U(104), h - U(41), U(104), U(36));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && !ending && floating != null)
            {
                if (m.WParam.ToInt32() == 53) { ToggleFromButton(Native.GetForegroundWindow()); return; }
                if (m.WParam.ToInt32() == 54) { SwitchMode(); return; }
            }
            if (m.Msg == 0x0312 && (m.WParam.ToInt32() == 51 || m.WParam.ToInt32() == 52))
            {
                Stop(m.WParam.ToInt32() == 52);
                return;
            }
            base.WndProc(ref m);
        }

        void Message(string text)
        {
            state.Text = text;
            if (floating != null && !Visible && !ending && !openingFromButton &&
                (text.StartsWith("Aufnahme gestoppt") || text.StartsWith("Aktion angehalten") ||
                 text.StartsWith("Aktion gestoppt") || text.StartsWith("Die Bildfreigabe")))
                floating.Notice(text);
        }
        void Sync()
        {
            if (ending) return;
            bool window = target != null && target.Monitor == null;
            bool valid = streaming && frame != null && window && hotkeys && !stopped && !attach.Checked;
            mode.Text = stopped ? "●  NOT-AUS" : executing ? "●  Eingabe läuft" : armed ? "●  Freigegeben" :
                !hotkeys ? "●  Tasten belegt" : streaming ? "●  Nur Ansicht" : "●  Bereitschaft";
            mode.ForeColor = stopped || armed ? Coral : Mint;
            arm.Text = armed ? "Sperren" : "Freigeben";
            arm.BackColor = armed ? Coral : Field;
            arm.ForeColor = armed ? Ink : Color.White;
            panic.Text = stopped ? "Sperre aufheben" : "NOT-AUS   Ctrl+Alt+F10";
            panic.BackColor = stopped ? Color.Gold : Coral;
            live.Text = streaming ? "Live anhalten" : "Live starten";
            mic.Text = voice == null ? "Mikrofon aus" : "Mikrofon an";
            mic.ForeColor = voice == null ? Color.White : Mint;
            ask.Text = asking ? "Abbrechen" : "Frage senden";
            use.Enabled = proposed != null && valid && !executing;
            targets.Enabled = refresh.Enabled = demo.Enabled = !stopped && !executing;
            live.Enabled = target != null && !stopped && !executing;
            read.Enabled = frame != null && !reading && !stopped;
            auto.Enabled = streaming;
            mic.Enabled = !stopped && !executing && hotkeys;
            attach.Enabled = frame != null && !asking && !stopped && !executing;
            ask.Enabled = !stopped && !executing;
            pause.Enabled = !stopped;
            arm.Enabled = valid && !asking && !executing;
            run.Enabled = armed && valid && !executing && !asking;
            script.Enabled = !stopped && !executing;
            preview.Cursor = valid ? Cursors.Cross : Cursors.Default;
            SyncTalk();
            RefreshButton();
        }

        void Stop(bool emergency)
        {
            stopped |= emergency;
            timer.Stop();
            streaming = armed = false;
            ResetInteraction();
            StopLimits();
            var oldTalk = talk;
            talk = null;
            if (oldTalk != null)
            {
                oldTalk.Dispose();
                script.Clear();
                query.Clear();
                result.Clear();
            }
            var old = session;
            session = new CancellationTokenSource();
            old.Cancel();
            old.Dispose();
            var oldVoice = voice;
            voice = null;
            if (oldVoice != null) oldVoice.Dispose();
            auto.Checked = attach.Checked = false;
            proposed = null;
            preview.Image = null;
            preview.Pin = null;
            preview.Invalidate();
            if (frame != null) { frame.Dispose(); frame = null; }
            info.Text = "";
            ocr.Clear();
            if (stopped) { script.Clear(); query.Clear(); result.Clear(); }
            Message(stopped ? "Not-Aus aktiv. Mikrofon, Aufnahme und Steuerung gestoppt." :
                "Manuelle Übernahme. Laufende Aufträge abgebrochen, Eingaben gesperrt.");
            Sync();
        }

        void Panic()
        {
            if (!stopped) { Stop(true); return; }
            stopped = false;
            Message("Sperre aufgehoben. Livebild und Freigabe bleiben aus.");
            Sync();
        }

        void Reload(IntPtr select)
        {
            if (talk == null) Stop(false);
            refreshing = true;
            try
            {
                targets.Items.Clear();
                targets.Items.Add("Fenster oder Anzeige auswählen …");
                var items = Target.List(practice == null || practice.IsDisposed ? IntPtr.Zero : practice.Handle);
                foreach (var t in items) targets.Items.Add(t);
                int ix = select == IntPtr.Zero ? -1 : items.FindIndex(t => t.Handle == select);
                targets.SelectedIndex = ix + 1;
            }
            finally { refreshing = false; }
            Choose(targets.SelectedItem as Target);
        }

        void Choose(Target next)
        {
            if (talk != null) { AdoptTarget(next); return; }
            Stop(false);
            target = next;
            script.Clear();
            if (next != null) ToggleLive();
            else { Message("Bitte ein Fenster wählen."); Sync(); }
        }

        void EnsurePractice()
        {
            if (practice == null || practice.IsDisposed)
            {
                practice = new Practice();
                practice.StartPosition = FormStartPosition.Manual;
                practice.Location = new Point(Left + U(50), Top + U(154));
                practice.Show();
            }
            practice.WindowState = FormWindowState.Normal;
            Activate();
        }

        void OpenPractice()
        {
            EnsurePractice();
            Reload(practice.Handle);
            if (talk != null) return;
            script.Text = "klick 90 170\r\nklick 85 105\r\ntext Hallo SkyBridge";
            Message("Zum Test „Freigeben“ und „Ausführen“ wählen. Die drei Schritte bleiben im Übungsfenster.");
        }

        void ToggleLive()
        {
            if (streaming) { Stop(false); return; }
            if (target == null || stopped) return;
            streaming = true;
            lastRead = 0;
            still = 0;
            timer.Interval = 330;
            timer.Start();
            Message(target.Monitor == null ? "Livebild aktiv. Ein Klick in die Vorschau bereitet eine Aktion vor." :
                "Gesamte Anzeige sichtbar. Keine Steuerung. Vor dem Teilen vertrauliche Inhalte schließen.");
            Sync();
            CaptureNext();
        }

        async void CaptureNext()
        {
            if (capturing || !streaming || ending || (talk == null && attach.Checked)) return;
            if (armed && Now - lastActivity > 60000 && !executing)
            {
                armed = false;
                Message("Freigabe nach 60 Sekunden Inaktivität beendet.");
                Sync();
            }
            if (WindowState == FormWindowState.Minimized && !armed && !auto.Checked && voice == null && talk == null) return;
            var token = session.Token;
            var selected = target;
            capturing = true;
            try
            {
                long start = Now;
                var next = await Task.Run(() => Frame.Capture(selected));
                if (token.IsCancellationRequested || ending || selected != target || (talk == null && attach.Checked)) { next.Dispose(); return; }
                bool controlsChanged = frame == null || frame.Original != next.Original;
                if (talk != null && attach.Checked && (!SpeechPlan.Suitable(selected) ||
                    SpeechPlan.TitleOf(selected) != talk.SharedTitle))
                {
                    attach.Checked = false;
                    Message("Die Bildfreigabe wurde für dieses Fenster beendet.");
                }
                bool changed = frame == null || frame.Signature != next.Signature;
                if (talk != null && frame != null)
                {
                    var p = talk.Pending;
                    bool resized = frame.Original != next.Original;
                    if (resized) ++talk.Change;
                    if (p != null && p.Reply.App == null && (resized || p.Title != SpeechPlan.TitleOf(selected)))
                    {
                        CancelProposal(talk);
                        talk.Status = "Hört zu";
                        result.Text = "Das Fenster hat sich geändert. Die Freigabe wurde verworfen.";
                        controlsChanged = true;
                    }
                }
                if (frame != null)
                {
                    if (frame.Original != next.Original)
                    {
                        armed = false;
                        proposed = null;
                        preview.Pin = null;
                        script.Clear();
                        Message("Größe geändert. Bitte die Aktion neu festlegen.");
                    }
                    frame.Dispose();
                }
                frame = next;
                preview.Image = frame.Image;
                preview.Invalidate();
                info.Text = String.Format("{0} × {1}   ·   {2} ms", next.Original.Width, next.Original.Height, Now - start);
                still = changed ? 0 : still + 1;
                bool background = !Visible && talk != null && !attach.Checked && !armed && !auto.Checked &&
                    !talk.OneFrame && !talk.Busy && talk.Pending == null;
                timer.Interval = background ? 1200 : still > 6 && !armed ? 950 : 330;
                if (auto.Checked && Now - lastRead >= (changed ? 1400 : 5500)) Read(false);
                if (controlsChanged) Sync();
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested && selected == target)
                {
                    if (talk != null && !executing && !talk.Busy && !attach.Checked)
                    {
                        AdoptTarget(null);
                        Message("Fenster nicht mehr verfügbar. Das Gespräch läuft weiter.");
                    }
                    else { Stop(false); Message("Aufnahme gestoppt. " + ex.Message); }
                }
            }
            finally { capturing = false; }
        }

        async void Read(bool explicitRequest)
        {
            if (reading || frame == null || stopped) return;
            reading = true;
            lastRead = Now;
            var sourceWindow = target;
            var token = session.Token;
            Sync();
            try
            {
                using (var snapshot = (Bitmap)frame.Image.Clone())
                {
                    string value = await Reader.ReadAsync(snapshot, token);
                    if (token.IsCancellationRequested || sourceWindow != target) return;
                    string shown = value.Length == 0 ? "Kein Text erkannt." : value;
                    if (ocr.Text != shown) ocr.Text = shown;
                    if (explicitRequest) Message("Windows-OCR lokal abgeschlossen.");
                }
            }
            catch (Exception ex) { if (!token.IsCancellationRequested) { auto.Checked = false; Message(ex.Message); } }
            finally { reading = false; Sync(); }
        }

        void Mark(object sender, MouseEventArgs e)
        {
            var box = preview.ImageBox;
            if (talk != null || stopped || executing || frame == null || target.Monitor != null || !box.Contains(e.Location)) return;
            var point = Frame.Map(new Point(e.X - box.X, e.Y - box.Y), box.Size, frame.Image.Size);
            var pixel = Frame.Map(point, frame.Image.Size, frame.Original);
            script.Text = (e.Button == MouseButtons.Right ? "rechtsklick " : "klick ") + pixel.X + " " + pixel.Y;
            preview.Pin = point;
            preview.Invalidate();
            Message("Ziel markiert. Position prüfen und die Eingabe separat ausführen.");
        }

        void Arm()
        {
            if (frame == null || target.Monitor != null || !hotkeys || stopped || executing || asking || attach.Checked) return;
            armed = !armed;
            lastActivity = Now;
            Message(armed ? "Eingaben für dieses Fenster aktiv. Ctrl+Alt+F9 übernimmt sofort." : "Eingaben gesperrt.");
            Sync();
        }

        async void Execute(string command, bool spoken)
        {
            if (!armed || !streaming || !hotkeys || stopped || frame == null || executing || asking || attach.Checked) return;
            if (spoken && Native.GetForegroundWindow() != target.Handle) { Message("Sprachbefehl ignoriert. Ziel ist nicht aktiv."); return; }
            var token = session.Token;
            executing = true;
            Sync();
            try
            {
                if (!spoken && !actionSize.IsEmpty && actionSize != frame.Original)
                    throw new InvalidOperationException("Bitte die Aktion für die aktuelle Fenstergröße neu festlegen.");
                if ((Stopwatch.GetTimestamp() - frame.Time) / (double)Stopwatch.Frequency > 3 || Now - lastActivity > 60000)
                    throw new InvalidOperationException("Freigabe oder Vorschau ist veraltet.");
                await new Controller(target, frame.Original, token, speed).Run(command);
                if (!token.IsCancellationRequested)
                {
                    lastActivity = Now;
                    if (!spoken) armed = false;
                    Message(spoken ? "Sprachbefehl ausgeführt." : "Aktion abgeschlossen. Freigabe beendet.");
                }
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                {
                    Stop(false);
                    Message("Aktion gestoppt. " + ex.Message);
                }
            }
            finally { executing = false; Sync(); }
        }

        async void ToggleMic()
        {
            if (voice != null) { Stop(false); return; }
            Voice current = null;
            try
            {
                armed = false;
                current = new Voice(cmd => Post(delegate {
                    if (voice != current || stopped) return;
                    switch (cmd)
                    {
                        case "stopp": Stop(true); break;
                        case "pause": Stop(false); break;
                        case "live": if (!streaming) ToggleLive(); break;
                        case "lesen": Read(true); break;
                        default: Execute(cmd, true); break;
                    }
                }), s => Post(delegate { if (voice == current) Message(s); }));
                voice = current;
                Sync();
                Message("Standardmikrofon wird geöffnet …");
                await current.StartAsync();
                if (voice != current) return;
                Message("Mikrofon aktiv. „Brücke Lesen“ oder „Stopp“. Für Eingaben erst freigeben, dann zum Ziel wechseln.");
            }
            catch (Exception ex)
            {
                if (voice != current) return;
                voice = null;
                if (current != null) current.Dispose();
                Message("Mikrofon aus. " + ex.Message);
            }
            Sync();
        }

        void Post(Action action)
        {
            try { if (!ending && IsHandleCreated) BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        internal static string Proposal(string answer, Size image, Size original)
        {
            if (String.IsNullOrWhiteSpace(answer)) return null;
            var line = answer.TrimEnd().Split('\n').Last().Trim();
            if (!line.StartsWith("AKTION: ", StringComparison.Ordinal)) return null;
            string cmd = line.Substring(8);
            try
            {
                var actions = Step.Parse(cmd, image);
                if (actions.Count != 1) return null;
                Step step = actions[0];
                if (cmd == "taste Tab" || (step.Name == "text" && cmd.StartsWith("text ", StringComparison.Ordinal))) return cmd;
                if (step.Name != "klick" || !step.Position.HasValue || image.IsEmpty) return null;
                Point p = Frame.Map(step.Position.Value, image, original);
                return "klick " + p.X + " " + p.Y;
            }
            catch (ArgumentException) { return null; }
        }

        async void Ask()
        {
            if (talk != null)
            {
                if (talk.Pending != null) { CancelProposal(talk); result.Text = "Verworfen."; FinishTurn(talk); }
                else Receive(talk, query.Text);
                return;
            }
            if (asking) { Stop(false); return; }
            if (String.IsNullOrWhiteSpace(query.Text)) { Message("Bitte eine Frage eingeben."); return; }
            bool include = attach.Checked && frame != null;
            var token = session.Token;
            var original = frame == null ? Size.Empty : frame.Original;
            var imageSize = include ? frame.Image.Size : Size.Empty;
            proposed = null;
            attach.Checked = false;
            armed = false;
            asking = true;
            result.Text = include ? "Codex analysiert das ausgewählte Einzelbild …" : "Codex beantwortet deine Frage ohne Bild …";
            Sync();
            try
            {
                using (var snapshot = include ? (Bitmap)frame.Image.Clone() : null)
                {
                    if (!await CanAsk(token)) return;
                    token.ThrowIfCancellationRequested();
                    string answer = await Advisor.AskAsync(query.Text, snapshot, token);
                    if (token.IsCancellationRequested) return;
                    result.Text = answer.Replace("\r\n", "\n").Replace("\n", "\r\n");
                    if (frame != null && frame.Original == original && target.Monitor == null)
                    {
                        proposedSize = original;
                        proposed = Proposal(answer, imageSize, original);
                    }
                    Message(proposed == null ? "Antwort erhalten." : "Vorschlag prüfen. Es wurde keine Eingabe ausgeführt.");
                }
            }
            catch (Exception ex) { if (!token.IsCancellationRequested) result.Text = ex.Message; }
            finally
            {
                if (token.IsCancellationRequested && !ending) result.Clear();
                asking = false;
                Sync();
            }
        }

        void Suggest()
        {
            if (talk != null)
            {
                if (talk.Pending != null) Confirm(talk);
                else { talk.Audio = !talk.Audio; Sync(); }
                return;
            }
            if (proposed == null || frame == null || frame.Original != proposedSize) return;
            armed = false;
            script.Text = proposed;
            var point = Step.Parse(proposed, frame.Original)[0].Position;
            if (point.HasValue) preview.Pin = Frame.Map(point.Value, frame.Original, frame.Image.Size);
            preview.Invalidate();
            proposed = null;
            Message("Nur übernommen. Aktuelles Fenster und Befehl prüfen, dann separat freigeben.");
            Sync();
        }

        void Help()
        {
            if (armed || executing || voice != null) Stop(false);
            MessageBox.Show(this,
                "Ein Befehl pro Zeile, maximal 30. Koordinaten in Pixeln ab der linken oberen Ecke des Fensterinhalts. " +
                "In die Vorschau klicken, um eine Position einzutragen.\n\n" +
                "klick 80 110     ·     doppelklick 90 170     ·     rechtsklick 50 50\n" +
                "maus 140 90     ·     hoch     ·     runter     ·     warte 500\n" +
                "text Hallo Welt     ·     taste Tab     ·     taste Enter\n" +
                "Auch Escape, Links, Rechts, Hoch, Runter, Pos1, Ende, Zurück, Leertaste, Bildauf und Bildab.\n\n" +
                "Für freie Sprache „Gespräch“ wählen. Für die optionalen lokalen Kurzbefehle „Brücke“ voranstellen. Live, Lesen, Pause, Klick, Doppelklick, Rechtsklick, Hoch, Runter, " +
                "Tabulator, Eingabe, Escape, Links und Rechts. „Stopp“ löst den Not-Aus aus. Für Sprachaktionen das Ziel nach der Freigabe aktivieren.\n\n" +
                "Ctrl+Alt+F9 übernimmt. Ctrl+Alt+F10 sperrt. Bereits erfolgte Eingaben bleiben bestehen.",
                "SkyBridge  /  Bedienung", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
