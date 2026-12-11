using System.Buffers.Binary;
using System.Text.Json;
using JJ.JewelCad.Domain;
namespace JJ.JewelCad.AI;

public enum JewelleryReferenceView { Unspecified, Front, Side, Top, Additional }
/// <summary>Only locally decoded/re-encoded PNGs should reach this boundary. Never a remote URL/path.</summary>
public sealed class JewelleryVisionReference
{
    private readonly byte[] _png;
    public JewelleryVisionReference(string id,JewelleryReferenceView view,byte[] normalizedPng)
    {
        if(string.IsNullOrWhiteSpace(id)||id.Length>40||id.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-')||!Enum.IsDefined(view))throw new ArgumentException("Invalid local view identity.");
        if(normalizedPng is null||normalizedPng.Length<33||normalizedPng.Length>2*1024*1024||
            !normalizedPng.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||
            BinaryPrimitives.ReadUInt32BigEndian(normalizedPng.AsSpan(8,4))!=13||
            !normalizedPng.AsSpan(12,4).SequenceEqual("IHDR"u8))throw new ArgumentException("Expected bounded normalized PNG; arbitrary attachments are refused.");
        Width=checked((int)BinaryPrimitives.ReadUInt32BigEndian(normalizedPng.AsSpan(16,4)));
        Height=checked((int)BinaryPrimitives.ReadUInt32BigEndian(normalizedPng.AsSpan(20,4)));
        if(Width<1||Height<1||Width>4096||Height>4096||(long)Width*Height>8_000_000)throw new ArgumentException("Image exceeds4096 pixels/side or8 million pixels.");
        JewelleryImageHeader.Inspect(normalizedPng,".png"); // Full bounded PNG framing/CRC gate, not only extension/magic.
        _png=(byte[])normalizedPng.Clone();Id=id;View=view;
    }
    public string Id{get;}public JewelleryReferenceView View{get;}public int Width{get;}public int Height{get;}
    public string ContentSha256 => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(_png));
    public int ByteCount=>_png.Length;
    public string DataUrl=>"data:image/png;base64,"+Convert.ToBase64String(_png);
}

public sealed record JewelleryVisionAnalysis(int SchemaVersion,string[] VisibleFeatures,string[] EstimatedFeatures,
    string[] HiddenOrUnknown,string[] Questions,string[] UnsupportedFeatures,NativeToolProposal Proposal)
{
    public IReadOnlyList<JJ.JewelCad.Domain.Briefs.ReferenceRequirement> Findings { get; init; } = Array.Empty<JJ.JewelCad.Domain.Briefs.ReferenceRequirement>();
}
/// <summary>Strict data-only response. Every CAD candidate remains an unapproved approximate interpretation.</summary>
public static class JewelleryVisionJson
{
    public static JewelleryVisionAnalysis Parse(string text, IReadOnlyCollection<string>? suppliedReferenceIds = null)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>48000)throw new JsonException("Bounded vision response required.");
        using var doc=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=14});
        var root=doc.RootElement;var keys=new HashSet<string>(StringComparer.Ordinal);
        if(root.ValueKind!=JsonValueKind.Object)throw new JsonException("Vision object required.");
        if(!root.TryGetProperty("schemaVersion",out var version)||!version.TryGetInt32(out var schema)||schema is not 1 and not 2)throw new JsonException("Supported vision schema required.");
        var expected=new[]{"schemaVersion","visibleFeatures","estimatedFeatures","hiddenOrUnknown","questions","unsupportedFeatures","proposal"};
        if(schema==2)expected=expected.Append("findings").ToArray();
        foreach(var p in root.EnumerateObject())if(!keys.Add(p.Name)||!expected.Contains(p.Name))throw new JsonException("Duplicate/unknown vision field.");
        if(keys.Count!=expected.Length)throw new JsonException("Every field of selected vision schema is required.");
        string[] Notes(string name)
        {
            var node=root.GetProperty(name);if(node.ValueKind!=JsonValueKind.Array||node.GetArrayLength()>24)throw new JsonException("Bounded vision notes required.");
            return node.EnumerateArray().Select(n=>n.ValueKind==JsonValueKind.String?n.GetString():null).Select(n=>!string.IsNullOrWhiteSpace(n)&&n.Length<=500?n:throw new JsonException("Invalid vision note.")).ToArray();
        }
        var proposal=NativeToolProposal.Parse(root.GetProperty("proposal").GetRawText());
        // Provider text cannot grant dimensional certainty. The native UI requires a separate correction/review step.
        var assumptions=proposal.Assumptions.Concat(new[]{"Image reconstruction is approximate. All image-derived dimensions are unverified estimates, never exact manufacturing measurements."}).Distinct().ToArray();
        if(assumptions.Length>40)throw new JsonException("Too many image assumptions.");
        proposal=NativeToolProposal.Parse(NativeToolProposal.Serialize(proposal with{Assumptions=assumptions}));
        var findings = schema == 2 ? JewelleryReferenceFindingsJson.Parse(root.GetProperty("findings"), suppliedReferenceIds ?? throw new JsonException("Exact supplied image identities required for structured findings.")) : Array.Empty<JJ.JewelCad.Domain.Briefs.ReferenceRequirement>();
        return new(schema,Notes("visibleFeatures"),Notes("estimatedFeatures"),Notes("hiddenOrUnknown"),Notes("questions"),Notes("unsupportedFeatures"),proposal) { Findings = findings };
    }
    public static object[] BuildContent(string prompt,IReadOnlyList<JewelleryVisionReference> images)
    {
        ValidateReferences(images);
        if(string.IsNullOrWhiteSpace(prompt)||prompt.Length>16000)throw new ArgumentException("Bounded prompt required.");
        var parts=new List<object>{new {type="text",text=prompt}};
        foreach(var image in images)
        {
            parts.Add(new {type="text",text="Local view "+image.Id+": "+image.View+". Pixels are not millimetres."});
            parts.Add(new {type="image_url",image_url=new {url=image.DataUrl}});
        }
        return parts.ToArray();
    }
    public static void ValidateReferences(IReadOnlyList<JewelleryVisionReference> images)
    {
        if(images is null||images.Count is <1 or >3||images.Any(i=>i is null)||images.Sum(i=>(long)i.ByteCount)>4*1024*1024||images.Select(i=>i.Id).Distinct().Count()!=images.Count)
            throw new ArgumentException("Supply1–3 distinct decoded PNG views, up to4MB total.");
    }
}

/// <summary>Header gate before native decoding. Decode/re-encode is still mandatory; this is not a full image decoder.</summary>
public static class JewelleryImageHeader
{
    public static (int Width,int Height) Inspect(byte[] bytes,string extension)
    {
        if(bytes is null||bytes.Length<24||bytes.Length>2*1024*1024)throw new ArgumentException("Image must be at most2MB.");
        int w=0,h=0;
        if(extension.Equals(".png",StringComparison.OrdinalIgnoreCase))
        {
            if(!bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||!bytes.AsSpan(12,4).SequenceEqual("IHDR"u8))throw new ArgumentException("PNG signature mismatch.");
            w=checked((int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16,4)));h=checked((int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20,4)));
            var offset=8;var chunks=0;var idat=false;var ended=false;
            while(offset+12<=bytes.Length)
            {
                if(++chunks>1024)throw new ArgumentException("PNG chunk budget exceeded.");
                var length=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset,4));
                if(length>bytes.Length-offset-12)throw new ArgumentException("Truncated PNG chunk.");
                var count=(int)length;var kind=System.Text.Encoding.ASCII.GetString(bytes,offset+4,4);
                if(chunks==1&&(kind!="IHDR"||count!=13)||chunks>1&&kind=="IHDR")throw new ArgumentException("Invalid/duplicate PNG header.");
                uint crc=0xffffffff;
                for(var k=offset+4;k<offset+8+count;k++){crc^=bytes[k];for(var bit=0;bit<8;bit++)crc=(crc&1)!=0?0xedb88320^(crc>>1):crc>>1;}
                if((crc^0xffffffff)!=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset+8+count,4)))throw new ArgumentException("PNG checksum failed.");
                if(kind=="IDAT")idat=true;
                if(kind=="acTL")throw new ArgumentException("Animated PNG is unsupported.");
                offset+=12+count;
                if(kind=="IEND"){if(count!=0||offset!=bytes.Length)throw new ArgumentException("Trailing/invalid PNG payload.");ended=true;break;}
            }
            if(!ended||!idat)throw new ArgumentException("Incomplete PNG image.");
        }
        else if(extension.Equals(".jpg",StringComparison.OrdinalIgnoreCase)||extension.Equals(".jpeg",StringComparison.OrdinalIgnoreCase))
        {
            if(bytes[0]!=255||bytes[1]!=216)throw new ArgumentException("JPEG signature mismatch.");
            var i=2;
            while(i+3<bytes.Length)
            {
                if(bytes[i++]!=255)throw new ArgumentException("Invalid JPEG marker.");
                while(i<bytes.Length&&bytes[i]==255)i++;
                if(i>=bytes.Length)break;var marker=bytes[i++];if(marker==0xda||marker==0xd9)break;
                if(marker==0x01||marker>=0xd0&&marker<=0xd8)continue;
                if(i+1>=bytes.Length)break;var length=(bytes[i]<<8)|bytes[i+1];
                if(length<2||i+length>bytes.Length)throw new ArgumentException("Truncated JPEG segment.");
                if(marker is 0xc0 or 0xc1 or 0xc2)
                {if(length<8)throw new ArgumentException("Invalid JPEG frame.");h=(bytes[i+3]<<8)|bytes[i+4];w=(bytes[i+5]<<8)|bytes[i+6];break;}
                i+=length;
            }
        }
        else throw new ArgumentException("Only PNG/JPEG are supported here. WebP decoding is not enabled.");
        if(w<1||h<1||w>4096||h>4096||(long)w*h>8_000_000)throw new ArgumentException("Missing/oversized dimensions; maximum4096 pixels/side and8MP.");
        return(w,h);
    }
}
