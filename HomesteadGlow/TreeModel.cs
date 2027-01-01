using Vintagestory.API.MathTools;
namespace HomesteadGlow;

public readonly record struct CellPos(int X, int Y, int Z)
{
    public BlockPos BlockPos => new(X,Y,Z,0);
    public CellPos Add(int x,int y,int z)=>new(X+x,Y+y,Z+z);
    public CellPos Add(CellPos p)=>Add(p.X,p.Y,p.Z);
    public CellPos Minus(CellPos p)=>new(X-p.X,Y-p.Y,Z-p.Z);
    public long Dist2(CellPos p){long x=(long)X-p.X,y=(long)Y-p.Y,z=(long)Z-p.Z;return x*x+y*y+z*z;}
    public long Hdist2(CellPos p){long x=(long)X-p.X,z=(long)Z-p.Z;return x*x+z*z;}
    public static CellPos From(BlockPos pos)=>new(pos.X,pos.Y,pos.Z);
}
[Flags] public enum TreeZones:byte { None=0, Trunk=1, Branches=2, Canopy=4, All=7 }
public enum TreeKind:byte { None, Wood, Branchy, Foliage, Stem }
public readonly record struct SurfaceBox(byte X0,byte Y0,byte Z0,byte X1,byte Y1,byte Z1)
{
    public static SurfaceBox Full=>new(0,0,0,255,255,255);
    public static SurfaceBox Foliage=>new(22,22,22,233,233,233);
}
public readonly record struct TreeCell(string Group,TreeKind Kind,bool Air,bool Vertical,SurfaceBox Box);
public readonly record struct Site(CellPos Host,TreeZones Zone,byte Face,SurfaceBox Box,uint Signature=0,byte Clearance=0);
public readonly record struct Bulb(CellPos Host,TreeZones Zone,byte Face,byte X,byte Y,byte Z,byte Slot,uint Signature=0,byte Drop=0);
public sealed record TreeLayout(CellPos Root,string Group,Site[] Sites,bool Limited,StringSpan? Span=null);
public readonly record struct TreeOptions(int Count,TreeZones Zones,int Seed,LightSettings Lights,byte DropLength=24,byte Spacing=5,bool Cord=true,CableStyle Cable=CableStyle.Legacy,byte CableWidth=100,CableColor CableColor=CableColor.Brown,bool CableWhenOff=false,byte CableSag=0,BulbShape Shape=BulbShape.Classic,BulbOrientation Orientation=BulbOrientation.Surface,bool MixedBulbs=false,byte BulbSizeVariation=0,byte BulbShapeMask=TreeOptions.AllBulbShapes)
{
    public const int MaxBulbs=256;
    public const byte AllBulbShapes=0x0f,MaxBulbSizeVariation=200;
    public static TreeOptions Default=>new(64,TreeZones.Branches|TreeZones.Canopy,Random.Shared.Next(),LightSettings.Default);
    public bool Valid=>Count>=1&&Count<=MaxBulbs&&(byte)Zones is >0 and <=63&&Lights.Valid&&DropLength is >=4 and <=48&&DropLength%4==0&&Spacing is >=1 and <=10&&(byte)Cable<=3&&CableWidth is >=50 and <=250&&CableWidth%25==0&&(byte)CableColor<=5&&CableSag<=100&&CableSag%10==0&&(byte)Shape<=3&&(byte)Orientation<=2&&BulbSizeVariation<=MaxBulbSizeVariation&&BulbShapeMask is >0 and <=AllBulbShapes;
    public CableStyle EffectiveCable(string group)=>Cable!=CableStyle.Legacy?Cable:(SurfaceBlocks.IsHanging(group)&&Cord?CableStyle.Solid:CableStyle.Off);
    public bool ValidFor(string group)=>Valid&&(StringModel.IsString(group)?Zones==TreeZones.Trunk:FrameBlocks.IsFrame(group)?
        (((FrameMask)Zones&FrameMask.Border)!=0&&((FrameMask)Zones&FrameMask.Faces)!=0):
        group==FrameBlocks.Fence||SurfaceBlocks.IsHanging(group)?(byte)Zones<=4:(byte)Zones<=7);
}
public readonly record struct DecorationKey(CellPos Root,string Group);
public sealed record TreeRecord(CellPos Root,string Group,TreeOptions Options,Bulb[] Bulbs,long Revision,int Paid=0,StringSpan? Span=null){ public DecorationKey Key=>new(Root,Group); }
public static class TreeDistribution
{
    // Stable across save/reload and across client and server, independent of System.Random.
    private struct Rng(uint seed)
    {
        private uint state=seed==0?0x9e3779b9u:seed;
        public uint Next(){state^=state<<13;state^=state>>17;state^=state<<5;return state;}
        public int Next(int n)=>(int)(Next()%(uint)n);
    }
    public static Bulb[] Choose(TreeLayout layout,TreeOptions settings)
    {
        if(!settings.ValidFor(layout.Group))return [];
        if(StringModel.IsString(layout.Group))return layout.Span is {} span?StringModel.Choose(span,settings):[];
        if(layout.Group==RoofBlocks.Group)return RoofDistribution.Choose(layout,settings);
        if(SurfaceBlocks.IsSurface(layout.Group))return SurfaceDistribution.Choose(layout,settings);
        if(FrameBlocks.IsStructure(layout.Group))return FrameDistribution.Choose(layout,settings);
        var candidates=layout.Sites.Where(s=>(s.Zone&settings.Zones)!=0).ToArray();
        var rng=new Rng(unchecked((uint)settings.Seed));
        int count=Math.Min(settings.Count,candidates.Length);
        var result=new Bulb[count];
        for(int i=0;i<count;i++){
            int index=i+rng.Next(candidates.Length-i);
            (candidates[index],candidates[i])=(candidates[i],candidates[index]);
            var s=candidates[i];var b=s.Box;
            byte Rand(byte lo,byte hi){int span=hi-lo;int inset=Math.Min(30,span/4);return (byte)(lo+inset+rng.Next(Math.Max(1,span-2*inset+1)));}
            byte x=Rand(b.X0,b.X1),y=Rand(b.Y0,b.Y1),z=Rand(b.Z0,b.Z1);
            // west east down up north south
            switch(s.Face){case 0:x=b.X0;break;case 1:x=b.X1;break;case 2:y=b.Y0;break;case 3:y=b.Y1;break;case 4:z=b.Z0;break;case 5:z=b.Z1;break;}
            result[i]=new(s.Host,s.Zone,s.Face,x,y,z,(byte)(i&3));
        }
        return result;
    }
}
/// <summary>Cooperative, bounded discovery. Only explicitly requested scans touch world blocks.</summary>
public sealed class TreeDiscovery
{
    public const int MaxSites=4096,MaxWood=512,MaxNodes=1536,MaxRadius=16,MaxHeight=64;
    private static readonly CellPos[] Faces=[new(-1,0,0),new(1,0,0),new(0,-1,0),new(0,1,0),new(0,0,-1),new(0,0,1)];
    private static readonly CellPos[] Neighbors=(from x in Enumerable.Range(-1,3) from y in Enumerable.Range(-1,3) from z in Enumerable.Range(-1,3) where x!=0||y!=0||z!=0 select new CellPos(x,y,z)).ToArray();
    public TreeLayout? Result{get;private set;}
    public string Error{get;private set;}="No supported tree found.";
    private bool limited;
    private readonly Dictionary<CellPos,TreeCell?> cache=new();
    private TreeCell? Read(CellPos p,Func<CellPos,TreeCell?> read)
    {
        if(cache.TryGetValue(p,out var cell))return cell;
        if(cache.Count>=16000){limited=true;return null;}
        cell=read(p);cache[p]=cell;return cell;
    }
    private static bool Wood(TreeCell c)=>c.Kind is TreeKind.Wood or TreeKind.Stem;
    public IEnumerable<int> Scan(CellPos hit,Func<CellPos,TreeCell?> read,Func<CellPos,bool> allowed)
    {
        var first=Read(hit,read);
        if(first is null||first.Value.Kind==TreeKind.None||string.IsNullOrEmpty(first.Value.Group))yield break;
        string group=first.Value.Group;
        bool Match(TreeCell? c)=>c is { } v&&v.Kind!=TreeKind.None&&v.Group==group;
        // Walk from leaves to the nearest actual connected wood. Never cross species.
        CellPos seed=hit;bool found=Wood(first.Value);
        if(!found){
            var queue=new Queue<(CellPos P,int D)>();var seen=new HashSet<CellPos>{hit};queue.Enqueue((hit,0));
            while(queue.Count>0&&seen.Count<600&&!found){
                var (p,d)=queue.Dequeue();
                if(d>=9)continue;
                foreach(var dir in Faces){
                    var next=p.Add(dir);if(!seen.Add(next))continue;
                    var c=Read(next,read);if(!Match(c))continue;
                    if(Wood(c!.Value)){seed=next;found=true;break;}
                    queue.Enqueue((next,d+1));
                }
                yield return 0;
            }
        }
        if(!found){Error="Aim at the trunk or a branch connected to it.";yield break;}
        // Connected grown wood, including diagonal branch segments.
        var woods=new HashSet<CellPos>{seed};
        var woodQueue=new Queue<CellPos>();woodQueue.Enqueue(seed);
        while(woodQueue.Count>0&&woods.Count<MaxWood){
            var p=woodQueue.Dequeue();
            foreach(var dir in Neighbors){
                var next=p.Add(dir);
                if(woods.Contains(next)||next.Hdist2(seed)>MaxRadius*MaxRadius||Math.Abs(next.Y-seed.Y)>MaxHeight)continue;
                var c=Read(next,read);
                if(Match(c)&&Wood(c!.Value)){woods.Add(next);woodQueue.Enqueue(next);if(woods.Count>=MaxWood)break;}
            }
            yield return 0;
        }
        if(woodQueue.Count>0)limited=true;
        int minY=woods.Min(p=>p.Y);
        var bases=woods.Where(p=>p.Y<=minY+4&&!woods.Contains(p.Add(0,-1,0))&&woods.Contains(p.Add(0,1,0))&&Read(p,read) is {Vertical:true})
            .OrderBy(p=>p.Y).ThenBy(p=>p.X).ThenBy(p=>p.Z).ToList();
        var clusters=new List<List<CellPos>>();
        foreach(var p in bases){
            var cluster=clusters.FirstOrDefault(c=>c.Any(q=>p.Hdist2(q)<=2&&Math.Abs(p.Y-q.Y)<=2));
            if(cluster==null)clusters.Add([p]);else cluster.Add(p);
        }
        var primary=clusters.OrderBy(c=>c.Min(p=>p.Hdist2(seed))).ThenBy(c=>c[0].Y).FirstOrDefault();
        var root=primary?[0]??woods.OrderBy(p=>p.Y).ThenBy(p=>p.X).ThenBy(p=>p.Z).First();
        if(!allowed(root)){Error="You do not have permission to decorate this trunk.";yield break;}
        bool InBounds(CellPos p)=>p.Hdist2(root)<=MaxRadius*MaxRadius&&p.Y>=root.Y&&p.Y-root.Y<=MaxHeight;
        var otherRoots=clusters.Where(c=>c!=primary).Select(c=>c[0]).ToArray();
        bool Own(CellPos p)=>!otherRoots.Any(r=>p.Hdist2(r)+2<p.Hdist2(root));
        var all=new Dictionary<CellPos,TreeCell>();
        foreach(var p in woods.OrderBy(p=>p.Y).ThenBy(p=>p.X).ThenBy(p=>p.Z)){
            if(InBounds(p)&&Own(p)&&Read(p,read) is {} cell)all[p]=cell;
            yield return 0;
        }
        // Multi-source foliage expansion only near this tree's wood, not the whole canopy.
        var leafQueue=new Queue<(CellPos P,int D)>(all.Keys.Select(p=>(p,0)));
        var tested=new HashSet<CellPos>(all.Keys);
        while(leafQueue.Count>0&&all.Count<MaxNodes){
            var (p,d)=leafQueue.Dequeue();if(d>=5)continue;
            foreach(var dir in Faces){
                var next=p.Add(dir);if(!InBounds(next)||!Own(next)||!tested.Add(next))continue;
                var c=Read(next,read);if(!Match(c)||Wood(c!.Value))continue;
                all[next]=c.Value;leafQueue.Enqueue((next,d+1));if(all.Count>=MaxNodes)break;
            }
            yield return 0;
        }
        if(leafQueue.Count>0)limited=true;
        // Identify the central upright stem separately from wood and twig branches.
        var sites=new List<Site>();
        foreach(var kv in all.OrderBy(k=>k.Key.Y).ThenBy(k=>k.Key.X).ThenBy(k=>k.Key.Z)){
            var p=kv.Key;var c=kv.Value;
            TreeZones zone=c.Kind==TreeKind.Foliage?TreeZones.Canopy:c.Kind==TreeKind.Branchy?TreeZones.Branches:
                 c.Kind==TreeKind.Stem||(c.Vertical&&p.Hdist2(root)<=2)?TreeZones.Trunk:TreeZones.Branches;
            if(allowed(p)){
                for(byte f=0;f<6;f++){
                    var n=Read(p.Add(Faces[f]),read);
                    // Exposed foliage faces; non-solid tree leaves can surround exposed wood.
                    if(n is null||(!n.Value.Air&&!(Wood(c)&&n.Value.Group==group&&n.Value.Kind is TreeKind.Branchy or TreeKind.Foliage)))continue;
                    sites.Add(new(p.Minus(root),zone,f,c.Box));
                }
            }
            yield return 0;
        }
        if(sites.Count==0){Error="No exposed, editable light locations found on this tree.";yield break;}
        if(sites.Count>MaxSites){
            limited=true;
            // Keep a deterministic, evenly spaced sample of the sorted sites.
            var sample=new List<Site>(MaxSites);for(int i=0;i<MaxSites;i++)sample.Add(sites[i*sites.Count/MaxSites]);sites=sample;
        }
        Result=new(root,group,sites.ToArray(),limited);
    }
}
