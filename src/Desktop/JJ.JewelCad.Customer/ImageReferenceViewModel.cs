using System.IO;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using JJ.JewelCad.AI;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>Session-only original bytes plus decoded/re-encoded provider PNG; no remote URL or automatic upload.</summary>
public sealed class ImageReferenceViewModel : ObservableObject, IDisposable
{
    private readonly byte[] _original;
    private string _label;
    private string _note = string.Empty;
    public ImageReferenceViewModel(string fileName, byte[] original, string extension, Action changed,
        Action<ImageReferenceViewModel> remove, Action<ImageReferenceViewModel, int> move)
    {
        JewelleryImageHeader.Inspect(original, extension);
        using var input = new MemoryStream(original, false);
        var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count != 1) throw new InvalidDataException("Animated/multipage references are unsupported.");
        var frame = decoder.Frames[0];
        if (frame.PixelWidth > 4096 || frame.PixelHeight > 4096 || (long)frame.PixelWidth * frame.PixelHeight > 8_000_000)
            throw new InvalidDataException("Reference exceeds 4096 pixels/side or 8 megapixels.");
        var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        var stride = checked(frame.PixelWidth * 4); var pixels = new byte[checked(stride * frame.PixelHeight)];
        converted.CopyPixels(pixels, stride, 0);
        var clean = BitmapSource.Create(frame.PixelWidth, frame.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(clean));
        using var output = new MemoryStream(); encoder.Save(output);
        var normalized = output.ToArray();
        try
        {
            Reference = new JewelleryVisionReference(Guid.NewGuid().ToString("N"), JewelleryReferenceView.Unspecified, normalized);
            using var thumbnailInput = new MemoryStream(normalized, false);
            var thumbnail = new BitmapImage(); thumbnail.BeginInit(); thumbnail.CacheOption = BitmapCacheOption.OnLoad;
            thumbnail.DecodePixelWidth = 128; thumbnail.StreamSource = thumbnailInput; thumbnail.EndInit(); thumbnail.Freeze(); Thumbnail = thumbnail;
        }
        finally { CryptographicOperations.ZeroMemory(normalized); CryptographicOperations.ZeroMemory(pixels); }
        _original = (byte[])original.Clone(); OriginalSha256 = Convert.ToHexString(SHA256.HashData(_original));
        FileName = new string(Path.GetFileName(fileName).Where(c => !char.IsControl(c)).Take(120).ToArray());
        _label = string.IsNullOrWhiteSpace(FileName) ? "Reference" : FileName;
        Changed = changed;
        RemoveCommand = new RelayCommand(() => remove(this));
        MoveUpCommand = new RelayCommand(() => move(this, -1)); MoveDownCommand = new RelayCommand(() => move(this, 1));
    }
    private Action Changed { get; }
    public JewelleryVisionReference Reference { get; }
    public BitmapSource Thumbnail { get; }
    public string FileName { get; }
    public string OriginalSha256 { get; }
    public string Metadata => $"{Reference.Width} × {Reference.Height} · {_original.Length:N0} original bytes · session-only";
    public string Label { get => _label; set { if (value is null || value.Length > 120 || value.Any(char.IsControl)) return; if (SetProperty(ref _label, value)) Changed(); } }
    public string Note { get => _note; set { if (value is null || value.Length > 1000 || value.Any(c => char.IsControl(c) && c is not '\n' and not '\t')) return; if (SetProperty(ref _note, value)) Changed(); } }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand MoveUpCommand { get; }
    public RelayCommand MoveDownCommand { get; }
    public void Dispose() => CryptographicOperations.ZeroMemory(_original);
}
