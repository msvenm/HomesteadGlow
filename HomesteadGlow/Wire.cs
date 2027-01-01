using System.Text;
using ProtoBuf;
namespace HomesteadGlow;
[ProtoContract] public sealed class ClientMessage { [ProtoMember(1)] public byte[] Data {get;set;}=[]; }
[ProtoContract] public sealed class ServerMessage { [ProtoMember(1)] public byte[] Data {get;set;}=[]; }
internal enum Request:byte { Open=1,Apply=2,Remove=3,Nearby=4, ApplyGroup=5, Edit=6, Locate=7, StringPoint=8, StringCancel=9, KeepEditor=10, CloseEditor=11, StringUndo=12, RouteEdit=13 }
internal enum Response:byte { Layout=1,Nearby=2,Error=3,Applied=4, GroupApplied=5, Choices=6, StringStatus=7, EditorError=8, RouteEdited=9 }
public static class Wire
{
    public const int DefaultNearbyRecords=64,MaxNearbyRecords=512,MaxNearbyPacketBytes=480_000;
    // Keep at least the previous nearby editing/locator coverage even if
    // the local renderer has a lower decoration budget.
    public static int NearbyLimit(int requested)=>Math.Clamp(requested,DefaultNearbyRecords,MaxNearbyRecords);
    // Whole snapshots remain atomic; only include complete nearest records
    // within the existing client's bounded packet envelope.
    public static byte[] NearbySnapshot(IEnumerable<TreeRecord> nearest,int requested){
        int limit=NearbyLimit(requested),count=0;
        using var ms=new MemoryStream();using var w=new BinaryWriter(ms,Encoding.UTF8,true);
        w.Write((byte)Response.Nearby);w.Write((ushort)0);
        foreach(var record in nearest){
            if(count>=limit)break;
            long start=ms.Position;
            Record(w,record);
            if(ms.Position>MaxNearbyPacketBytes){ms.SetLength(start);ms.Position=start;break;}
            count++;
        }
        ms.Position=1;w.Write((ushort)count);w.Flush();
        return ms.ToArray();
    }
    public static TreeRecord[] ReadNearbySnapshot(BinaryReader r){
        if(r.BaseStream.Length>MaxNearbyPacketBytes)throw new InvalidDataException("Nearby snapshot too large");
        int count=r.ReadUInt16();if(count>MaxNearbyRecords)throw new InvalidDataException("Too many nearby decorations");
        var records=new TreeRecord[count];var keys=new HashSet<DecorationKey>();
        for(int i=0;i<count;i++){records[i]=Record(r);if(!keys.Add(records[i].Key))throw new InvalidDataException("Duplicate nearby decoration");}
        End(r);return records;
    }
    internal static byte[] Packet(byte tag,Action<BinaryWriter>? write=null)
    {
        using var ms=new MemoryStream();using var w=new BinaryWriter(ms,Encoding.UTF8,true);
        w.Write(tag);write?.Invoke(w);w.Flush();return ms.ToArray();
    }
    internal static BinaryReader Reader(byte[] data,int max)
    {
        if(data==null||data.Length==0||data.Length>max)throw new InvalidDataException("Invalid packet size");
        return new BinaryReader(new MemoryStream(data,false));
    }
    internal static void End(BinaryReader r){if(r.BaseStream.Position!=r.BaseStream.Length)throw new InvalidDataException("Trailing data");}
    internal static void Pos(BinaryWriter w,CellPos p){w.Write(p.X);w.Write(p.Y);w.Write(p.Z);}
    internal static CellPos Pos(BinaryReader r)=>new(r.ReadInt32(),r.ReadInt32(),r.ReadInt32());
    internal static void Key(BinaryWriter w,DecorationKey key){Pos(w,key.Root);Group(w,key.Group);}
    internal static DecorationKey Key(BinaryReader r)=>new(Pos(r),Group(r));
    internal static void Anchor(BinaryWriter w,StringAnchor a){Pos(w,a.Host);w.Write(a.Face);w.Write(a.X);w.Write(a.Y);w.Write(a.Z);w.Write(a.Signature);}
    internal static StringAnchor Anchor(BinaryReader r){var a=new StringAnchor(Pos(r),Face(r),r.ReadInt16(),r.ReadInt16(),r.ReadInt16(),r.ReadUInt32());if(!a.Valid)throw new InvalidDataException("Invalid string anchor");return a;}
    internal static void Sags(BinaryWriter w,IEnumerable<byte> sags){var a=sags.ToArray();w.Write((byte)a.Length);w.Write(a);}
    internal static byte[] Sags(BinaryReader r){int n=r.ReadByte();if(n>=StringSpan.MaxAnchors)throw new InvalidDataException("Too many sections");var a=r.ReadBytes(n);if(a.Length!=n||a.Any(x=>x!=StringSpan.Inherit&&(x>100||x%10!=0)))throw new InvalidDataException("Invalid section sag");return a;}
    private static void Knot(BinaryWriter w,StringKnot p){w.Write(p.X);w.Write(p.Y);w.Write(p.Z);}
    private static StringKnot Knot(BinaryReader r)=>new(r.ReadInt16(),r.ReadInt16(),r.ReadInt16());
    internal static void Wraps(BinaryWriter w,IEnumerable<StringWrap> values){
        var wraps=values.ToArray();if(wraps.Length>=StringSpan.MaxAnchors)throw new InvalidDataException("Too many wrap sections");
        w.Write((byte)wraps.Length);
        foreach(var wrap in wraps){if(!wrap.Valid)throw new InvalidDataException("Invalid wrap");
            w.Write(wrap.Count);if(wrap.Count>0)Knot(w,wrap.First);if(wrap.Count>1)Knot(w,wrap.Second);}
    }
    internal static StringWrap[] Wraps(BinaryReader r){
        int n=r.ReadByte();if(n>=StringSpan.MaxAnchors)throw new InvalidDataException("Too many wrap sections");
        var wraps=new StringWrap[n];
        for(int i=0;i<n;i++){
            byte count=r.ReadByte();if(count>2)throw new InvalidDataException("Too many corner bends");
            var wrap=new StringWrap(count,count>0?Knot(r):default,count>1?Knot(r):default);
            if(!wrap.Valid)throw new InvalidDataException("Invalid corner bend");wraps[i]=wrap;
        }
        return wraps;
    }
    private static void Span(BinaryWriter w,StringSpan? value,CellPos root){
        if(value is not {} span||!span.Valid||span.Root!=root)throw new InvalidDataException("Invalid suspended string");
        w.Write((byte)span.Count);foreach(var a in span.Anchors)Anchor(w,a);Sags(w,span.Overrides);Wraps(w,span.Wraps);
    }
    private static StringSpan Span(BinaryReader r,CellPos root,int version=13){
        StringSpan s;if(version<12){s=new StringSpan(Anchor(r),Anchor(r));}
        else{int n=r.ReadByte();if(n<2||n>StringSpan.MaxAnchors)throw new InvalidDataException("Invalid anchor count");var a=new StringAnchor[n];for(int i=0;i<n;i++)a[i]=Anchor(r);var sags=Sags(r);s=new(root,a,sags,version>=13?Wraps(r):null);}
        if(!s.Valid||s.Root!=root)throw new InvalidDataException("Invalid suspended string");return s;
    }
    private static void Rel(BinaryWriter w,CellPos p){w.Write((sbyte)p.X);w.Write((sbyte)p.Y);w.Write((sbyte)p.Z);}
    private static CellPos Rel(BinaryReader r,bool roof=false){var p=new CellPos(r.ReadSByte(),r.ReadSByte(),r.ReadSByte());
        if(roof?Math.Abs(p.X)>RoofDiscovery.MaxSpan||Math.Abs(p.Z)>RoofDiscovery.MaxSpan||Math.Abs(p.Y)>RoofDiscovery.MaxSpan:Math.Abs(p.X)>TreeDiscovery.MaxRadius||Math.Abs(p.Z)>TreeDiscovery.MaxRadius||p.Y<0||p.Y>TreeDiscovery.MaxHeight)throw new InvalidDataException("Invalid relative coordinate");return p;}
    private static void Group(BinaryWriter w,string s){if(s.Length>96)throw new InvalidDataException("Bad tree group");w.Write(s);}
    private static string Group(BinaryReader r){var s=r.ReadString();if(s.Length==0||s.Length>96)throw new InvalidDataException("Bad tree group");return s;}
    private static TreeZones Zone(BinaryReader r,string group){var z=(TreeZones)r.ReadByte();
        bool valid=FrameBlocks.IsFrame(group)?(byte)z<=63&&((FrameMask)z&FrameMask.Border)!=0&&((FrameMask)z&FrameMask.Faces)!=0:
            group==RoofBlocks.Group||SurfaceBlocks.IsSurface(group)?z!=0&&(byte)z<=7:z is TreeZones.Trunk or TreeZones.Branches or TreeZones.Canopy;
        if(!valid)throw new InvalidDataException("Invalid decoration zone");return z;}
    private static byte Face(BinaryReader r){byte f=r.ReadByte();if(f>5)throw new InvalidDataException("Invalid face");return f;}
    internal static void Options(BinaryWriter w,TreeOptions o){w.Write((ushort)o.Count);w.Write((byte)o.Zones);w.Write(o.Seed);w.Write(o.Lights.Encode());w.Write(o.DropLength);w.Write(o.Spacing);w.Write(o.Cord);w.Write((byte)o.Cable);w.Write(o.CableWidth);w.Write((byte)o.CableColor);w.Write(o.CableWhenOff);w.Write(o.CableSag);w.Write((byte)o.Shape);w.Write((byte)o.Orientation);w.Write(o.MixedBulbs);w.Write(o.BulbSizeVariation);w.Write(o.BulbShapeMask);}
    internal static TreeOptions Options(BinaryReader r,int version=15)
    {
        int count=r.ReadUInt16();var zones=(TreeZones)r.ReadByte();int seed=r.ReadInt32();byte[] raw=r.ReadBytes(version<=4?7:version==5?12:version<=9?14:version==10?16:LightSettings.EncodedLength);
        if(!LightSettings.TryDecode(raw,out var settings))throw new InvalidDataException("Invalid light settings");
        byte drop=version>=6?r.ReadByte():(byte)24,spacing=version>=6?r.ReadByte():(byte)5;byte cord=version>=6?r.ReadByte():(byte)1;
        if(cord>1)throw new InvalidDataException("Invalid cord option");
        var cable=version>=7?(CableStyle)r.ReadByte():CableStyle.Legacy;
        byte width=version>=7?r.ReadByte():(byte)100;
        var color=version>=7?(CableColor)r.ReadByte():CableColor.Brown;
        byte whenOff=version>=7?r.ReadByte():(byte)0;
        if(whenOff>1)throw new InvalidDataException("Invalid cable visibility");
        byte sag=version>=8?r.ReadByte():(byte)0;
        var shape=version>=8?(BulbShape)r.ReadByte():BulbShape.Classic;
        var orientation=version>=8?(BulbOrientation)r.ReadByte():BulbOrientation.Surface;
        byte mixed=version>=14?r.ReadByte():(byte)0,variation=version>=14?r.ReadByte():(byte)0;if(mixed>1||version==14&&variation>50)throw new InvalidDataException("Invalid bulb mix");
        byte mask=version>=15?r.ReadByte():TreeOptions.AllBulbShapes;
        var val=new TreeOptions(count,zones,seed,settings,drop,spacing,cord==1,cable,width,color,whenOff==1,sag,shape,orientation,mixed==1,variation,mask);if(!val.Valid)throw new InvalidDataException("Invalid tree settings");return val;
    }
    internal static void Layout(BinaryWriter w,TreeLayout layout)
    {
        Pos(w,layout.Root);Group(w,layout.Group);w.Write(layout.Limited);w.Write((ushort)layout.Sites.Length);
        foreach(var s in layout.Sites){Rel(w,s.Host);w.Write((byte)s.Zone);w.Write(s.Face);var b=s.Box;w.Write(b.X0);w.Write(b.Y0);w.Write(b.Z0);w.Write(b.X1);w.Write(b.Y1);w.Write(b.Z1);if(FrameBlocks.IsExtended(layout.Group))w.Write(s.Signature);if(SurfaceBlocks.IsHanging(layout.Group))w.Write(s.Clearance);}
        if(StringModel.IsString(layout.Group))Span(w,layout.Span,layout.Root);
    }
    internal static TreeLayout Layout(BinaryReader r){
        var root=Pos(r);string group=Group(r);bool limited=r.ReadBoolean();int count=r.ReadUInt16();
        bool roof=FrameBlocks.IsExtended(group);if(count>(FrameBlocks.IsStructure(group)?FrameDiscovery.MaxSites:SurfaceBlocks.IsSurface(group)?SurfaceDiscovery.MaxSites:roof?RoofDiscovery.MaxSites:TreeDiscovery.MaxSites))throw new InvalidDataException("Too many sites");
        var sites=new Site[count];for(int i=0;i<count;i++){var p=Rel(r,roof);var z=Zone(r,group);var f=Face(r);var b=new SurfaceBox(r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte());if(b.X0>b.X1||b.Y0>b.Y1||b.Z0>b.Z1)throw new InvalidDataException("Invalid surface");uint sig=roof?r.ReadUInt32():0;byte depth=SurfaceBlocks.IsHanging(group)?r.ReadByte():(byte)0;if(depth>48)throw new InvalidDataException("Invalid drop clearance");sites[i]=new(p,z,f,b,sig,depth);}
        if(StringModel.IsString(group)){if(count!=0)throw new InvalidDataException("String layout has sites");return new(root,group,sites,limited,Span(r,root));}
        return new(root,group,sites,limited);
    }
    internal static void Record(BinaryWriter w,TreeRecord record)
    {
        Pos(w,record.Root);Group(w,record.Group);Options(w,record.Options);w.Write(record.Revision);w.Write((ushort)record.Bulbs.Length);
        foreach(var b in record.Bulbs){Rel(w,b.Host);w.Write((byte)b.Zone);w.Write(b.Face);w.Write(b.X);w.Write(b.Y);w.Write(b.Z);w.Write(b.Slot);if(FrameBlocks.IsExtended(record.Group))w.Write(b.Signature);if(SurfaceBlocks.IsHanging(record.Group))w.Write(b.Drop);}
        if(record.Paid<0||record.Paid>record.Bulbs.Length)throw new InvalidDataException("Invalid paid bulb count");
        w.Write((ushort)record.Paid);
        if(StringModel.IsString(record.Group))Span(w,record.Span,record.Root);
    }
    internal static TreeRecord Record(BinaryReader r,int version=15,bool migrate=false)
    {
        var root=Pos(r);string group=Group(r);if(migrate)group=LegacyMigration.NormalizeSavedGroup(group);var opts=Options(r,version);long rev=r.ReadInt64();int count=r.ReadUInt16();if(count>TreeOptions.MaxBulbs)throw new InvalidDataException("Too many bulbs");
        bool roof=(version>=9&&StringModel.IsString(group))||(version>=3&&group==RoofBlocks.Group)||(version>=4&&FrameBlocks.IsStructure(group))||(version>=6&&SurfaceBlocks.IsSurface(group));
        if(StringModel.IsString(group)&&version<9||FrameBlocks.IsStructure(group)&&version<4||SurfaceBlocks.IsSurface(group)&&version<6||!opts.ValidFor(group))throw new InvalidDataException("Invalid decoration settings");
        var bulbs=new Bulb[count];for(int i=0;i<count;i++){var p=Rel(r,roof);var z=Zone(r,group);var f=Face(r);byte x=r.ReadByte(),y=r.ReadByte(),zz=r.ReadByte(),slot=r.ReadByte();if(slot>3)throw new InvalidDataException("Invalid color slot");uint sig=roof?r.ReadUInt32():0;byte drop=SurfaceBlocks.IsHanging(group)?r.ReadByte():(byte)0;if(SurfaceBlocks.IsHanging(group)&&(drop<4||drop>opts.DropLength||drop%4!=0))throw new InvalidDataException("Invalid hanging bulb drop");bulbs[i]=new(p,z,f,x,y,zz,slot,sig,drop);}
        int paid=version>=2?r.ReadUInt16():0;if(paid>count)throw new InvalidDataException("Invalid paid bulb count");
        if(StringModel.IsString(group)){var span=Span(r,root,version);if(!StringModel.Choose(span,opts).AsSpan().SequenceEqual(bulbs))throw new InvalidDataException("Invalid saved string geometry");return new(root,group,opts,bulbs,rev,paid,span);}
        return new(root,group,opts,bulbs,rev,paid);
    }
    public static byte[] Save(IEnumerable<TreeRecord> records)
    {
        var arr=records.ToArray();if(arr.Length>TreeRegistry.MaxRecords)throw new InvalidDataException("Too many records");
        return Packet(15,w=>{w.Write(arr.Length);foreach(var record in arr)Record(w,record);});
    }
    public static TreeRecord[] Load(byte[] data)
    {
        using var r=Reader(data,8_000_000);byte version=r.ReadByte();if(version!=1&&version!=2&&version!=3&&version!=4&&version!=5&&version!=6&&version!=7&&version!=8&&version!=9&&version!=10&&version!=11&&version!=12&&version!=13&&version!=14&&version!=15)throw new InvalidDataException("Unsupported save version");
        int count=r.ReadInt32();if(count<0||count>TreeRegistry.MaxRecords)throw new InvalidDataException("Invalid record count");
        var arr=new TreeRecord[count];for(int i=0;i<count;i++)arr[i]=Record(r,version,true);End(r);return arr;
    }
}
/// <summary>Chunk-cell spatial index, not a scan of all decorated trees.</summary>
public sealed class TreeRegistry
{
    public const int MaxRecords=2048;
    private readonly Dictionary<DecorationKey,TreeRecord> records=new();
    private readonly Dictionary<(int X,int Z),HashSet<DecorationKey>> cells=new();
    private readonly Dictionary<CellPos,HashSet<DecorationKey>> hosts=new();
    private static (int,int) Chunk(CellPos p)=>(p.X>>5,p.Z>>5);
    public IEnumerable<TreeRecord> All=>records.Values;
    public int Count=>records.Count;
    public bool TryGet(DecorationKey key,out TreeRecord? record)=>records.TryGetValue(key,out record);
    public bool TryGet(CellPos p,string group,out TreeRecord? record)=>TryGet(new DecorationKey(p,group),out record);
    // Compatibility helper for the older unit tests and callers where only one
    // decoration occupies an anchor. Production edits always use the full key.
    public bool TryGet(CellPos p,out TreeRecord? record){record=AtHost(p).FirstOrDefault(r=>r.Root==p);return record!=null;}
    public bool Put(TreeRecord r)
    {
        var key=r.Key;
        if(!records.ContainsKey(key)&&records.Count>=MaxRecords)return false;
        if(records.TryGetValue(key,out var previous))UnindexHosts(previous);
        records[key]=r;
        foreach(var host in Hosts(r)){if(!hosts.TryGetValue(host,out var set))hosts[host]=set=new();set.Add(key);}
        if(!cells.TryGetValue(Chunk(r.Root),out var roots))cells[Chunk(r.Root)]=roots=new();
        roots.Add(key);return true;
    }
    public bool UpdateLights(DecorationKey key,long expectedRevision,LightSettings settings,long revision)
    {
        if(!settings.Valid||!records.TryGetValue(key,out var record)||record.Revision!=expectedRevision)return false;
        records[key]=record with{Options=record.Options with{Lights=settings},Revision=revision};
        return true;
    }
    public bool UpdateLights(CellPos p,long expectedRevision,LightSettings settings,long revision)=>TryGet(p,out var r)&&UpdateLights(r!.Key,expectedRevision,settings,revision);
    public bool Remove(DecorationKey key)
    {
        if(!records.Remove(key,out var old))return false;
        UnindexHosts(old);
        var k=Chunk(key.Root);if(cells.TryGetValue(k,out var set)){set.Remove(key);if(set.Count==0)cells.Remove(k);}
        return true;
    }
    public bool Remove(CellPos p)=>TryGet(p,out var r)&&Remove(r!.Key);
    private static IEnumerable<CellPos> Hosts(TreeRecord r)=>StringModel.Hosts(r);
    private void UnindexHosts(TreeRecord r)
    {
        foreach(var host in Hosts(r))if(hosts.TryGetValue(host,out var roots)){roots.Remove(r.Key);if(roots.Count==0)hosts.Remove(host);}
    }
    public TreeRecord[] AtHost(CellPos pos)=>hosts.TryGetValue(pos,out var roots)?roots.Select(root=>records[root]).ToArray():[];
    public TreeRecord[] Near(CellPos p,int radius,int limit=64,Func<TreeRecord,bool>? filter=null)
    {
        var result=new List<TreeRecord>();long range=(long)radius*radius;
        for(int x=(p.X-radius)>>5;x<=(p.X+radius)>>5;x++)
        for(int z=(p.Z-radius)>>5;z<=(p.Z+radius)>>5;z++)
            if(cells.TryGetValue((x,z),out var set))
                foreach(var k in set)if(k.Root.Hdist2(p)<=range&&(filter==null||filter(records[k])))result.Add(records[k]);
        return result.OrderBy(r=>r.Root.Dist2(p)).Take(limit).ToArray();
    }
}
