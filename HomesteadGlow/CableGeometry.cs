using System.Numerics;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
namespace HomesteadGlow;

public enum CableStyle:byte { Legacy,Off,Flat,Solid }
public enum CableColor:byte { Brown,Black,Green,Gray,Copper,Ivory }
public static class CablePalette
{
    public static (float R,float G,float B) Rgb(CableColor c)=>c switch{
        CableColor.Black=>(.035f,.032f,.028f),CableColor.Green=>(.10f,.19f,.095f),
        CableColor.Gray=>(.28f,.28f,.27f),CableColor.Copper=>(.42f,.23f,.12f),
        CableColor.Ivory=>(.69f,.66f,.55f),_=>(.13f,.105f,.07f)};
}
public readonly record struct CableSpan(Vector3 A,Vector3 B);
public static class CableGeometry
{
    public const float MaximumGap=8f, TreeGap=3.75f;
    public const int MaxSegmentsPerBulb=12;
    private static Vector3 Center(TreeRecord r,Bulb b){var(x,y,z)=DecorationSelection.LocalCenter(r,b);return new(x,y,z);}
    private static float Coord(Vector3 p,int axis)=>axis==0?p.X:axis==1?p.Y:p.Z;
    private static Vector3 Set(Vector3 p,int axis,float v){if(axis==0)p.X=v;else if(axis==1)p.Y=v;else p.Z=v;return p;}
    private readonly record struct Candidate(int A,int B,float Cost);

    /// <summary>Route in layout order, not nearest-neighbor pairs. A bounded
    /// clearance predicate can reject any span; detours are atomic.</summary>
    public static CableSpan[] Build(TreeRecord r,bool[] valid,System.Func<CableSpan,bool>? clear=null,
        System.Func<Vector3,Vector3,Vector3[]?>? followSurface=null)
    {
        if(r.Options.EffectiveCable(r.Group)==CableStyle.Off||r.Bulbs.Length==0)return [];
        if(r.Span is {} span){
            if(valid.Length!=r.Bulbs.Length||valid.Any(v=>!v))return [];
            var segments=StringModel.Segments(span,r.Options.CableSag);
            return clear==null||segments.All(clear)?segments:[];
        }
        var bulbs=r.Bulbs;int n=bulbs.Length;
        var ids=Enumerable.Range(0,n).Where(i=>i<valid.Length&&valid[i]).ToArray();
        var p=bulbs.Select(b=>Center(r,b)).ToArray();
        var result=new List<CableSpan>(n*2);int checks=0;
        int checkLimit=Math.Min(2000,Math.Max(64,n*10)), spanLimit=n*MaxSegmentsPerBulb;
        var edgeKeys=new HashSet<(int,int)>();
        bool AddPath(Vector3[] points,bool sag=false,bool trusted=false){
            var spans=new List<CableSpan>();
            for(int i=1;i<points.Length;i++){
                var a=points[i-1];var b=points[i];float len=Vector3.Distance(a,b);
                if(len<.001f)continue;
                if(len>MaximumGap||!float.IsFinite(len))return false;
                var horizontal=new Vector2(b.X-a.X,b.Z-a.Z).Length();
                if(sag&&r.Options.CableSag>0&&horizontal>.16f){
                    float depth=Math.Min(.45f,horizontal*.20f)*r.Options.CableSag/100f;
                    Vector3 last=a;
                    for(int j=1;j<=4;j++){
                        float t=j/4f;var next=Vector3.Lerp(a,b,t)-Vector3.UnitY*(4*t*(1-t)*depth);
                        spans.Add(new(last,next));last=next;
                    }
                }else spans.Add(new(a,b));
            }
            if(spans.Count==0)return true;
            if(result.Count+spans.Count>spanLimit)return false;
            if(!trusted&&clear!=null)foreach(var span in spans){if(++checks>checkLimit||!clear(span))return false;}
            result.AddRange(spans);return true;
        }
        bool Route(Vector3 a,Vector3 b,bool surface=false,Vector3[]? corner=null,bool sag=true){
            if(Vector3.Distance(a,b)>MaximumGap)return false;
            if(corner!=null)return (sag&&r.Options.CableSag>0&&AddPath(corner,true))||AddPath(corner);
            if(sag&&r.Options.CableSag>0&&AddPath([a,b],true))return true;
            if(AddPath([a,b]))return true;
            if(surface&&checks<checkLimit&&followSurface?.Invoke(a,b) is {} path&&AddPath(path))return true;
            return false;
        }
        bool Link(int a,int b,bool surface=false,Vector3[]? corner=null,bool sag=true){
            if(a==b)return true;
            var key=(Math.Min(a,b),Math.Max(a,b));
            if(edgeKeys.Contains(key))return true;
            if(!Route(p[a],p[b],surface,corner,sag))return false;
            edgeKeys.Add(key);return true;
        }
        void Chain(IEnumerable<int> order,bool surface=false,bool sag=true){
            int previous=-1;
            foreach(int i in order){if(previous>=0)Link(previous,i,surface,sag:sag);previous=i;}
        }
        int GX(int i)=>bulbs[i].Host.X*256+bulbs[i].X;
        int GZ(int i)=>bulbs[i].Host.Z*256+bulbs[i].Z;
        void Rows(bool ew,bool cross,bool surface){
            var lanes=ids.GroupBy(i=>ew?GZ(i):GX(i)).OrderBy(g=>g.Key).ToArray();
            int last=-1;
            for(int k=0;k<lanes.Length;k++){
                var row=lanes[k].OrderBy(i=>ew?GX(i):GZ(i)).ThenBy(i=>p[i].Y).ToArray();
                if(cross&&k%2==1)Array.Reverse(row);
                Chain(row,surface);
                // Link only neighboring row ends, via an orthogonal turn
                // instead of cutting diagonally across the decoration.
                if(cross&&last>=0&&row.Length>0){
                    var a=p[last];var b=p[row[0]];
                    if(Vector3.Distance(a,b)<=MaximumGap){
                        if(Math.Abs(a.Y-b.Y)<.15f&&Math.Abs(ew?a.X-b.X:a.Z-b.Z)>.05f){
                            var c=ew?new Vector3(a.X,b.Y,b.Z):new Vector3(b.X,b.Y,a.Z);
                            if(!Link(last,row[0],surface,[a,c,b]))Link(last,row[0],surface);
                        }else Link(last,row[0],surface);
                    }
                }
                if(row.Length>0)last=row[^1];
            }
        }
        if(SurfaceBlocks.IsHanging(r.Group)){
            var anchors=ids.GroupBy(i=>(bulbs[i].Host,bulbs[i].Face,bulbs[i].X,bulbs[i].Y,bulbs[i].Z))
                .Select(g=>g.OrderByDescending(i=>bulbs[i].Drop).First()).ToArray();
            Vector3 Anchor(int i)=>p[i]+Vector3.UnitY*(bulbs[i].Drop/16f);
            // Vertical drops were already clearance-checked by placement.
            foreach(int i in anchors)AddPath([Anchor(i),p[i]],trusted:true);
            bool xface=SurfaceBlocks.Face(r.Group) is 0 or 1;
            var ordered=anchors.OrderBy(i=>xface?p[i].Z:p[i].X).ToArray();
            for(int i=1;i<ordered.Length;i++)Route(Anchor(ordered[i-1]),Anchor(ordered[i]));
            return result.ToArray();
        }
        if(FrameBlocks.IsFrame(r.Group)){
            foreach(var face in ids.GroupBy(i=>((FrameMask)bulbs[i].Zone&FrameMask.Faces,bulbs[i].Face))){
                var side=face.GroupBy(i=>(FrameMask)bulbs[i].Zone&FrameMask.Border).ToDictionary(g=>g.Key,g=>g.ToArray());
                Vector3 Mean(int[] a)=>a.Aggregate(Vector3.Zero,(s,i)=>s+p[i])/a.Length;
                // Frame's horizontal axis: use the actual opposite borders
                // when available (also works on diagonal modded fixtures).
                Vector3 h=bulbs[face.First()].Face is 0 or 1?Vector3.UnitZ:Vector3.UnitX;
                if(side.TryGetValue(FrameMask.Left,out var l)&&side.TryGetValue(FrameMask.Right,out var rr)){
                    var d=Mean(rr)-Mean(l);d.Y=0;if(d.LengthSquared()>.01f)h=Vector3.Normalize(d);
                }else{
                    foreach(var border in new[]{FrameMask.Top,FrameMask.Bottom})if(side.TryGetValue(border,out var a)&&a.Length>1){
                        var e=a.OrderBy(i=>Vector3.Dot(p[i],h)).ToArray();var d=p[e[^1]]-p[e[0]];d.Y=0;
                        if(d.LengthSquared()>.01f)h=Vector3.Normalize(d);break;
                    }
                    // Front/back labels are not tied to world east/west.
                    if(side.TryGetValue(FrameMask.Left,out l)&&side.TryGetValue(FrameMask.Top,out var top)&&Vector3.Dot(Mean(top)-Mean(l),h)<0)h=-h;
                    if(side.TryGetValue(FrameMask.Right,out rr)&&side.TryGetValue(FrameMask.Top,out top)&&Vector3.Dot(Mean(rr)-Mean(top),h)<0)h=-h;
                }
                FrameMask[] cycle=[FrameMask.Left,FrameMask.Top,FrameMask.Right,FrameMask.Bottom];
                var sides=new int[4][];
                for(int k=0;k<4;k++){
                    if(!side.TryGetValue(cycle[k],out var v)){sides[k]=[];continue;}
                    sides[k]=v.OrderBy(i=>k switch{0=>p[i].Y,1=>Vector3.Dot(p[i],h),2=>-p[i].Y,_=>-Vector3.Dot(p[i],h)}).ToArray();
                    Chain(sides[k],sag:k%2==1);
                }
                for(int k=0;k<4;k++){
                    var a=sides[k];var b=sides[(k+1)%4];if(a.Length==0||b.Length==0)continue;
                    int i=a[^1],j=b[0];var vertical=k%2==0?p[i]:p[j];var horizontal=k%2==0?p[j]:p[i];
                    var corner=new Vector3(vertical.X,horizontal.Y,vertical.Z);
                    // Follow the border even at a sparsely populated corner.
                    Link(i,j,corner:[p[i],corner,p[j]],sag:false);
                }
            }
            return result.ToArray();
        }
        if(r.Group==RoofBlocks.Group){
            var pattern=(RoofPattern)r.Options.Zones;
            if(pattern is RoofPattern.RowsEW or RoofPattern.SingleEW){Rows(true,pattern==RoofPattern.RowsEW,true);return result.ToArray();}
            if(pattern is RoofPattern.RowsNS or RoofPattern.SingleNS){Rows(false,pattern==RoofPattern.RowsNS,true);return result.ToArray();}
            if(pattern is RoofPattern.Edges or RoofPattern.Ridge){
                // Order straight border/ridge runs first, then join their
                // exposed endpoints using the local surface graph below.
                Graph(roof:true,tree:false,edge:true);return result.ToArray();
            }
            Graph(roof:true,tree:false);return result.ToArray();
        }
        if(r.Group==SurfaceBlocks.Ceiling){
            var pattern=(CeilingPattern)r.Options.Zones;
            if(pattern==CeilingPattern.RowsEW){Rows(true,true,true);return result.ToArray();}
            if(pattern==CeilingPattern.RowsNS){Rows(false,true,true);return result.ToArray();}
            if(pattern==CeilingPattern.Grid){Rows(true,false,true);Rows(false,false,true);return result.ToArray();}
            if(pattern is CeilingPattern.Diagonal or CeilingPattern.Zigzag){
                // Grid coordinates are spaced .2 block apart; use site grid,
                // not floating point equality at rounded byte boundaries.
                int Q(int i,bool x)=> (x?bulbs[i].Host.X:bulbs[i].Host.Z)*5+Array.IndexOf(RoofGeometry.Grid,x?bulbs[i].X:bulbs[i].Z);
                int Mod(int v,int d)=>((v%d)+d)%d;
                foreach(var lane in ids.GroupBy(i=>pattern==CeilingPattern.Diagonal?Q(i,true)-Q(i,false):Q(i,false)-Math.Abs(Mod(Q(i,true),10)-5)))Chain(lane.OrderBy(i=>GX(i)),true);
                return result.ToArray();
            }
            Graph(roof:true,tree:false,edge:pattern==CeilingPattern.Perimeter);return result.ToArray();
        }
        if(r.Group==FrameBlocks.Fence){Graph(roof:true,tree:false,edge:true,fence:true);return result.ToArray();}
        Graph(roof:false,tree:true);
        return result.ToArray();

        void Graph(bool roof,bool tree,bool edge=false,bool fence=false){
            // Global component joining avoids isolated pairs/triples: the
            // minimum spanning forest can branch where real branches or
            // corner rails meet. Every considered link remains local.
            var candidates=new List<Candidate>();
            float limit=tree?TreeGap:fence?5f:MaximumGap;
            foreach(int i in ids)foreach(int j in ids)if(j>i){
                var d=p[j]-p[i];float dist=d.Length();
                if(dist<.007f||dist>limit)continue;
                if(fence&&(Math.Abs(d.X)>.18f&&Math.Abs(d.Z)>.18f))continue;
                if(edge&&!fence&&Math.Abs(d.X)>.15f&&Math.Abs(d.Z)>.15f&&dist>.48f)continue;
                if(tree&&bulbs[i].Zone!=bulbs[j].Zone&&dist>2.3f)continue;
                float cost=dist;
                if(tree){
                    if(bulbs[i].Zone!=bulbs[j].Zone)cost+=.6f;
                    if(bulbs[i].Face!=bulbs[j].Face)cost+=.25f;
                    if(bulbs[i].Host==bulbs[j].Host)cost*=.8f;
                }
                if(edge&&!fence&&Math.Abs(d.X)>.15f&&Math.Abs(d.Z)>.15f)cost+=.5f;
                candidates.Add(new(i,j,cost));
            }
            var parent=Enumerable.Range(0,n).ToArray();int[] degree=new int[n];
            int Find(int i){while(i!=parent[i]){parent[i]=parent[parent[i]];i=parent[i];}return i;}
            int attempts=0;
            foreach(var c in candidates.OrderBy(v=>v.Cost).ThenBy(v=>v.A).ThenBy(v=>v.B)){
                if(attempts>=n*8||checks>checkLimit)break;
                int i=c.A,j=c.B;
                // Prefer a chain, but allow a third branch at real surface
                // junctions to avoid the old degree-2 fragmentation.
                if(Find(i)==Find(j)||degree[i]>=3||degree[j]>=3)continue;
                attempts++;
                bool ok=Link(i,j,roof);
                if(!ok&&tree){
                    var a=p[i];var b=p[j];int ai=bulbs[i].Face/2,bi=bulbs[j].Face/2;
                    if(ai!=bi){
                        var mid=Set(Set((a+b)*.5f,ai,Coord(a,ai)),bi,Coord(b,bi));
                        ok=Link(i,j,corner:[a,mid,b],sag:false);
                    }
                    if(!ok&&bulbs[i].Host==bulbs[j].Host&&ai==bi){
                        // Route opposite faces around a host's exterior,
                        // not through the wood. Choose a clear third side.
                        var host=bulbs[i].Host;
                        for(int axis=0;axis<3&&!ok;axis++)if(axis!=ai)foreach(float side in new[]{-.055f,1.055f}){
                            float v=(axis==0?host.X:axis==1?host.Y:host.Z)+side;
                            ok=Link(i,j,corner:[a,Set(a,axis,v),Set(b,axis,v),b],sag:false);
                            if(ok)break;
                        }
                    }
                }
                if(ok){parent[Find(i)]=Find(j);degree[i]++;degree[j]++;}
            }
        }
    }
    // Eight vertices for both versions; two crossed double-sided quads (4
    // triangles) versus a square prism (12 triangles, including end caps).
    public static readonly int[] FlatIndices=[0,1,2,1,3,2,4,5,6,5,7,6];
    public static readonly int[] SolidIndices=[0,2,1,1,2,3,4,5,6,5,7,6,0,1,4,1,5,4,2,6,3,3,6,7,0,4,2,2,4,6,1,3,5,3,7,5];
    public static bool Vertices(CableSpan span,CableStyle style,float halfWidth,Span<Vector3> v)
    {
        var d=span.B-span.A;float len=d.Length();
        if(v.Length<8||len<.0001f||!float.IsFinite(len)||style is not (CableStyle.Flat or CableStyle.Solid))return false;
        d/=len;var perpendicular=Math.Abs(d.Y)>.9f?Vector3.UnitX:Vector3.UnitY;
        var u=Vector3.Normalize(Vector3.Cross(d,perpendicular))*halfWidth;
        var w=Vector3.Normalize(Vector3.Cross(d,u))*halfWidth;
        if(style==CableStyle.Flat){
            v[0]=span.A-u;v[1]=span.A+u;v[2]=span.B-u;v[3]=span.B+u;
            v[4]=span.A-w;v[5]=span.A+w;v[6]=span.B-w;v[7]=span.B+w;
        }else for(int j=0;j<8;j++){
            v[j]=((j&2)==0?span.A:span.B)+((j&1)==0?-u:u)+((j&4)==0?-w:w);
        }
        return true;
    }
}

/// <summary>Local, cached clearance checks only while a cable mesh is built.
/// Bounded to the immediate short connector paths; no recurring traversal.</summary>
public sealed class CableClearance(ICoreAPI api,IBlockAccessor acc,TreeRecord record,RoofGeometry geometry)
{
    private sealed record Cell(Block? Block,Cuboidf[] Boxes,RoofPoint[] Profile,bool Passable);
    private readonly Dictionary<CellPos,Cell> cache=new();
    public IEnumerable<CellPos> Dependencies=>cache.Keys;
    private Cell Get(CellPos p){
        if(cache.TryGetValue(p,out var old))return old;
        var world=record.Root.Add(p);
        var b=SurfaceBlocks.Read(acc,world);
        bool passable=b?.BlockId==0||(!FrameBlocks.IsExtended(record.Group)&&!SurfaceBlocks.IsSurface(record.Group)&&
            TreeBlocks.Group(b,out var kind,out _)==record.Group&&kind is TreeKind.Branchy or TreeKind.Foliage);
        var boxes=b?.BlockId>0&&!passable?b.GetCollisionBoxes(acc,world.BlockPos)??[]:[];
        RoofPoint[] profile=[];
        if(b?.BlockId>0&&(record.Group==RoofBlocks.Group||record.Group==SurfaceBlocks.Ceiling)&&RoofBlocks.IsRoof(b))
            profile=geometry.Profile(b,acc,world,record.Group==SurfaceBlocks.Ceiling);
        else if(b?.BlockId>0&&record.Group==FrameBlocks.Fence&&FrameBlocks.Kind(b)==FrameBlocks.Fence&&!FrameBlocks.GateOpen(b))
            profile=geometry.Profile(FrameBlocks.ClosedGate(api.World,b),acc,world);
        var result=new Cell(b,boxes,profile,passable);cache[p]=result;return result;
    }
    // Interpolate the actual static sampled upper/lower roof/fence envelope
    // when the engine's coarse collision box is larger than the visible model.
    internal static float ProfileY(RoofPoint[] pts,float x,float z,bool underside)
    {
        var grid=RoofGeometry.Grid;
        int Bracket(float a){for(int i=0;i<grid.Length-1;i++)if(a<=grid[i+1]/255f)return i;return grid.Length-2;}
        int ix=Bracket(x),iz=Bracket(z);float x0=grid[ix]/255f,x1=grid[ix+1]/255f,z0=grid[iz]/255f,z1=grid[iz+1]/255f;
        float At(byte px,byte pz){foreach(var q in pts)if(q.X==px&&q.Z==pz)return q.Y/(underside?255f:127.5f);return float.NaN;}
        float a=At(grid[ix],grid[iz]),b=At(grid[ix+1],grid[iz]),c=At(grid[ix],grid[iz+1]),d=At(grid[ix+1],grid[iz+1]);
        float tx=(x-x0)/(x1-x0),tz=(z-z0)/(z1-z0);
        if(float.IsFinite(a)&&float.IsFinite(b)&&float.IsFinite(c)&&float.IsFinite(d))return (a+(b-a)*tx)*(1-tz)+(c+(d-c)*tx)*tz;
        // Narrow rails/partial models may have only centerline samples.
        var closest=pts.OrderBy(q=>Math.Abs(q.X/255f-x)+Math.Abs(q.Z/255f-z)).FirstOrDefault();
        if(Math.Abs(closest.X/255f-x)+Math.Abs(closest.Z/255f-z)<=.16f)return closest.Y/(underside?255f:127.5f);
        return float.NaN;
    }
    // Follow local sampled upper/lower surfaces instead of drawing a
    // chord through a sloped roof, ridge or tall fence post. No scans beyond
    // the immediate line. The final segments must still pass Clear().
    public Vector3[]? Follow(Vector3 a,Vector3 b){
        bool under=record.Group==SurfaceBlocks.Ceiling;
        bool fence=record.Group==FrameBlocks.Fence;
        if(!under&&!fence&&record.Group!=RoofBlocks.Group)return null;
        int count=Math.Clamp((int)Math.Ceiling(new Vector2(b.X-a.X,b.Z-a.Z).Length()/.40f),2,18);
        var points=new List<Vector3>{a};
        for(int i=1;i<count;i++){
            var p=Vector3.Lerp(a,b,i/(float)count);
            int x=(int)Math.Floor(p.X),z=(int)Math.Floor(p.Z),y=(int)Math.Floor(p.Y);
            float? best=null;
            for(int dy=-1;dy<=1;dy++){
                var q=new CellPos(x,y+dy,z);var c=Get(q);
                if(c.Block==null||c.Block.BlockId==0)continue;
                float h=float.NaN;
                if(c.Profile.Length>0)h=ProfileY(c.Profile,p.X-x,p.Z-z,under);
                else if(under&&SurfaceBlocks.Candidate(c.Block)){
                    var heights=c.Boxes.Where(box=>p.X-x>=box.X1&&p.X-x<=box.X2&&p.Z-z>=box.Z1&&p.Z-z<=box.Z2).Select(box=>box.Y1);
                    if(heights.Any())h=heights.Min();
                }
                if(!float.IsFinite(h))continue;
                float py=q.Y+h+(under?-.045f:.09f);
                if(Math.Abs(py-p.Y)>.95f)continue;
                if(best==null||Math.Abs(py-p.Y)<Math.Abs(best.Value-p.Y))best=py;
            }
            if(best==null)return null;
            points.Add(new(p.X,best.Value,p.Z));
        }
        points.Add(b);return points.ToArray();
    }
    public bool Clear(CableSpan span){
        int steps=Math.Clamp((int)Math.Ceiling(Vector3.Distance(span.A,span.B)/.12f),1,68);
        for(int i=0;i<=steps;i++){
            var p=Vector3.Lerp(span.A,span.B,i/(float)steps);
            var cell=new CellPos((int)Math.Floor(p.X),(int)Math.Floor(p.Y),(int)Math.Floor(p.Z));
            // Include the block below for tall fence/roof collision shapes.
            for(int k=0;k<2;k++){
                var q=cell.Add(0,-k,0);var c=Get(q);
                if(c.Block==null)return false;
                // Own foliage is passable, solid wood/foreign blocks are not.
                if(c.Passable)continue;
                float x=p.X-q.X,y=p.Y-q.Y,z=p.Z-q.Z;
                bool inside=false;
                foreach(var b in c.Boxes)if(x>b.X1+.009f&&x<b.X2-.009f&&y>b.Y1+.009f&&y<b.Y2-.009f&&z>b.Z1+.009f&&z<b.Z2-.009f){inside=true;break;}
                if(!inside)continue;
                if(c.Profile.Length>0){
                    bool underside=record.Group==SurfaceBlocks.Ceiling;
                    float h=ProfileY(c.Profile,x,z,underside);
                    if(float.IsFinite(h)&&(underside?y<=h+.035f:y>=h-.035f))continue;
                }
                return false;
            }
        }
        return true;
    }
}
