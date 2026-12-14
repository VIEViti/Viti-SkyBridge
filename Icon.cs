using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using SkyBridge;

// Use the actual idle sphere for the executable and desktop shortcut.
internal static class IconBuilder
{
    static void Main(string[] args)
    {
        const int edge = 256;
        var sphere = new Sphere(edge);
        sphere.Render(1.7, MicState.Idle, 0, true, false);
        using (var file = new BinaryWriter(File.Create(args[0])))
        using (var image = new Bitmap(edge, edge, PixelFormat.Format32bppPArgb))
        using (var png = new MemoryStream())
        {
            var data = image.LockBits(new Rectangle(0, 0, edge, edge), ImageLockMode.WriteOnly, image.PixelFormat);
            try { Marshal.Copy(sphere.Pixels, 0, data.Scan0, sphere.Pixels.Length); }
            finally { image.UnlockBits(data); }
            image.Save(png, ImageFormat.Png);
            file.Write((short)0); file.Write((short)1); file.Write((short)1);
            file.Write(0); file.Write((short)1); file.Write((short)32);
            file.Write((int)png.Length); file.Write(22); file.Write(png.ToArray());
        }
    }
}
