using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
namespace HomesteadGlow;

// Roofs share the existing renderer and spatial registry, but use their own
// item, distribution modes and host geometry. No block replacement.
public enum RoofPattern:byte { Random=1, RowsEW=2, RowsNS=3, SingleEW=4, SingleNS=5, Edges=6, Ridge=7 }
public readonly record struct RoofPoint(byte X,byte Y,byte Z);
public static class RoofBlocks
{
    public const string Group="homesteadglow:roof";
    public static bool IsRoof(Block? block)
    {
        if(block?.Code==null||block.BlockId==0)return false;
        string path=block.Code.Path;
        // Dynamically positioned support beams do not share the owning block's
        // static shape. Do not pretend that their item shape is world geometry.
        if(path.StartsWith("beam-",StringComparison.Ordinal)||block.GetType().Name.Contains("SupportBeam"))return false;
        var hint=LegacyMigration.Attribute(block.Attributes,"Roof");
        if(hint?.Exists==true)return hint.AsBool(false);
        var shape=block.Shape?.Base?.Path??"";
        return path.StartsWith("slantedroofing",StringComparison.Ordinal)||path.StartsWith("shingleblock",StringComparison.Ordinal)||
               path.Split('-','_').Any(s=>s is "roof" or "roofing" or "rooftile" or "rooftiles")||
               shape.Contains("/roofing/")||shape.Contains("/roof/")||shape.Contains("/roofs/");
    }
    public static bool Ridge(Block block)=>block.Code.Path.Contains("ridge")||block.Code.Path.Contains("roofingtip");
    public static uint Signature(Block block)
    {
        // Ignore the game's transient snow-cover state; material and facing
        // changes invalidate the old host geometry.
        var code=block.Code.ToString();
        if(code.EndsWith("-free"))code=code[..^5];else if(code.EndsWith("-snow"))code=code[..^5];
        uint h=2166136261;
        foreach(char ch in code)h=unchecked((h^ch)*16777619);
        return h==0?1:h;
    }
}
/// <summary>Samples the upper envelope of the resolved static roof model.
/// Uses the game's element transformation matrices, including child transforms,
/// and the block's composite rotation. Does not read or modify chunk meshes.</summary>
public sealed class RoofGeometry(ICoreAPI api)
{
    public static readonly byte[] Grid=[26,77,128,179,230];
    private readonly Dictionary<string,RoofPoint[]> profiles=new();
    private readonly record struct P(double X,double Y,double Z);
    private readonly record struct Tri(P A,P B,P C);
    private static readonly int[] Faces=[0,1,3,2,4,6,7,5,0,4,5,1,2,3,7,6,0,2,6,4,1,5,7,3];
    public RoofPoint[] Profile(Block block,IBlockAccessor acc,CellPos pos,bool underside=false)
    {
        var shape=block.Shape;
        string key=shape?.Base==null?"block:"+block.Code:$"{shape.Base}|{shape.rotateX}|{shape.rotateY}|{shape.rotateZ}|{shape.offsetX}|{shape.offsetY}|{shape.offsetZ}|{shape.Scale}|{shape.QuantityElements}|{string.Join(",",shape.SelectiveElements??[])}|{string.Join(",",shape.IgnoreElements??[])}";
        if(underside)key="underside:"+key;
        if(profiles.TryGetValue(key,out var found))return found;
        var points=new List<RoofPoint>(25);
        var triangles=new List<Tri>();
        try{
            if(shape?.Base!=null){
                var path=shape.Base.Clone().WithPathPrefixOnce("shapes/").WithPathAppendixOnce(".json");
                var asset=api.Assets.TryGet(path);
                if(asset!=null){
                    var model=asset.ToObject<Shape>();
                    var transform=Mat4f.Create();
                    Mat4f.Translate(transform,transform,.5f+shape.offsetX,.5f+shape.offsetY,.5f+shape.offsetZ);
                    Mat4f.RotateX(transform,transform,shape.rotateX*MathF.PI/180);
                    Mat4f.RotateY(transform,transform,shape.rotateY*MathF.PI/180);
                    Mat4f.RotateZ(transform,transform,shape.rotateZ*MathF.PI/180);
                    float scale=shape.Scale>0?shape.Scale:1;
                    // Composite scale is about the block center.
                    Mat4f.Translate(transform,transform,-.5f,-.5f,-.5f);
                    foreach(var element in model.Elements??[])Add(element,transform,0);
                    if(scale!=1){
                        for(int i=0;i<triangles.Count;i++){var t=triangles[i];P S(P p)=>new(.5+(p.X-.5)*scale,.5+(p.Y-.5)*scale,.5+(p.Z-.5)*scale);triangles[i]=new(S(t.A),S(t.B),S(t.C));}
                    }
                    void Add(ShapeElement e,float[] parent,int depth)
                    {
                        if(depth>32||triangles.Count>=8192||e.From==null||e.To==null)return;
                        if(shape.IgnoreElements?.Contains(e.Name)==true)return;
                        var local=e.GetLocalTransformMatrix(0,Mat4f.Create(),null!);
                        var matrix=Mat4f.Multiply(Mat4f.Create(),parent,local);
                        double dx=(e.To[0]-e.From[0])/16,dy=(e.To[1]-e.From[1])/16,dz=(e.To[2]-e.From[2])/16;
                        if(dx>0&&dy>0&&dz>0&&(shape.SelectiveElements==null||shape.SelectiveElements.Length==0||shape.SelectiveElements.Contains(e.Name))){
                            var vertices=new P[8];
                            for(int i=0;i<8;i++){var v=Mat4f.MulWithVec4(matrix,(float)((i&1)==0?0:dx),(float)((i&2)==0?0:dy),(float)((i&4)==0?0:dz),1);vertices[i]=new(v[0],v[1],v[2]);}
                            for(int i=0;i<Faces.Length;i+=4){var a=vertices[Faces[i]];var b=vertices[Faces[i+1]];var c=vertices[Faces[i+2]];var d=vertices[Faces[i+3]];triangles.Add(new(a,b,c));triangles.Add(new(a,c,d));}
                        }
                        foreach(var child in e.Children??[])Add(child,matrix,depth+1);
                    }
                }
            }
        }catch(Exception e){api.Logger.Warning("[HomesteadGlow] Roof shape sampling fallback for {0}: {1}",block.Code,e.Message);triangles.Clear();}
        var boxes=triangles.Count==0?block.GetSelectionBoxes(acc,pos.BlockPos):null;
        foreach(byte x in Grid)foreach(byte z in Grid){
            double fx=x/255d,fz=z/255d;
            double y=underside?double.PositiveInfinity:double.NegativeInfinity;
            foreach(var t in triangles){
                double denominator=(t.B.Z-t.C.Z)*(t.A.X-t.C.X)+(t.C.X-t.B.X)*(t.A.Z-t.C.Z);
                if(Math.Abs(denominator)<1e-8)continue;
                double u=((t.B.Z-t.C.Z)*(fx-t.C.X)+(t.C.X-t.B.X)*(fz-t.C.Z))/denominator;
                double v=((t.C.Z-t.A.Z)*(fx-t.C.X)+(t.A.X-t.C.X)*(fz-t.C.Z))/denominator;
                double w=1-u-v;
                if(u>=-1e-5&&v>=-1e-5&&w>=-1e-5)y=underside?Math.Min(y,u*t.A.Y+v*t.B.Y+w*t.C.Y):Math.Max(y,u*t.A.Y+v*t.B.Y+w*t.C.Y);
            }
            if(boxes!=null)foreach(var b in boxes)
                if(fx>=b.X1&&fx<=b.X2&&fz>=b.Z1&&fz<=b.Z2)y=underside?Math.Min(y,b.Y1):Math.Max(y,b.Y2);
            if(y>=0&&y<(underside?1.001:1.98))points.Add(new(x,(byte)Math.Clamp((int)Math.Round(y*(underside?255:127.5)),0,255),z));
        }
        // Cache only static model profiles. Collision fallback can depend on position.
        var result=points.ToArray();
        if(triangles.Count>0&&profiles.Count<2048)profiles[key]=result;
        return result;
    }
}
public sealed class RoofDiscovery
{
    public const int MaxBlocks=256,MaxSites=MaxBlocks*25,MaxSpan=64;
    public TreeLayout? Result{get;private set;}
    public string Error{get;private set;}="No supported roof found.";
    public IEnumerable<int> Scan(CellPos hit,System.Func<CellPos,Block?> read,System.Func<CellPos,bool> allowed,System.Func<Block,CellPos,RoofPoint[]> profile,IEnumerable<CellPos> existingRoots)
    {
        var first=read(hit);if(!RoofBlocks.IsRoof(first))yield break;
        // Only adjacent roof blocks, including the up/down step of sloping roofs.
        // Never flood-fill walls, ordinary planks or the surrounding terrain.
        CellPos[] horizontal=[new(1,0,0),new(-1,0,0),new(0,0,1),new(0,0,-1)];
        var offsets=horizontal.SelectMany(d=>new[]{d,d.Add(0,1,0),d.Add(0,-1,0)}).Append(new(0,1,0)).Append(new(0,-1,0)).ToArray();
        var roof=new Dictionary<CellPos,Block>{{hit,first!}};
        var visited=new HashSet<CellPos>{hit};var queue=new Queue<CellPos>();queue.Enqueue(hit);
        while(queue.Count>0){
            var p=queue.Dequeue();
            foreach(var d in offsets){
                var n=p.Add(d);
                if(!visited.Add(n))continue;
                var b=read(n);
                if(!RoofBlocks.IsRoof(b))continue;
                // Do not cross claims to join someone else's roof.
                if(!allowed(n))continue;
                if(roof.Count>=MaxBlocks||Math.Abs(n.X-hit.X)>MaxSpan||Math.Abs(n.Z-hit.Z)>MaxSpan||Math.Abs(n.Y-hit.Y)>MaxSpan){
                    Error="Connected roof is too large (maximum 256 roof blocks / 64-block span). Separate roof sections before decorating.";yield break;
                }
                roof[n]=b!;queue.Enqueue(n);
            }
            yield return 0;
        }
        var previous=existingRoots.Where(roof.ContainsKey).Distinct().ToArray();
        if(previous.Length>1){Error="This roof connects multiple decorated sections. Open a roof section after separating them.";yield break;}
        var root=previous.FirstOrDefault(roof.Keys.OrderBy(p=>p.Y).ThenBy(p=>p.X).ThenBy(p=>p.Z).First());
        if(roof.Keys.Any(p=>Math.Abs(p.X-root.X)>MaxSpan||Math.Abs(p.Y-root.Y)>MaxSpan||Math.Abs(p.Z-root.Z)>MaxSpan)){
            Error="Connected roof exceeds the supported 64-block span.";yield break;
        }
        var sites=new List<Site>();
        foreach(var (p,block) in roof.OrderBy(k=>k.Key.Y).ThenBy(k=>k.Key.X).ThenBy(k=>k.Key.Z)){
            if(!allowed(p)){yield return 0;continue;}
            // Stacked roofs/half pieces: don't put lights under a roof block
            // immediately above. Unloaded space is not treated as air.
            var above=read(p.Add(0,1,0));
            if(above==null||above.BlockId!=0){yield return 0;continue;}
            var points=profile(block,p);
            bool neighbor(int x,int z)=>Enumerable.Range(-1,3).Any(dy=>roof.ContainsKey(p.Add(x,dy,z)));
            bool west=!neighbor(-1,0),east=!neighbor(1,0),north=!neighbor(0,-1),south=!neighbor(0,1);
            int peak=points.Length==0?0:points.Max(v=>v.Y);
            foreach(var point in points){
                bool edge=(west&&point.X==RoofGeometry.Grid[0])||(east&&point.X==RoofGeometry.Grid[^1])||(north&&point.Z==RoofGeometry.Grid[0])||(south&&point.Z==RoofGeometry.Grid[^1]);
                bool ridge=RoofBlocks.Ridge(block)&&point.Y>=peak-2;
                var zone=TreeZones.Trunk|(ridge?TreeZones.Canopy:0)|(edge?TreeZones.Branches:0);
                var box=new SurfaceBox(point.X,point.Y,point.Z,point.X,point.Y,point.Z);
                sites.Add(new(p.Minus(root),zone,3,box,RoofBlocks.Signature(block)));
            }
            yield return 0;
        }
        if(sites.Count==0){Error="No exposed editable roof surfaces found.";yield break;}
        if(!sites.Any(s=>(s.Zone&TreeZones.Canopy)!=0)){
            int top=sites.Max(s=>s.Host.Y*255+s.Box.Y0*2);
            for(int i=0;i<sites.Count;i++)if(sites[i].Host.Y*255+sites[i].Box.Y0*2>=top-6)sites[i]=sites[i] with{Zone=sites[i].Zone|TreeZones.Canopy};
        }
        Result=new(root,RoofBlocks.Group,sites.ToArray(),false);
    }
}
public static class RoofDistribution
{
    private static uint Hash(uint x){x^=x>>16;x*=0x7feb352d;x^=x>>15;x*=0x846ca68b;x^=x>>16;return x;}
    public static Bulb[] Choose(TreeLayout layout,TreeOptions options)
    {
        if(!options.ValidFor(layout.Group))return [];
        var pattern=(RoofPattern)options.Zones;
        var sites=layout.Sites;
        uint seed=(uint)options.Seed;
        int Lane(Site s,bool ew)=>ew?s.Host.Z*256+s.Box.Z0:s.Host.X*256+s.Box.X0;
        int Along(Site s,bool ew)=>ew?s.Host.X*256+s.Box.X0:s.Host.Z*256+s.Box.Z0;
        Site[] ordered;
        if(pattern==RoofPattern.Random){
            ordered=sites.Select((s,i)=>(s,h:Hash(seed+(uint)i*0x9e3779b9))).OrderBy(x=>x.h).Select(x=>x.s).ToArray();
            return Bulbs(ordered.Take(options.Count));
        }
        if(pattern==RoofPattern.Edges||pattern==RoofPattern.Ridge){
            var zone=pattern==RoofPattern.Edges?TreeZones.Branches:TreeZones.Canopy;
            ordered=sites.Where(s=>(s.Zone&zone)!=0).OrderBy(s=>s.Host.Y).ThenBy(s=>s.Host.Z*256+s.Box.Z0).ThenBy(s=>s.Host.X*256+s.Box.X0).ToArray();
        }else{
            bool ew=pattern is RoofPattern.RowsEW or RoofPattern.SingleEW;
            bool single=pattern is RoofPattern.SingleEW or RoofPattern.SingleNS;
            var lanes=sites.GroupBy(s=>Lane(s,ew)).OrderBy(g=>g.Key).ToArray();
            if(lanes.Length==0)return [];
            if(single){
                int max=lanes.Max(g=>g.Count());
                var best=lanes.Where(g=>g.Count()>=max*.75).ToArray();
                var lane=best[(int)(seed%((uint)best.Length))];
                ordered=lane.OrderBy(s=>Along(s,ew)).ThenBy(s=>s.Host.Y).ToArray();
            }else{
                // Parallel, regularly spaced lanes; seed selects the phase.
                int phase=(int)(seed%5);
                var chosen=lanes.Where(g=>Array.IndexOf(RoofGeometry.Grid,(byte)((g.Key%256+256)%256))==phase).ToArray();
                if(chosen.Length==0)chosen=[lanes[lanes.Length/2]];
                ordered=chosen.SelectMany((g,i)=>i%2==0?g.OrderBy(s=>Along(s,ew)).ThenBy(s=>s.Host.Y):g.OrderByDescending(s=>Along(s,ew)).ThenBy(s=>s.Host.Y)).ToArray();
            }
        }
        int count=Math.Min(options.Count,ordered.Length);
        // Even coverage along the selected lines instead of filling the first section.
        return count==0?[]:Bulbs(Enumerable.Range(0,count).Select(i=>ordered[(int)((i+((seed%7+.5)/7d))*ordered.Length/count)]));
    }
    private static Bulb[] Bulbs(IEnumerable<Site> sites)=>sites.Select((s,i)=>new Bulb(s.Host,s.Zone,3,s.Box.X0,s.Box.Y0,s.Box.Z0,(byte)(i&3),s.Signature)).ToArray();
}
