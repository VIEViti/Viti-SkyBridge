using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

// Build the executable's icon from the same suspension bridge as the preview.
internal static class IconBuilder
{
    static void Main(string[] args)
    {
        using (var file = new BinaryWriter(File.Create(args[0])))
        using (var image = new Bitmap(256, 256))
        using (var g = Graphics.FromImage(image))
        using (var png = new MemoryStream())
        using (var bg = new SolidBrush(Color.FromArgb(16, 36, 57)))
        using (var blue = new Pen(Color.FromArgb(106, 170, 223), 11))
        using (var mint = new Pen(Color.FromArgb(84, 226, 195), 14))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillEllipse(bg, 0, 0, 256, 256);
            g.DrawLine(blue, 33, 161, 223, 161);
            g.DrawLine(blue, 72, 72, 72, 190);
            g.DrawLine(blue, 184, 72, 184, 190);
            g.DrawBezier(mint, 72, 74, 100, 146, 156, 146, 184, 74);
            g.DrawLine(mint, 72, 74, 31, 134);
            g.DrawLine(mint, 184, 74, 225, 134);
            image.Save(png, ImageFormat.Png);
            file.Write((short)0); file.Write((short)1); file.Write((short)1);
            file.Write(0); file.Write((short)1); file.Write((short)32);
            file.Write((int)png.Length); file.Write(22); file.Write(png.ToArray());
        }
    }
}
