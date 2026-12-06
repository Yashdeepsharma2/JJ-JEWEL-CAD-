using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Export;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class BinaryStlCodecTests
{
    private static ManufacturingTriangle Triangle()=>new(new double[]{0,0,0,1,0,0,0,1,0});
    private static MemoryStream Written(){var s=new MemoryStream();BinaryStlCodec.Write(s,new[]{Triangle()},CancellationToken.None);s.Position=0;return s;}
    [Fact]public void RoundtripExactLength(){using var s=Written();var result=BinaryStlCodec.Verify(s,CancellationToken.None);Assert.Equal(1,result.TriangleCount);Assert.Equal(134,result.ByteCount);}
    [Fact]public void TrailingBytesRefused(){using var s=Written();s.Position=s.Length;s.WriteByte(0);s.Position=0;Assert.Throws<DomainValidationException>(()=>BinaryStlCodec.Verify(s,CancellationToken.None));}
    [Fact]public void TruncationRefused(){using var s=Written();s.SetLength(133);Assert.Throws<DomainValidationException>(()=>BinaryStlCodec.Verify(s,CancellationToken.None));}
    [Fact]public void BadHeaderRefused(){using var s=Written();s.WriteByte(0);s.Position=0;Assert.Throws<DomainValidationException>(()=>BinaryStlCodec.Verify(s,CancellationToken.None));}
    [Fact]public void InvalidNormalRefused(){using var s=Written();s.Position=84;s.Write(new byte[12]);s.Position=0;Assert.Throws<DomainValidationException>(()=>BinaryStlCodec.Verify(s,CancellationToken.None));}
    [Fact]public void AttributeRefused(){using var s=Written();s.Position=132;s.WriteByte(1);s.Position=0;Assert.Throws<DomainValidationException>(()=>BinaryStlCodec.Verify(s,CancellationToken.None));}
    [Fact]public void EmptyRefused(){using var s=new MemoryStream();Assert.Throws<DomainValidationException>(()=>BinaryStlCodec.Write(s,Array.Empty<ManufacturingTriangle>(),CancellationToken.None));}
    [Fact]public void CancelledWriter(){using var s=new MemoryStream();Assert.Throws<OperationCanceledException>(()=>BinaryStlCodec.Write(s,new[]{Triangle()},new CancellationToken(true)));Assert.Equal(0,s.Length);}
    [Fact]public void CancelledParser(){using var s=Written();Assert.Throws<OperationCanceledException>(()=>BinaryStlCodec.Verify(s,new CancellationToken(true)));}
    [Fact]public void FloatCollapseRefused()=>Assert.Throws<DomainValidationException>(()=>new ManufacturingTriangle(new double[]{1000000,0,0,1000000.001,0,0,1000000,1,0}));
    [Fact]public void NonFiniteRefused()=>Assert.Throws<DomainValidationException>(()=>new ManufacturingTriangle(new double[]{0,0,0,double.NaN,0,0,0,1,0}));
    [Fact]public void DegenerateRefused()=>Assert.Throws<DomainValidationException>(()=>new ManufacturingTriangle(new double[9]));
    [Fact]public void ExportRechecksSourceAndRefusesOverwrite()
    {
        var folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try{var path=Path.Combine(folder,"piece.stl");var checks=0;VerifiedStlExport.Export(path,new[]{Triangle()},()=>checks++,CancellationToken.None);Assert.Equal(2,checks);Assert.Throws<DomainValidationException>(()=>VerifiedStlExport.Export(path,new[]{Triangle()},()=>{},CancellationToken.None));Assert.Single(Directory.GetFiles(folder));}
        finally{Directory.Delete(folder,true);}
    }
    [Fact]public void ChangedSourceNeverPublished()
    {
        var folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try{var checks=0;var path=Path.Combine(folder,"piece.stl");Assert.Throws<DomainValidationException>(()=>VerifiedStlExport.Export(path,new[]{Triangle()},()=>{if(++checks==2)throw new DomainValidationException("stale");},CancellationToken.None));Assert.Empty(Directory.GetFiles(folder));}
        finally{Directory.Delete(folder,true);}
    }
}
