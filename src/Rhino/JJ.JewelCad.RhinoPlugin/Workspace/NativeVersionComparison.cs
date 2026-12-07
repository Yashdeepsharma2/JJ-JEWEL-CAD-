using System.Security.Cryptography;
using System.Globalization;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Revisions;
using Rhino.FileIO;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Read-only saved-archive comparison, NOT snapshot capture, tolerance equivalence or restoration.</summary>
internal static class NativeVersionComparison
{
    internal static string Compare(string previous,string current,CancellationToken token)
    {
        static FileStream Open(string path)
        {
            if(!Path.GetExtension(path).Equals(".3dm",StringComparison.OrdinalIgnoreCase))throw new DomainValidationException("Choose explicit saved3DM files.");
            var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(stream.Length is <32 or >268435456){stream.Dispose();throw new DomainValidationException("Each archive must fit32bytes–256MiB budget.");}return stream;
        }
        static string Hash(FileStream s){s.Position=0;return Convert.ToHexString(SHA256.HashData(s));}
        token.ThrowIfCancellationRequested();
        using var beforeStream=Open(previous);using var afterStream=Open(current);var beforeHash=Hash(beforeStream);var afterHash=Hash(afterStream);
        using var a=File3dm.Read(previous)??throw new DomainValidationException("Previous archive unreadable.");using var b=File3dm.Read(current)??throw new DomainValidationException("Current archive unreadable.");
        if(a.Settings.ModelUnitSystem!=b.Settings.ModelUnitSystem)throw new DomainValidationException("Archive units differ; no implicit coordinate scaling or comparable-dimension claim.");
        var aa=a.Objects.Take(1001).ToArray();var bb=b.Objects.Take(1001).ToArray();if(aa.Length>1000||bb.Length>1000)throw new DomainValidationException("1000objects per archive budget exceeded.");
        if(aa.Any(o=>o.Geometry is null)||bb.Any(o=>o.Geometry is null))throw new DomainValidationException("Object without geometry; comparison incomplete.");
        var ai=aa.ToDictionary(o=>o.Attributes.ObjectId);var bi=bb.ToDictionary(o=>o.Attributes.ObjectId);
        var evidence=new List<VersionObjectEvidence>();var dimensions=new List<string>();
        var keys=new[]{"JJ.JewelCad.Managed","JJ.JewelCad.Category","JJ.JewelCad.DesignId","JJ.JewelCad.ComponentId",SmartComponentHost.Key,"JJ.JewelCad.Finishing.Recipe.v1"};
        var tolerance=Math.Max(a.Settings.ModelAbsoluteTolerance,b.Settings.ModelAbsoluteTolerance);
        if(double.IsNaN(tolerance)||double.IsInfinity(tolerance)||tolerance<=0)throw new DomainValidationException("Positive finite archive absolute tolerance required.");
        foreach(var id in ai.Keys.Intersect(bi.Keys))
        {
            token.ThrowIfCancellationRequested();var old=ai[id];var now=bi[id];
            // Metadata comparison deliberately limited; numeric material indices are not physical/appearance equivalence.
            var metadata=old.Attributes.Name==now.Attributes.Name&&old.Attributes.LayerIndex==now.Attributes.LayerIndex&&old.Attributes.MaterialIndex==now.Attributes.MaterialIndex&&keys.All(k=>old.Attributes.GetUserString(k)==now.Attributes.GetUserString(k));
            evidence.Add(new(id,GeometryBase.GeometryEquals(old.Geometry,now.Geometry),metadata));
            var x=old.Geometry.GetBoundingBox(true);var y=now.Geometry.GetBoundingBox(true);
            if(!x.IsValid||!y.IsValid){dimensions.Add(id+": world AABB unavailable; dimensional delta not evaluated.");continue;}
            var dx=y.Min-x.Min;var dy=y.Max-x.Max;var delta=new[]{Math.Abs(dx.X),Math.Abs(dx.Y),Math.Abs(dx.Z),Math.Abs(dy.X),Math.Abs(dy.Y),Math.Abs(dy.Z)}.Max();
            if(delta>tolerance)dimensions.Add(id+": world-AABB corner maximum axis delta="+delta.ToString("G17",CultureInfo.InvariantCulture)+" > combined absolute tolerance="+tolerance.ToString("G17",CultureInfo.InvariantCulture)+". Envelope/position evidence only, NOT wall/ring/clearance or whole-shape distance.");
        }
        var changes=VersionObjectComparison.Compare(ai.Keys,bi.Keys,evidence,token);
        if(Hash(beforeStream)!=beforeHash||Hash(afterStream)!=afterHash)throw new DomainValidationException("Archive content changed during comparison; discard results.");
        return "Saved-file SHA256 identifiers (not project/version lineage):\nBEFORE "+beforeHash+"\nAFTER "+afterHash+"\nCompared UTC "+DateTimeOffset.UtcNow.ToString("O")+"\nUnits "+a.Settings.ModelUnitSystem+"\nPrevious/current absolute tolerances "+a.Settings.ModelAbsoluteTolerance.ToString("G17",CultureInfo.InvariantCulture)+" / "+b.Settings.ModelAbsoluteTolerance.ToString("G17",CultureInfo.InvariantCulture)+
            "\nMatch method: stable ObjectId only; new GUID replacements appear added+removed, not guessed.\n"+string.Join("\n",changes.GroupBy(c=>c.Change).Select(g=>g.Key+": "+g.Count()))+"\n\n"+string.Join("\n",changes.Select(c=>c.ObjectId+" · "+c.Change))+"\n\nMeasured envelope deltas beyond tolerance:\n"+(dimensions.Count==0?"None observed on matched usable boxes. This is NOT geometric equivalence or complete dimensional validation.":string.Join("\n",dimensions))+
            "\nExact GeometryEquals=false is representation difference; significance within document tolerance is UNRESOLVED, not a proven meaningful design change. Equality does not compare materials/metadata.\nCompared metadata ONLY: name, layer INDEX, material INDEX and named JJ recipe/identity keys. Layer/material table contents, all attributes, appearance, constraints, assemblies, rendering and source validity NOT compared.\nNo geometry added to active Rhino, no file writes, restoration, full snapshots, visual overlays, engineering dimensions or version lineage claimed.";
    }
}
