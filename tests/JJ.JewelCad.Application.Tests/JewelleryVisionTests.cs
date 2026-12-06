using System.Text.Json;
using JJ.JewelCad.AI;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class JewelleryVisionTests
{
    // Tiny image fixture only: NOT a provider or Rhino operation.
    private static byte[] Png()=>Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg==");
    private static JewelleryVisionReference Image(string id="front")=>new(id,JewelleryReferenceView.Front,Png());
    private const string Tool="""{"schemaVersion":1,"tool":"OriginalMotif","parameters":{"schemaVersion":1,"radiusMm":10,"bandWidthMm":2,"thicknessMm":1,"waveAmplitudeMm":1,"lobes":6,"samples":96,"phaseDegrees":0},"assumptions":[],"unknowns":[]}""";
    private static string Response()=>"{\"schemaVersion\":1,\"visibleFeatures\":[\"front: annulus\"],\"estimatedFeatures\":[\"radius unmeasured\"],\"hiddenOrUnknown\":[],\"questions\":[],\"unsupportedFeatures\":[],\"proposal\":"+Tool+"}";
    [Fact]public void HeaderProbeReturnsPixelDimensionsNotMillimetres(){var d=JewelleryImageHeader.Inspect(Png(),".png");Assert.Equal(1,d.Width);Assert.Equal(1,d.Height);}
    [Fact]public void ExecutableBytesRefused()=>Assert.Throws<ArgumentException>(()=>JewelleryImageHeader.Inspect(new byte[50],".png"));
    [Fact]public void UnsupportedExtensionRefused()=>Assert.Throws<ArgumentException>(()=>JewelleryImageHeader.Inspect(Png(),".exe"));
    [Fact]public void OversizedFileRefused()=>Assert.Throws<ArgumentException>(()=>JewelleryImageHeader.Inspect(new byte[2*1024*1024+1],".png"));
    [Fact]public void WebpNotFalselyAdvertised()=>Assert.Throws<ArgumentException>(()=>JewelleryImageHeader.Inspect(Png(),".webp"));
    [Fact]public void TruncatedJpegRefused()=>Assert.Throws<ArgumentException>(()=>JewelleryImageHeader.Inspect(new byte[]{255,216},".jpg"));
    [Fact]public void DuplicateViewsRefused()=>Assert.Throws<ArgumentException>(()=>JewelleryVisionJson.ValidateReferences(new[]{Image(),Image()}));
    [Fact]public void TooManyViewsRefused()=>Assert.Throws<ArgumentException>(()=>JewelleryVisionJson.ValidateReferences(Enumerable.Range(0,4).Select(i=>Image("v"+i)).ToArray()));
    [Fact]public void RequestUsesInlineImagesAndViewLabels(){var json=JsonSerializer.Serialize(JewelleryVisionJson.BuildContent("Inspect proportions",new[]{Image()}));Assert.Contains("data:image/png;base64,",json);Assert.Contains("Front",json);Assert.DoesNotContain("file:",json);}
    [Fact]public void MetadataKeepsViewAndPixels(){var image=Image();Assert.Equal(JewelleryReferenceView.Front,image.View);Assert.Equal(1,image.Width);}
    [Fact]public void ParsedCandidateAlwaysRetainsUncertainty(){var a=JewelleryVisionJson.Parse(Response());Assert.Contains(a.Proposal.Assumptions,n=>n.Contains("unverified estimates"));}
    [Fact]public void DuplicateResponseFieldsRefused()=>Assert.Throws<JsonException>(()=>JewelleryVisionJson.Parse(Response().Replace("\"schemaVersion\":1,\"visibleFeatures\"","\"schemaVersion\":1,\"schemaVersion\":1,\"visibleFeatures\"")));
    [Fact]public void UnknownResponseFieldsRefused()=>Assert.Throws<JsonException>(()=>JewelleryVisionJson.Parse(Response().Replace("\"visibleFeatures\"","\"script\":\"anything\",\"visibleFeatures\"")));
    [Fact]public void QuestionsAreNotSilentlyCleared(){var a=JewelleryVisionJson.Parse(Response().Replace("\"questions\":[]","\"questions\":[\"Supply thickness\"]"));Assert.Single(a.Questions);}
    [Fact]public void CandidateBoundsStillReject()=>Assert.Throws<JJ.JewelCad.Domain.DomainValidationException>(()=>JewelleryVisionJson.Parse(Response().Replace("\"thicknessMm\":1","\"thicknessMm\":-1")));
    [Fact]public void CorruptPngChecksumRefused(){var bytes=Png();bytes[29]^=1;Assert.Throws<ArgumentException>(()=>JewelleryImageHeader.Inspect(bytes,".png"));}
    [Fact]public void TruncatedPngRefused()=>Assert.Throws<ArgumentException>(()=>JewelleryImageHeader.Inspect(Png().Take(30).ToArray(),".png"));
}
