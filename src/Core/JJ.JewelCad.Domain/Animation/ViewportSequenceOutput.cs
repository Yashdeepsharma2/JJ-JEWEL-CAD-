namespace JJ.JewelCad.Domain.Animation;

/// <summary>PNG viewport frame budget and deterministic naming. Does not claim a renderer/video encoder or write files.</summary>
public sealed class ViewportSequenceOutput
{
    public ViewportSequenceOutput(int width,int height,int frameCount)
    {
        if(width is <64 or >2048||height is <64 or >2048||frameCount is <2 or >600||(long)width*height*frameCount>200_000_000)
            throw new DomainValidationException("Viewport sequence requires 64–2048 px axes, 2–600 frames and at most 200M total pixels.");
        Width=width;Height=height;FrameCount=frameCount;
    }
    public int Width{get;}public int Height{get;}public int FrameCount{get;}
    public string FileBaseName(int frame)
    {
        if(frame<0||frame>=FrameCount)throw new DomainValidationException("Frame outside output sequence.");
        return "frame-"+frame.ToString("D6",System.Globalization.CultureInfo.InvariantCulture);
    }
    public IEnumerable<int> Frames(CancellationToken token)
    {
        for(var frame=0;frame<FrameCount;frame++){token.ThrowIfCancellationRequested();yield return frame;}
    }
}
