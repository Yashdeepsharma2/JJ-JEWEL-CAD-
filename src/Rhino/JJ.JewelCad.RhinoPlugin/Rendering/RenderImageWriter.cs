using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using JJ.JewelCad.Domain.Rendering;

namespace JJ.JewelCad.RhinoPlugin.Rendering;

/// <summary>What happened when an image was written.</summary>
public sealed record RenderWriteResult
{
    private RenderWriteResult(bool succeeded, string? path, long byteCount, int width, int height, string? failure)
    {
        Succeeded = succeeded;
        Path = path;
        ByteCount = byteCount;
        Width = width;
        Height = height;
        Failure = failure;
    }

    public bool Succeeded { get; }
    public string? Path { get; }

    /// <summary>The file's size on disk, read back after writing. Zero when nothing was written.</summary>
    public long ByteCount { get; }

    /// <summary>The dimensions read back from the written file, not the dimensions requested.</summary>
    public int Width { get; }
    public int Height { get; }

    public string? Failure { get; }

    public static RenderWriteResult Ok(string path, long byteCount, int width, int height) =>
        new(true, path, byteCount, width, height, null);

    public static RenderWriteResult Failed(string reason) =>
        new(false, null, 0, 0, 0, reason);
}

/// <summary>
/// Writes a captured bitmap to disk in the requested format, downscaling when the tier asks for it.
///
/// <para><b>Why this lives in the plugin.</b> The bitmap comes from Rhino's capture and the plugin is the process that holds both the
/// bitmap and RhinoCommon's own <c>System.Drawing</c> dependency. The desktop never receives pixels, only a path, which keeps a
/// multi-megapixel image out of the IPC channel and means the layer that captures is the layer that writes. A write that fails is
/// reported to the desktop as a failure rather than as a path to a file that does not exist.</para>
///
/// <para><b>What is verified by reading the file back.</b> After writing, the file's length and its dimensions are read back from disk. A
/// write that reports success while producing a zero-byte file is the failure this project's whole discipline exists to prevent, and the
/// only way to catch it is to look at what actually landed.</para>
/// </summary>
public static class RenderImageWriter
{
    /// <summary>
    /// Saves a bitmap, applying the output's format, quality and any downscale its tier requires.
    ///
    /// <para>The caller owns <paramref name="source"/> and it is not disposed here, because a caller rendering several outputs from one
    /// capture must not have its bitmap taken away by the first.</para>
    /// </summary>
    public static RenderWriteResult Write(Bitmap source, RenderOutput output, CancellationToken cancellationToken = default)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (output is null) throw new ArgumentNullException(nameof(output));

        if (string.IsNullOrWhiteSpace(output.OutputDirectory))
            return RenderWriteResult.Failed(
                "No output directory was chosen. The image was captured but there is nowhere to write it, so nothing is claimed.");

        if (cancellationToken.IsCancellationRequested)
            return RenderWriteResult.Failed("The write was cancelled before it started.");

        try
        {
            Directory.CreateDirectory(output.OutputDirectory);
        }
        catch (Exception exception)
        {
            return RenderWriteResult.Failed(
                $"The output directory '{output.OutputDirectory}' could not be created: {exception.Message}");
        }

        if(File.Exists(output.FilePath))return RenderWriteResult.Failed("Output already exists; choose a new filename. Existing images are never overwritten.");
        var temporary=output.FilePath+".tmp-"+Guid.NewGuid().ToString("N");
        Bitmap working = source;

        try
        {
            // A High-tier render captures at twice the deliverable size, so it must be brought down before encoding or the file is
            // the wrong size. High-quality bicubic is used rather than nearest, because the point of the tier is a cleaner edge.
            // Normalize to the promised deliverable dimensions. Draft/Preview may upscale their lower-resolution capture;
            // this does not add detail or increase engine samples. High is downscaled from its larger source.
            if (source.Width != output.WidthPixels || source.Height != output.HeightPixels)
            {
                working = new Bitmap(output.WidthPixels, output.HeightPixels, PixelFormat.Format32bppArgb);

                using var graphics = Graphics.FromImage(working);
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(source, 0, 0, working.Width, working.Height);
            }

            cancellationToken.ThrowIfCancellationRequested();

            // A JPEG quality setting needs an encoder parameter rather than Save(path, format), so JPEG takes the encoder path and
            // every other format takes the simple one. Saving twice would encode the image twice for no benefit.
            if (output.Format == RenderOutputFormat.Jpeg)
                SaveJpegWithQuality(working, temporary, output.JpegQuality);
            else
                working.Save(temporary, ToImageFormat(output.Format));
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary,output.FilePath,false); // atomic non-overwriting publication; destination race is refused
        }
        catch (Exception exception)
        {
            return RenderWriteResult.Failed($"The image could not be written to '{output.FilePath}': {exception.Message}");
        }
        finally
        {
            if (!ReferenceEquals(working, source)) working.Dispose();
            if(File.Exists(temporary))try{File.Delete(temporary);}catch(IOException){ /* unclaimed temporary artifact, never an output success */ }
        }

        return Verify(output);
    }

    /// <summary>
    /// Reads the written file back and confirms it exists, is not empty, and has the dimensions the output asked for.
    ///
    /// This is the check that makes the difference between "the render ran" and "an image exists". It does not verify what the image
    /// contains — that needs eyes — and the report says so.
    /// </summary>
    private static RenderWriteResult Verify(RenderOutput output)
    {
        var path = output.FilePath;

        if (!File.Exists(path))
            return RenderWriteResult.Failed(
                $"The write reported success but '{path}' does not exist. Nothing is claimed about this render.");

        var length = new FileInfo(path).Length;
        if (length == 0)
            return RenderWriteResult.Failed($"'{path}' was created but is empty, so it is not usable as a render.");

        try
        {
            // Reading the dimensions back catches a writer that silently produced a different size, which is what a wrong downscale or a
            // format fallback looks like.
            using var check = Image.FromFile(path);

            if (check.Width != output.WidthPixels || check.Height != output.HeightPixels)
                return RenderWriteResult.Failed(
                    $"'{path}' was written at {check.Width} × {check.Height} but {output.WidthPixels} × {output.HeightPixels} was " +
                    "requested, so the file is not the resolution that was asked for.");

            return RenderWriteResult.Ok(path, length, check.Width, check.Height);
        }
        catch (Exception exception)
        {
            return RenderWriteResult.Failed(
                $"'{path}' was written but could not be opened again ({exception.Message}), so it may be corrupt.");
        }
    }

    private static ImageFormat ToImageFormat(RenderOutputFormat format) => format switch
    {
        RenderOutputFormat.Png => ImageFormat.Png,
        RenderOutputFormat.Jpeg => ImageFormat.Jpeg,
        RenderOutputFormat.Tiff => ImageFormat.Tiff,
        RenderOutputFormat.Bmp => ImageFormat.Bmp,
        _ => ImageFormat.Png
    };

    /// <summary>
    /// Saves a JPEG at a given quality.
    ///
    /// The encoder's quality parameter is looked up by GUID because that is the only way <c>System.Drawing</c> exposes it.
    /// </summary>
    private static void SaveJpegWithQuality(Bitmap bitmap, string path, int quality)
    {
        var encoder = ImageCodecInfo.GetImageEncoders()
            .FirstOrDefault(codec => codec.FormatID == ImageFormat.Jpeg.Guid);

        if (encoder is null) throw new InvalidOperationException("JPEG encoder unavailable; no image produced.");

        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(Encoder.Quality, Math.Clamp(quality, 1, 100));
        bitmap.Save(path, encoder, parameters);
    }

    /// <summary>
    /// A description of what this writer supports, shown beside an export control so the limits are visible before a render is queued.
    /// </summary>
    public const string SupportedFormatsDescription =
        "PNG (lossless, supports a transparent background), JPEG (lossy, no transparency), TIFF (lossless) and BMP. " +
        "Files are written at 8 bits per channel, which is what the .NET image writer provides; a 16-bit TIFF is not offered because " +
        "this writer would silently produce 8-bit instead.";
}
