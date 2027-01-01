namespace HomesteadGlow;

/// <summary>Zero still means the original four-color palette, not all nine.</summary>
public static class LightPalette
{
    public const ushort Original=15, All=511;
    public static readonly string[] Names=["red","yellow","green","blue","warmwhite","coolwhite","purple","orange","turquoise"];
    public static ushort Sanitize(int mask)=>mask>=0&&mask<=All?(ushort)mask:(ushort)0;
    public static ushort Active(ushort mask)=>mask==0?Original:Sanitize(mask);
    public readonly record struct Palette(int Low,int High,int Count);
    private static readonly Palette[] packed=Enumerable.Range(0,All+1).Select(Make).ToArray();
    public static Palette Pack(ushort mask)=>packed[Sanitize(mask)];
    private static Palette Make(int mask)
    {
        int active=mask==0?Original:mask;
        int low=0,high=0,count=0;
        for(int i=0;i<Names.Length;i++){
            if((active&(1<<i))==0)continue;
            if(count<8)low|=i<<(4*count);else high=i;
            count++;
        }
        return new(low,high,count);
    }
    public static int Index(Palette p,int slot)=>slot<8?(p.Low>>(slot*4))&15:p.High&15;
}
