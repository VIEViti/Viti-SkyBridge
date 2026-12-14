using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SkyBridge
{
    internal sealed class Step
    {
        public string Name;
        public string Value;
        public Point? Position;
        public int Delay;
        public ushort Key;
        static readonly Dictionary<string, Keys> KeysByName = new Dictionary<string, Keys>(StringComparer.OrdinalIgnoreCase) {
            { "Tab", Keys.Tab }, { "Enter", Keys.Enter }, { "Escape", Keys.Escape },
            { "Links", Keys.Left }, { "Rechts", Keys.Right }, { "Hoch", Keys.Up }, { "Runter", Keys.Down },
            { "Pos1", Keys.Home }, { "Ende", Keys.End }, { "Leertaste", Keys.Space },
            { "Zurück", Keys.Back }, { "Bildauf", Keys.PageUp }, { "Bildab", Keys.PageDown }
        };

        // Parse and bound the whole batch before injecting its first input.
        public static List<Step> Parse(string script, Size size)
        {
            var steps = new List<Step>();
            if (script == null || script.Length > 4096) throw new ArgumentException("Maximal 4096 Zeichen.");
            foreach (string line in script.Replace("\r\n", "\n").Split('\n'))
            {
                if (String.IsNullOrWhiteSpace(line)) continue;
                if (steps.Count >= 30) throw new ArgumentException("Maximal 30 Schritte.");
                string[] parts = line.TrimStart().Split(new char[] { ' ' }, 2);
                Step s = new Step { Name = parts[0].ToLowerInvariant(), Value = parts.Length > 1 ? parts[1] : "" };
                string[] xy = s.Value.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                switch (s.Name)
                {
                    case "klick": case "doppelklick": case "rechtsklick": case "maus": case "hoch": case "runter":
                        if (xy.Length != 0)
                        {
                            int x, y;
                            if (xy.Length != 2 || !Int32.TryParse(xy[0], out x) || !Int32.TryParse(xy[1], out y) ||
                                !new Rectangle(Point.Empty, size).Contains(x, y))
                                throw new ArgumentException("Ungültige Fensterkoordinaten.");
                            s.Position = new Point(x, y);
                        }
                        break;
                    case "text":
                        if (s.Value.Length == 0 || s.Value.Length > 1000) throw new ArgumentException("Text mit 1 bis 1000 Zeichen angeben.");
                        foreach (char c in s.Value) if (Char.IsControl(c)) throw new ArgumentException("Steuerzeichen im Text.");
                        break;
                    case "taste":
                        Keys key;
                        if (!KeysByName.TryGetValue(s.Value.Trim(), out key)) throw new ArgumentException("Taste nicht unterstützt.");
                        s.Key = (ushort)key;
                        break;
                    case "warte":
                        if (!Int32.TryParse(s.Value, out s.Delay) || s.Delay < 1 || s.Delay > 10000)
                            throw new ArgumentException("Wartezeit zwischen 1 und 10000 ms wählen.");
                        break;
                    default: throw new ArgumentException("Unbekannter Befehl. Beispiel: klick 120 80");
                }
                steps.Add(s);
            }
            if (steps.Count == 0) throw new ArgumentException("Zuerst einen Befehl eingeben.");
            return steps;
        }
    }

    internal sealed class Controller
    {
        readonly Target target;
        readonly Size expected;
        readonly CancellationToken token;
        uint last;
        Point cursor;
        public Controller(Target target, Size expected, CancellationToken token)
        {
            if (target == null || target.Monitor != null) throw new ArgumentException("Ein einzelnes Fenster auswählen.");
            this.target = target;
            this.expected = expected;
            this.token = token;
        }

        static uint Stamp()
        {
            var info = new Native.LastInfo { Size = 8 };
            if (!Native.GetLastInputInfo(ref info)) throw new InvalidOperationException("Eingabestatus fehlt.");
            return info.Time;
        }

        void Remember() { last = Stamp(); cursor = Cursor.Position; }

        void Check()
        {
            token.ThrowIfCancellationRequested();
            if (Native.GetForegroundWindow() != target.Handle || target.Bounds().Size != expected)
                throw new InvalidOperationException("Übernahme: Fenster oder Fokus geändert.");
            if (Stamp() != last || Cursor.Position != cursor)
                throw new InvalidOperationException("Übernahme: manuelle Eingabe erkannt.");
            foreach (int key in Modifiers)
                if (Native.GetAsyncKeyState(key) < 0) throw new InvalidOperationException("Übernahme: Taste oder Maustaste aktiv.");
        }

        static readonly int[] Modifiers = { 1, 2, 4, 16, 17, 18, 91, 92 };
        void Send(params Native.Input[] events)
        {
            Check();
            if (Native.SendInput((uint)events.Length, events, 40) != events.Length)
                throw new InvalidOperationException("Windows hat die Eingabe blockiert.");
            Remember();
        }

        async Task Wait(int ms)
        {
            while (ms > 0) { int part = Math.Min(ms, 35); await Task.Delay(part, token); Check(); ms -= part; }
        }

        void Hit(Point p)
        {
            Check();
            if (!target.Bounds().Contains(p) || Native.GetAncestor(Native.WindowFromPoint(p), 2) != target.Handle)
                throw new InvalidOperationException("Punkt liegt nicht frei im Zielfenster.");
        }

        static Native.Input Mouse(uint flags) { return new Native.Input { MouseFlags = flags }; }
        static Native.Input Keyboard(ushort key, ushort unicode, uint flags)
        {
            return new Native.Input { Type = 1, Key = key, Code = unicode, KeyFlags = flags };
        }

        async Task Pointer(Step s)
        {
            Rectangle b = target.Bounds();
            Point p = s.Position ?? cursor;
            if (s.Position.HasValue) p.Offset(b.Location);
            Hit(p);
            if (p != cursor)
            {
                Rectangle screen = SystemInformation.VirtualScreen;
                var move = Mouse(0xC001); // absolute, virtual desktop, move
                move.X = (int)(((long)(p.X - screen.X) * 65536 + 32768) / screen.Width);
                move.Y = (int)(((long)(p.Y - screen.Y) * 65536 + 32768) / screen.Height);
                Send(move);
                await Wait(35);
            }
            if (p != cursor || b != target.Bounds()) throw new InvalidOperationException("Position geändert.");
            Hit(cursor);
            if (s.Name == "maus") return;
            if (s.Name == "hoch" || s.Name == "runter")
            {
                var wheel = Mouse(0x0800);
                wheel.Data = s.Name == "hoch" ? 120 : -120;
                Send(wheel);
                return;
            }
            bool right = s.Name == "rechtsklick";
            Send(Mouse(right ? 8u : 2u), Mouse(right ? 16u : 4u));
            if (s.Name == "doppelklick")
            {
                await Wait(65);
                Hit(cursor);
                if (b != target.Bounds()) throw new InvalidOperationException("Fenster verschoben.");
                Send(Mouse(2), Mouse(4));
            }
        }

        public async Task Run(string script)
        {
            var steps = Step.Parse(script, expected);
            token.ThrowIfCancellationRequested();
            if (target.Bounds().Size != expected) throw new InvalidOperationException("Fenstergröße geändert.");
            Remember();
            if (Native.GetForegroundWindow() != target.Handle) Native.SetForegroundWindow(target.Handle);
            await Task.Delay(110, token);
            foreach (Step s in steps)
            {
                Check();
                if (s.Name == "warte") await Wait(s.Delay);
                else if (s.Name == "text")
                {
                    for (int i = 0, batch = 0; i < s.Value.Length; )
                    {
                        int n = Char.IsSurrogatePair(s.Value, i) ? 2 : 1;
                        var keys = new Native.Input[n * 2];
                        for (int k = 0; k < n; k++)
                        {
                            ushort ch = s.Value[i++];
                            keys[k * 2] = Keyboard(0, ch, 4);
                            keys[k * 2 + 1] = Keyboard(0, ch, 6);
                        }
                        Send(keys);
                        if (++batch == 5) { batch = 0; await Wait(15); }
                    }
                }
                else if (s.Name == "taste")
                {
                    uint ext = s.Key >= 33 && s.Key <= 40 ? 1u : 0u;
                    Send(Keyboard(s.Key, 0, ext), Keyboard(s.Key, 0, ext | 2));
                }
                else await Pointer(s);
                await Wait(45);
            }
        }
    }
}
