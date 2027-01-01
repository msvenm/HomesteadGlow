using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
namespace HomesteadGlow;

// No tick listeners, raycasts of the terrain, or new world blocks. Selection
// uses the stored geometry, only on an explicit click or locator request.
public sealed record DecorationChoice(TreeRecord Record,CellPos Host);
public static class DecorationSelection
{
    public const int Reach=7,MaxChoices=64;
    public static bool IsLight(AssetLocation? code)=>code!=null&&
        (code.Equals(LightInventory.Code)||code.Equals(LightInventory.RoofCode)||code.Equals(LightInventory.FrameCode)||
         code.Equals(LightInventory.FenceCode)||code.Equals(LightInventory.CeilingCode)||code.Equals(LightInventory.HangingCode)||code.Equals(LightInventory.StringCode));
    public static bool HoldsFor(AssetLocation? code,string group)=>code!=null&&code.Equals(LightInventory.CodeFor(group));
    public static bool ContainsHost(TreeRecord record,CellPos host)=>record.Span!=null?StringModel.Hosts(record).Contains(host):record.Root==host||record.Bulbs.Any(b=>record.Root.Add(b.Host)==host);
    public static byte NearestEdge(double x,double z){
        x=Math.Clamp(x,0,1);z=Math.Clamp(z,0,1);
        return new[]{(D:x,F:(byte)0),(D:1-x,F:(byte)1),(D:z,F:(byte)4),(D:1-z,F:(byte)5)}.OrderBy(v=>v.D).First().F;
    }
    public static string PlacementGroup(IBlockAccessor acc,CellPos hit,byte face,AssetLocation? held){
        if(!IsLight(held)||LightInventory.StringCode.Equals(held))return "";
        var b=SurfaceBlocks.Read(acc,hit);
        if(held!.Equals(LightInventory.HangingCode))return SurfaceBlocks.Candidate(b)&&(face is 0 or 1 or 4 or 5)?SurfaceBlocks.Hanging(face):"";
        if(held.Equals(LightInventory.CeilingCode))return face==2&&SurfaceBlocks.Candidate(b)?SurfaceBlocks.Ceiling:"";
        if(held.Equals(LightInventory.RoofCode))return RoofBlocks.IsRoof(b)&&face!=2?RoofBlocks.Group:"";
        if(held.Equals(LightInventory.FrameCode)||held.Equals(LightInventory.FenceCode)){
            string group=FrameBlocks.KindAt(acc,hit);return group!=""&&HoldsFor(held,group)?group:"";
        }
        var tree=TreeBlocks.Group(b,out var kind,out _);
        return kind==TreeKind.None?"":tree;
    }
    public static bool FaceMatches(TreeRecord record,CellPos host,byte face,double x,double z){
        if(record.Group==SurfaceBlocks.Ceiling)return face==2;
        if(SurfaceBlocks.IsHanging(record.Group))return SurfaceBlocks.Face(record.Group)==(face is 2 or 3?NearestEdge(x,z):face);
        if(record.Group==RoofBlocks.Group)return face!=2;
        // A tree or opening can be edited from any side of an occupied host.
        return true;
    }
    private static readonly (float X,float Y,float Z)[] Normals=[(-1,0,0),(1,0,0),(0,-1,0),(0,1,0),(0,0,-1),(0,0,1)];
    // The renderer and picker share identical geometry, including the drop
    // and offset of a hanging strand, so visual and interaction positions agree.
    public static (float X,float Y,float Z) LocalCenter(TreeRecord r,Bulb b){
        if(r.Span!=null)return (b.Host.X+b.X/255f,b.Host.Y+b.Y/255f,b.Host.Z+b.Z/255f);
        if(SurfaceBlocks.IsHanging(r.Group))return (b.Host.X+b.X/255f+SurfaceBlocks.XOffset(b.Face),b.Host.Y+b.Y/255f-b.Drop/16f,b.Host.Z+b.Z/255f+SurfaceBlocks.ZOffset(b.Face));
        var n=Normals[b.Face];float horizontal=FrameBlocks.IsFrame(r.Group)?.045f:.026f,vertical=FrameBlocks.TallCoordinates(r.Group)?.071f:.026f;
        return (b.Host.X+b.X/255f+n.X*horizontal,b.Host.Y+b.Y/(FrameBlocks.TallCoordinates(r.Group)?127.5f:255f)+n.Y*vertical,b.Host.Z+b.Z/255f+n.Z*horizontal);
    }
    // A generous small crosshair tolerance, with terrain hit distance as
    // the occlusion limit. The actual selection is validated by the server.
    public static DecorationChoice? Aim(IEnumerable<TreeRecord> records,Vec3d eye,Vec3d direction,double maxDistance,System.Func<TreeRecord,CellPos,bool> eligible){
        double len=Math.Sqrt(direction.X*direction.X+direction.Y*direction.Y+direction.Z*direction.Z);
        if(!double.IsFinite(len)||len<.0001||!double.IsFinite(maxDistance)||maxDistance<=0)return null;
        double dx=direction.X/len,dy=direction.Y/len,dz=direction.Z/len;
        maxDistance=Math.Min(Reach,maxDistance);
        DecorationChoice? chosen=null;double best=double.PositiveInfinity;
        foreach(var r in records){
            if(r.Span is {} span&&r.Options.EffectiveCable(r.Group)!=CableStyle.Off){
                foreach(var s in StringModel.Segments(span,r.Options.CableSag)){
                    double ax=r.Root.X+(double)s.A.X-eye.X,ay=r.Root.Y+(double)s.A.Y-eye.Y,az=r.Root.Z+(double)s.A.Z-eye.Z;
                    double vx=s.B.X-s.A.X,vy=s.B.Y-s.A.Y,vz=s.B.Z-s.A.Z;
                    double vv=vx*vx+vy*vy+vz*vz;if(vv<1e-8)continue;
                    double av=ax*vx+ay*vy+az*vz,ad=ax*dx+ay*dy+az*dz,dv=dx*vx+dy*vy+dz*vz;
                    double denom=vv-dv*dv;
                    double u=denom>1e-8?Math.Clamp((ad*dv-av)/denom,0,1):Math.Clamp(-av/vv,0,1);
                    double t=Math.Clamp(ad+u*dv,0,maxDistance);
                    u=Math.Clamp((t*dv-av)/vv,0,1);t=Math.Clamp(ad+u*dv,0,maxDistance);
                    double ex=ax+u*vx-t*dx,ey=ay+u*vy-t*dy,ez=az+u*vz-t*dz;
                    double perp=ex*ex+ey*ey+ez*ez,score=t+perp*2;
                    if(perp>.13*.13||score>=best)continue;
                    var host=r.Root.Add(StringModel.Floor(System.Numerics.Vector3.Lerp(s.A,s.B,(float)u)));
                    if(!eligible(r,host))continue;
                    best=score;chosen=new(r,host);
                }
            }
            foreach(var b in r.Bulbs){
                var local=LocalCenter(r,b);
                double x=r.Root.X+local.X-eye.X,y=r.Root.Y+local.Y-eye.Y,z=r.Root.Z+local.Z-eye.Z;
                // For hanging strands, include the vertical cord/space above
                // the bulb too, even if the player disabled visible cables.
                double drop=SurfaceBlocks.IsHanging(r.Group)?b.Drop/16d:0;
                double t=x*dx+y*dy+z*dz;
                if(drop>0){
                    double denom=1-dy*dy;
                    if(denom>1e-6){
                        double up=Math.Clamp((dy*t-y)/denom,0,drop);
                        y+=up;t+=up*dy;
                    }
                }
                if(t<0||t>maxDistance)continue;
                double perp=(x-t*dx)*(x-t*dx)+(y-t*dy)*(y-t*dy)+(z-t*dz)*(z-t*dz);
                double tolerance=Math.Max(.13,.035*r.Options.Lights.Size/100d+.09);
                if(perp>tolerance*tolerance)continue;
                double distance=t+perp*2;
                if(distance>=best)continue;
                var host=r.Root.Add(b.Host);
                if(!eligible(r,host))continue;
                best=distance;chosen=new(r,host);
            }
        }
        return chosen;
    }
    // Explicit, bounded spatial-index query: never scans world blocks, nor
    // relies on a record's distant root being inside the player's reach.
    public static DecorationChoice[] Nearby(TreeRegistry registry,CellPos center,System.Func<CellPos,bool> inReach,System.Func<TreeRecord,CellPos,bool> allowed){
        var nearest=new Dictionary<DecorationKey,DecorationChoice>();
        int d=Reach+1;
        for(int x=-d;x<=d;x++)for(int y=-d;y<=d;y++)for(int z=-d;z<=d;z++){
            var p=center.Add(x,y,z);
            if(!inReach(p))continue;
            foreach(var r in registry.AtHost(p)){
                if(nearest.TryGetValue(r.Key,out var old)&&old.Host.Dist2(center)<=p.Dist2(center))continue;
                if(allowed(r,p))nearest[r.Key]=new(r,p);
            }
        }
        return nearest.Values.OrderBy(c=>c.Host.Dist2(center)).ThenBy(c=>c.Record.Group,StringComparer.Ordinal).ThenBy(c=>c.Record.Root.X).ThenBy(c=>c.Record.Root.Y).ThenBy(c=>c.Record.Root.Z).Take(MaxChoices).ToArray();
    }
}
