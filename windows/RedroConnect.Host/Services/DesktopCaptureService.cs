using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media.Imaging;

namespace RedroConnect.Host.Services;

public sealed class DesktopCaptureService
{
    private int _adaptiveJpegQuality = 55;
    public BitmapImage CaptureVirtualDesktop()
    {
        var bounds = System.Windows.Forms.SystemInformation.VirtualScreen;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            throw new InvalidOperationException("No display is available for capture.");
        using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, new Size(bounds.Width, bounds.Height), CopyPixelOperation.SourceCopy);
        }
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    public byte[] CaptureAdaptiveJpegFrame()
    {
        var quality = Volatile.Read(ref _adaptiveJpegQuality);
        var frame = CaptureJpegFrame(1280, 720, quality);
        if (frame.Length > 450 * 1024)
            Interlocked.Exchange(ref _adaptiveJpegQuality, Math.Max(35, quality - 5));
        else if (frame.Length < 150 * 1024)
            Interlocked.Exchange(ref _adaptiveJpegQuality, Math.Min(70, quality + 2));
        return frame;
    }

    public byte[] CaptureJpegFrame(int maximumWidth = 1280, int maximumHeight = 720, long quality = 55)
    {
        var bounds = System.Windows.Forms.SystemInformation.VirtualScreen;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            throw new InvalidOperationException("No display is available for capture.");
        using var source = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(source))
        {
            graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, new Size(bounds.Width, bounds.Height), CopyPixelOperation.SourceCopy);
        }
        var scale = Math.Min(1d, Math.Min(maximumWidth / (double)bounds.Width, maximumHeight / (double)bounds.Height));
        var width = Math.Max(1, (int)Math.Round(bounds.Width * scale));
        var height = Math.Max(1, (int)Math.Round(bounds.Height * scale));
        using var resized = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(resized))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(source, 0, 0, width, height);
        }
        var encoder = ImageCodecInfo.GetImageEncoders().First(x => x.MimeType == "image/jpeg");
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, Math.Clamp(quality, 30, 85));
        using var output = new MemoryStream();
        resized.Save(output, encoder, parameters);
        return output.ToArray();
    }
}
