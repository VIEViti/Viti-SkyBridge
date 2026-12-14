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
        public Point? Destination;
        public int Delay;
        public ushort Key;
        static readonly Dictionary<string, Keys> KeysByName = new Dictionary<string, Keys>(StringComparer.OrdinalIgnoreCase) {
            { "Tab", Keys.Tab }, { "Enter", Keys.Enter }, { "Escape", Keys.Escape },
            { "Links", Keys.Left }, { "Rechts", Keys.Right }, { "Hoch", Keys.Up }, { "Runter", Keys.Down },
            { "Pos1", Keys.Home }, { "Ende", Keys.End }, { "Leertaste", Keys.Space },
            { "Zurück", Keys.Back }, { "Bildauf", Keys.PageUp }, { "Bildab", Keys.PageDown }
        };

        static Point Coordinates(string[] values, int index, Size size)
        {
            int x, y;
            if (!Int32.TryParse(values[index], out x) || !Int32.TryParse(values[index + 1], out y) ||
                !new Rectangle(Point.Empty, size).Contains(x, y))
                throw new ArgumentException("Ungültige Fensterkoordinaten.");
            return new Point(x, y);
        }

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
                        if (xy.Length == 0) break;
                        if (xy.Length != 2) throw new ArgumentException("Ungültige Fensterkoordinaten.");
                        s.Position = Coordinates(xy, 0, size);
                        break;
                    case "ziehen":
                        if (xy.Length != 4) throw new ArgumentException("Zum Ziehen Start und Ziel angeben, z. B. ziehen 20 30 180 90.");
                        s.Position = Coordinates(xy, 0, size);
                        s.Destination = Coordinates(xy, 2, size);
                        if (s.Position == s.Destination) throw new ArgumentException("Start und Ziel müssen verschieden sein.");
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

    internal enum ActionSpeed { Deliberate, Balanced, Fast }

    internal sealed class Controller
    {
        readonly Target target;
        readonly Size expected;
        readonly CancellationToken token;
        readonly ActionSpeed speed;
        readonly object mouseGate = new object();
        volatile bool dragging;
        uint last;
        Point cursor;
        public Controller(Target target, Size expected, CancellationToken token, ActionSpeed speed = ActionSpeed.Balanced)
        {
            if (target == null || target.Monitor != null) throw new ArgumentException("Ein einzelnes Fenster auswählen.");
            this.target = target;
            this.expected = expected;
            this.token = token;
            this.speed = speed;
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
                if ((Native.GetAsyncKeyState(key) < 0) != (dragging && key == 1))
                    throw new InvalidOperationException("Übernahme: Tasten- oder Mauszustand geändert.");
        }

        static readonly int[] Modifiers = { 1, 2, 4, 16, 17, 18, 91, 92 };
        void Send(params Native.Input[] events)
        {
            lock (mouseGate)
            {
                Check();
                if (Native.SendInput((uint)events.Length, events, 40) != events.Length)
                    throw new InvalidOperationException("Windows hat die Eingabe blockiert.");
                Remember();
            }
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

        Point[] PathTo(Point destination, bool drag)
        {
            var start = cursor;
            int count = drag ? (speed == ActionSpeed.Deliberate ? 24 : speed == ActionSpeed.Fast ? 8 : 14)
                : (speed == ActionSpeed.Deliberate ? 14 : speed == ActionSpeed.Fast ? 1 : 4);
            var path = new Point[count];
            for (int i = 1; i <= count; i++)
            {
                double fraction = (1 - Math.Cos(Math.PI * i / count)) / 2;
                path[i - 1] = new Point(start.X + (int)Math.Round((destination.X - start.X) * fraction),
                    start.Y + (int)Math.Round((destination.Y - start.Y) * fraction));
            }
            return path;
        }

        async Task MoveAlong(Point[] path, Rectangle bounds, bool drag)
        {
            Rectangle screen = SystemInformation.VirtualScreen;
            var move = Mouse(0xC001); // absolute, virtual desktop, move
            foreach (Point p in path)
            {
                if (drag)
                {
                    if (target.Bounds() != bounds) throw new InvalidOperationException("Fenster verschoben.");
                    Hit(p);
                }
                move.X = (int)(((long)(p.X - screen.X) * 65536 + 32768) / screen.Width);
                move.Y = (int)(((long)(p.Y - screen.Y) * 65536 + 32768) / screen.Height);
                Send(move);
                await Wait(speed == ActionSpeed.Deliberate ? 25 : 16);
                if (drag && cursor != p) throw new InvalidOperationException("Position geändert.");
            }
        }

        // Stop may also be shutting down the UI loop. Release immediately from
        // the cancellation callback, independently of focus and token checks.
        void ReleaseDrag()
        {
            lock (mouseGate)
            {
                for (int i = 0; dragging && i < 3; ++i)
                    if (Native.SendInput(1, new[] { Mouse(4) }, 40) == 1) dragging = false;
            }
        }

        async Task Drag(Point destination, Rectangle bounds)
        {
            destination.Offset(bounds.Location);
            var path = PathTo(destination, true);
            foreach (Point p in path) Hit(p);
            using (token.Register(ReleaseDrag))
            {
                try
                {
                    lock (mouseGate)
                    {
                        Hit(cursor);
                        if (target.Bounds() != bounds) throw new InvalidOperationException("Fenster verschoben.");
                        if (Native.SendInput(1, new[] { Mouse(2) }, 40) != 1)
                            throw new InvalidOperationException("Windows hat die Eingabe blockiert.");
                        dragging = true;
                        Remember();
                    }
                    await Wait(35);
                    await MoveAlong(path, bounds, true);
                    Hit(destination);
                    if (target.Bounds() != bounds) throw new InvalidOperationException("Fenster verschoben.");
                }
                finally
                {
                    ReleaseDrag();
                    if (dragging) throw new InvalidOperationException("Windows blockiert das Loslassen. Bitte die linke Maustaste selbst lösen.");
                }
            }
            Remember();
        }

        async Task Pointer(Step s)
        {
            Rectangle b = target.Bounds();
            Point p = s.Position ?? cursor;
            if (s.Position.HasValue) p.Offset(b.Location);
            Hit(p);
            if (p != cursor) await MoveAlong(PathTo(p, false), b, false);
            if (p != cursor || b != target.Bounds()) throw new InvalidOperationException("Position geändert.");
            Hit(cursor);
            if (s.Name == "ziehen") { await Drag(s.Destination.Value, b); return; }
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
                        if (++batch == (speed == ActionSpeed.Deliberate ? 1 : speed == ActionSpeed.Fast ? 10 : 5))
                        { batch = 0; await Wait(speed == ActionSpeed.Deliberate ? 45 : 15); }
                    }
                }
                else if (s.Name == "taste")
                {
                    uint ext = s.Key >= 33 && s.Key <= 40 ? 1u : 0u;
                    Send(Keyboard(s.Key, 0, ext), Keyboard(s.Key, 0, ext | 2));
                }
                else await Pointer(s);
                await Wait(speed == ActionSpeed.Deliberate ? 240 : speed == ActionSpeed.Fast ? 20 : 45);
            }
        }
    }
}
