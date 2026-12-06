using System.Xml.Linq;
using JJ.JewelCad.Domain.Packaging;
using JJ.JewelCad.Infrastructure.Packaging;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

/// <summary>Output structure tests; independent decoding and printing are separate acceptance requirements.</summary>
public sealed class TrackingImageGeneratorTests
{
    [Fact]
    public void BothGeneratorsProduceSvgDocuments()
    {
        var code = new InternalTrackingCode(TrackingRecordKind.Product, Guid.NewGuid());
        var barcode = XDocument.Parse(TrackingImageGenerator.Code128Svg(code));
        var qr = XDocument.Parse(TrackingImageGenerator.QrSvg(code));
        Assert.Equal("svg", barcode.Root!.Name.LocalName);
        Assert.Equal("svg", qr.Root!.Name.LocalName);
        Assert.NotEmpty(barcode.Root.Elements()); Assert.NotEmpty(qr.Root.Elements());
    }
    [Fact]
    public void NewImageExportDoesNotReplaceAnExistingFile()
    {
        var folder = Path.Combine(Path.GetTempPath(), "jj-code-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "code.svg");
            var code = new InternalTrackingCode(TrackingRecordKind.Package, Guid.NewGuid());
            TrackingImageGenerator.WriteNewSvg(path, code, true);
            var original = File.ReadAllBytes(path);
            Assert.Throws<IOException>(() => TrackingImageGenerator.WriteNewSvg(path, code, false));
            Assert.Equal(original, File.ReadAllBytes(path));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
