using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace SkyBridge
{
    internal static class Reader
    {
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        private static OcrEngine engine;

        // The caller retains the snapshot until completion. No image is written to disk.
        public static Task<string> ReadAsync(Bitmap frame, CancellationToken token)
        {
            if (frame == null) throw new ArgumentNullException("frame");
            return Task.Run(async delegate
            {
                await Gate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    if (engine == null) engine = OcrEngine.TryCreateFromUserProfileLanguages();
                    if (engine == null)
                        throw new InvalidOperationException("Windows-OCR fehlt. Bitte die Texterkennung für eine Anzeigesprache installieren.");

                    token.ThrowIfCancellationRequested();
                    using (var pixels = CopyFrame(frame))
                    {
                        token.ThrowIfCancellationRequested();
                        var result = await RecognizeAsync(pixels, token).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        var text = new StringBuilder();
                        foreach (var line in result.Lines)
                        {
                            if (text.Length != 0) text.AppendLine();
                            text.Append(line.Text);
                        }
                        return text.ToString();
                    }
                }
                finally { Gate.Release(); }
            }, token);
        }

        // Use the native async contract so the local Windows metadata is sufficient.
        private static async Task<OcrResult> RecognizeAsync(SoftwareBitmap pixels, CancellationToken token)
        {
            var op = engine.RecognizeAsync(pixels);
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                op.Completed = delegate { done.TrySetResult(true); };
                // Completion can race cancellation. Never let a native refusal
                // to cancel interrupt other emergency-stop callbacks.
                using (token.Register(delegate
                {
                    try { op.Cancel(); }
                    catch (COMException) { }
                    catch (InvalidOperationException) { }
                }))
                    await done.Task.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return op.GetResults();
            }
            finally { op.Close(); }
        }

        private static SoftwareBitmap CopyFrame(Bitmap frame)
        {
            int width = frame.Width, height = frame.Height;
            int max = (int)OcrEngine.MaxImageDimension;
            if (Math.Max(width, height) > max)
            {
                double scale = (double)max / Math.Max(width, height);
                var size = new Size(Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)));
                using (var scaled = new Bitmap(frame, size))
                    return CopyFrame(scaled);
            }

            // Ask GDI+ to write straight into Windows' OCR surface. This avoids
            // allocating another frame-sized byte[] on the large object heap.
            var pixels = new SoftwareBitmap(BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore);
            try
            {
                using (var buffer = pixels.LockBuffer(BitmapBufferAccessMode.Write))
                using (var reference = buffer.CreateReference())
                {
                    var plane = buffer.GetPlaneDescription(0);
                    IntPtr address;
                    uint capacity;
                    ((IMemoryBufferByteAccess)reference).GetBuffer(out address, out capacity);
                    if (address == IntPtr.Zero || plane.StartIndex < 0 || plane.Stride < width * 4 ||
                        plane.StartIndex + (long)plane.Stride * height > capacity)
                        throw new InvalidOperationException("Ungültige Bildfläche für Windows-OCR.");
                    var data = new BitmapData
                    {
                        Scan0 = IntPtr.Add(address, plane.StartIndex),
                        Stride = plane.Stride, Width = width, Height = height,
                        PixelFormat = PixelFormat.Format32bppArgb
                    };
                    frame.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly | ImageLockMode.UserInputBuffer,
                        data.PixelFormat, data);
                    frame.UnlockBits(data);
                }
                return pixels;
            }
            catch { pixels.Dispose(); throw; }
        }

        // Windows SDK, MemoryBuffer.h
        [ComImport, Guid("5b0d3235-4dba-4d44-865e-8f1d0e4fd04d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMemoryBufferByteAccess
        {
            void GetBuffer(out IntPtr address, out uint capacity);
        }
    }
}
