using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
namespace HomesteadGlow;

[Flags] public enum FrameMask:byte { Left=1,Right=2,Top=4,Bottom=8,Front=16,Back=32,Border=15,Faces=48,All=63 }
public enum FencePattern:byte { TopLine=1,Posts=2,Rails=3,Random=4 }

public readonly record struct FrameInfo(string Group,CellPos Owner,float Angle,float Low,float High,uint Signature)
{
    public bool IsCardinal=>Math.Min(Math.Abs(Angle),Math.Abs(Angle-MathF.PI))<.035f||Math.Abs(Angle-MathF.PI/2)<.035f;
    public bool NormalX=>Math.Abs(MathF.Sin(Angle))>Math.Abs(MathF.Cos(Angle));
    public CellPos Along=>NormalX?new(0,0,1):new(1,0,0);
}
public static class FrameBlocks
{
    public const string Window="homesteadglow:window",Door="homesteadglow:door",Fence="homesteadglow:fence";
    public static bool IsFrame(string group)=>group==Window||group==Door;
    public static bool IsStructure(string group)=>IsFrame(group)||group==Fence;
    public static bool IsExtended(string group)=>StringModel.IsString(group)||IsStructure(group)||group==RoofBlocks.Group||SurfaceBlocks.IsSurface(group);
    public static bool TallCoordinates(string group)=>group==Fence||group==RoofBlocks.Group;
    public static string Title(string group)=>StringModel.IsString(group)?"string-title":group==Window?"window-title":group==Door?"door-title":group==Fence?"fence-title":group==RoofBlocks.Group?"roof-title":group==SurfaceBlocks.Ceiling?"ceiling-title":SurfaceBlocks.IsHanging(group)?"hanging-title":"title";
    private static readonly Dictionary<(Type,string),FieldInfo?> fields=new();
    private static readonly Dictionary<(Type,string),PropertyInfo?> props=new();
    private static object? Field(object? obj,string name){
        if(obj==null)return null;var key=(obj.GetType(),name);
        lock(fields){if(!fields.TryGetValue(key,out var f))fields[key]=f=key.Item1.GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);return f?.GetValue(obj);}
    }
    private static object? Prop(object? obj,string name){
        if(obj==null)return null;var key=(obj.GetType(),name);
        lock(props){if(!props.TryGetValue(key,out var p))props[key]=p=key.Item1.GetProperty(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);return p?.GetValue(obj);}
    }
    private static Block? Read(IBlockAccessor acc,CellPos p)=>p.Y>=0&&p.Y<acc.MapSizeY?acc.GetBlockOrNull(p.X,p.Y,p.Z,BlockLayersAccess.Solid):null;
    private static bool IsWindowDisplay(Block? b)=>b?.Code?.Domain=="windowdisplay"&&(b.Code.Path.StartsWith("windowdisplay-")||b.Code.Path.StartsWith("vanillapanedisplay-")||b.Code.Path.StartsWith("customwindow-"));
    public static string Kind(Block? b)
    {
        if(b?.Code==null||b.BlockId==0)return "";
        string p=b.Code.Path;string type=b.GetType().Name;
        if(IsWindowDisplay(b))return Window;
        var opt=LegacyMigration.Attribute(b.Attributes,"Frame")?.AsString("");
        if(opt is "window" or "door" or "fence")return "homesteadglow:"+opt;
        if(opt=="none")return "";
        if(type.Contains("Fence",StringComparison.OrdinalIgnoreCase)||b.Attributes?["isFence"].AsBool(false)==true||p.StartsWith("woodenfence")||p.StartsWith("wattlefence")||p.StartsWith("wattlegate")||p.StartsWith("roughhewnfence")||p.StartsWith("bamboofence")||p.StartsWith("drystonefence")||p.StartsWith("coralfence")||p.StartsWith("ironfence")||p.StartsWith("fence-"))return Fence;
        if(p.StartsWith("trapdoor")||p.StartsWith("cokeovendoor")||p.StartsWith("door-kiln")||p.Contains("trapdoor"))return "";
        if(b.BlockEntityBehaviors?.Any(v=>v.Name=="Door")==true||b.BlockBehaviors?.Any(v=>v.GetType().Name=="BlockBehaviorDoor")==true||p.StartsWith("door-")||p.StartsWith("irondoor-")||p.Split('-','_').Contains("door"))return Door;
        if(p.StartsWith("glassslab-")&&b.Variant.TryGetValue("rot",out var rot)&&rot is "up" or "down")return "";
        if(type=="BlockGlassPane"||p.StartsWith("glasspane-")||p.StartsWith("glassslab-")||p.StartsWith("glass-")||p.Split('-','_').Any(v=>v is "window" or "windowpane"))return Window;
        return "";
    }
    // A vanilla multi-block filler has a relative owner offset. Probe both
    // directions and accept only a supported owner, never unrelated air/terrain.
    public static (CellPos Owner,Block Block)? OwnerAt(IBlockAccessor acc,CellPos pos){
        var b=Read(acc,pos);if(b==null)return null;
        // Tall Window Display models use Universal Display's invisible
        // AutoBoxes filler blocks in the upper cells. Follow only vertical,
        // bounded ownership: horizontal fillers can be moving open sashes.
        if(b.GetType().Name=="BlockAutoBoxesFiller"&&b.Code.Domain=="universaldisplaylib"){
            var be=acc.GetBlockEntity(pos.BlockPos);
            if(Prop(be,"Owner") is BlockPos op&&op.dimension==0){
                var p=CellPos.From(op);
                if(p.X==pos.X&&p.Z==pos.Z&&pos.Y-p.Y is >=1 and <=3){
                    var ob=Read(acc,p);
                    if(IsWindowDisplay(ob)&&ob!.Code.Path.Contains("tall"))return (p,ob);
                }
            }
            return null;
        }
        // Older window versions placed explicit legacy top/middle segments.
        // Their own mesh angle can be unset; use the actual lower owner.
        if(IsWindowDisplay(b)&&b.Attributes?["legacySegment"].AsBool(false)==true){
            for(int dy=1;dy<=3;dy++){
                var p=pos.Add(0,-dy,0);var ob=Read(acc,p);
                if(!IsWindowDisplay(ob)||!ob!.Code.Path.Contains("tall"))break;
                if(ob.Attributes?["legacySegment"].AsBool(false)!=true)return (p,ob);
            }
        }
        if(Kind(b)!="")return (pos,b);
        if(b.GetType().Name!="BlockMultiblock")return null;
        if((Field(b,"OffsetInv")??Field(b,"Offset")) is not Vec3i d||Math.Abs(d.X)>8||Math.Abs(d.Y)>8||Math.Abs(d.Z)>8)return null;
        var owner=pos.Add(d.X,d.Y,d.Z);var block=Read(acc,owner);
        return block!=null&&(Kind(block)==Door||Kind(block)==Window)?(owner,block):null;
    }
    public static string KindAt(IBlockAccessor acc,CellPos pos)=>OwnerAt(acc,pos) is {} owner?Kind(owner.Block):"";
    private static float NormalizeAngle(float angle){
        if(!float.IsFinite(angle))return 0;
        angle%=2*MathF.PI;if(angle<0)angle+=2*MathF.PI;
        if(Math.Abs(angle-2*MathF.PI)<.0001f)angle=0;
        return angle;
    }
    private static uint Hash(string str){
        uint h=2166136261;foreach(char ch in str)h=unchecked((h^ch)*16777619);return h==0?1:h;
    }
    private static string StableCode(Block block){
        var code=block.Code.ToString();
        foreach(string state in new[]{"-opened-","-closed-","-open-"})code=code.Replace(state,"-state-",StringComparison.Ordinal);
        foreach(string state in new[]{"-opened","-closed","-open","-free","-snow"})if(code.EndsWith(state,StringComparison.Ordinal))code=code[..^state.Length];
        return code;
    }
    private static float FacingAngle(BlockFacing? f)=>f?.Code switch{"east"=>MathF.PI/2,"west"=>3*MathF.PI/2,"north"=>MathF.PI,_=>0};
    public static FrameInfo? Describe(IBlockAccessor acc,CellPos pos,byte hitFace=5)
    {
        if(OwnerAt(acc,pos) is not {} owner)return null;
        var (anchor,b)=owner;string group=Kind(b);if(group=="")return null;
        if(group==Fence)return new(group,anchor,0,0,1,Hash(StableCode(b)));
        float angle=hitFace is 0 or 1?MathF.PI/2:0,low=.40f,high=.60f;
        var path=b.Code.Path;bool angleInSignature=false;
        if(IsWindowDisplay(b)){
            // Universal Display is entirely optional. Its public mesh rotation
            // is read via a cached field without calling any of its mutators.
            var be=acc.GetBlockEntity(anchor.BlockPos);
            float? actual=Field(be,"MeshAngleRad") is float a?a:null;
            if(actual==null&&path.Contains("tall")){
                for(int d=1;d<=3;d++){
                    var below=anchor.Add(0,-d,0);
                    if(!IsWindowDisplay(Read(acc,below)))break;
                    if(Field(acc.GetBlockEntity(below.BlockPos),"MeshAngleRad") is float lower){actual=lower;break;}
                }
            }
            if(actual is float value)angle=value;else if(b.Shape!=null)angle=b.Shape.rotateY*MathF.PI/180;
            angleInSignature=actual.HasValue;
            bool edge=path.Contains("edge",StringComparison.Ordinal);
            low=edge?.012f:.42f;high=edge?.16f:.58f;
        }else if(group==Door){
            var be=acc.GetBlockEntity(anchor.BlockPos);
            var behavior=be?.Behaviors?.FirstOrDefault(v=>v.GetType().Name=="BEBehaviorDoor");
            if(Prop(behavior,"facingWhenClosed") is BlockFacing face){angle=FacingAngle(face);angleInSignature=true;}
            else if(Field(behavior,"RotateYRad") is float r){angle=r;angleInSignature=true;}
            else if(b.Variant.TryGetValue("facing",out var facing))angle=FacingAngle(BlockFacing.FromCode(facing));
            else if(b.Variant.TryGetValue("side",out var side))angle=FacingAngle(BlockFacing.FromCode(side));
            // Decorate the stationary opening, not the swinging door leaf.
            low=.025f;high=.975f;
        }else if(path.StartsWith("glasspane-")||b.GetType().Name=="BlockGlassPane"){
            if(b.Variant.TryGetValue("type",out var type))angle=type=="ew"?MathF.PI/2:0;
            else angle=(b.Shape?.rotateY??0)*MathF.PI/180+MathF.PI/2;
            low=.45f;high=.55f;
        }else if(path.StartsWith("glassslab-")){
            if(b.Variant.TryGetValue("rot",out var rot))angle=FacingAngle(BlockFacing.FromCode(rot));
            // Physical slab bounds, independent of the side from which it was clicked.
            bool x=Math.Abs(MathF.Sin(angle))>.7f;var boxes=b.GetSelectionBoxes(acc,pos.BlockPos);
            if(boxes is {Length:>0}){
                angle=x?MathF.PI/2:0;
                low=Math.Clamp(boxes.Min(v=>x?v.X1:v.Z1),0,1);
                high=Math.Clamp(boxes.Max(v=>x?v.X2:v.Z2),0,1);
            }
        }else if(path.StartsWith("glass-")){low=.015f;high=.985f;}
        else {
            var boxes=b.GetSelectionBoxes(acc,pos.BlockPos);
            if(boxes is {Length:>0}){
                float x0=boxes.Min(v=>v.X1),x1=boxes.Max(v=>v.X2),z0=boxes.Min(v=>v.Z1),z1=boxes.Max(v=>v.Z2);
                if(x1-x0<z1-z0-.12f){angle=MathF.PI/2;low=Math.Clamp(x0,0,1);high=Math.Clamp(x1,0,1);}
                else if(z1-z0<x1-x0-.12f){angle=0;low=Math.Clamp(z0,0,1);high=Math.Clamp(z1,0,1);}
            }
        }
        float physical=NormalizeAngle(angle);
        // Keep a consistent left/right and front/back ordering across reversed
        // orientations; edge windows on opposite sides still have distinct planes.
        angle=physical;
        if(angle>=MathF.PI){angle-=MathF.PI;(low,high)=(1-high,1-low);}
        if(Math.Abs(angle-MathF.PI)<.035f){angle=0;(low,high)=(1-high,1-low);}
        if(Math.Abs(angle-MathF.PI/2)<.035f)angle=MathF.PI/2;
        if(Math.Abs(angle)<.035f)angle=0;
        string sig=StableCode(b)+(angleInSignature?":"+Math.Round(physical*180/MathF.PI*4):"");
        return new(group,anchor,angle,low,high,Hash(sig));
    }
    public static bool Matches(IBlockAccessor acc,CellPos pos,string group,uint signature=0)
    {
        if(!IsStructure(group))return false;
        if(signature==0)return KindAt(acc,pos)==group;
        var info=Describe(acc,pos);return info is {} v&&v.Group==group&&v.Signature==signature;
    }
    public static bool GateOpen(Block? b)=>b?.Code!=null&&Kind(b)==Fence&&(b.Code.Path.Contains("-opened-")||b.Code.Path.Contains("-open-")||b.Code.Path.EndsWith("-opened")||b.Code.Path.EndsWith("-open"));
    public static Block ClosedGate(IWorldAccessor world,Block b)
    {
        if(!GateOpen(b))return b;
        var code=b.Code.Clone();code.Path=code.Path.Replace("-opened-","-closed-").Replace("-open-","-closed-");
        if(code.Path.EndsWith("-opened"))code.Path=code.Path[..^7]+"-closed";
        if(code.Path.EndsWith("-open"))code.Path=code.Path[..^5]+"-closed";
        return world.GetBlock(code) is {BlockId:>0} closed?closed:b;
    }
}

public sealed class FrameDiscovery
{
    public const int MaxBlocks=256,MaxSites=MaxBlocks*40,MaxSpan=64;
    public TreeLayout? Result{get;private set;}
    public string Error{get;private set;}="No supported structure found.";
    private static readonly CellPos[] Horizontal=[new(1,0,0),new(-1,0,0),new(0,0,1),new(0,0,-1)];
    private static readonly CellPos Up=new(0,1,0),Down=new(0,-1,0);
    public IEnumerable<int> Scan(CellPos hit,System.Func<CellPos,FrameInfo?> read,System.Func<CellPos,bool> allowed,System.Func<CellPos,RoofPoint[]> fenceProfile,IEnumerable<CellPos> oldRoots)
    {
        if(read(hit) is not {} first||!allowed(hit))yield break;
        bool fence=first.Group==FrameBlocks.Fence;
        var along=first.Along;
        var reverse=new CellPos(-along.X,0,-along.Z);
        var dirs=fence?Horizontal.SelectMany(d=>new[]{d,d.Add(0,1,0),d.Add(0,-1,0)}).Append(Up).Append(Down).ToArray():first.IsCardinal?[along,reverse,Up,Down]:[Up,Down];
        var cells=new Dictionary<CellPos,FrameInfo>{{hit,first}};var visited=new HashSet<CellPos>{hit};var queue=new Queue<CellPos>();queue.Enqueue(hit);
        while(queue.Count>0){
            var p=queue.Dequeue();
            foreach(var d in dirs){
                var n=p.Add(d);if(!visited.Add(n))continue;
                if(read(n) is not {} v||v.Group!=first.Group||!allowed(n))continue;
                if(!fence&&(Math.Abs(v.Angle-first.Angle)>.06f||Math.Abs((v.Low+v.High)-(first.Low+first.High))>.32f))continue;
                if(cells.Count>=MaxBlocks||Math.Abs(n.X-hit.X)>MaxSpan||Math.Abs(n.Y-hit.Y)>MaxSpan||Math.Abs(n.Z-hit.Z)>MaxSpan){
                    Error="Connected structure exceeds 256 blocks or the 64-block span. Separate a section before decorating.";yield break;
                }
                cells[n]=v;queue.Enqueue(n);
            }
            yield return 0;
        }
        var previous=oldRoots.Where(cells.ContainsKey).Distinct().ToArray();
        if(previous.Length>1){Error="This connects more than one decorated structure. Separate the sections before editing.";yield break;}
        var root=previous.FirstOrDefault(cells.Keys.OrderBy(p=>p.Y).ThenBy(p=>p.X).ThenBy(p=>p.Z).First());
        if(cells.Keys.Any(p=>Math.Abs(p.X-root.X)>MaxSpan||Math.Abs(p.Y-root.Y)>MaxSpan||Math.Abs(p.Z-root.Z)>MaxSpan)){
            Error="Connected structure exceeds the anchor's supported span.";yield break;
        }
        var sites=new List<Site>();
        static byte Q(double f)=>(byte)Math.Clamp((int)Math.Round(f*255),0,255);
        foreach(var (p,info) in cells.OrderBy(k=>k.Key.Y).ThenBy(k=>k.Key.X).ThenBy(k=>k.Key.Z)){
            if(!allowed(p)){yield return 0;continue;}
            if(fence){
                if(cells.ContainsKey(p.Add(Up))){yield return 0;continue;}
                foreach(var pt in fenceProfile(p)){
                    // Follow the centerline of actual fence rails and post tops.
                    if(pt.X!=RoofGeometry.Grid[2]&&pt.Z!=RoofGeometry.Grid[2])continue;
                    bool post=pt.X==RoofGeometry.Grid[2]&&pt.Z==RoofGeometry.Grid[2];
                    sites.Add(new(p.Minus(root),post?TreeZones.Trunk:TreeZones.Branches,3,new(pt.X,pt.Y,pt.Z,pt.X,pt.Y,pt.Z),info.Signature));
                }
            }else{
                float c=MathF.Cos(info.Angle),s=MathF.Sin(info.Angle);
                // The local horizontal direction can be opposite to the chosen
                // world axis; select the correct neighboring cell for each border.
                var right=info.NormalX?new CellPos(0,0,-1):new CellPos(c>=0?1:-1,0,0);
                var left=new CellPos(-right.X,0,-right.Z);
                if(!info.IsCardinal||!cells.ContainsKey(p.Add(left)))Line(FrameMask.Left);
                if(!info.IsCardinal||!cells.ContainsKey(p.Add(right)))Line(FrameMask.Right);
                if(!cells.ContainsKey(p.Add(Up)))Line(FrameMask.Top);
                if(!cells.ContainsKey(p.Add(Down)))Line(FrameMask.Bottom);
                void Line(FrameMask side){
                    for(int i=0;i<5;i++){
                        float t=(i+.5f)/5f;
                        float u=side==FrameMask.Left?.055f:side==FrameMask.Right?.945f:t;
                        float y=side==FrameMask.Top?.945f:side==FrameMask.Bottom?.055f:.1f+.8f*t;
                        foreach(bool front in new[]{true,false}){
                            float depth=front?info.High:info.Low;
                            float x=.5f+c*(u-.5f)+s*(depth-.5f);
                            float z=.5f-s*(u-.5f)+c*(depth-.5f);
                            // Coordinates remain local to the actual host. The
                            // renderer applies a small outward normal offset.
                            byte face=info.NormalX?(byte)(front?1:0):(byte)(front==(c>=0)?5:4);
                            var zone=(TreeZones)(side|(front?FrameMask.Front:FrameMask.Back));
                            byte bx=Q(x),by=Q(y),bz=Q(z);
                            sites.Add(new(p.Minus(root),zone,face,new(bx,by,bz,bx,by,bz),info.Signature));
                        }
                    }
                }
            }
            yield return 0;
        }
        if(sites.Count==0){Error="No exposed editable frame or fence positions found.";yield break;}
        Result=new(root,first.Group,sites.ToArray(),false);
    }
}
public static class FrameDistribution
{
    public static Bulb[] Choose(TreeLayout layout,TreeOptions options)
    {
        if(!options.ValidFor(layout.Group))return [];
        var seed=(uint)options.Seed;IEnumerable<Site> query=layout.Sites;
        if(layout.Group==FrameBlocks.Fence){
            var pattern=(FencePattern)options.Zones;
            if(pattern==FencePattern.Posts)query=query.Where(s=>s.Zone==TreeZones.Trunk);
            if(pattern==FencePattern.Rails)query=query.Where(s=>s.Zone==TreeZones.Branches);
            if(pattern==FencePattern.Random){
                static uint Mix(uint v){v^=v>>16;v*=0x7feb352d;v^=v>>15;v*=0x846ca68b;return v^(v>>16);}
                query=query.Select((s,i)=>(s,order:Mix(seed+(uint)i*0x9e3779b9))).OrderBy(x=>x.order).Select(x=>x.s);
                return ToBulbs(query.Take(options.Count));
            }
        }else{
            var mask=(FrameMask)options.Zones;
            query=query.Where(s=>((FrameMask)s.Zone&mask&FrameMask.Border)!=0&&((FrameMask)s.Zone&mask&FrameMask.Faces)!=0)
                .OrderBy(s=>((FrameMask)s.Zone&FrameMask.Faces)).ThenBy(s=>((FrameMask)s.Zone&FrameMask.Border)).ThenBy(s=>s.Host.Y).ThenBy(s=>s.Host.X).ThenBy(s=>s.Host.Z);
        }
        var ordered=query.ToArray();int n=Math.Min(options.Count,ordered.Length);
        return n==0?[]:ToBulbs(Enumerable.Range(0,n).Select(i=>ordered[(int)((i+(seed%7+.5)/7d)*ordered.Length/n)]));
    }
    private static Bulb[] ToBulbs(IEnumerable<Site> sites)=>sites.Select((s,i)=>new Bulb(s.Host,s.Zone,s.Face,s.Box.X0,s.Box.Y0,s.Box.Z0,(byte)(i&3),s.Signature)).ToArray();
}
