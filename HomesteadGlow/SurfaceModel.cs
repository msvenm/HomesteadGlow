using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
namespace HomesteadGlow;

public enum CeilingPattern:byte { Random=1,Grid,RowsEW,RowsNS,Perimeter,Zigzag,Diagonal }
public enum HangingPattern:byte { Even=1,Alternating,Icicle,Wave }
public static class SurfaceBlocks
{
    public const string Ceiling="homesteadglow:ceiling";
    private const string Prefix="homesteadglow:hanging-";
    public static bool IsHanging(string group)=>group is Prefix+"west" or Prefix+"east" or Prefix+"north" or Prefix+"south";
    public static bool IsSurface(string group)=>group==Ceiling||IsHanging(group);
    public static string Hanging(byte face)=>face switch{0=>Prefix+"west",1=>Prefix+"east",4=>Prefix+"north",5=>Prefix+"south",_=>""};
    public static byte Face(string group)=>group switch{Prefix+"west"=>0,Prefix+"east"=>1,Prefix+"north"=>4,Prefix+"south"=>5,_=>2};
    public static bool Candidate(Block? b)
    {
        if(b?.Code==null||b.BlockId==0)return false;
        var hint=LegacyMigration.Attribute(b.Attributes,"Surface");if(hint?.Exists==true)return hint.AsBool(false);
        if(RoofBlocks.IsRoof(b))return true;
        if(FrameBlocks.Kind(b)!=""||TreeBlocks.Group(b,out var kind,out _)!=""||kind!=TreeKind.None)return false;
        // Only static solid construction surfaces, not moving furniture,
        // entities, plants or arbitrary interactable block entities.
        if(b.EntityClass!=null||b.GetType().Name.Contains("SupportBeam")||b.Code.Path.StartsWith("beam-"))return false;
        return b.BlockMaterial.ToString() is "Wood" or "Stone" or "Ceramic" or "Brick" or "Metal" or "Glass" or "Sandstone" or "Other"
            &&b.CollisionBoxes is {Length:>0};
    }
    public static uint Signature(Block b)=>RoofBlocks.Signature(b);
    public static Block? Read(IBlockAccessor acc,CellPos p)=>p.Y<0||p.Y>=acc.MapSizeY?null:acc.GetBlockOrNull(p.X,p.Y,p.Z,BlockLayersAccess.Solid);
    public static float XOffset(byte face)=>face==0?-.09f:face==1?.09f:0;
    public static float ZOffset(byte face)=>face==4?-.09f:face==5?.09f:0;
    // Query a vertical column only at an explicitly discovered hanging site.
    // Use collision boxes and loaded cells; never load a chunk or modify blocks.
    public static byte FreeDepth(IBlockAccessor acc,CellPos host,byte face,byte x,byte y,byte z,System.Func<CellPos,bool> allowed,int max=48){
        double wx=host.X+x/255d+XOffset(face),wz=host.Z+z/255d+ZOffset(face),wy=host.Y+y/255d;
        int ix=(int)Math.Floor(wx),iz=(int)Math.Floor(wz);
        float lx=(float)(wx-ix),lz=(float)(wz-iz);
        double clear=max/16d;
        // Include host cell if the actual side is inset, plus at most four
        // lower cells. Stop at the highest intervening collision box.
        int top=(int)Math.Floor(wy-.001),bottom=(int)Math.Floor(wy-clear-.001);
        for(int cy=top;cy>=bottom;cy--){
            var p=new CellPos(ix,cy,iz);var b=Read(acc,p);
            if(b==null||!allowed(p)){clear=Math.Min(clear,Math.Max(0,wy-(cy+1)));break;}
            if(b.BlockId==0||face==2&&p==host&&RoofBlocks.IsRoof(b))continue;
            var boxes=b.GetCollisionBoxes(acc,p.BlockPos);
            if(boxes==null)continue;
            foreach(var box in boxes){
                if(lx<box.X1-.025||lx>box.X2+.025||lz<box.Z1-.025||lz>box.Z2+.025)continue;
                double b0=cy+box.Y1,b1=cy+box.Y2;
                if(b0>=wy-.001||b1<=wy-clear)continue;
                clear=Math.Min(clear,Math.Max(0,wy-b1-.10));
            }
        }
        return (byte)Math.Clamp((int)Math.Floor(clear*16+.001),0,max);
    }
    private static byte Q(double a)=>(byte)Math.Clamp((int)Math.Round(a*255),0,255);
    public static RoofPoint[] Underside(Block b,IBlockAccessor acc,CellPos p,RoofGeometry geom){
        if(!Candidate(b))return [];
        // Slanted roof surfaces use the resolved model's lower envelope.
        if(RoofBlocks.IsRoof(b))return geom.Profile(b,acc,p,true);
        var boxes=b.GetCollisionBoxes(acc,p.BlockPos);
        if(boxes is not {Length:>0})return [];
        var result=new List<RoofPoint>(25);
        foreach(byte x in RoofGeometry.Grid)foreach(byte z in RoofGeometry.Grid){
            float fx=x/255f,fz=z/255f;
            float y=float.PositiveInfinity;
            foreach(var box in boxes)if(fx>=box.X1&&fx<=box.X2&&fz>=box.Z1&&fz<=box.Z2)y=Math.Min(y,box.Y1);
            if(y>=0&&y<=1)result.Add(new(x,Q(y),z));
        }
        return result.ToArray();
    }
    public static Site[] HangingSites(Block b,IBlockAccessor acc,CellPos p,byte face,RoofGeometry geom,System.Func<CellPos,bool> allowed){
        if(!Candidate(b)||face is not (0 or 1 or 4 or 5))return [];
        var boxes=b.GetCollisionBoxes(acc,p.BlockPos);
        if(boxes is not {Length:>0})return [];
        var result=new List<Site>(5);
        // Trace the selected side of the actual collision geometry. Ordinary
        // full cubes, slabs and narrow fixed beams don't share a fake width.
        bool xface=face is 0 or 1;bool low=face is 0 or 4;
        var roof=RoofBlocks.IsRoof(b)?geom.Profile(b,acc,p,true):[];
        foreach(byte a in RoofGeometry.Grid){
            float along=a/255f;
            var hits=boxes.Where(v=>xface?along>=v.Z1&&along<=v.Z2:along>=v.X1&&along<=v.X2).ToArray();
            if(hits.Length==0)continue;
            float edge=low?hits.Min(v=>xface?v.X1:v.Z1):hits.Max(v=>xface?v.X2:v.Z2);
            var side=hits.Where(v=>Math.Abs((low?(xface?v.X1:v.Z1):(xface?v.X2:v.Z2))-edge)<.015).ToArray();
            float y=side.Min(v=>v.Y1);
            // Roof collision approximates the side; use the sampled lower
            // model envelope along the chosen eave for its anchor height.
            if(roof.Length>0){
                var matching=roof.Where(r=>(xface?r.Z:r.X)==a).OrderBy(r=>Math.Abs((xface?r.X:r.Z)-edge*255)).ToArray();
                if(matching.Length>0)y=matching[0].Y/255f;
            }
            if(edge<0||edge>1||y<0||y>1)continue;
            byte bx=xface?Q(edge):a,bz=xface?a:Q(edge),by=Q(y);
            byte depth=FreeDepth(acc,p,face,bx,by,bz,allowed);
            if(depth<4)continue;
            result.Add(new(p,TreeZones.Trunk,face,new(bx,by,bz,bx,by,bz),Signature(b),depth));
        }
        return result.ToArray();
    }
}

public sealed class SurfaceDiscovery
{
    public const int MaxBlocks=256,MaxSites=MaxBlocks*25,MaxSpan=64;
    public TreeLayout? Result{get;private set;}
    public string Error{get;private set;}="No exposed surface was found.";
    public IEnumerable<int> Scan(CellPos hit,string group,System.Func<CellPos,Site[]> read,System.Func<CellPos,bool> allowed,IEnumerable<CellPos> existingRoots)
    {
        bool hang=SurfaceBlocks.IsHanging(group);
        var dirs=hang?(SurfaceBlocks.Face(group) is 0 or 1?new[]{new CellPos(0,0,1),new CellPos(0,0,-1)}:new[]{new CellPos(1,0,0),new CellPos(-1,0,0)}):
            new[]{new CellPos(1,0,0),new CellPos(-1,0,0),new CellPos(0,0,1),new CellPos(0,0,-1)};
        if(!allowed(hit))yield break;
        var first=read(hit);if(first.Length==0)yield break;
        var hosts=new Dictionary<CellPos,Site[]>{{hit,first}};
        var visited=new HashSet<CellPos>{hit};var queue=new Queue<CellPos>();queue.Enqueue(hit);
        while(queue.Count>0){
            var p=queue.Dequeue();
            foreach(var d in dirs){
                var n=p.Add(d);
                if(!visited.Add(n)||!allowed(n))continue;
                var sites=read(n);
                yield return 0;
                if(sites.Length==0)continue;
                if(hosts.Count>=MaxBlocks||Math.Abs(n.X-hit.X)>MaxSpan||Math.Abs(n.Z-hit.Z)>MaxSpan){
                    Error="Connected surface is too large (256 blocks / 64-block span). Separate the section before decorating.";yield break;
                }
                hosts[n]=sites;queue.Enqueue(n);
            }
            yield return 0;
        }
        var previous=existingRoots.Where(hosts.ContainsKey).Distinct().ToArray();
        if(previous.Length>1){Error="This surface connects multiple decorated sections. Separate sections before editing.";yield break;}
        var root=previous.FirstOrDefault(hosts.Keys.OrderBy(p=>p.X).ThenBy(p=>p.Z).First());
        if(hosts.Keys.Any(p=>Math.Abs(p.X-root.X)>MaxSpan||Math.Abs(p.Z-root.Z)>MaxSpan)){Error="Surface exceeds supported span.";yield break;}
        var output=new List<Site>();
        foreach(var (p,sites) in hosts.OrderBy(k=>k.Key.Z).ThenBy(k=>k.Key.X)){
            foreach(var s in sites){
                var box=s.Box;
                // Border around connected exposed underside, including gaps
                // inside irregular ceilings. Grid spacing tracks world axis.
                bool edge=!hang&&((!hosts.ContainsKey(p.Add(-1,0,0))&&box.X0==RoofGeometry.Grid[0])||(!hosts.ContainsKey(p.Add(1,0,0))&&box.X0==RoofGeometry.Grid[^1])||
                    (!hosts.ContainsKey(p.Add(0,0,-1))&&box.Z0==RoofGeometry.Grid[0])||(!hosts.ContainsKey(p.Add(0,0,1))&&box.Z0==RoofGeometry.Grid[^1]));
                output.Add(s with{Host=p.Minus(root),Zone=TreeZones.Trunk|(edge?TreeZones.Branches:0)});
            }
            yield return 0;
        }
        Result=new(root,group,output.ToArray(),false);
    }
}

public static class SurfaceDistribution
{
    private static uint Hash(uint x){x^=x>>16;x*=0x7feb352d;x^=x>>15;x*=0x846ca68b;return x^(x>>16);}
    private static Bulb Bulb(Site s,int i,byte drop=0)=>new(s.Host,s.Zone,s.Face,s.Box.X0,s.Box.Y0,s.Box.Z0,(byte)(i&3),s.Signature,drop);
    private static int X(Site s)=>s.Host.X*5+Array.IndexOf(RoofGeometry.Grid,s.Box.X0);
    private static int Z(Site s)=>s.Host.Z*5+Array.IndexOf(RoofGeometry.Grid,s.Box.Z0);
    private static int Mod(int v,int n)=>((v%n)+n)%n;
    public static Bulb[] Choose(TreeLayout layout,TreeOptions options)
    {
        if(!options.ValidFor(layout.Group)||layout.Sites.Length==0)return [];
        uint seed=(uint)options.Seed;
        if(SurfaceBlocks.IsHanging(layout.Group)){
            bool xface=SurfaceBlocks.Face(layout.Group) is 0 or 1;
            var ordered=layout.Sites.OrderBy(s=>xface?Z(s):X(s)).ToArray();
            int pitch=options.Spacing;int phase=(int)(seed%(uint)pitch);
            var anchors=ordered.Where((s,i)=>i%pitch==phase).ToArray();
            if(anchors.Length==0)anchors=[ordered[(int)(seed%(uint)ordered.Length)]];
            if(anchors.Length>options.Count)anchors=Enumerable.Range(0,options.Count).Select(i=>anchors[(int)((i+.5)*anchors.Length/options.Count)]).ToArray();
            int Len(int i){
                int max=options.DropLength;
                int variant=(HangingPattern)options.Zones switch{
                    HangingPattern.Alternating=>i%2==0?max:Math.Max(4,max/2),
                    HangingPattern.Icicle=>4+(int)(Hash(seed+(uint)i*29)%(uint)(max/4))*4,
                    HangingPattern.Wave=>Math.Max(4,(int)Math.Round(max*(.38+.62*(.5+.5*Math.Cos(i*.85)))/4)*4),
                    _=>max
                };
                return Math.Min(variant,anchors[i].Clearance);
            }
            var selection=new List<(int i,int drop)>();
            // Allocate bulbs evenly across the strands from their attachment
            // points downward, not one fully filled edge before all others.
            int[] lengths=Enumerable.Range(0,anchors.Length).Select(Len).ToArray();
            for(int drop=4;drop<=options.DropLength&&selection.Count<options.Count;drop+=4){
                var usable=Enumerable.Range(0,anchors.Length).Where(i=>lengths[i]>=drop).ToArray();
                int remaining=options.Count-selection.Count;
                if(remaining<usable.Length)usable=Enumerable.Range(0,remaining).Select(i=>usable[(int)((i+.5)*usable.Length/remaining)]).ToArray();
                foreach(int i in usable)selection.Add((i,drop));
            }
            // Stretch the allocated bulbs down the available length, so the
            // length control is meaningful even for sparse strands.
            var spread=selection.GroupBy(v=>v.i).OrderBy(g=>g.Key).SelectMany(g=>{
                int n=g.Count(),steps=lengths[g.Key]/4;
                return Enumerable.Range(1,n).Select(j=>(i:g.Key,drop:(int)Math.Round(j*steps/(double)n)*4));
            });
            return spread.Select((v,i)=>Bulb(anchors[v.i],i,(byte)v.drop)).ToArray();
        }
        int phaseC=(int)(seed%5);
        var candidates=layout.Sites;
        IEnumerable<Site> chosen= (CeilingPattern)options.Zones switch{
            CeilingPattern.Random=>candidates.Select((s,i)=>(s,h:Hash(seed+(uint)i*0x9e3779b9))).OrderBy(v=>v.h).Select(v=>v.s),
            CeilingPattern.Grid=>candidates.Where(s=>Mod(X(s),5)==phaseC&&Mod(Z(s),5)==phaseC),
            CeilingPattern.RowsEW=>candidates.Where(s=>Mod(Z(s),5)==phaseC),
            CeilingPattern.RowsNS=>candidates.Where(s=>Mod(X(s),5)==phaseC),
            CeilingPattern.Perimeter=>candidates.Where(s=>(s.Zone&TreeZones.Branches)!=0),
            CeilingPattern.Zigzag=>candidates.Where(s=>Mod(Z(s)-Math.Abs(Mod(X(s),10)-5)-phaseC,5)==0),
            CeilingPattern.Diagonal=>candidates.Where(s=>Mod(X(s)-Z(s)-phaseC,5)==0),
            _=>candidates
        };
        var array=chosen.ToArray();
        if((CeilingPattern)options.Zones==CeilingPattern.Random)return array.Take(options.Count).Select((s,i)=>Bulb(s,i)).ToArray();
        if((CeilingPattern)options.Zones==CeilingPattern.RowsNS)array=array.OrderBy(X).ThenBy(Z).ToArray();else array=array.OrderBy(Z).ThenBy(X).ToArray();
        int n=Math.Min(options.Count,array.Length);
        return n==0?[]:Enumerable.Range(0,n).Select(i=>Bulb(array[(int)((i+(seed%7+.5)/7d)*array.Length/n)],i)).ToArray();
    }
}
