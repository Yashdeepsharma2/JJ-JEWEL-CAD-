using QRCoder;
using ZXing;
using ZXing.Common;
using JJ.JewelCad.Domain.Packaging;

namespace JJ.JewelCad.Infrastructure.Packaging;

/// <summary>Library-backed SVG images for opaque internal identifiers only. No free-text customer data or URLs.</summary>
public static class TrackingImageGenerator
{
    public static string Code128Svg(InternalTrackingCode code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var writer = new BarcodeWriterSvg
        {
            Format = BarcodeFormat.CODE_128,
            Options = new EncodingOptions { Width = 800, Height = 100, Margin = 20, PureBarcode = true }
        };
        return writer.Write(code.Payload).ToString();
    }

    public static string QrSvg(InternalTrackingCode code)
    {
        ArgumentNullException.ThrowIfNull(code);
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(code.Payload, QRCodeGenerator.ECCLevel.Q);
        using var renderer = new SvgQRCode(data);
        return renderer.GetGraphic(8);
    }

    /// <summary>New .svg files only. No print-size or physical scanner compatibility guarantee.</summary>
    public static void WriteNewSvg(string path, InternalTrackingCode code, bool qr)
    {
        if (!string.Equals(Path.GetExtension(path), ".svg", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Use .svg output for tracking images.", nameof(path));
        var bytes = System.Text.Encoding.UTF8.GetBytes(qr ? QrSvg(code) : Code128Svg(code));
        var target = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(target)!;
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException(parent);
        var stage = Path.Combine(parent, ".jj-code-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { output.Write(bytes); output.Flush(flushToDisk: true); }
            if (!File.ReadAllBytes(stage).SequenceEqual(bytes)) throw new IOException("Tracking image write verification failed.");
            File.Move(stage, target, overwrite: false);
        }
        finally
        {
            try { File.Delete(stage); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
