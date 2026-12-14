using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace SkyBridge
{
    internal enum MicState { Idle, Starting, Listening, Busy, Speaking, Review, Locked, Unavailable, Typing }

    // Orthographic projection of a luminous sphere. The threads are contour
    // lines on its front and rear hemispheres. All coordinates are normalized.
    internal sealed class Sphere
    {
        const double Tau = Math.PI * 2;
        const int Mask = 4095;
        static readonly double[] wave = MakeWave();
        readonly int edge;
        readonly Star[] stars;
        internal readonly int[] Pixels;

        struct Star { public double X, Y, Z, Speed, Phase; }
        static double[] MakeWave()
        {
            var a = new double[Mask + 1];
            for (int i = 0; i < a.Length; ++i) a[i] = Math.Sin(Tau * i / a.Length);
            return a;
        }
        static double Sin(double x) { return wave[(int)(x * (4096.0 / Tau) + 65536) & Mask]; }
        static double Sat(double a) { return a < 0 ? 0 : a > 1 ? 1 : a; }
        static double Lobe(double x) { return 1 / (1 + x * x); }

        public Sphere(int size)
        {
            edge = size;
            Pixels = new int[size * size];
            stars = new Star[225];
            var rand = new Random(153);
            for (int i = 0; i < stars.Length; i++)
            {
                double y = rand.NextDouble() * 2 - 1;
                double r = Math.Sqrt(1 - y * y) * (.76 + rand.NextDouble() * .23);
                double a = rand.NextDouble() * Tau;
                stars[i] = new Star { X = r * Math.Cos(a), Y = y * .98, Z = r * Math.Sin(a),
                    Phase = rand.NextDouble() * Tau, Speed = .8 + rand.NextDouble() * 1.5 };
            }
        }

        public void Render(double time, MicState mode, double signal, bool over, bool sharing)
        {
            bool locked = mode == MicState.Locked || mode == MicState.Unavailable;
            bool pending = mode == MicState.Review;
            bool busy = mode == MicState.Busy || mode == MicState.Starting;
            bool speaking = mode == MicState.Speaking;
            bool listening = mode == MicState.Listening;
            double voice = Sat(signal);
            double beat = .5 + .5 * Math.Sin(time * 1.74);
            double flash = listening ? .5 + .5 * Math.Sin(time * 4.7) : 0;
            double energy = (over ? .18 : 0) + (listening ? .25 : 0) + .64 * voice + (speaking ? .38 : 0);
            double R = edge * (.337 + .009 * beat + .010 * flash + .038 * voice + (over ? .014 : 0));
            double inv = 1 / R, mid = edge * .5;
            double t = time * .69;
            double ca = Math.Cos(t * .54), sa = Math.Sin(t * .54);
            double c = Math.Cos(.35 + .38 * Math.Sin(t * .57)), s = Math.Sin(.35 + .38 * Math.Sin(t * .57));
            double accent = time * (busy ? 3.8 : 1.0), ax = Math.Cos(accent), ay = Math.Sin(accent);
            double strands = 6.4 + 1.25 * voice;
            int k = 0;
            for (int j = 0; j < edge; ++j)
            {
                double y = (j + .5 - mid) * inv;
                for (int i = 0; i < edge; ++i, ++k)
                {
                    double x = (i + .5 - mid) * inv, d = x * x + y * y;
                    if (d > 1.85) { Pixels[k] = 0; continue; }
                    double r = Math.Sqrt(d), dist = 1 - r;
                    double edgeLight = Lobe(dist * 33);
                    double bloom = Lobe(dist * 8);
                    double spinner = Sat(3 * (x * ax + y * ay) - 2);
                    double light = .53 + .22 * Sin(t * 2.2 + x * 4 + y * 4) + .16 * (x - y) +
                        (busy ? spinner * 1.6 : spinner * .23) + energy * .29;
                    double opacity = Sat(.5 + dist * R);
                    double glow = Sat((.38 * bloom + .59 * edgeLight) * (.55 + light) * Sat((1.36 - r) * 5.3));
                    double a = glow + opacity * (1 - glow);
                    if (a < .008) { Pixels[k] = 0; continue; }

                    double red = 0, green = 0, blue = 0;
                    if (opacity > 0)
                    {
                        double z = Math.Sqrt(Math.Max(0, 1 - d));
                        double u = c * x + s * y, v = c * y - s * x;
                        double m = ca * u + sa * z, n = ca * z - sa * u;
                        double warp = .32 * Sin(m * 3.1 + t + .7 * Sin(n * 5 + t)) +
                            .14 * Sin(n * 5 - m * 2 - t * .58) + .08 * Sin(u * 7 - v * 3 + t);
                        double b = v + warp;
                        double f = strands * b + .53 * Sin(5 * v - 4 * u + t);
                        double w = Sin(f);
                        double near = Lobe(12 * w) + .48 * Lobe(7 * Sin(f - .30)) + .24 * Lobe(6 * Sin(f - .62));
                        double far = Lobe(8 * Sin(6.7 * (v - .29 * Sin(u * 3 - n * 2 - t * .57) + .18 * Sin(m * 5 + t))));
                        double haze = Lobe(w * 2.0) * (.45 + .40 * Sin(2.6 * m + v * 5 - t));
                        double pool = Lobe((b + .04) * 3.7);
                        double waves = (.22 * haze + .21 * pool + .19 * far + near * (.44 + .35 * pool))
                            * (.74 + .26 * Sin(3 * u + 2.3 * n + t * 1.9)) * (1 + energy);
                        double glass = Lobe(17 * ((x + .42) * (x + .42) + (y + .56) * (y + .56)));
                        double reflection = Lobe(17 * (r - .83)) * Sat(-y - .43 * x);
                        double bounce = Lobe(13 * (r - .84)) * Sat(.55 * x + y);
                        double hot = waves * waves;
                        red = 3 + 22 * hot + 9 * waves + 40 * glass + 54 * reflection + 19 * bounce;
                        green = 22 + 153 * waves + 46 * hot + 49 * glass + 62 * reflection + 46 * bounce + energy * 27;
                        blue = 84 + 172 * waves + 47 * glass + 53 * reflection + 85 * bounce + 20 * (1 - z) + energy * 40;
                    }

                    double rim = (edgeLight * .94 + .32 * bloom) * light;
                    red = opacity * red + 110 * rim + (1 - opacity) * 10;
                    green = opacity * green + 204 * rim + (1 - opacity) * 115;
                    blue = opacity * blue + 220 * rim + (1 - opacity) * 255;
                    if (mode == MicState.Typing) { green += 72 * a; blue *= .72; }
                    if (listening) green += 34 * a + voice * 34;
                    if (speaking) { red += 57 * bloom + 38 * a; green += 16 * a; }
                    if (sharing) { red += 140 * edgeLight; green += 70 * edgeLight; }
                    if (pending || locked)
                    {
                        double white = red;
                        red = blue;
                        blue = white + (pending ? 7 : 43);
                        green = green * (pending ? 1.3 : .31) + (pending ? 57 : 6);
                    }
                    Pixels[k] = ((int)(a * 255) << 24) | ((int)(Math.Min(255, red) * a) << 16) |
                        ((int)(Math.Min(255, green) * a) << 8) | (int)(Math.Min(255, blue) * a);
                }
            }

            // Small points rotating with the surface add depth at low resolution.
            foreach (var star in stars)
            {
                double front = star.X * sa + star.Z * ca;
                if (front < 0) continue;
                double u = star.X * ca - star.Z * sa;
                double x = mid + R * (c * u - s * star.Y), y = mid + R * (s * u + c * star.Y);
                double light = (80 + 55 * Sin(star.Phase + time * star.Speed)) * front;
                int ix = (int)x, iy = (int)y;
                for (int sy = iy; sy <= iy + 1; ++sy)
                    for (int sx = ix; sx <= ix + 1; ++sx)
                    {
                        int at = sy * edge + sx;
                        int color = Pixels[at];
                        if ((uint)color >> 24 < 250) continue;
                        int add = (int)(light * (1 - Math.Abs(sx - x)) * (1 - Math.Abs(sy - y)));
                        Pixels[at] = unchecked((int)0xff000000) | Math.Min(255, (color >> 16 & 255) + add) << 16 |
                            Math.Min(255, (color >> 8 & 255) + add) << 8 | Math.Min(255, (color & 255) + add);
                    }
            }
        }
    }

    // Reuse a single top-down 32-bit DIB. No color key or rectangular background.
    internal sealed class SphereSurface : IDisposable
    {
        readonly IntPtr dc, bitmap, prior, pixels;
        readonly Size size;
        internal readonly Sphere Ball;
        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            internal uint Bytes;
            internal int Width, Height;
            internal ushort Planes, Depth;
            internal uint Compression, ImageBytes;
            internal int XPerMeter, YPerMeter;
            internal uint Used, Important;
        }
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, int usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr window, IntPtr desktop, ref Point destination,
            ref Size dimensions, IntPtr source, ref Point origin, uint colorKey, ref uint blend, uint flags);

        internal SphereSurface(int edge)
        {
            size = new Size(edge, edge);
            Ball = new Sphere(edge);
            dc = CreateCompatibleDC(IntPtr.Zero);
            var header = new Header { Bytes = 40, Width = edge, Height = -edge, Planes = 1, Depth = 32 };
            bitmap = CreateDIBSection(dc, ref header, 0, out pixels, IntPtr.Zero, 0);
            if (dc == IntPtr.Zero || bitmap == IntPtr.Zero || pixels == IntPtr.Zero)
            {
                Dispose();
                throw new Win32Exception("Zeichenfläche konnte nicht erstellt werden.");
            }
            prior = SelectObject(dc, bitmap);
        }

        internal bool Paint(IntPtr handle, Point destination)
        {
            Marshal.Copy(Ball.Pixels, 0, pixels, Ball.Pixels.Length);
            var origin = Point.Empty;
            var dimensions = size;
            uint blend = 0x01ff0000; // AC_SRC_OVER, full opacity, per-pixel alpha
            return UpdateLayeredWindow(handle, IntPtr.Zero, ref destination, ref dimensions, dc, ref origin, 0, ref blend, 2);
        }

        public void Dispose()
        {
            if (prior != IntPtr.Zero) SelectObject(dc, prior);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (dc != IntPtr.Zero) DeleteDC(dc);
        }
    }
}
