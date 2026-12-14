using System;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace SkyBridge
{
    internal sealed partial class Dashboard
    {
        readonly Timer escapeTimer = new Timer { Interval = 24 };
        bool escapeDown, headset, typeShortcut;
        long firstEscape = -2000;
        Keys shortcut;
        ActionSpeed speed = ActionSpeed.Balanced;
        string preferences = "", theme = "blau";
        Guide overlay;
        Form editor;
        Label response;
        TextBox entry;
        bool editingPreferences;

        void PrepareShortcuts()
        {
            if (floating == null) return;
            SetShortcut(Keys.F8);
            typeShortcut = Native.RegisterHotKey(Handle, 54, 0x4003, (uint)Keys.D);
            escapeTimer.Tick += delegate { TrackEscape(Native.GetAsyncKeyState(27) < 0, Now); };
        }

        bool SetShortcut(Keys key)
        {
            if (key == shortcut) return true;
            if (shortcut != Keys.None) Native.UnregisterHotKey(Handle, 53);
            if (key == Keys.None || Native.RegisterHotKey(Handle, 53, 0x4003, (uint)key))
            {
                shortcut = key;
                return true;
            }
            if (shortcut != Keys.None && !Native.RegisterHotKey(Handle, 53, 0x4003, (uint)shortcut)) shortcut = Keys.None;
            return false;
        }

        void TrackEscape(bool down, long stamp)
        {
            bool pressed = down && !escapeDown;
            escapeDown = down;
            if (!pressed || !HasSession) return;
            if (stamp - firstEscape <= 1000) Stop(false);
            else firstEscape = stamp;
        }

        void ClearMarker()
        {
            if (talk != null && talk.Pending != null && talk.Pending.Patch != null)
                talk.Pending.VoiceAllowed = false;
            if (overlay != null && !overlay.IsDisposed) overlay.Close();
            overlay = null;
        }

        void ResetInteraction()
        {
            escapeTimer.Stop();
            firstEscape = -2000;
            escapeDown = false;
            ClearMarker();
            CloseEditor();
        }

        void CloseEditor()
        {
            if (editor != null) editor.Close();
        }

        void DisplayReply()
        {
            if (editor != null && !editingPreferences && talk != null)
                response.Text = String.IsNullOrEmpty(result.Text) ? "Frage oder Auftrag eingeben" : result.Text;
        }

        void SwitchMode()
        {
            if (ending || stopped || !hotkeys || voice != null || asking || executing || armed) return;
            var t = talk;
            if (t == null || !t.Typed) TypeInstead(Native.GetForegroundWindow());
            else
            {
                if (t.Busy) { Interrupt(t); return; }
                CloseEditor();
                CancelProposal(t);
                t.Audio = readAloud;
                t.HandsFree = spokenApproval;
                StartInput(t);
            }
        }

        async void TypeInstead(IntPtr foreground)
        {
            if (ending || stopped || !hotkeys || voice != null || asking || executing || armed) return;
            var t = talk;
            if (t == null)
            {
                SelectForeground(foreground);
                t = new Talk { Typed = true, HandsFree = false, Listening = true, Status = "Text · Mikrofon aus" };
                talk = t;
                attach.Checked = false;
                result.Text = "Was möchtest du wissen oder tun?";
                query.Clear();
                Sync();
                if (!await StartLimits(t)) return;
            }
            else if (!t.Typed)
            {
                if (t.Busy) Interrupt(t);
                t.Typed = true;
                t.Listening = true;
                t.Audio = t.HandsFree = false;
                if (t.Input != null) { var old = t.Input; t.Input = null; old.Dispose(); }
                t.Status = "Text · Mikrofon aus";
                if (t.Pending != null) t.Pending.VoiceAllowed = false;
            }
            if (talk != t || !t.Typed) return;
            Sync();
            EditLine(false);
        }

        // Only shown on request. The microphone stays closed throughout text mode.
        void EditLine(bool prefs)
        {
            if (floating == null || ending || stopped || (prefs ? HasSession : talk == null || !talk.Typed)) return;
            if (editor != null && editingPreferences == prefs) { editor.Activate(); entry.Focus(); return; }
            CloseEditor();
            var box = new Form {
                ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, TopMost = true,
                FormBorderStyle = FormBorderStyle.None, BackColor = Ink, Font = Font, KeyPreview = true
            };
            var area = Screen.FromRectangle(floating.Bounds).WorkingArea;
            int w = Math.Min(U(498), area.Width - 16), h = Math.Min(area.Height - 16, U(prefs ? 142 : 254));
            box.ClientSize = new Size(w, h);
            box.Location = FloatingButton.Clamp(new Point(floating.Right - w,
                floating.Top - h - 6 >= area.Top ? floating.Top - h - 6 : floating.Bottom + 6), box.Size, area);
            var title = LabelOn(box, prefs ? "Persönliche Hinweise für Codex · nur bis zum Beenden" : "SkyBridge    /    Text    ·    Mikrofon aus", 10, true, Mint);
            title.SetBounds(U(16), U(8), w - U(32), U(26));
            response = LabelOn(box, prefs ? "Mit jeder Frage gesendet. Keine vertraulichen Angaben." : "", 10, false, Color.White);
            response.UseMnemonic = false;
            response.SetBounds(U(16), U(36), w - U(32), h - U(110));
            var line = new TextBox { MaxLength = prefs ? 320 : 2000, Font = new Font("Segoe UI", 11),
                BackColor = Field, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle,
                AccessibleName = prefs ? "Persönliche Hinweise" : "Nachricht an SkyBridge", Text = prefs ? preferences : "" };
            box.Controls.Add(line);
            line.SetBounds(U(16), h - U(64), w - U(32), U(32));
            LabelOn(box, prefs ? "Enter speichert    ·    Esc verwirft" : "Enter sendet    ·    Esc blendet aus    ·    Klick auf Kugel beendet", 9, false, Muted)
                .SetBounds(U(16), h - U(32), w - U(32), U(25));
            editor = box;
            entry = line;
            editingPreferences = prefs;
            box.FormClosed += delegate { if (editor == box) { editor = null; entry = null; response = null; } };
            line.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; box.Close(); return; }
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                string value = line.Text.Trim();
                if (prefs) { preferences = value; box.Close(); return; }
                if (talk == null || !talk.Typed || value.Length == 0) return;
                line.Clear();
                Receive(talk, value);
                DisplayReply();
            };
            DisplayReply();
            box.Show();
            box.Activate();
            line.Focus();
        }

        bool LocalGuidance(string words)
        {
            string normal = SpeechPlan.Normal(words);
            if (!Regex.IsMatch(normal, @"^(?:bitte )?(?:(?:entferne|lösche|versteck|verberge|nimm) (?:bitte )?(?:die |den |das )?(?:markierung|hinweis|pfeil|notiz|kreis|einblendung)(?: weg)?|(?:markierung|hinweis|pfeil|notiz|kreis|einblendung) (?:weg|ausblenden|entfernen))(?: bitte)?$"))
                return false;
            ClearMarker();
            result.Text = "Markierung entfernt.";
            return true;
        }

        void InteractionMenu(ContextMenuStrip menu, Talk t)
        {
            bool ready = !stopped && hotkeys && !ending && !asking && !armed && !executing && voice == null;
            if (t != null)
            {
                if (t.Busy)
                    menu.Items.Add("Nur Auftrag stoppen", null, delegate { Interrupt(t); });
                if (t.Typed)
                    menu.Items.Add("Textfeld öffnen", null, delegate { if (talk == t && t.Typed) EditLine(false); }).Enabled = ready;
                if (!t.Busy && t.Pending == null)
                    menu.Items.Add("Aktives Fenster übernehmen · Bild aus", null, delegate {
                        if (talk == t && !t.Busy && t.Pending == null) SelectForeground(Native.GetForegroundWindow());
                    }).Enabled = ready;
                if (overlay != null && !overlay.IsDisposed)
                    menu.Items.Add("Markierung entfernen", null, delegate { ClearMarker(); });
            }
            string modeName = t != null && t.Typed ? "Zum Mikrofon wechseln" : "Tippen · Mikrofon aus";
            menu.Items.Add(modeName + (typeShortcut ? "    Strg+Alt+D" : ""), null, delegate { SwitchMode(); }).Enabled = ready;
            var adjust = new ToolStripMenuItem("Anpassen");
            var pace = new ToolStripMenuItem("Aktionstempo");
            foreach (var level in new[] { ActionSpeed.Deliberate, ActionSpeed.Balanced, ActionSpeed.Fast })
            {
                ActionSpeed selected = level;
                var item = new ToolStripMenuItem(level == ActionSpeed.Fast ? "Schnell" : level == ActionSpeed.Balanced ? "Ausgewogen" : "Langsam");
                item.Checked = speed == level;
                item.Click += delegate { speed = selected; };
                pace.DropDownItems.Add(item);
            }
            adjust.DropDownItems.Add(pace);
            var keys = new ToolStripMenuItem("Gespräch starten oder beenden");
            foreach (var key in new[] { Keys.F8, Keys.F7, Keys.F6, Keys.Space, Keys.None })
            {
                Keys selected = key;
                var item = new ToolStripMenuItem(key == Keys.None ? "Ohne Kürzel" : "Strg+Alt+" + (key == Keys.Space ? "Leertaste" : key.ToString()));
                item.Checked = key == shortcut;
                item.Click += delegate { if (!SetShortcut(selected)) floating.Notice("Dieses Kürzel ist bereits belegt."); };
                keys.DropDownItems.Add(item);
            }
            adjust.DropDownItems.Add(keys);
            var colors = new ToolStripMenuItem("Hinweisfarben");
            foreach (var value in new[] { "blau", "hell", "dunkel" })
            {
                string selected = value;
                var choice = new ToolStripMenuItem(value) { Checked = theme == value };
                choice.Click += delegate { theme = selected; };
                colors.DropDownItems.Add(choice);
            }
            adjust.DropDownItems.Add(colors);
            var fast = new ToolStripMenuItem("Headset · beim Dazwischenreden sofort pausieren") { Checked = headset };
            fast.Click += delegate { headset = !headset; };
            adjust.DropDownItems.Add(fast);
            adjust.DropDownItems.Add("Persönliche Hinweise …", null, delegate { EditLine(true); }).Enabled = !HasSession && !stopped;
            menu.Items.Add(adjust);
            LimitOptions(menu);
        }
    }
}
