using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Export;
namespace JJ.JewelCad.Application.Cad;

/// <summary>New-file-only publication; caller must obtain approval and validate the live source before publication.</summary>
public static class VerifiedStlExport
{
    public static BinaryStlVerification Export(string path,IReadOnlyList<ManufacturingTriangle> triangles,Action validateSource,CancellationToken token)
    {
        if(validateSource is null)throw new ArgumentNullException(nameof(validateSource));
        path=Path.GetFullPath(path);
        if(!string.Equals(Path.GetExtension(path),".stl",StringComparison.OrdinalIgnoreCase)||File.Exists(path))throw new DomainValidationException("Choose a NEW .stl file; overwrite is forbidden.");
        var folder=Path.GetDirectoryName(path)!;
        if(!Directory.Exists(folder))throw new DomainValidationException("Output directory must already exist.");
        var temporary=Path.Combine(folder,".jj-stl-"+Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            token.ThrowIfCancellationRequested();validateSource();
            BinaryStlVerification verification;
            using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            {BinaryStlCodec.Write(stream,triangles,token);stream.Flush(true);stream.Position=0;verification=BinaryStlCodec.Verify(stream,token);}
            token.ThrowIfCancellationRequested();validateSource();token.ThrowIfCancellationRequested();
            File.Move(temporary,path); // no overwrite, same filesystem
            return verification;
        }
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
}
