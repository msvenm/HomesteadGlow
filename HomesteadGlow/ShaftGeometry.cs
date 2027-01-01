namespace HomesteadGlow;

/// <summary>One screen-aligned, depth-tested shaft sprite per sampled bulb.
/// </summary>
public static class ShaftGeometry
{
    // 256 bulbs maximum, 4 palette-slot IDs each; four corner indices.
    public const int Stride=1024, MaximumPerDecoration=128, MaximumAll=512;
    public static int[] Select(bool[] visible)
    {
        var indices=Enumerable.Range(0,visible.Length).Where(i=>visible[i]).ToArray();
        if(indices.Length<=MaximumPerDecoration)return indices;
        return Enumerable.Range(0,MaximumPerDecoration).Select(i=>indices[i*(indices.Length-1)/(MaximumPerDecoration-1)]).ToArray();
    }
    public static int Encode(int bulbIndex,int slot,int corner)=>corner*Stride+bulbIndex*4+slot;
    public static float Radius(byte length)=>.12f+.58f*length/100f;
}
