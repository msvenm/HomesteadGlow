namespace HomesteadGlow;
public static class AnimationCoordinates
{
    // Geometry is immutable during playback. Precompute only when an editor
    // switches spatial axis or changes the actual position layout.
    public static float[] Build(TreeRecord record)
    {
        int n=record.Bulbs.Length;
        var result=new float[n];
        if(n==0)return result;
        var axis=record.Options.Lights.Axis;
        if(axis==AnimationAxis.Sequence){for(int i=0;i<n;i++)result[i]=(float)i/n;return result;}
        bool tall=FrameBlocks.TallCoordinates(record.Group);
        int Coord(Bulb b)=>axis switch{
            AnimationAxis.Height=>b.Host.Y*255+b.Y*(tall?2:1)-(b.Drop*255+8)/16,
            AnimationAxis.EastWest=>b.Host.X*255+b.X,
            _=>b.Host.Z*255+b.Z
        };
        int min=record.Bulbs.Min(Coord),max=record.Bulbs.Max(Coord);
        if(min==max)return result;
        for(int i=0;i<n;i++)result[i]=(Coord(record.Bulbs[i])-min)/(float)(max-min);
        return result;
    }
}
