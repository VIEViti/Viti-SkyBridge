using System.Drawing;
using System.Windows.Forms;

namespace SkyBridge
{
    internal sealed class Practice : Form
    {
        internal readonly TextBox Field = new TextBox();
        internal readonly Button Counter = new Button();
        internal int Clicks;
        public Practice()
        {
            Text = "SkyBridge · Übungsfenster";
            ClientSize = new Size(550, 265);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            BackColor = Color.White;
            ForeColor = Color.FromArgb(21, 43, 61);
            Font = new Font("Segoe UI", 12);
            var heading = new Label { Text = "SkyBridge Test 482", Font = new Font("Segoe UI", 24, FontStyle.Bold) };
            heading.SetBounds(23, 16, 490, 60);
            Field.SetBounds(30, 93, 487, 32);
            Counter.SetBounds(30, 146, 200, 46);
            Counter.Text = "Klicks   0";
            Counter.Click += delegate { Counter.Text = "Klicks   " + (++Clicks); };
            var note = new Label { Text = "Alle Eingaben bleiben in diesem Testfenster." };
            note.SetBounds(26, 209, 510, 37);
            Controls.AddRange(new Control[] { heading, Field, Counter, note });
            ActiveControl = Field;
        }
    }
}
