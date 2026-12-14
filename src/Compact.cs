using System;
using System.Linq;
using System.Windows.Forms;

namespace SkyBridge
{
    internal sealed partial class Dashboard
    {
        FloatingButton floating;
        bool openingFromButton;
        bool readAloud = true, spokenApproval = true;

        internal void Bind(FloatingButton button)
        {
            floating = button;
            InitializeControls();
            PrepareShortcuts();
            RefreshButton();
        }

        bool HasSession
        {
            get { return talk != null || voice != null || asking || executing || armed; }
        }

        void RefreshButton()
        {
            if (floating == null || ending) return;
            escapeTimer.Enabled = HasSession;
            DisplayReply();
            MicState icon;
            string message;
            if (stopped) { icon = MicState.Locked; message = "Not-Aus aktiv · Klicken zum Entsperren"; }
            else if (!hotkeys) { icon = MicState.Unavailable; message = "Stopptasten belegt · Bitte SkyBridge neu starten"; }
            else if (!HasSession)
            {
                icon = MicState.Idle;
                message = "Gespräch starten · Erkannte Sätze an Codex · Bild aus";
            }
            else
            {
                icon = talk != null && !talk.Listening ? MicState.Starting :
                    talk != null && talk.Status == "Spricht" ? MicState.Speaking :
                    asking || executing || (talk != null && talk.Busy) ? MicState.Busy :
                    talk != null && talk.Pending != null ? MicState.Review :
                    talk != null && talk.Typed ? MicState.Typing : MicState.Listening;
                message = (talk != null ? talk.Status : "Aktiv") + " · Zum Beenden klicken";
                if (talk != null && (attach.Checked || talk.OneFrame)) message += " · Bildfreigabe aktiv";
            }
            floating.UpdateState(icon, message, talk != null && (attach.Checked || talk.OneFrame));
        }

        internal void ToggleFromButton(IntPtr foreground)
        {
            if (ending) return;
            if (HasSession) { Stop(false); return; }
            if (stopped) { Panic(); floating.Notice("Entsperrt. Mikrofon aus."); return; }
            if (!hotkeys) { floating.Notice("Strg + Alt + F9 oder F10 belegt. Bitte Konflikt beheben und neu starten."); return; }

            CloseEditor();
            SelectForeground(foreground);
            StartTalk(readAloud, spokenApproval, false);
        }

        void SelectForeground(IntPtr foreground)
        {
            // Select once, before starting recognition. Never follow later focus
            // changes. Sharing images always needs a separate opt-in.
            openingFromButton = true;
            try
            {
                if (Visible && foreground == Handle && target != null && target.Monitor == null)
                    foreground = target.Handle;
                var selected = Target.List(DemoHandle).FirstOrDefault(t => t.Handle == foreground &&
                    foreground != IntPtr.Zero && SpeechPlan.Suitable(t));
                if (selected != null)
                {
                    try { selected.Bounds(); }
                    catch (InvalidOperationException) { selected = null; }
                }
                Reload(selected == null ? IntPtr.Zero : selected.Handle);

            }
            finally { openingFromButton = false; }
        }

        void ShowControls()
        {
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (talk != null && talk.Pending != null) use.Focus();
        }

        internal void FillMenu(ContextMenuStrip menu)
        {
            while (menu.Items.Count > 0)
            {
                var old = menu.Items[0];
                menu.Items.RemoveAt(0);
                old.Dispose();
            }
            var t = talk;
            bool pending = t != null && t.Pending != null;
            bool canChange = t == null || (t.Listening && !t.Busy && !pending);
            menu.Items.Add(floating.AccessibleName).Enabled = false;
            menu.Items.Add(new ToolStripSeparator());
            InteractionMenu(menu, t);
            if (pending)
            {
                menu.Items.Add("Aktion prüfen …", null, delegate { ShowControls(); });
                menu.Items.Add("Vorschlag verwerfen", null, delegate {
                    if (talk != t || t.Busy || t.Pending == null) return;
                    CancelProposal(t);
                    result.Text = "Verworfen.";
                    FinishTurn(t);
                }).Enabled = canChange || !t.Busy;
                menu.Items.Add(new ToolStripSeparator());
            }
            if (t != null)
            {
                var reviewedTarget = target;
                var reviewedTitle = SpeechPlan.TitleOf(target);
                bool wasShared = attach.Checked;
                var choice = new ToolStripMenuItem("Fensterbild pro Schritt mit Codex teilen") {
                    Checked = attach.Checked, Enabled = attach.Enabled
                };
                choice.Click += delegate {
                    if (talk != t) return;
                    if (wasShared || (attach.Enabled && !t.Busy && t.Pending == null && target == reviewedTarget &&
                        reviewedTitle == SpeechPlan.TitleOf(target) && SpeechPlan.Suitable(target)))
                    {
                        attach.Checked = !wasShared;
                        floating.Notice(attach.Checked ? "Pro Schritt ein freigegebenes Fensterbild an Codex" : "Bildfreigabe aus");
                    }
                };
                menu.Items.Add(choice);
            }

            if (t != null && t.Typed) canChange = false;
            var audio = new ToolStripMenuItem("Antworten vorlesen") {
                Checked = t == null ? readAloud : t.Audio, Enabled = canChange
            };
            audio.Click += delegate {
                if (talk != t || (t != null && (t.Busy || t.Pending != null || t.Typed))) return;
                readAloud = !audio.Checked;
                if (t != null) t.Audio = readAloud;
                Sync();
            };
            menu.Items.Add(audio);

            var consent = new ToolStripMenuItem("Per Sprache bestätigen") {
                Checked = t == null ? spokenApproval : t.HandsFree, Enabled = canChange
            };
            consent.Click += delegate {
                if (talk != t || (t != null && (t.Busy || t.Pending != null || t.Typed))) return;
                spokenApproval = !consent.Checked;
                if (t != null) t.HandsFree = spokenApproval;
            };
            menu.Items.Add(consent);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Visible ? "Nur Knopf anzeigen" : "Erweiterte Ansicht …", null, delegate {
                if (Visible) Hide(); else ShowControls();
            });
            menu.Items.Add("SkyBridge beenden", null, delegate { floating.Close(); });
        }

        void NoticeIfCompact(string text)
        {
            if (floating != null && !Visible && !ending) floating.Notice(text);
        }
    }
}
