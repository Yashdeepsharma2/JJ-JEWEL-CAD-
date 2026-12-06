namespace JJ.JewelCad.Domain;

/// <summary>Original polar-wave annular silhouette extruded along Z. All distances are explicit millimetres.</summary>
public sealed record RadialMotifParameters(int SchemaVersion,double RadiusMm,double BandWidthMm,double ThicknessMm,
    double WaveAmplitudeMm,int Lobes,int Samples,double PhaseDegrees)
{
    public void Validate()
    {
        if(SchemaVersion!=1)throw new DomainValidationException("Unsupported radial-motif schema.");
        if(new[]{RadiusMm,BandWidthMm,ThicknessMm,WaveAmplitudeMm,PhaseDegrees}.Any(v=>double.IsNaN(v)||double.IsInfinity(v)))throw new DomainValidationException("Finite explicit motif dimensions required.");
        if(RadiusMm<3||RadiusMm>40||BandWidthMm<0.5||BandWidthMm>8||ThicknessMm<0.4||ThicknessMm>6||
            WaveAmplitudeMm<0||WaveAmplitudeMm>RadiusMm*0.25||RadiusMm-WaveAmplitudeMm-BandWidthMm<1||
            Lobes<3||Lobes>12||Samples<48||Samples>384||Samples%Lobes!=0||Samples<Lobes*12||Math.Abs(PhaseDegrees)>180)
            throw new DomainValidationException("Motif bounds: radius3–40, band0.5–8, thickness0.4–6 mm; amplitude0–25% radius; inner radius>=1 mm; lobes3–12; samples48–384, divisible by lobes and >=12/lobe; phase±180 degrees.");
    }
}

/// <summary>No scripts, Booleans or inferred dimensions. Produces a faceted solid motif, not a finished pendant/setting.</summary>
public static class RadialMotifDesign
{
    public static SettingMesh Generate(RadialMotifParameters p)
    {
        p.Validate();var n=p.Samples;var vertices=new List<SettingMesh.Vertex>(4*n);var triangles=new List<int>(24*n);
        for(var ring=0;ring<4;ring++)for(var i=0;i<n;i++)
        {
            var angle=2*Math.PI*i/n;var radius=p.RadiusMm+p.WaveAmplitudeMm*Math.Cos(p.Lobes*angle+p.PhaseDegrees*Math.PI/180);
            if(ring%2==1)radius-=p.BandWidthMm;
            vertices.Add(new(radius*Math.Cos(angle),radius*Math.Sin(angle),ring>=2?p.ThicknessMm:0));
        }
        void Quad(int a,int b,int c,int d){triangles.AddRange(new[]{a,b,c,a,c,d});}
        for(var i=0;i<n;i++)
        {
            var j=(i+1)%n;
            Quad(i,j,2*n+j,2*n+i); // outside, radial outward
            Quad(n+j,n+i,3*n+i,3*n+j); // inside, toward aperture
            Quad(2*n+i,2*n+j,3*n+j,3*n+i); // top +Z
            Quad(j,i,n+i,n+j); // bottom -Z
        }
        var mesh=new SettingMesh(vertices,triangles);
        if(!mesh.HasNoDegenerateTriangles()||!mesh.IsClosedManifold()||mesh.SignedVolumeCubicMillimeters()<=0)
            throw new DomainValidationException("Generated motif failed closed/manifold/positive-winding checks.");
        return mesh;
    }
    /// <summary>Caller chooses the field and all values; never interprets a style label as geometric authority.</summary>
    public static IReadOnlyList<RadialMotifParameters> VaryAmplitude(RadialMotifParameters baseline,IReadOnlyList<double> explicitAmplitudes)
    {
        baseline.Validate();
        if(explicitAmplitudes is null||explicitAmplitudes.Count is <2 or >4||explicitAmplitudes.Distinct().Count()!=explicitAmplitudes.Count)
            throw new DomainValidationException("Choose2–4 distinct explicit amplitudes; all other constraints stay fixed.");
        return explicitAmplitudes.Select(a=>{var p=baseline with{WaveAmplitudeMm=a};p.Validate();return p;}).ToArray();
    }
}
