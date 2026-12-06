using System.Text;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Export;
namespace JJ.JewelCad.Application.Cad;

public sealed record BinaryStlVerification(int TriangleCount,long ByteCount,string Units,string Limitation);
/// <summary>Own bounded binary-STL writer/parser, no external exporter or licence. Byte/triangle integrity is NOT topology/manufacturing validation.</summary>
public static class BinaryStlCodec
{
    public const int MaximumTriangles=250000;
    private const string Header="JJ-JEWEL-CAD units=mm; file integrity is NOT manufacturing certification";
    public static void Write(Stream stream,IReadOnlyList<ManufacturingTriangle> triangles,CancellationToken token)
    {
        if(stream is null||!stream.CanWrite||triangles is null||triangles.Count is <1 or >MaximumTriangles)throw new DomainValidationException("Writable stream and 1–250000 validated triangles required.");
        token.ThrowIfCancellationRequested();
        using var writer=new BinaryWriter(stream,Encoding.ASCII,true);var header=new byte[80];Encoding.ASCII.GetBytes(Header).CopyTo(header,0);writer.Write(header);writer.Write((uint)triangles.Count);
        foreach(var triangle in triangles)
        {
            token.ThrowIfCancellationRequested();if(triangle is null)throw new DomainValidationException("Missing triangle.");
            writer.Write((float)triangle.NormalX);writer.Write((float)triangle.NormalY);writer.Write((float)triangle.NormalZ);
            foreach(var coordinate in triangle.Coordinates)writer.Write((float)coordinate);writer.Write((ushort)0);
        }
        writer.Flush();token.ThrowIfCancellationRequested();
    }
    public static BinaryStlVerification Verify(Stream stream,CancellationToken token)
    {
        if(stream is null||!stream.CanRead||!stream.CanSeek||stream.Position!=0||stream.Length<84)throw new DomainValidationException("Seekable complete binary STL stream required at position zero.");
        token.ThrowIfCancellationRequested();using var reader=new BinaryReader(stream,Encoding.ASCII,true);
        var header=reader.ReadBytes(80);if(!Encoding.ASCII.GetString(header).StartsWith("JJ-JEWEL-CAD units=mm;",StringComparison.Ordinal))throw new DomainValidationException("Not this explicit-mm writer's STL header; standard STL has no reliable unit field.");
        var count=reader.ReadUInt32();if(count is <1 or >MaximumTriangles||stream.Length!=84L+50L*count)throw new DomainValidationException("STL triangle count/byte length mismatch or budget exceeded.");
        for(var i=0u;i<count;i++)
        {
            token.ThrowIfCancellationRequested();var nx=reader.ReadSingle();var ny=reader.ReadSingle();var nz=reader.ReadSingle();
            var triangle=new ManufacturingTriangle(Enumerable.Range(0,9).Select(_=>(double)reader.ReadSingle()).ToArray());
            if(float.IsNaN(nx)||float.IsInfinity(nx)||float.IsNaN(ny)||float.IsInfinity(ny)||float.IsNaN(nz)||float.IsInfinity(nz)||Math.Abs((double)nx*nx+(double)ny*ny+(double)nz*nz-1)>0.0001||nx*triangle.NormalX+ny*triangle.NormalY+nz*triangle.NormalZ<0.9999)throw new DomainValidationException("Nonfinite/invalid normal or inconsistent triangle orientation.");
            if(reader.ReadUInt16()!=0)throw new DomainValidationException("Unexpected STL attribute data in this writer's output.");
        }
        token.ThrowIfCancellationRequested();return new((int)count,stream.Length,"mm (JJ header convention; STL itself is unitless)","Parsed triangle/byte integrity only. Topology, self-intersection, wall/clearance, printability and castability are separate checks; not certified.");
    }
}
