using System.Numerics;
using Vintagestory.API.Common;
namespace HomesteadGlow;

/// <summary>Local, deterministic outside-corner routing. Direct cables are
/// always tried first. No pathfinding through chunks or terrain modification.
/// One or two derived bends stay separate from the player's actual anchors.</summary>
public static class StringCornerRouting
{
    public readonly record struct Resolved(StringSpan Span,byte Sag);
    private const float Clearance=.064f;
    private static int Axis(byte face)=>face/2;
    private static float Coord(Vector3 p,int axis)=>axis==0?p.X:axis==1?p.Y:p.Z;
    private static Vector3 Set(Vector3 p,int axis,float value)=>axis==0?p with{X=value}:axis==1?p with{Y=value}:p with{Z=value};
    public static bool CanWrap(StringAnchor a,StringAnchor b){
        if(!a.Valid||!b.Valid||a.Face==b.Face)return false;
        long dx=Math.Abs((long)a.Host.X-b.Host.X),dy=Math.Abs((long)a.Host.Y-b.Host.Y),dz=Math.Abs((long)a.Host.Z-b.Host.Z);
        int aa=Axis(a.Face),bb=Axis(b.Face);
        // Opposite side faces on the same trunk; perpendicular sides of local
        // corners, including offset adjacent blocks and several vertical logs.
        if(aa==bb)return aa!=1&&dx==0&&dz==0&&dy<=8;
        return dx<=1&&dz<=1&&dy<=(aa==1||bb==1?1:8);
    }
    public static bool CanWrapLast(StringSpan span)=>span.Count>=2&&span.Count<=StringSpan.MaxAnchors&&CanWrap(span.At(span.Count-2),span.B);
    private static StringWrap Make(params Vector3[] points){
        if(points.Any(p=>Math.Abs(p.X)>59||Math.Abs(p.Y)>59||Math.Abs(p.Z)>59))return default;
        return new((byte)points.Length,StringKnot.At(points[0]),points.Length==2?StringKnot.At(points[1]):default);
    }
    // Intersect the two exterior face planes. Interpolate the remaining
    // coordinate by distance along the faces (a diagonal spiral on a trunk).
    public static StringWrap Corner(StringAnchor first,StringAnchor second,CellPos root){
        if(!CanWrap(first,second))return default;
        int a=Axis(first.Face),b=Axis(second.Face);if(a==b)return default;
        int free=3-a-b;
        var p=first.Local(root);var q=second.Local(root);
        float len1=Math.Abs(Coord(p,b)-Coord(q,b)),len2=Math.Abs(Coord(p,a)-Coord(q,a));
        float t=len1+len2<.0001f?.5f:len1/(len1+len2);
        var corner=Set(Set(Set(Vector3.Zero,a,Coord(p,a)),b,Coord(q,b)),free,Coord(p,free)+(Coord(q,free)-Coord(p,free))*t);
        return Make(corner);
    }
    private static IEnumerable<StringWrap> Opposite(IBlockAccessor acc,StringAnchor first,StringAnchor second,CellPos root){
        int axis=Axis(first.Face),side=axis==0?2:0;
        float min=float.PositiveInfinity,max=float.NegativeInfinity;
        for(int y=Math.Min(first.Host.Y,second.Host.Y);y<=Math.Max(first.Host.Y,second.Host.Y);y++){
            var host=new CellPos(first.Host.X,y,first.Host.Z);
            var block=acc.GetBlockOrNull(host.X,host.Y,host.Z,BlockLayersAccess.Solid);
            if(block==null)yield break;
            if(block.BlockId==0)continue;
            Vintagestory.API.MathTools.Cuboidf[] boxes;
            try{boxes=block.GetCollisionBoxes(acc,host.BlockPos)??[];}catch{yield break;}
            float offset=side==0?host.X-root.X:host.Z-root.Z;
            foreach(var box in boxes){
                min=Math.Min(min,offset+(side==0?box.X1:box.Z1));
                max=Math.Max(max,offset+(side==0?box.X2:box.Z2));
            }
        }
        if(!float.IsFinite(min)||!float.IsFinite(max))yield break;
        var a=first.Local(root);var b=second.Local(root);
        var candidates=new List<(float length,StringWrap wrap)>();
        foreach(float edge in new[]{min-Clearance,max+Clearance}){
            float d1=Math.Abs(Coord(a,side)-edge),d2=Math.Abs(Coord(a,axis)-Coord(b,axis)),d3=Math.Abs(Coord(b,side)-edge),total=d1+d2+d3;
            if(total<.001f)continue;
            var p=Set(Set(a,side,edge),1,a.Y+(b.Y-a.Y)*d1/total);
            var q=Set(Set(b,side,edge),1,a.Y+(b.Y-a.Y)*(d1+d2)/total);
            var wrap=Make(p,q);if(wrap.Count==2)candidates.Add((total,wrap));
        }
        foreach(var c in candidates.OrderBy(c=>c.length))yield return c.wrap;
    }
    private static IEnumerable<StringWrap> Candidates(IBlockAccessor acc,StringSpan span,int leg){
        var a=span.At(leg);var b=span.At(leg+1);if(!CanWrap(a,b))yield break;
        if(Axis(a.Face)==Axis(b.Face)){
            foreach(var w in Opposite(acc,a,b,span.Root))yield return w;
        }else{
            var w=Corner(a,b,span.Root);if(w.Count>0)yield return w;
        }
    }
    // Placement: preserve every accepted section; only try a bend on the
    // newest section. A clear free-hanging path never gets rerouted.
    public static Resolved? ResolveLast(IBlockAccessor acc,StringSpan span,IEnumerable<byte> sags,System.Func<CellPos,bool>? allowed=null){
        if(span.Count<2||span.Count>StringSpan.MaxAnchors)return null;
        var choices=sags.ToArray();
        foreach(byte sag in choices)if(StringModel.Clear(acc,span,sag,allowed))return new(span,sag);
        int leg=span.Count-2;
        foreach(var wrap in Candidates(acc,span,leg)){
            var candidate=span.WithWrap(leg,wrap);
            // Surface wraps start at the tightest requested sag, preventing
            // an unwanted drape into the block at a top/side junction.
            foreach(byte sag in choices.OrderBy(s=>s))
                if(StringModel.Clear(acc,candidate,sag,allowed))return new(candidate,sag);
        }
        return null;
    }
    // Resolve only the sections invalidated by move/insert/remove. Never
    // straighten a previously accepted wrap just because it is being edited.
    public static StringSpan ResolveEdit(IBlockAccessor acc,StringSpan edited,byte sag,int index,byte op,System.Func<CellPos,bool>? allowed=null){
        if(edited.Count<2||edited.Count>StringSpan.MaxAnchors)return edited;
        int first=op==1?index:index-1, last=op==1?index+1:op==0?index:index-1;
        if(op==2&&(index==0||index==edited.Count))return edited; // removed endpoint, no merged section
        for(int i=Math.Max(0,first);i<=Math.Min(edited.Count-2,last);i++){
            if(edited.WrapAt(i).Count!=0||!CanWrap(edited.At(i),edited.At(i+1)))continue;
            var local=new StringSpan(edited.Root,new[]{edited.At(i),edited.At(i+1)},new[]{edited.Override(i)});
            if(StringModel.Clear(acc,local,sag,allowed))continue;
            foreach(var wrap in Candidates(acc,local,0)){
                var candidate=local.WithWrap(0,wrap);
                if(StringModel.Clear(acc,candidate,sag,allowed)||StringModel.Clear(acc,candidate.WithOverrides(new byte[]{0}),0,allowed)){
                    edited=edited.WithWrap(i,wrap);break;
                }
            }
        }
        return edited;
    }
}
