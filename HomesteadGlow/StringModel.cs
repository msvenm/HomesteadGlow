using System.Numerics;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
namespace HomesteadGlow;

/// <summary>Two world-space supports, with a precise point on each selected face.
/// Local coordinates use 1/256 block units and also cover tall block shapes.</summary>
public readonly record struct StringAnchor(CellPos Host,byte Face,short X,short Y,short Z,uint Signature)
{
    public bool Valid=>Face<=5&&X is >=-64 and <=512&&Y is >=-64 and <=512&&Z is >=-64 and <=512&&Signature!=0&&
        Math.Abs((long)Host.X)<30_000_000&&Math.Abs((long)Host.Z)<30_000_000&&Host.Y>=0&&Host.Y<=4096;
    public Vector3 Local(CellPos root){
        var h=Host.Minus(root);
        return new Vector3(h.X+X/256f,h.Y+Y/256f,h.Z+Z/256f)+StringModel.Normal(Face)*.064f;
    }
}
// Server-resolved bends, not user anchors. Quantized in 1/256 block units
// relative to the stable record origin; no terrain data needed to render/save.
public readonly record struct StringKnot(short X,short Y,short Z){
    public Vector3 Local=>new(X/256f,Y/256f,Z/256f);
    public bool Valid=>Math.Abs((int)X)<=59*256&&Math.Abs((int)Y)<=59*256&&Math.Abs((int)Z)<=59*256;
    public static StringKnot At(Vector3 p)=>new((short)Math.Round(p.X*256),(short)Math.Round(p.Y*256),(short)Math.Round(p.Z*256));
}
public readonly record struct StringWrap(byte Count,StringKnot First,StringKnot Second=default){
    public bool Valid=>Count<=2&&(Count==0?First==default&&Second==default:First.Valid&&(Count==1?Second==default:Second.Valid&&First!=Second));
    public Vector3 At(int i)=>i==0?First.Local:Second.Local;
}
// One decoration, one ordered route. Origin remains stable during edits.
public readonly struct StringSpan : IEquatable<StringSpan>
{
    public const int MaxAnchors=16;
    public const byte Inherit=255;
    private readonly StringAnchor[]? anchors;
    private readonly byte[]? overrides;
    private readonly StringWrap[]? wraps;
    public CellPos Root{get;}
    public StringSpan(StringAnchor a,StringAnchor b):this(a.Host,[a,b]){}
    public StringSpan(CellPos root,IEnumerable<StringAnchor> points,IEnumerable<byte>? sags=null,IEnumerable<StringWrap>? corners=null){
        Root=root;anchors=points.ToArray();overrides=sags?.ToArray()??Enumerable.Repeat(Inherit,Math.Max(0,anchors.Length-1)).ToArray();wraps=corners?.ToArray()??new StringWrap[Math.Max(0,anchors.Length-1)];
    }
    public int Count=>anchors?.Length??0;
    public StringAnchor A=>anchors![0];
    public StringAnchor B=>anchors![^1];
    public StringAnchor At(int i)=>anchors![i];
    public byte Override(int i)=>overrides![i];
    public byte SagAt(int i,byte fallback)=>Override(i)==Inherit?fallback:Override(i);
    public IEnumerable<StringAnchor> Anchors=>Enumerable.Range(0,Count).Select(At);
    public IEnumerable<byte> Overrides=>Enumerable.Range(0,Math.Max(0,Count-1)).Select(Override);
    public StringWrap WrapAt(int i)=>wraps![i];
    public IEnumerable<StringWrap> Wraps=>Enumerable.Range(0,Math.Max(0,Count-1)).Select(WrapAt);
    public Vector3[] LegPoints(int i){
        var w=WrapAt(i);var p=new Vector3[w.Count+2];p[0]=At(i).Local(Root);p[^1]=At(i+1).Local(Root);
        for(int j=0;j<w.Count;j++)p[j+1]=w.At(j);
        return p;
    }
    public float LegLength(int i){
        if(WrapAt(i).Count==0)return Vector3.Distance(At(i).Local(At(i).Host),At(i+1).Local(At(i).Host));
        var points=LegPoints(i);float length=0;for(int j=1;j<points.Length;j++)length+=Vector3.Distance(points[j-1],points[j]);return length;
    }
    public float Length{get{float length=0;for(int i=0;i<Count-1;i++)length+=LegLength(i);return length;}}
    public bool Valid{
        get{
            if(Count<2||Count>MaxAnchors||overrides?.Length!=Count-1||wraps?.Length!=Count-1||Root.Y<0||Root.Y>4096||Math.Abs((long)Root.X)>=30_000_000||Math.Abs((long)Root.Z)>=30_000_000)return false;
            for(int i=0;i<Count;i++){
                var a=At(i);if(!a.Valid)return false;
                var p=a.Local(Root);if(Math.Abs(p.X)>59||Math.Abs(p.Y)>59||Math.Abs(p.Z)>59)return false;
                if(i==Count-1)continue;
                if(!WrapAt(i).Valid||LegLength(i)<(WrapAt(i).Count==0?.5f:.15f)||LegLength(i)>StringModel.MaxLength||Override(i)!=Inherit&&(Override(i)>100||Override(i)%10!=0))return false;
            }
            return Length<=60;
        }
    }
    public StringSpan WithOverrides(IEnumerable<byte> values)=>new(Root,Anchors,values,Wraps);
    public StringSpan WithWrap(int leg,StringWrap value){var w=Wraps.ToArray();w[leg]=value;return new(Root,Anchors,Overrides,w);}
    public StringSpan Append(StringAnchor point)=>new(Root,Anchors.Append(point),Overrides.Append(Inherit),Wraps.Append(default(StringWrap)));
    public StringSpan Edit(int index,byte op,StringAnchor point){
        var a=Anchors.ToList();var s=Overrides.ToList();var w=Wraps.ToList();
        if(index<0||index>=a.Count)throw new ArgumentOutOfRangeException(nameof(index));
        if(op==0){a[index]=point;if(index>0)w[index-1]=default;if(index<w.Count)w[index]=default;}
        else if(op==1&&a.Count<MaxAnchors){
            a.Insert(index+1,point);s.Insert(Math.Min(index,s.Count),index<s.Count?s[index]:Inherit);
            w.Insert(Math.Min(index,w.Count),default);if(index+1<w.Count)w[index+1]=default;
        }else if(op==2&&a.Count>2){
            a.RemoveAt(index);int removed=Math.Min(index,s.Count-1);s.RemoveAt(removed);w.RemoveAt(removed);
            if(index>0&&index<a.Count)w[index-1]=default;
        }else throw new ArgumentException("Invalid route edit");
        return new(Root,a,s,w);
    }
    public bool Equals(StringSpan other)=>Root==other.Root&&Count==other.Count&&Anchors.SequenceEqual(other.Anchors)&&Overrides.SequenceEqual(other.Overrides)&&Wraps.SequenceEqual(other.Wraps);
    public override bool Equals(object? other)=>other is StringSpan s&&Equals(s);
    public override int GetHashCode(){var h=new HashCode();h.Add(Root);foreach(var a in Anchors)h.Add(a);foreach(var s in Overrides)h.Add(s);foreach(var w in Wraps)h.Add(w);return h.ToHashCode();}
    public static bool operator ==(StringSpan a,StringSpan b)=>a.Equals(b);
    public static bool operator !=(StringSpan a,StringSpan b)=>!a.Equals(b);
}

public static class StringModel
{
    public const float MaxLength=32,MaxSag=4;
    private const string Prefix="homesteadglow:span-";
    internal static readonly Vector3[] Normals=[-Vector3.UnitX,Vector3.UnitX,-Vector3.UnitY,Vector3.UnitY,-Vector3.UnitZ,Vector3.UnitZ];
    public static Vector3 Normal(byte face)=>Normals[Math.Min(5,(int)face)];
    public static bool IsString(string group)=>group.StartsWith(Prefix,StringComparison.Ordinal)&&Guid.TryParseExact(group[Prefix.Length..],"N",out _);
    public static string NewGroup()=>Prefix+Guid.NewGuid().ToString("N");
    public static TreeOptions InitialOptions(StringSpan span,byte sag)=>new(Math.Clamp((int)Math.Round(span.Length*3),2,span.Count==2?96:180),TreeZones.Trunk,0,LightSettings.Default,Cable:CableStyle.Flat,CableSag:sag,CableWhenOff:true,Orientation:BulbOrientation.Downward);
    public static float Sag(StringSpan span,byte sag){
        var d=span.B.Local(span.A.Host)-span.A.Local(span.A.Host);
        return Math.Min(MaxSag,new Vector2(d.X,d.Z).Length()*.25f)*sag/100f;
    }
    public static Vector3[] Curve(StringSpan span,byte sag)
    {
        if(!span.Valid||sag>100)return [];
        var points=new List<Vector3>();
        for(int leg=0;leg<span.Count-1;leg++){
            var path=span.LegPoints(leg);
            for(int part=1;part<path.Length;part++){
                var a=path[part-1];var b=path[part];var d=b-a;
                float depth=Math.Min(MaxSag,new Vector2(d.X,d.Z).Length()*.25f)*span.SagAt(leg,sag)/100f;
                float length=path.Length==2?span.LegLength(leg):d.Length();
                if(length<.0001f)continue;
                int segments=depth<.0001f?1:Math.Clamp((int)Math.Ceiling(length*2),8,64);
                for(int i=points.Count==0?0:1;i<=segments;i++){
                    float t=i/(float)segments;
                    points.Add(i==0?a:i==segments?b:Vector3.Lerp(a,b,t)-Vector3.UnitY*(4*t*(1-t)*depth));
                }
            }
        }
        return points.ToArray();
    }
    public static Bulb[] Choose(StringSpan span,TreeOptions options)
    {
        if(!span.Valid||!options.Valid||options.Zones!=TreeZones.Trunk)return [];
        var points=Curve(span,options.CableSag);if(points.Length<2)return [];
        // Equal arc-length spacing, including two short bare tails at the supports.
        var lengths=new float[points.Length];for(int i=1;i<points.Length;i++)lengths[i]=lengths[i-1]+Vector3.Distance(points[i-1],points[i]);
        var bulbs=new Bulb[options.Count];int segment=1;
        for(int i=0;i<bulbs.Length;i++){
            float distance=lengths[^1]*(i+.5f)/bulbs.Length;
            while(segment<lengths.Length-1&&lengths[segment]<distance)segment++;
            var p=Vector3.Lerp(points[segment-1],points[segment],(distance-lengths[segment-1])/Math.Max(.000001f,lengths[segment]-lengths[segment-1]));
            // Quantize the center, not a physical host. The wire passes through
            // this exact center to within 1/510 block along each axis.
            static byte Q(float v)=>(byte)Math.Clamp((int)Math.Round((v-MathF.Floor(v))*255),0,255);
            bulbs[i]=new(Floor(p),TreeZones.Trunk,2,Q(p.X),Q(p.Y),Q(p.Z),(byte)(i&3));
        }
        return bulbs;
    }
    public static CellPos Floor(Vector3 p)=>new((int)MathF.Floor(p.X),(int)MathF.Floor(p.Y),(int)MathF.Floor(p.Z));
    public static CableSpan[] Segments(StringSpan span,byte sag)
    {
        var p=Curve(span,sag);return Enumerable.Range(1,Math.Max(0,p.Length-1)).Select(i=>new CableSpan(p[i-1],p[i])).ToArray();
    }
    // Break the curve into short pieces so exact per-piece box intersection
    // and claim checks remain bounded even across a 32-block diagonal.
    private static IEnumerable<CableSpan> Pieces(StringSpan span,byte sag){
        foreach(var s in Segments(span,sag)){
            int n=Math.Max(1,(int)Math.Ceiling(Vector3.Distance(s.A,s.B)*4));
            for(int i=0;i<n;i++)yield return new(Vector3.Lerp(s.A,s.B,i/(float)n),Vector3.Lerp(s.A,s.B,(i+1)/(float)n));
        }
    }
    private static IEnumerable<CellPos> Cells(CableSpan s,float pad=.026f){
        var a=Floor(Vector3.Min(s.A,s.B)-new Vector3(pad));var b=Floor(Vector3.Max(s.A,s.B)+new Vector3(pad));
        for(int x=a.X;x<=b.X;x++)for(int y=a.Y;y<=b.Y;y++)for(int z=a.Z;z<=b.Z;z++)yield return new(x,y,z);
    }
    public static IEnumerable<CellPos> Hosts(TreeRecord record){
        if(record.Span is not {} span)return record.Bulbs.Select(b=>record.Root.Add(b.Host)).Append(record.Root).Distinct();
        return Pieces(span,record.Options.CableSag).SelectMany(s=>Cells(s)).Select(record.Root.Add).Concat(span.Anchors.Select(a=>a.Host)).Distinct();
    }
    public static IEnumerable<CellPos> SupportsAndPath(StringSpan span,byte sag)=>Pieces(span,sag).SelectMany(s=>Cells(s)).Select(span.Root.Add).Concat(span.Anchors.Select(a=>a.Host)).Distinct();
    // Segment/box slab test. Coordinates are local to the first anchor, so
    // large world coordinates never lose fractional precision.
    public static bool Intersects(CableSpan s,Vector3 lo,Vector3 hi){
        float t0=0,t1=1;var d=s.B-s.A;
        for(int i=0;i<3;i++){
            float a=i==0?s.A.X:i==1?s.A.Y:s.A.Z,v=i==0?d.X:i==1?d.Y:d.Z,l=i==0?lo.X:i==1?lo.Y:lo.Z,h=i==0?hi.X:i==1?hi.Y:hi.Z;
            if(Math.Abs(v)<.000001f){if(a<l||a>h)return false;continue;}
            float t=(l-a)/v,u=(h-a)/v;if(t>u)(t,u)=(u,t);
            t0=Math.Max(t0,t);t1=Math.Min(t1,u);if(t0>t1)return false;
        }
        return true;
    }
    public static uint Signature(Block b){
        if(b.Code==null)return 0;uint h=2166136261;foreach(char ch in b.Code.ToString())h=unchecked((h^ch)*16777619);return h==0?1:h;
    }
    private static Block? Read(IBlockAccessor acc,CellPos p)=>p.Y<0||p.Y>=acc.MapSizeY?null:acc.GetBlockOrNull(p.X,p.Y,p.Z,BlockLayersAccess.Solid);
    public static bool Matches(IBlockAccessor acc,StringAnchor a){
        var b=Read(acc,a.Host);return b is {BlockId:>0}&&Signature(b)==a.Signature;
    }
    public static bool SupportsPresent(IBlockAccessor acc,StringSpan span)=>span.Anchors.All(a=>Matches(acc,a));
    public static bool TryAnchor(IBlockAccessor acc,CellPos host,byte face,short x,short y,short z,out StringAnchor anchor){
        anchor=default;var b=Read(acc,host);
        if(b is not {BlockId:>0}||face>5||x is <-64 or >512||y is <-64 or >512||z is <-64 or >512)return false;
        var hit=new Vector3(x/256f,y/256f,z/256f);float best=.20f;Vector3? chosen=null;
        Cuboidf[] selection;
        try{selection=b.GetSelectionBoxes(acc,host.BlockPos)??[];}catch{return false;}
        foreach(var box in selection){
            var lo=new Vector3(box.X1,box.Y1,box.Z1);var hi=new Vector3(box.X2,box.Y2,box.Z2);
            var p=Vector3.Clamp(hit,lo,hi);
            switch(face){case 0:p.X=lo.X;break;case 1:p.X=hi.X;break;case 2:p.Y=lo.Y;break;case 3:p.Y=hi.Y;break;case 4:p.Z=lo.Z;break;case 5:p.Z=hi.Z;break;}
            float dist=Vector3.Distance(hit,p);
            if(dist<best){best=dist;chosen=p;}
        }
        if(chosen==null)return false;
        static short Q(float v)=>(short)Math.Clamp((int)Math.Round(v*256),short.MinValue,short.MaxValue);
        var a=new StringAnchor(host,face,Q(chosen.Value.X),Q(chosen.Value.Y),Q(chosen.Value.Z),Signature(b));
        if(!a.Valid)return false;anchor=a;return true;
    }
    /// <summary>One bounded check on apply or mesh rebuild. No chunk loads,
    /// terrain mutation, ticking ropes, or physics. Collision uses real boxes.</summary>
    public static bool Clear(IBlockAccessor acc,StringSpan span,byte sag,System.Func<CellPos,bool>? allowed=null)
    {
        if(!span.Valid||sag>100||!SupportsPresent(acc,span))return false;
        var blocks=new Dictionary<CellPos,Cuboidf[]>();
        var permissions=new HashSet<CellPos>();
        bool Allowed(CellPos p)=>allowed==null||!permissions.Add(p)||allowed(p);
        if(!Allowed(span.Root)||span.Anchors.Any(a=>!Allowed(a.Host)))return false;
        foreach(var piece in Pieces(span,sag)){
            foreach(var cell in Cells(piece)){
                if(!Allowed(span.Root.Add(cell)))return false;
                for(int i=0;i<2;i++){
                    var local=cell.Add(0,-i,0);
                    if(!blocks.TryGetValue(local,out var boxes)){
                        var world=span.Root.Add(local);
                        var b=Read(acc,world);
                        // Below-world/unknown chunks are never crossed.
                        if(b==null)return false;
                        // Unsupported custom geometry must never suspend the whole
                        // decoration renderer. Treat just this string as blocked.
                        try{boxes=b.BlockId==0?[]:b.GetCollisionBoxes(acc,world.BlockPos)??[];}catch{return false;}
                        blocks[local]=boxes;
                    }
                    var origin=new Vector3(local.X,local.Y,local.Z);
                    foreach(var box in boxes){
                        var lo=origin+new Vector3(box.X1,box.Y1,box.Z1)-new Vector3(.026f);
                        var hi=origin+new Vector3(box.X2,box.Y2,box.Z2)+new Vector3(.026f);
                        if(Intersects(piece,lo,hi))return false;
                    }
                }
            }
        }
        return true;
    }
}
