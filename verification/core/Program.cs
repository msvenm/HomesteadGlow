using HomesteadGlow;
var map=new Dictionary<CellPos,TreeCell>();
TreeCell wood=new("pine",TreeKind.Wood,false,true,SurfaceBox.Full);
TreeCell branch=wood with{Vertical=false};
TreeCell twig=new("pine",TreeKind.Branchy,false,false,SurfaceBox.Foliage);
TreeCell leaf=new("pine",TreeKind.Foliage,false,false,SurfaceBox.Foliage);
TreeCell air=new("",TreeKind.None,true,false,SurfaceBox.Full);
var root=new CellPos(100,50,100);
void Put(int x,int y,int z,TreeCell b)=>map[root.Add(x,y,z)]=b;
for(int y=0;y<8;y++)Put(0,y,0,wood);
for(int x=1;x<5;x++)Put(x,4,0,branch);
for(int z=-3;z<=3;z++)if(z!=0)Put(1,5,z,twig);
for(int x=-4;x<=4;x++)for(int z=-4;z<=4;z++)if(Math.Abs(x)+Math.Abs(z)<=5&&!(x==0&&z==0))Put(x,7,z,leaf);
Put(0,6,1,leaf);Put(1,6,1,leaf);Put(1,6,0,leaf);
Put(0,1,1,new("",TreeKind.None,false,true,SurfaceBox.Full)); // placed log
Put(1,2,0,new("oak",TreeKind.Wood,false,true,SurfaceBox.Full)); // foreign species
TreeCell? Read(CellPos p)=>map.TryGetValue(p,out var cell)?cell:air;
TreeLayout Scan(CellPos p,System.Func<CellPos,bool>? allowed=null){
 var scanner=new TreeDiscovery();
 foreach(var _ in scanner.Scan(p,Read,allowed??(_=>true))){}
 return scanner.Result??throw new Exception(scanner.Error);
}
var layout=Scan(root.Add(0,3,0));
if(layout.Root!=root)throw new Exception("Wrong root");
if(Scan(root.Add(3,4,0)).Root!=root||Scan(root.Add(2,7,0)).Root!=root)throw new Exception("Root differs from branch or leaf");
if(layout.Sites.Any(s=>s.Host==new CellPos(0,1,1)||s.Host==new CellPos(1,2,0)))throw new Exception("Foreign or placed wood included");
var filtered=Scan(root,p=>p!=root.Add(0,2,0));if(filtered.Sites.Any(s=>s.Host==new CellPos(0,2,0)))throw new Exception("Permission filter");
var options=new TreeOptions(256,TreeZones.All,123,LightSettings.Default);
for(int zone=1;zone<=7;zone++)for(int count=1;count<=256;count+=15){
 var o=options with{Count=count,Zones=(TreeZones)zone};var bulbs=TreeDistribution.Choose(layout,o);
 if(bulbs.Length!=Math.Min(count,layout.Sites.Count(s=>(s.Zone&o.Zones)!=0))||bulbs.Any(b=>(b.Zone&o.Zones)==0)||!bulbs.SequenceEqual(TreeDistribution.Choose(layout,o))||bulbs.GroupBy(b=>(b.Host,b.Face)).Any(g=>g.Count()>1))throw new Exception("Selection mismatch");
}
var a=TreeDistribution.Choose(layout,options);var b=TreeDistribution.Choose(layout,options with{Seed=124});if(a.SequenceEqual(b))throw new Exception("No randomization");
var rec=new TreeRecord(root,layout.Group,options,a,4);var rr=Wire.Load(Wire.Save([rec])).Single();
if(rr.Root!=rec.Root||rr.Options!=rec.Options||!rr.Bulbs.SequenceEqual(rec.Bulbs))throw new Exception("Save roundtrip");
var registry=new TreeRegistry();registry.Put(rec);registry.Put(rec with{Root=root.Add(1000,0,0)});if(registry.Near(root,112).Length!=1)throw new Exception("Spatial index");
registry.Remove(root);if(registry.Near(root,112).Length!=0)throw new Exception("Removal");
for(byte color=1;color<=15;color++){
 var s=options.Lights with{Colors=color};if(!LightSettings.TryDecode(s.Encode(),out var read)||read!=s)throw new Exception("Palette");
}
Console.WriteLine($"PASS {layout.Sites.Length} sites; trunk/branch/leaf aiming; placed and foreign species rejected; claim filtering; 126 section/amount combinations; stable seeds; save roundtrip and proximity index; all 15 palettes.");

// Exhaustive invariant checks across survival or creative counts and paid states.
for(int old=0;old<=256;old++)
for(int paid=0;paid<=old;paid++)
for(int next=0;next<=256;next++)
foreach(bool creative in new[]{false,true}){
    var plan=LightEconomy.Plan(old,paid,next,creative);
    if(plan.Paid<0||plan.Paid>next||plan.Refund>paid||plan.Cost<0||plan.Refund<0||
       plan.Cost!=((creative)?0:Math.Max(0,next-old))||
       (creative?plan.Refund!=0:plan.Paid!=paid+plan.Cost-plan.Refund))
        throw new Exception("Economy invariant failure");
}
var paidRec=rec with{Paid=20};
if(Wire.Load(Wire.Save([paidRec])).Single().Paid!=20)throw new Exception("Paid count roundtrip failed");
Console.WriteLine("PASS paid-light arithmetic and persistence across all supported counts.");

// Synthetic roof distribution: even lanes with stable seeds, distinct material
// signature and signed coordinates in the extended save format, plus direct reverse host index.
var roofSites=new List<Site>();
for(int x=-2;x<=2;x++)for(int z=-2;z<=2;z++)
foreach(byte px in RoofGeometry.Grid)foreach(byte pz in RoofGeometry.Grid){
 var zone=TreeZones.Trunk|(x==-2||x==2||z==-2||z==2?TreeZones.Branches:0)|(z==0?TreeZones.Canopy:0);
 roofSites.Add(new(new CellPos(x,-1,z),zone,3,new SurfaceBox(px,98,pz,px,98,pz),42));
}
var roofLayout=new TreeLayout(root.Add(0,10,0),RoofBlocks.Group,roofSites.ToArray(),false);
for(int pattern=1;pattern<=7;pattern++){
 var opt=options with{Count=200,Zones=(TreeZones)pattern};
 var lights=TreeDistribution.Choose(roofLayout,opt);
 if(lights.Length==0||lights.Length>200||lights.Length!=lights.Distinct().Count()||!lights.SequenceEqual(TreeDistribution.Choose(roofLayout,opt)))throw new Exception("Roof selection");
 if(pattern==4&&lights.Select(b=>b.Host.Z*256+b.Z).Distinct().Count()!=1)throw new Exception("Roof single E-W");
 if(pattern==5&&lights.Select(b=>b.Host.X*256+b.X).Distinct().Count()!=1)throw new Exception("Roof single N-S");
 var roofRec=new TreeRecord(roofLayout.Root,roofLayout.Group,opt,lights,8,Math.Min(16,lights.Length));
 var decoded=Wire.Load(Wire.Save([rec,roofRec])).Single(r=>r.Group==RoofBlocks.Group);
 if(!decoded.Bulbs.SequenceEqual(lights)||decoded.Paid!=roofRec.Paid)throw new Exception("Roof wire format");
 registry.Put(roofRec);
 if(!registry.AtHost(roofRec.Root.Add(lights[0].Host)).Any(r=>r.Root==roofRec.Root))throw new Exception("Host index");
 registry.Remove(roofRec.Root);
 if(registry.AtHost(roofRec.Root.Add(lights[0].Host)).Any(r=>r.Root==roofRec.Root))throw new Exception("Host cleanup");
}
Console.WriteLine("PASS seven roof patterns, negative roof-relative coordinates, mixed save and reverse host indexing.");

// Connected frames: perimeter without internal seams, independent sides/faces,
// deterministic redistribution, claims and safe rejection of oversized regions.
var frameMap=new Dictionary<CellPos,FrameInfo>();
for(int x=0;x<3;x++)for(int y=0;y<2;y++){
 var p=root.Add(x,y,0);frameMap[p]=new(FrameBlocks.Window,p,0,.42f,.58f,77);
}
TreeLayout ScanFrame(CellPos hit,System.Func<CellPos,bool>? allowed=null){
 var scanner=new FrameDiscovery();
 foreach(var _ in scanner.Scan(hit,p=>frameMap.TryGetValue(p,out var info)?info:null,allowed??(_=>true),_=>[],[])){}
 return scanner.Result??throw new Exception(scanner.Error);
}
var frameLayout=ScanFrame(root.Add(2,1,0));
if(frameLayout.Root!=root||frameLayout.Sites.Length!=100)throw new Exception("Frame perimeter");
foreach(var site in frameLayout.Sites){
 var edge=(FrameMask)site.Zone&FrameMask.Border;
 if(edge==FrameMask.Left&&site.Host.X!=0||edge==FrameMask.Right&&site.Host.X!=2||edge==FrameMask.Top&&site.Host.Y!=1||edge==FrameMask.Bottom&&site.Host.Y!=0)throw new Exception("Frame seam");
}
for(int mask=1;mask<=63;mask++){
 var opt=options with{Count=32,Zones=(TreeZones)mask};
 var lights=TreeDistribution.Choose(frameLayout,opt);
 bool valid=(mask&15)!=0&&(mask&48)!=0;
 if(valid!=(lights.Length>0)||lights.Any(b=>((byte)b.Zone&mask&15)==0||((byte)b.Zone&mask&48)==0)||!lights.SequenceEqual(TreeDistribution.Choose(frameLayout,opt)))throw new Exception("Frame mask");
 if(valid){
  var frameRec=new TreeRecord(root,FrameBlocks.Window,opt,lights,9,lights.Length);
  var decoded=Wire.Load(Wire.Save([frameRec])).Single();
  if(decoded.Options!=opt||decoded.Paid!=lights.Length||!decoded.Bulbs.SequenceEqual(lights))throw new Exception("Frame v4 roundtrip");
 }
}
var bounded=ScanFrame(root,p=>p.X!=root.X+2);
if(bounded.Sites.Any(s=>s.Host.X==2))throw new Exception("Frame claim filter");
Console.WriteLine("PASS 3×2 connected frame perimeter, all 63 side/face masks, v4 save, claim filter.");

// Appearance migration and extended settings (all color masks, all effects).
for(int color=0;color<=LightPalette.All;color++){
 var palette=LightPalette.Pack((ushort)color);int active=color==0?15:color;
 var expected=Enumerable.Range(0,9).Where(i=>(active&(1<<i))!=0).ToArray();
 if(palette.Count!=expected.Length||Enumerable.Range(0,palette.Count).Any(i=>LightPalette.Index(palette,i)!=expected[i]))throw new Exception("Palette packing "+color);
 for(int mode=0;mode<LightSettings.ModeCount;mode++){
    var s=new LightSettings((LightMode)mode,SyncMode.Group,7,175,85,(ushort)color,175,true,LightSchedule.Night,AnimationAxis.NorthSouth);
    if(!LightSettings.TryDecode(s.Encode(),out var decoded)||decoded!=s)throw new Exception("Extended light settings");
 }
}
byte[] legacyBytes=[2,4,0,3,100,75,12];
if(!LightSettings.TryDecode(legacyBytes,out var legacy)||legacy!=new LightSettings(LightMode.Chase,SyncMode.Individual,3,100,75,12))throw new Exception("Legacy light defaults");
if(!LightSettings.TryDecode([1,2,0,0,100,75],out var first)||first!=LightSettings.Default)throw new Exception("Legacy v1 codec");
var newest=new LightSettings(LightMode.ColorWave,SyncMode.Group,3,175,90,511,200,true,LightSchedule.Night,AnimationAxis.Height);
var enc=newest.Encode();
foreach(var (index,value) in new (int,byte)[]{(1,15),(2,3),(3,8),(4,24),(5,101),(7,2),(8,76),(9,2),(10,3),(11,4),(12,101),(13,101)}){
 var invalid=(byte[])enc.Clone();invalid[index]=value;
 if(LightSettings.TryDecode(invalid,out _))throw new Exception("Malformed extended settings accepted "+index);
}
var upgraded=rec with{Options=rec.Options with{Lights=newest},Paid=20};
var again=Wire.Load(Wire.Save([upgraded])).Single();
if(again.Options.Lights!=newest||again.Paid!=20||!again.Bulbs.SequenceEqual(upgraded.Bulbs)||Wire.Save([upgraded])[0]!=15)throw new Exception("v5 appearance persistence");
// Construct a previous v4 record directly from the v5 serialization with the
// exact legacy 7-byte LightSettings payload replacing the encoded settings.
var legacyRecord=rec with{Options=rec.Options with{Lights=legacy},Paid=17};
var currentBytes=Wire.Save([legacyRecord]);
using(var br=new BinaryReader(new MemoryStream(currentBytes))){
 br.ReadByte();br.ReadInt32();br.ReadInt32();br.ReadInt32();br.ReadInt32();br.ReadString();br.ReadUInt16();br.ReadByte();br.ReadInt32();
 int pos=(int)br.BaseStream.Position;var v4=currentBytes.Take(pos).Concat(legacyBytes).Concat(currentBytes.Skip(pos+LightSettings.EncodedLength+13)).ToArray();v4[0]=4;
 var restored=Wire.Load(v4).Single();
 if(restored.Options.Lights!=legacy||restored.Paid!=17||!restored.Bulbs.SequenceEqual(rec.Bulbs))throw new Exception("v4 migration");
}
if(newest.SolarFactor(-.5f)!=1||newest.SolarFactor(.5f)!=0||Math.Abs(newest.SolarFactor(0)-.5f)>.001||
 (newest with{Schedule=LightSchedule.Day}).SolarFactor(.5f)!=1||(newest with{Schedule=LightSchedule.Always}).SolarFactor(.9f)!=1)throw new Exception("Astronomical scheduling");
foreach(var axis in Enum.GetValues<AnimationAxis>()){
 var record=upgraded with{Options=upgraded.Options with{Lights=newest with{Axis=axis}}};
 var coords=AnimationCoordinates.Build(record);
 if(coords.Length!=record.Bulbs.Length||coords.Any(x=>x<0||x>1||!float.IsFinite(x)))throw new Exception("Invalid animation axis");
 if(axis==AnimationAxis.Height){
  var sorted=record.Bulbs.Select((b,i)=>(h:b.Host.Y*255+b.Y,i)).OrderBy(v=>v.h).ToArray();
  if(sorted.Zip(sorted.Skip(1)).Any(pair=>coords[pair.First.i]>coords[pair.Second.i]))throw new Exception("Height path order");
 }
}
var preset=new LightPresetConfig();
for(int i=0;i<LightPresetConfig.Slots;i++){
 if(!preset.Store(i,newest with{Group=(byte)i})||!preset.TryLoad(i,out var val)||val!=newest with{Group=(byte)i})throw new Exception("Preset roundtrip");
}
preset.Saved[0]="not base64";preset.Normalize();
if(preset.TryLoad(0,out _)||!preset.TryLoad(1,out _))throw new Exception("Preset validation");
var groups=new TreeRegistry();
var gr=upgraded with{Root=root,Revision=12};
groups.Put(gr);groups.Put(gr with{Root=root.Add(10,0,0),Revision=13});
groups.Put(gr with{Root=root.Add(100,0,0)});
groups.Put(gr with{Root=root.Add(0,40,0)});
groups.Put(gr with{Root=root.Add(2,0,0),Options=gr.Options with{Lights=newest with{Group=2}}});
groups.Put(gr with{Root=root.Add(3,0,0),Options=gr.Options with{Lights=newest with{Sync=SyncMode.Global}}});
var targets=GroupLighting.Targets(groups,root,32,3);
if(targets.Length!=2||targets.Any(t=>t.Options.Lights.Group!=3))throw new Exception("Group scope");
if(groups.UpdateLights(root,11,newest,14)||!groups.UpdateLights(root,12,newest with{Mode=LightMode.Twinkle},14))throw new Exception("Group revision guard");
if(!groups.TryGet(root,out var modified)||modified!.Paid!=gr.Paid||!ReferenceEquals(modified.Bulbs,gr.Bulbs)||modified.Options.Count!=gr.Options.Count||!groups.AtHost(root.Add(gr.Bulbs[0].Host)).Any(r=>r.Root==root))throw new Exception("Group changed geometry/payment");
Console.WriteLine("PASS 512 palettes × 15 modes, strict codec, v4 migration/v8 roundtrip, celestial schedules, four animation axes, six persistent preset slots, group radius/revision/geometry/payment invariants.");

var old5=newest.Encode().Take(12).ToArray();old5[0]=3;
if(!LightSettings.TryDecode(old5,out var old5Light)||old5Light!=newest)throw new Exception("v5 settings compatibility");
var ceilLayout=new TreeLayout(root,SurfaceBlocks.Ceiling,roofSites.Select(s=>s with{Face=2}).ToArray(),false);
var hangGroup=SurfaceBlocks.Hanging(4);
var edgeSites=Enumerable.Range(0,20).Select(i=>new Site(new(i/5,0,0),TreeZones.Trunk,4,new(RoofGeometry.Grid[i%5],0,0,RoofGeometry.Grid[i%5],0,0),77,(byte)(i%4==0?8:48))).ToArray();
var hangLayout=new TreeLayout(root,hangGroup,edgeSites,false);
for(int pat=1;pat<=7;pat++){var o=options with{Count=200,Zones=(TreeZones)pat};var bs=TreeDistribution.Choose(ceilLayout,o);if(bs.Length==0||bs.Length>200||bs.Distinct().Count()!=bs.Length||!bs.SequenceEqual(TreeDistribution.Choose(ceilLayout,o)))throw new Exception("Ceiling pattern "+pat);}
for(int pat=1;pat<=4;pat++)for(byte d=4;d<=48;d+=4)for(byte sp=1;sp<=10;sp++){
 var o=options with{Count=64,Zones=(TreeZones)pat,DropLength=d,Spacing=sp};
 var bs=TreeDistribution.Choose(hangLayout,o);
 if(bs.Length==0||bs.Length>64||!bs.SequenceEqual(TreeDistribution.Choose(hangLayout,o))||bs.GroupBy(b=>(b.Host,b.X,b.Drop)).Any(g=>g.Count()>1)||bs.Any(b=>b.Drop>d||b.Drop%4!=0||b.Drop>edgeSites.Single(s=>s.Host==b.Host&&s.Box.X0==b.X).Clearance))throw new Exception("Hanging pattern/clearance "+pat);
}
var co=options with{Count=12,Zones=(TreeZones)CeilingPattern.RowsEW,Lights=newest with{TrailLength=80,TrailStrength=90}};
var ho=co with{Zones=(TreeZones)HangingPattern.Icicle,DropLength=40,Spacing=2,Cord=false};
var cr=new TreeRecord(root,SurfaceBlocks.Ceiling,co,TreeDistribution.Choose(ceilLayout,co),71,3);
var hr=new TreeRecord(root,hangGroup,ho,TreeDistribution.Choose(hangLayout,ho),72,4);
var multi=new TreeRegistry();multi.Put(cr);multi.Put(hr);multi.Put(rec);
var decodedMulti=Wire.Load(Wire.Save(multi.All));if(decodedMulti.Length!=3||decodedMulti.Any(r=>!multi.TryGet(r.Key,out var v)||v!.Options!=r.Options||v.Paid!=r.Paid||!v.Bulbs.SequenceEqual(r.Bulbs)))throw new Exception("Composite-key save/persistence");
if(!multi.Remove(cr.Key)||multi.Count!=2||!multi.TryGet(hr.Key,out _))throw new Exception("Independent removal");
Console.WriteLine("PASS 7 ceiling layouts, 480 hanging pattern/length/spacing combinations, deterministic drops, clearance, v5 codec, v8 composite-key persistence and independent removal.");

// Interaction tests: no item-free creation, exact face/group and a locator
// that finds occupied hosts even when the record's canonical anchor is far away.
void Require(bool ok,string detail){if(!ok)throw new Exception(detail);}
Require(!DecorationSelection.IsLight(null)&&!DecorationSelection.IsLight(new Vintagestory.API.Common.AssetLocation("game:stick")),"Nonlight item recognized");
foreach(var code in new[]{LightInventory.Code,LightInventory.RoofCode,LightInventory.CeilingCode,LightInventory.HangingCode,LightInventory.FrameCode,LightInventory.FenceCode})
    Require(DecorationSelection.IsLight(code),"Crafted item not recognized");
Require(DecorationSelection.HoldsFor(LightInventory.HangingCode,hangGroup)&&!DecorationSelection.HoldsFor(LightInventory.CeilingCode,hangGroup),"Wrong held type");
Require(DecorationSelection.NearestEdge(.01,.5)==0&&DecorationSelection.NearestEdge(.99,.5)==1&&DecorationSelection.NearestEdge(.5,.01)==4&&DecorationSelection.NearestEdge(.5,.99)==5,"Edge selection");
Require(DecorationSelection.FaceMatches(hr,root,4,.5,.5)&&!DecorationSelection.FaceMatches(hr,root,5,.5,.5),"Hanging face filter");
Require(DecorationSelection.FaceMatches(cr,root,2,.5,.5)&&!DecorationSelection.FaceMatches(cr,root,3,.5,.5),"Ceiling face filter");
var nearRegistry=new TreeRegistry();
var farRecord=hr with{Root=root.Add(-50,0,0),Bulbs=[new(new(50,0,0),TreeZones.Trunk,4,128,0,0,0,77,32)]};
nearRegistry.Put(cr);nearRegistry.Put(hr);nearRegistry.Put(farRecord);
var nearest=DecorationSelection.Nearby(nearRegistry,root,p=>root.Dist2(p)<=49,(r,p)=>true);
Require(nearest.Length==3&&nearest.Any(c=>c.Record.Key==farRecord.Key&&c.Host==root),"Remote anchor not found by nearby occupied host");
Require(DecorationSelection.Nearby(nearRegistry,root,p=>root.Dist2(p)<=49,(r,p)=>r.Key!=hr.Key).All(c=>c.Record.Key!=hr.Key),"Permission ignored");
Require(DecorationSelection.ContainsHost(farRecord,root)&&!DecorationSelection.ContainsHost(farRecord,root.Add(0,0,1)),"Host validation");
var local=DecorationSelection.LocalCenter(farRecord,farRecord.Bulbs[0]);
var eye=new Vintagestory.API.MathTools.Vec3d(farRecord.Root.X+local.X,farRecord.Root.Y+local.Y+1,farRecord.Root.Z+local.Z-2);
var direction=new Vintagestory.API.MathTools.Vec3d(0,0,1);
var picked=DecorationSelection.Aim([farRecord],eye,direction,6,(r,p)=>true);
Require(picked?.Record.Key==farRecord.Key&&picked.Host==root,"Ray missed hanging section without an aimed block");
Require(DecorationSelection.Aim([farRecord],eye,direction,1,(r,p)=>true)==null,"Ray ignored foreground occlusion");
Require(DecorationSelection.Aim([farRecord],eye,direction,6,(r,p)=>false)==null,"Ray ignored host rejection");
Require(DecorationSelection.Aim([farRecord],new Vintagestory.API.MathTools.Vec3d(eye.X+2,eye.Y,eye.Z),direction,6,(r,p)=>true)==null,"Ray selected empty space");
Require(nearRegistry.Remove(hr.Key)&&nearRegistry.TryGet(cr.Key,out _)&&nearRegistry.TryGet(farRecord.Key,out _),"Removing hanging altered other decorations");
Console.WriteLine("PASS correct held items, face and nearest-edge routing, remote-root locator, permissions, hanging cord ray, blocked/miss rejection and exact independent removal.");

// Cable migration and invariants. Legacy v6 retains solid brown hanging
// cable if enabled; other decorations remain entirely cable-free.
Require(hr.Options.EffectiveCable(hr.Group)==CableStyle.Off,"Disabled legacy hanging cord changed");
var legacyHanging=hr with{Options=hr.Options with{Cord=true}};
Require(legacyHanging.Options.EffectiveCable(legacyHanging.Group)==CableStyle.Solid&&cr.Options.EffectiveCable(cr.Group)==CableStyle.Off,"Legacy geometry changed");
byte[] Legacy13(TreeRecord r){
 var current=Wire.Save([r]);using var rd=new BinaryReader(new MemoryStream(current));
 rd.ReadByte();rd.ReadInt32();rd.ReadInt32();rd.ReadInt32();rd.ReadInt32();rd.ReadString();rd.ReadUInt16();rd.ReadByte();rd.ReadInt32();
 int at=(int)rd.BaseStream.Position+LightSettings.EncodedLength+10;
 var pre=current.Take(at).Concat(current.Skip(at+3)).ToArray();pre[0]=13;return pre;
}
byte[] Legacy12(TreeRecord r){
 var current=Legacy13(r);
 if(r.Span is {} span){
  Require(span.Wraps.All(w=>w.Count==0),"Not a legacy route");
  current=current[..^(span.Count)]; // wrap section count + one zero per section
 }
 current[0]=12;return current;
}
byte[] Legacy11(TreeRecord r){
 var current=Legacy12(r);
 if(r.Span is {} span){
  Require(span.Count==2&&span.Root==span.A.Host&&span.Override(0)==StringSpan.Inherit,"Not a legacy route");
  // Ends with [count][two 23-byte anchors][sag count][inherit].
  current=current.Take(current.Length-49).Concat(current.Skip(current.Length-48).Take(46)).ToArray();
 }
 current[0]=11;return current;
}
byte[] LegacySave9(TreeRecord r){
 var current=Legacy11(r);using var rd=new BinaryReader(new MemoryStream(current));
 rd.ReadByte();rd.ReadInt32();rd.ReadInt32();rd.ReadInt32();rd.ReadInt32();rd.ReadString();rd.ReadUInt16();rd.ReadByte();rd.ReadInt32();
 int at=(int)rd.BaseStream.Position;var pre=current.Take(at+14).Concat(current.Skip(at+17)).ToArray();pre[0]=9;pre[at]=4;return pre;
}
var v8=LegacySave9(legacyHanging);int cableOffset;
using(var reader=new BinaryReader(new MemoryStream(v8))){
 reader.ReadByte();reader.ReadInt32();reader.ReadInt32();reader.ReadInt32();reader.ReadInt32();reader.ReadString();reader.ReadUInt16();reader.ReadByte();reader.ReadInt32();
 cableOffset=(int)reader.BaseStream.Position+14+3;
}
var v7=v8.Take(cableOffset+4).Concat(v8.Skip(cableOffset+7)).ToArray();v7[0]=7;
var from7=Wire.Load(v7).Single();
Require(from7.Options==legacyHanging.Options&&from7.Bulbs.SequenceEqual(legacyHanging.Bulbs),"v7 migration");
var v6=v7.Take(cableOffset).Concat(v7.Skip(cableOffset+4)).ToArray();v6[0]=6;
var migrated=Wire.Load(v6).Single();
Require(migrated.Options==legacyHanging.Options&&migrated.Bulbs.SequenceEqual(legacyHanging.Bulbs)&&migrated.Paid==legacyHanging.Paid,"v6 cable defaults");
var custom=hr with{Options=hr.Options with{Cable=CableStyle.Flat,CableWidth=175,CableColor=CableColor.Green,CableWhenOff=true,CableSag=70,Shape=BulbShape.Candle,Orientation=BulbOrientation.Downward}};
var persisted=Wire.Load(Wire.Save([custom])).Single();
Require(persisted.Options==custom.Options&&persisted.Paid==custom.Paid&&persisted.Bulbs.SequenceEqual(custom.Bulbs),"Cable style/color/width/dark visibility save");
foreach(var (offset,bad) in new (int,byte)[]{(0,4),(1,49),(1,51),(2,6),(3,2),(4,101),(4,11),(5,4),(6,3)}){
 var malformed=(byte[])v8.Clone();malformed[cableOffset+offset]=bad;
 bool rejected=false;try{Wire.Load(malformed);}catch(InvalidDataException){rejected=true;}
 Require(rejected,"Invalid cable data accepted");
}
var cableOn=legacyHanging with{Options=legacyHanging.Options with{Cable=CableStyle.Flat}};
var allValid=Enumerable.Repeat(true,cableOn.Bulbs.Length).ToArray();
var hangingCables=CableGeometry.Build(cableOn,allValid);
int strandCount=cableOn.Bulbs.GroupBy(b=>(b.Host,b.Face,b.X,b.Y,b.Z)).Count();
Require(hangingCables.Count(s=>Math.Abs(s.A.X-s.B.X)<.0001f&&Math.Abs(s.A.Z-s.B.Z)<.0001f&&s.A.Y>s.B.Y)==strandCount,"One vertical cable per strand");
Require(hangingCables.Length==strandCount*2-1,"Horizontal feeder missing");
Require(CableGeometry.Build(cableOn with{Options=cableOn.Options with{Cable=CableStyle.Off}},allValid).Length==0,"Off emits geometry");
Require(hangingCables.SequenceEqual(CableGeometry.Build(cableOn with{Options=cableOn.Options with{Cable=CableStyle.Solid}},allValid)),"2D/3D route differs");
var sampleBulbs=new[]{new Bulb(new(0,0,0),TreeZones.Trunk,2,128,0,128,0,77),new Bulb(new(1,0,0),TreeZones.Trunk,2,128,0,128,1,77),new Bulb(new(2,0,0),TreeZones.Trunk,2,128,0,128,2,77),new Bulb(new(0,0,1),TreeZones.Trunk,2,128,0,128,3,77),new Bulb(new(1,0,1),TreeZones.Trunk,2,128,0,128,0,77)};
var rowRec=cr with{Bulbs=sampleBulbs,Options=cr.Options with{Cable=CableStyle.Flat,Zones=(TreeZones)CeilingPattern.RowsEW}};
var vv=Enumerable.Repeat(true,sampleBulbs.Length).ToArray();
var lines=CableGeometry.Build(rowRec,vv);
Require(lines.Length==5&&lines.All(s=>Math.Abs(s.A.Z-s.B.Z)<.0001f||Math.Abs(s.A.X-s.B.X)<.0001f),"Serpentine rows crossed or missing");
Require(CableGeometry.Build(rowRec,vv,_=>false).Length==0,"Occlusion predicate ignored");
var gridRec=rowRec with{Options=rowRec.Options with{Zones=(TreeZones)CeilingPattern.Grid}};
var gridLines=CableGeometry.Build(gridRec,vv);
Require(gridLines.Length>=4&&gridLines.All(s=>Math.Abs(s.A.X-s.B.X)<.001f||Math.Abs(s.A.Z-s.B.Z)<.001f),"Grid crossed diagonally");
var roofRow=rowRec with{Group=RoofBlocks.Group,Bulbs=sampleBulbs.Select(b=>b with{Face=3,Y=50}).ToArray(),Options=rowRec.Options with{Zones=(TreeZones)RoofPattern.RowsEW}};
Require(CableGeometry.Build(roofRow,vv).Length==5,"Roof rows/feeder missing");
var frameCable=new TreeRecord(root,FrameBlocks.Window,co with{Cable=CableStyle.Flat,Zones=(TreeZones)FrameMask.All},[
 new(new(0,0,0),(TreeZones)(FrameMask.Top|FrameMask.Front),5,26,240,150,0,77),
 new(new(0,0,0),(TreeZones)(FrameMask.Top|FrameMask.Front),5,128,240,150,1,77),
 new(new(0,0,0),(TreeZones)(FrameMask.Bottom|FrameMask.Front),5,128,15,150,2,77),
 new(new(0,0,0),(TreeZones)(FrameMask.Top|FrameMask.Back),4,128,240,100,3,77)
],1);
Require(CableGeometry.Build(frameCable,[true,true,true,true]).Length==1,"Frame crosses opening/front-back");
var treeCable=rec with{Options=rec.Options with{Cable=CableStyle.Flat},Bulbs=[
 new(new(0,0,0),TreeZones.Trunk,0,0,128,128,0),
 new(new(0,1,0),TreeZones.Trunk,0,0,128,128,1),
 new(new(0,1,0),TreeZones.Trunk,1,255,128,128,2),
 new(new(8,0,0),TreeZones.Trunk,0,0,128,128,3)
]};
var routedTree=CableGeometry.Build(treeCable,[true,true,true,true],s=>{
 // a fake 1x2x1 solid trunk; reject through its interior
 for(int i=0;i<=24;i++){var pt=System.Numerics.Vector3.Lerp(s.A,s.B,i/24f);if(pt.X>.005f&&pt.X<.995f&&pt.Y>0&&pt.Y<2&&pt.Z>.005f&&pt.Z<.995f)return false;}return true;
});
Require(routedTree.Length>=2&&routedTree.All(s=>s.A.X<3&&s.B.X<3),"Tree route didn't wrap trunk or crossed distant branch");
Span<System.Numerics.Vector3> vertices=stackalloc System.Numerics.Vector3[8];
foreach(var span in new[]{hangingCables[0],lines[0],new CableSpan(new(0,0,0),new(1,1,1))})
foreach(var style in new[]{CableStyle.Flat,CableStyle.Solid}){
 Require(CableGeometry.Vertices(span,style,.009f,vertices),"Mesh generation failed");
 var inds=style==CableStyle.Flat?CableGeometry.FlatIndices:CableGeometry.SolidIndices;
 Require(inds.Length==(style==CableStyle.Flat?12:36)&&inds.All(i=>i>=0&&i<8),"Wrong triangles or invalid indices");
 for(int i=0;i<8;i++)Require(float.IsFinite(vertices[i].X)&&float.IsFinite(vertices[i].Y)&&float.IsFinite(vertices[i].Z),"Invalid mesh vertex");
}
var sagged=CableGeometry.Build(rowRec with{Options=rowRec.Options with{CableSag=100}},vv);
Require(sagged.Length>lines.Length&&sagged.Any(s=>s.A.Y<lines[0].A.Y-.05f||s.B.Y<lines[0].A.Y-.05f),"Sag not generated");
var blockedSag=CableGeometry.Build(rowRec with{Options=rowRec.Options with{CableSag=100}},vv,s=>s.A.Y>=lines[0].A.Y-.01f&&s.B.Y>=lines[0].A.Y-.01f);
Require(blockedSag.SequenceEqual(lines),"Blocked sag didn't fall back to straight path");
foreach(var shape in Enum.GetValues<BulbShape>()){
 var template=BulbGeometry.Template(shape);
 Require(template.Indices.Length==(shape==BulbShape.Classic?36:72)&&template.Indices.All(i=>i>=0&&i<template.Vertices.Length),"Invalid bulb template");
 foreach(var orientation in Enum.GetValues<BulbOrientation>()){
  var shaped=custom with{Options=custom.Options with{Shape=shape,Orientation=orientation}};
  foreach(var v in template.Vertices){var pos=BulbGeometry.LocalVertex(shaped,shaped.Bulbs[0],v);Require(float.IsFinite(pos.X)&&Math.Abs(v.Length()-pos.Length())<.0001f,"Invalid bulb orientation");}
 }
}
Console.WriteLine("PASS v6/v7 migration to v8, shape/orientation/sag roundtrip/rejection, feeder, ordered rows/grid, frame isolation, trunk wrapping, sag obstruction fallback, and bulb mesh invariants.");
 
// Coverage and deterministic route regression on every layout, several
// densities, both cable geometries and nonzero sag.
int routeCases=0;
foreach(var target in new[]{roofLayout,ceilLayout})
for(int pat=1;pat<=7;pat++)
foreach(int amount in new[]{16,64,256}){
 var o=options with{Count=amount,Zones=(TreeZones)pat,Cable=CableStyle.Flat,CableSag=50};
 var bulbs=TreeDistribution.Choose(target,o);
 var record=new TreeRecord(target.Root,target.Group,o,bulbs,1);
 var validity=Enumerable.Repeat(true,bulbs.Length).ToArray();
 var route=CableGeometry.Build(record,validity);
 Require(route.Length<=bulbs.Length*CableGeometry.MaxSegmentsPerBulb,"Route budget");
 Require(route.SequenceEqual(CableGeometry.Build(record with{Options=o with{Cable=CableStyle.Solid}},validity)),"Deterministic shape-independent route");
 Require(route.All(s=>float.IsFinite(s.A.X)&&float.IsFinite(s.B.Y)&&System.Numerics.Vector3.Distance(s.A,s.B)<=CableGeometry.MaximumGap),"Invalid route segment");
 routeCases++;
}
var clusters=new TreeRecord(root,layout.Group,options with{Cable=CableStyle.Flat},
 Enumerable.Range(0,12).Select(i=>new Bulb(new(i/3,0,0),TreeZones.Canopy,3,(byte)(30+i%3*12),255,128,(byte)(i&3))).ToArray(),1);
var clusterPath=CableGeometry.Build(clusters,Enumerable.Repeat(true,12).ToArray());
Require(clusterPath.Length==11,"Forest left adjacent small clusters isolated");
var rectangular=new TreeRecord(frameLayout.Root,frameLayout.Group,options with{Count=40,Zones=(TreeZones)FrameMask.All,Cable=CableStyle.Flat},
 TreeDistribution.Choose(frameLayout,options with{Count=40,Zones=(TreeZones)FrameMask.All}),1);
var rectanglePath=CableGeometry.Build(rectangular,Enumerable.Repeat(true,rectangular.Bulbs.Length).ToArray());
Require(rectanglePath.Length>=rectangular.Bulbs.Length,"Missing complete frame perimeter corners");
Console.WriteLine($"PASS {routeCases} cable patterns/densities, deterministic identical 2D/3D routes, global cluster joining and continuous frame perimeter.");

// Two-point suspended strings: height differences, long/sparse and dense
// arcs, exact attachment positions and equal spacing independent of count.
var start=new StringAnchor(new(500,100,500),1,256,128,128,1);
var end=new StringAnchor(new(520,103,500),0,0,128,128,2);
var testSpan=new StringSpan(start,end);Require(testSpan.Valid,"Valid testSpan rejected");
Require(!new StringSpan(start,end with{Host=end.Host.Add(50,0,0)}).Valid,"Overlong testSpan accepted");
Require(!new StringSpan(start,start).Valid,"Zero-length testSpan accepted");
var spanGroup=StringModel.NewGroup();Require(StringModel.IsString(spanGroup)&&spanGroup!=StringModel.NewGroup(),"Unique group");
Require(LightInventory.CodeFor(spanGroup).Equals(LightInventory.StringCode)&&DecorationSelection.IsLight(LightInventory.StringCode),"Dedicated String Light item");
var stringLayout=new TreeLayout(testSpan.A.Host,spanGroup,[],false,testSpan);
foreach(byte sag in new byte[]{0,10,40,100})
foreach(int amount in new[]{1,2,16,96,256}){
 var o=options with{Count=amount,Zones=TreeZones.Trunk,Cable=CableStyle.Flat,CableSag=sag,Shape=BulbShape.Oval,Orientation=BulbOrientation.Downward};
 var bs=TreeDistribution.Choose(stringLayout,o);
 Require(bs.Length==amount&&bs.SequenceEqual(StringModel.Choose(testSpan,o)),"String bulb distribution");
 var sr=new TreeRecord(testSpan.A.Host,spanGroup,o,bs,5,amount,testSpan);
 var decoded=Wire.Load(Wire.Save([sr])).Single();
 Require(decoded.Span==testSpan&&decoded.Options==o&&decoded.Paid==amount&&decoded.Bulbs.SequenceEqual(bs),"String v9 save roundtrip");
 var segs=CableGeometry.Build(sr,Enumerable.Repeat(true,amount).ToArray());
 Require(segs.Length is >=1 and <=64&&segs[0].A==start.Local(start.Host)&&segs[^1].B==end.Local(start.Host),"Cable does not meet both anchors");
 Require(segs.SequenceEqual(CableGeometry.Build(sr with{Options=o with{Cable=CableStyle.Solid}},Enumerable.Repeat(true,amount).ToArray())),"String 2D and 3D differ");
 Require(CableGeometry.Build(sr with{Options=o with{Cable=CableStyle.Off}},Enumerable.Repeat(true,amount).ToArray()).Length==0,"String cable off not honored");
 foreach(var bulb in bs){
  var(x,y,z)=DecorationSelection.LocalCenter(sr,bulb);
  var v=new System.Numerics.Vector3(x,y,z);
  float near=segs.Min(seg=>{var d=seg.B-seg.A;return System.Numerics.Vector3.Distance(v,seg.A+d*Math.Clamp(System.Numerics.Vector3.Dot(v-seg.A,d)/d.LengthSquared(),0,1));});
  Require(near<.004f,"Bulb detached from string curve");
 }
 if(sag>0)Require(StringModel.Curve(testSpan,sag).Any(pt=>pt.Y<start.Local(start.Host).Y+1),"Sag geometry missing");
}
var oneOpt=options with{Count=1,Zones=TreeZones.Trunk,Cable=CableStyle.Flat,CableSag=50};
var oneRec=new TreeRecord(start.Host,spanGroup,oneOpt,StringModel.Choose(testSpan,oneOpt),8,1,testSpan);
var other=oneRec with{Group=StringModel.NewGroup()};
var stringRegistry=new TreeRegistry();Require(stringRegistry.Put(oneRec)&&stringRegistry.Put(other),"Independent string keys");
Require(stringRegistry.AtHost(end.Host).Length==2,"Far support not indexed");
var arc=StringModel.Curve(testSpan,50);var atMiddle=arc[arc.Length/2];
var mid=start.Host.Add(StringModel.Floor(atMiddle));
Require(stringRegistry.AtHost(mid).Length==2&&DecorationSelection.ContainsHost(oneRec,mid),"Air/path cells not indexed");
var offBulb=arc[arc.Length/4];var away=start.Host.Add(StringModel.Floor(offBulb));
var eye2=new Vintagestory.API.MathTools.Vec3d(start.Host.X+offBulb.X,start.Host.Y+offBulb.Y,start.Host.Z+offBulb.Z-2);
Require(DecorationSelection.Aim([oneRec],eye2,new Vintagestory.API.MathTools.Vec3d(0,0,1),6,(r,p)=>true)?.Record.Key==oneRec.Key,"Sparse cable ray failed");
Require(DecorationSelection.Aim([oneRec],eye2,new Vintagestory.API.MathTools.Vec3d(0,0,1),1,(r,p)=>true)==null,"Occluded string selected");
Require(DecorationSelection.Nearby(stringRegistry,away,p=>p.Dist2(away)<=49,(r,p)=>true).Length==2,"String middle locator failed");
Require(stringRegistry.Remove(oneRec.Key)&&stringRegistry.TryGet(other.Key,out _)&&stringRegistry.AtHost(end.Host).Length==1,"Removing string affected neighbor");
var straightBox=new CableSpan(new(0,0,0),new(2,2,2));
Require(StringModel.Intersects(straightBox,new(.9f,.9f,.9f),new(1.1f,1.1f,1.1f))&&!StringModel.Intersects(straightBox,new(0,1.5f,0),new(.1f,1.9f,.1f)),"Box intersection");
var prev8=LegacySave9(custom);prev8[0]=8;Require(Wire.Load(prev8).Single().Options==custom.Options,"v8 migration changed previous decorations");
var invalidStringBytes=LegacySave9(oneRec);invalidStringBytes[0]=8;bool refused=false;try{Wire.Load(invalidStringBytes);}catch(InvalidDataException){refused=true;}Require(refused,"String record accepted as old save");
Console.WriteLine("PASS 20 suspended-string sag/density cases, attachment/tail continuity, exact bulb positions, air-cell locator and cable ray, independent keys, old v8 migration and v9 string save.");

// Editor lifetime, server token replacement, reach and replay regression.
// Advance a fake monotonic clock, not the actual wall clock or game ticks.
var leases=new EditorSessions();const long t0=1_000_000;
var sessionLayout=new TreeLayout(oneRec.Root,oneRec.Group,[],false,oneRec.Span);
leases.Open("player-a",41,oneRec.Root,sessionLayout,t0,oneRec.Revision,false,true);
Require(leases.Find("player-a",41,t0+6*60_000,out _)==EditSessionFailure.None,"Old five-minute expiry still active");
for(long t=t0+EditorSessions.HeartbeatMs;t<=t0+3*60*60_000;t+=EditorSessions.HeartbeatMs)
 Require(leases.Renew("player-a",41,t),"Open editor expired during sustained heartbeat");
long later=t0+3*60*60_000;
Require(leases.Find("player-a",41,later+EditorSessions.IdleMs,out var longSession)==EditSessionFailure.None,"Lease not renewed");
Require(leases.Find("player-a",41,later+EditorSessions.IdleMs+1,out _)==EditSessionFailure.Expired,"Inactive editor should expire");
Require(!leases.Renew("player-a",41,later+EditorSessions.IdleMs+1),"Expired session was revived");
leases.Open("player-a",42,oneRec.Root,sessionLayout,later,oneRec.Revision,false,true);
leases.Open("player-b",41,oneRec.Root,sessionLayout,later,oneRec.Revision,false,true);
Require(leases.Find("player-a",41,later,out _)==EditSessionFailure.Replaced&&!leases.Renew("player-a",41,later)&&!leases.Close("player-a",41),"Stale heartbeat/close invalidated the new editor");
Require(leases.Find("player-a",42,later,out var edit)==EditSessionFailure.None&&leases.Find("player-b",41,later,out _)==EditSessionFailure.None,"Player sessions not independent");
var origin=edit!.Hit;
bool WithinAt(double x,double y,double z,CellPos p,int reach)=>EditorSessions.InRange(x,y,z,p,reach);
Require(EditorSessions.IsNear(edit,oneRec,(p,re)=>WithinAt(origin.X+.5,origin.Y+.5,origin.Z+10.5,p,re),_=>true),"Small movement rejected existing edit");
Require(!EditorSessions.IsNear(edit with{Existing=false},null,(p,re)=>WithinAt(origin.X+.5,origin.Y+.5,origin.Z+10.5,p,re),_=>true),"New placement range widened");
var farSupport=oneRec.Span!.Value.B.Host;
Require(EditorSessions.IsNear(edit,oneRec,(p,re)=>WithinAt(farSupport.X+.5,farSupport.Y+.5,farSupport.Z+.5,p,re),_=>true),"Moving to far string attachment rejected edit");
Require(!EditorSessions.IsNear(edit,oneRec,(p,re)=>WithinAt(farSupport.X+.5,farSupport.Y+.5,farSupport.Z+.5,p,re),_=>false),"Denied alternate attachment accepted");
Require(!EditorSessions.IsNear(edit,oneRec,(p,re)=>WithinAt(origin.X+100,origin.Y,origin.Z,p,re),_=>true),"Remote edit accepted");
Require(EditorSessions.CheckContext(edit,oneRec,true,true)==EditSessionFailure.None,"Valid session rejected");
Require(EditorSessions.CheckContext(edit,oneRec with{Revision=oneRec.Revision+1},true,true)==EditSessionFailure.Changed,"Stale record could overwrite concurrent change");
Require(EditorSessions.CheckContext(edit,null,true,true)==EditSessionFailure.Changed,"Deleted record accepted");
Require(EditorSessions.CheckContext(edit,oneRec,true,false)==EditSessionFailure.Permission,"Claim change bypassed");
Require(EditorSessions.CheckContext(edit,oneRec,false,true)==EditSessionFailure.TooFar,"Remote edit bypassed");
Require(leases.Close("player-a",42)&&leases.Find("player-a",42,later,out _)==EditSessionFailure.Missing,"Closing editor did not revoke session");
Require(leases.Find("player-b",41,later,out _)==EditSessionFailure.None,"Closing another player affected active session");
var receiptTable=new EditReceipts();byte[] ack=[4,8,2];
receiptTable.Put("player-a",42,2,later,ack);
Require(receiptTable.Replay("player-a",42,2,later+15_000)?.SequenceEqual(ack)==true,"Retry not acknowledged");
Require(receiptTable.Replay("player-a",42,3,later)==null&&receiptTable.Replay("player-a",99,2,later)==null&&receiptTable.Replay("player-b",42,2,later)==null,"Unrelated operation replayed");
Require(receiptTable.Replay("player-a",42,2,later+EditReceipts.RetainMs+1)==null,"Receipt did not expire");
Console.WriteLine("PASS editor leases: 3 hours active heartbeat, 15-minute inactivity, stale token/close rejection, independent players, editing movement tolerance, strict new placement, alternate string attachment, range/claim/revision validation and bounded retry receipts.");


// Optional shafts: exact migration, presets, geometry sampling and payment.
var shaftLight=newest with{ShaftStrength=80,ShaftLength=90};
Require(LightSettings.TryDecode(shaftLight.Encode(),out var shaftDecoded)&&shaftDecoded==shaftLight,"Shaft codec");
foreach(var (i,bad) in new (int,byte)[]{(14,101),(14,31),(15,0),(15,101),(15,12)}){
 var malformed=shaftLight.Encode();malformed[i]=bad;Require(!LightSettings.TryDecode(malformed,out _),"Bad shaft settings accepted");
}
var priorString=Wire.Load(LegacySave9(oneRec)).Single();
Require(priorString.Options==oneRec.Options&&priorString.Paid==oneRec.Paid&&priorString.Span==oneRec.Span&&priorString.Bulbs.SequenceEqual(oneRec.Bulbs)&&priorString.Options.Lights.ShaftStrength==0,"Old string changed during shaft migration");
var shaftRecord=oneRec with{Options=oneRec.Options with{Lights=shaftLight}};
var shaftRound=Wire.Load(Wire.Save([shaftRecord])).Single();
Require(shaftRound.Options==shaftRecord.Options&&shaftRound.Span==shaftRecord.Span&&shaftRound.Paid==shaftRecord.Paid&&shaftRound.Bulbs.SequenceEqual(shaftRecord.Bulbs),"Shaft save changed geometry/payment");
Require(preset.Store(0,shaftLight)&&preset.TryLoad(0,out var storedShaft)&&storedShaft==shaftLight,"Shaft preset");
for(int n=0;n<=256;n++){
 var mask=Enumerable.Range(0,n).Select(i=>i%5!=0).ToArray();var selected=ShaftGeometry.Select(mask);
 Require(selected.Length==Math.Min(ShaftGeometry.MaximumPerDecoration,mask.Count(v=>v))&&selected.Distinct().Count()==selected.Length&&selected.All(i=>mask[i])&&selected.SequenceEqual(ShaftGeometry.Select(mask)),"Shaft sampling budget/determinism");
}
for(int i=0;i<256;i++)for(int slot=0;slot<4;slot++)for(int corner=0;corner<4;corner++){
 int packed=ShaftGeometry.Encode(i,slot,corner);
 Require(packed/1024==corner&&(packed%1024)==i*4+slot,"Shaft GPU corner packing altered bulb animation ID");
}
Require(ShaftGeometry.Radius(10)<ShaftGeometry.Radius(100)&&ShaftGeometry.MaximumAll==512,"Shaft length or global budget");
Console.WriteLine("PASS optional shafts: format-9 radial migration defaults off, current persistence, presets, strict settings, unchanged geometry/payment, exact GPU IDs and bounded deterministic sampling.");

// Native game-mask strength is independent of sprite shafts and persistent.
byte[] LegacySave10(TreeRecord rec){
 var current=Legacy11(rec);using var rd=new BinaryReader(new MemoryStream(current));
 rd.ReadByte();rd.ReadInt32();rd.ReadInt32();rd.ReadInt32();rd.ReadInt32();rd.ReadString();rd.ReadUInt16();rd.ReadByte();rd.ReadInt32();
 int at=(int)rd.BaseStream.Position;var pre=current.Take(at+16).Concat(current.Skip(at+17)).ToArray();pre[0]=10;pre[at]=5;return pre;
}
var legacy10=Wire.Load(LegacySave10(shaftRecord)).Single();
Require(legacy10.Options==shaftRecord.Options&&legacy10.Paid==shaftRecord.Paid&&legacy10.Span==shaftRecord.Span&&legacy10.Bulbs.SequenceEqual(shaftRecord.Bulbs)&&legacy10.Options.Lights.GodrayStrength==50,"v10 native godray migration preserved neither old shafts nor default");
for(byte g=0;g<=100;g+=10){
 var light=shaftLight with{GodrayStrength=g};
 Require(LightSettings.TryDecode(light.Encode(),out var decoded)&&decoded==light&&decoded.ShaftStrength==shaftLight.ShaftStrength,"Native ray codec or independent shaft value");
 var original=shaftRecord with{Options=shaftRecord.Options with{Lights=light}};
 var round=Wire.Load(Wire.Save([original])).Single();
 Require(round.Options==original.Options&&round.Paid==original.Paid&&round.Bulbs.SequenceEqual(original.Bulbs)&&round.Span==original.Span,"Native ray persistence");
 Require(preset.Store(0,light)&&preset.TryLoad(0,out var stored)&&stored==light,"Native ray preset");
}
foreach(byte bad in new byte[]{1,11,101,255}){var packed=shaftLight.Encode();packed[16]=bad;Require(!LightSettings.TryDecode(packed,out _),"Invalid native ray strength accepted");}
var oldPreset=shaftLight.Encode().Take(16).ToArray();oldPreset[0]=5;
preset.Saved[0]=Convert.ToBase64String(oldPreset);preset.Normalize();Require(preset.TryLoad(0,out var prior)&&prior==shaftLight,"Old preset lost radial settings");
Console.WriteLine("PASS native ray strength (0–100), independent radial effects, exact v10 migration and prior preset, strict codec, v11 roundtrip, untouched geometry/payment.");

// Transient cursor preview: no registered record or mutation; same default
// geometry as the server, no checks while moving, one check when settled.
var placementState=new StringPlacementState();
int clearanceChecks=0;
byte? PreviewCheck(StringSpan s){clearanceChecks++;return 20;}
long aimNow=5000;
var hover=placementState.Update(start,aimNow,PreviewCheck)!.Value;
Require(hover.Start==null&&hover.Target==start&&hover.Span==null&&clearanceChecks==0,"First point hover created a string");
placementState.Confirm(start,StringPlacementState.LeaseMs,aimNow);
var pending=placementState.Update(end,aimNow+10,PreviewCheck)!.Value;
Require(pending.Start==start&&pending.Target==end&&pending.Span==testSpan&&pending.State==PlacementTarget.Pending&&pending.Sag==40,"Live ghost missing anchored start");
for(int i=1;i<=12;i++){
 var moving=end with{Y=(short)(128+i*10)};
 var g=placementState.Update(moving,aimNow+10+i*80,PreviewCheck)!.Value;
 Require(g.Start==start&&g.Target==moving&&g.State==PlacementTarget.Pending,"Moving endpoint failed");
}
Require(clearanceChecks==0,"Moving cursor triggered path traversal");
var settled=placementState.Update(end,aimNow+1200,PreviewCheck)!.Value;
Require(settled.State==PlacementTarget.Pending,"Freshly changed target prematurely checked");
settled=placementState.Update(end,aimNow+1600,PreviewCheck)!.Value;
Require(settled.State==PlacementTarget.Clear&&settled.Sag==20&&clearanceChecks==1,"Settled clearance or fallback sag incorrect");
for(int i=0;i<100;i++)Require(placementState.Update(end with{X=(short)(i%7)},aimNow+1700+i*80,PreviewCheck)==settled,"Sub-1/32 jitter rebuilt preview");
Require(clearanceChecks==1,"Repeated stationary checks");
var farEnd=end with{Host=end.Host.Add(50,0,0)};
var invalidGhost=placementState.Update(farEnd,aimNow+10_000,PreviewCheck)!.Value;
Require(invalidGhost.State==PlacementTarget.Blocked&&invalidGhost.Span==null&&clearanceChecks==1,"Overlong preview creates cable or checks clearance");
var firstOnly=placementState.Update(null,aimNow+10_080,PreviewCheck)!.Value;
Require(firstOnly.Start==start&&firstOnly.Target==null,"Aim into air lost first anchor");
placementState.Update(end,aimNow+11_000,_=>null);
var blocked=placementState.Update(end,aimNow+11_400,_=>null)!.Value;
Require(blocked.State==PlacementTarget.Blocked&&blocked.Span==testSpan,"Blocked path preview status");
placementState.ResetAim();
Require(placementState.Update(null,aimNow+12_000)!.Value.Start==start,"Item switch erased accepted anchor");
Require(placementState.Update(null,aimNow+StringPlacementState.LeaseMs)==null,"Preview lease not expired");
placementState.Confirm(start,5_000,aimNow);
placementState.Confirm(null,0,aimNow+1);
Require(placementState.Update(null,aimNow+2)==null,"Cancelled preview retained an anchor");
foreach(var ghost in new[]{hover,pending,settled,invalidGhost,firstOnly,blocked}){
 var mesh=StringPlacementGeometry.Build(ghost);
 try{
  Require(mesh.VerticesCount>0&&mesh.VerticesCount<=1600&&mesh.IndicesCount<=5000,"Placement mesh budget");
  Require(mesh.xyz.Take(mesh.VerticesCount*3).All(float.IsFinite),"Preview nonfinite vertex");
  Require(mesh.Indices.Take(mesh.IndicesCount).All(i=>i>=0&&i<mesh.VerticesCount),"Preview invalid index");
  int positive=Enumerable.Range(0,mesh.VerticesCount).Count(i=>mesh.Uv[i*2+1]>=0);
  int expected=ghost.Span is {} span?StringModel.InitialOptions(span,ghost.Sag).Count*BulbGeometry.Template(BulbShape.Classic).Vertices.Length:0;
  Require(positive==expected,"Preview bulb count differs from actual default");
 }finally{mesh.Dispose();}
}
Console.WriteLine("PASS live string placement: first/second markers, moving endpoints, no checks during motion, bounded settled check, same sag and default bulb geometry, invalid distance/blocked path, jitter suppression, aim loss, cancel, expiry, finite bounded mesh.");

// Client-side placement samples and global controls: fixed geometry budgets,
// orientation, marker visibility, and old client-config defaults remain safe.
foreach(var quality in Enum.GetValues<PreviewQuality>()){
 int budget=SurfacePlacement.Budget(quality);
 for(byte face=0;face<6;face++){
  var points=SurfacePlacement.FaceSamples(new(.1f,.2f,.3f),new(.9f,.8f,.7f),face,budget);
  Require(points.Length==budget&&points.Distinct().Count()==budget,"Surface sample budget/duplicates");
  var normal=StringModel.Normal(face);
  var bound=face switch{0=>-.1f,1=>.9f,2=>-.2f,3=>.8f,4=>-.3f,_=>.7f};
  Require(points.All(p=>Math.Abs(System.Numerics.Vector3.Dot(p,normal)-bound-.065f)<.00001f),"Wrong surface sample plane");
  var ghost=new SurfaceGhost(root,"test",face,points,[],points[0],false);
  var marked=SurfacePlacement.Build(ghost);var unmarked=SurfacePlacement.Build(ghost,false);
  try{
   Require(unmarked.VerticesCount==budget*8&&marked.VerticesCount>unmarked.VerticesCount&&marked.VerticesCount<=256,"Marker or sample mesh budget");
   Require(marked.Indices.Take(marked.IndicesCount).All(i=>i>=0&&i<marked.VerticesCount),"Sample index overflow");
  }finally{marked.Dispose();unmarked.Dispose();}
 }
 foreach(float angle in new[]{0f,MathF.PI/2,MathF.PI/4}){
  var frameInfo=new FrameInfo(FrameBlocks.Window,root,angle,.4f,.6f,1);
  var points=SurfacePlacement.FrameSamples(frameInfo,5,budget);
  Require(points.Length==budget&&points.All(p=>float.IsFinite(p.X)&&float.IsFinite(p.Z)),"Frame preview orientation");
 }
}
Require(SurfacePlacement.PlacementFace(LightInventory.HangingCode,2,.05,.5)==0&&SurfacePlacement.PlacementFace(LightInventory.HangingCode,3,.5,.95)==5&&SurfacePlacement.PlacementFace(LightInventory.CeilingCode,2,.05,.5)==2,"Preview/click edge routing");
var cfg=new ClientConfig();
Require(cfg.PlacementPreviews&&cfg.AttachmentMarkers&&cfg.MouseEditing&&cfg.PreviewOpacity==60&&cfg.PreviewQuality==PreviewQuality.Balanced,"Default client preferences");
cfg.PreviewOpacity=999;cfg.PreviewQuality=(PreviewQuality)255;cfg.Normalize();
Require(cfg.PreviewOpacity==100&&cfg.PreviewQuality==PreviewQuality.Balanced,"Invalid client preference not normalized");
Console.WriteLine("PASS bounded surface preview geometry for six faces, three detail levels, frame rotations, marker toggle, common edge routing and client defaults.");


// Multi-anchor route: geometry, stable identity, overrides, old saves and pending edits.
var guide1=start with{Host=start.Host.Add(4,4,0)};
var guide2=start with{Host=start.Host.Add(8,4,0)};
var guide3=start with{Host=start.Host.Add(8,4,4)};
var multiRoute=new StringSpan(start.Host,new[]{start,guide1,guide2,guide3,end},new byte[]{0,0,20,StringSpan.Inherit});
Require(multiRoute.Valid&&multiRoute.Count==5,"Five anchor route rejected");
var routeOpt=StringModel.InitialOptions(multiRoute,40);
var routeCurve=StringModel.Curve(multiRoute,routeOpt.CableSag);
foreach(var anchorPoint in multiRoute.Anchors)Require(routeCurve.Contains(anchorPoint.Local(multiRoute.Root)),"Curve missed anchor");
Require(routeCurve[0]==start.Local(multiRoute.Root)&&routeCurve[^1]==end.Local(multiRoute.Root),"Route endpoints changed");
var routeRecord=new TreeRecord(multiRoute.Root,StringModel.NewGroup(),routeOpt,StringModel.Choose(multiRoute,routeOpt),37,routeOpt.Count,multiRoute);
var routeRound=Wire.Load(Wire.Save([routeRecord])).Single();
Require(routeRound.Span==multiRoute&&routeRound.Bulbs.SequenceEqual(routeRecord.Bulbs)&&routeRound.Paid==routeRecord.Paid,"Route persistence");
Require(Wire.Load(Legacy11(oneRec)).Single().Span==oneRec.Span,"v11 pair migration");
Require(Wire.Load(Legacy12(routeRecord)).Single().Span==multiRoute&&Wire.Load(Legacy12(routeRecord)).Single().Bulbs.SequenceEqual(routeRecord.Bulbs),"Exact v12 multi-anchor migration");
Require(StringModel.Hosts(routeRound).Contains(guide2.Host),"Guide not indexed");
var moved=multiRoute.Edit(0,0,start with{Host=start.Host.Add(1,0,0)});
Require(moved.Valid&&moved.Root==multiRoute.Root&&moved.A!=multiRoute.A,"Stable origin when moving first point");
var inserted=multiRoute.Edit(1,1,guide1 with{Host=guide1.Host.Add(2,0,0)});
Require(inserted.Valid&&inserted.Count==6&&inserted.Edit(2,2,default)==multiRoute,"Insert/remove split sag");
Require(!multiRoute.WithOverrides(new byte[]{1,0,0,0}).Valid,"Bad override accepted");
Require(!new StringSpan(start.Host,Enumerable.Repeat(start,17)).Valid,"Anchor cap");
var tight=multiRoute.WithOverrides(Enumerable.Repeat((byte)0,4));Require(StringModel.Curve(tight,100).SequenceEqual(tight.Anchors.Select(a=>a.Local(tight.Root))),"Tight route does not follow all anchors");
var routePlacement=new StringPlacementState();
routePlacement.ConfirmRoute(new[]{start,guide1,guide2},new byte[]{0,0},120000,1000);
var routeGhost=routePlacement.Update(guide3,1500,_=>0,true)!.Value;
Require(routeGhost.Fixed?.Count==3&&routeGhost.Span?.Count==4&&routeGhost.Sag==0,"Live multi-anchor preview");
var noAim=routePlacement.Update(null,1600,_=>0,true)!.Value;
Require(noAim.Span?.Count==3,"Fixed cable disappeared when looking away");
var routeMesh=StringPlacementGeometry.Build(routeGhost);
try{Require(routeMesh.VerticesCount>0&&Enumerable.Range(0,routeMesh.VerticesCount).Any(i=>routeMesh.Uv[i*2+1]==StringPlacementGeometry.GuideKind),"No intermediate marker");}finally{routeMesh.Dispose();}
Console.WriteLine("PASS multi-anchor route: exact anchors, sag overrides, geometry, bounded guides, v11 migration, v12 persistence, move/insert/remove, host index and fixed preview.");


// Derived corners are distinct from anchors and stay in the same string.
var trunk=new CellPos(500,120,500);
StringAnchor TrunkFace(byte f,int dy=0,short min=0,short max=256)=>new(trunk.Add(0,dy,0),f,
 f==0?min:f==1?max:(short)128,128,f==4?min:f==5?max:(short)128,42);
foreach(byte face1 in new byte[]{0,1,4,5})
foreach(byte face2 in new byte[]{0,1,4,5}.Where(f=>f/2!=face1/2))
foreach(int rise in new[]{0,1,3}){
 var p=TrunkFace(face1);var q=TrunkFace(face2,rise);var span=new StringSpan(p,q);
 var bend=StringCornerRouting.Corner(p,q,span.Root);
 var wrapped=span.WithWrap(0,bend);
 Require(bend.Count==1&&wrapped.Valid&&wrapped.Count==2&&wrapped.Length>span.Length,"Corner not routed");
 var points=StringModel.Curve(wrapped,0);
 Require(points.Length==3&&points[0]==p.Local(span.Root)&&points[2]==q.Local(span.Root),"Corner route endpoint");
 for(int h=0;h<=rise;h++){
  var lo=new System.Numerics.Vector3(-.026f,h-.026f,-.026f);var hi=new System.Numerics.Vector3(1.026f,h+1.026f,1.026f);
  Require(!StringModel.Segments(wrapped,0).Any(seg=>StringModel.Intersects(seg,lo,hi)),"Corner cut through wood");
 }
 var o=StringModel.InitialOptions(wrapped,0) with{Count=32};
 var r=new TreeRecord(wrapped.Root,StringModel.NewGroup(),o,StringModel.Choose(wrapped,o),1,32,wrapped);
 var restored=Wire.Load(Wire.Save([r])).Single();
 Require(restored.Span==wrapped&&restored.Paid==32&&restored.Bulbs.SequenceEqual(r.Bulbs),"Wrapped roundtrip");
 Require(CableGeometry.Build(r,Enumerable.Repeat(true,32).ToArray()).SequenceEqual(StringModel.Segments(wrapped,0)),"Cable and wrap different");
 Require(wrapped.WithOverrides(new byte[]{10}).WrapAt(0)==bend,"Sag edit erased corner");
}
var wp=new[]{TrunkFace(4),TrunkFace(1,1),TrunkFace(5,2),TrunkFace(0,3)};
var spiral=new StringSpan(trunk,wp,new byte[]{0,0,0},Enumerable.Range(0,3).Select(i=>StringCornerRouting.Corner(wp[i],wp[i+1],trunk)));
Require(spiral.Valid&&spiral.Count==4&&StringModel.Curve(spiral,0).Length==7,"Spiral curve");
var spiralState=new StringPlacementState();
spiralState.ConfirmRoute(wp[..3],new byte[]{0,0},120000,1000,spiral.Wraps.Take(2).ToArray());
var initialGhost=spiralState.Update(wp[3],1100,guide:true,resolve:_=>new(spiral,0))!.Value;
var wrappedGhost=spiralState.Update(wp[3],1500,guide:true,resolve:_=>new(spiral,0))!.Value;
Require(initialGhost.State==PlacementTarget.Pending&&wrappedGhost.State==PlacementTarget.Clear&&wrappedGhost.Span==spiral,"Wrapped settled preview");
Require(spiralState.Update(null,1600).Value.Span!.Value.WrapAt(0)==spiral.WrapAt(0),"Fixed wraps forgotten");
Require(spiral.Edit(1,0,wp[1] with{Y=180}).WrapAt(2)==spiral.WrapAt(2),"Move changed untouched section");
Require(spiral.Edit(1,1,TrunkFace(1,2)).WrapAt(0)==spiral.WrapAt(0),"Insert changed untouched section");
Require(spiral.Edit(0,2,default).WrapAt(0)==spiral.WrapAt(1),"Removing endpoint cleared next section");
Console.WriteLine("PASS 24 oriented/ascending corner routes, wood clearance, saved derived bends, 2D cable consistency, confirmed guide preview, stable unaffected segments, exact v12 migration.");

// Old records must be decoded under the renamed domain before reading type-specific fields.
LegacyRenameTests.Run(new[]{rec,roofRecForRename(),routeRecord,WrappedRecordForRename()});
TreeRecord roofRecForRename(){
 var o=options with{Count=40,Zones=(TreeZones)4};var bulbs=TreeDistribution.Choose(roofLayout,o);
 return new(roofLayout.Root,roofLayout.Group,o,bulbs,7,bulbs.Length);
}
TreeRecord WrappedRecordForRename(){
 var o=StringModel.InitialOptions(spiral,0);return new(spiral.Root,StringModel.NewGroup(),o,StringModel.Choose(spiral,o),9,o.Count,spiral);
}


// Version 14: mix and size variation are appearance-only, deterministic and opt-in.
var mixOptions=rec.Options with{MixedBulbs=true,BulbSizeVariation=40,Seed=12345};
var mixedRecord=rec with{Options=mixOptions};
var restoredMix=Wire.Load(Wire.Save([mixedRecord])).Single();
Require(restoredMix.Options==mixOptions&&restoredMix.Bulbs.SequenceEqual(rec.Bulbs)&&restoredMix.Paid==rec.Paid,"Mixed bulb v15 persistence");
Require(Wire.Load(Legacy13(rec)).Single().Options==rec.Options,"v13 legacy defaults changed");
Require(Wire.Load(Legacy13(routeRecord)).Single().Span==routeRecord.Span,"v13 wrapped route migration");
Require(Enumerable.Range(0,256).Select(i=>BulbGeometry.ShapeAt(mixOptions,i)).Distinct().Count()==4,"Mixed shapes missing");
Require(Enumerable.Range(0,256).All(i=>BulbGeometry.ShapeAt(mixOptions,i)==BulbGeometry.ShapeAt(restoredMix.Options,i)&&BulbGeometry.SizeAt(mixOptions,i)==BulbGeometry.SizeAt(restoredMix.Options,i)),"Non-deterministic bulb variation");
Require(Enumerable.Range(0,256).All(i=>BulbGeometry.ShapeAt(rec.Options,i)==rec.Options.Shape&&Math.Abs(BulbGeometry.SizeAt(rec.Options,i)-rec.Options.Lights.Size/100f)<.00001f),"Legacy bulb design changed");
Require(Enumerable.Range(0,256).All(i=>BulbGeometry.SizeAt(mixOptions,i)>=mixOptions.Lights.Size/100f*.5999f&&BulbGeometry.SizeAt(mixOptions,i)<=mixOptions.Lights.Size/100f*1.4001f),"Variation outside range");
Require(!(mixOptions with{BulbSizeVariation=201}).Valid,"Bad variation accepted");
Require(BulbGeometry.Distant.Indices.Length<BulbGeometry.Template(BulbShape.Classic).Indices.Length,"LOD does not reduce geometry");
var config=new ClientConfig{GlowDistanceBlocks=999,FullDetailBlocks=-1,CableDistanceBlocks=-1,ShaftDistanceBlocks=999,NativeRayDistanceBlocks=-1,FadeBlocks=0,MaximumRenderedTrees=999,MaximumRenderedBulbs=99999,MaximumRenderedShafts=999,PlacementPreviews=false};
config.Normalize();Require(config.GlowDistanceBlocks==256&&config.FullDetailBlocks==8&&config.CableDistanceBlocks==0&&config.ShaftDistanceBlocks==256&&config.NativeRayDistanceBlocks==0&&config.FadeBlocks==4&&config.MaximumRenderedTrees==512&&config.MaximumRenderedBulbs==16384&&config.MaximumRenderedShafts==512,"Technical bounds");
config.ResetTechnical();Require(!config.PlacementPreviews&&config.Fade(0)==1&&config.Fade(config.GlowDistanceBlocks)==0&&Math.Abs(config.Fade(config.GlowDistanceBlocks-config.FadeBlocks/2.0)-.5)<.001,"Reset/fade");
config.SmoothFade=false;Require(config.Fade(128)==1,"Disabled fade");
config.AutoTechnical();Require(!config.PlacementPreviews&&config.AutomaticLod&&config.SmoothFade&&config.MaximumRenderedBulbs<8192,"Auto preset scopes");
Console.WriteLine("PASS format-15 mixed bulb design and stable size variation, v13 legacy route migration, lower geometry cost, technical normalization, auto/reset and smooth fade.");

config.AutoTechnical(64);Require(config.GlowDistanceBlocks==64&&config.CableDistanceBlocks==64,"Auto did not respect game view distance");

// Format 15: every nonempty palette, including single-shape masks, and
// expanded, positive size range. Legacy v14 uses the exact original hash.
byte[] Legacy14(TreeRecord r){
 var current=Wire.Save([r]);using var rd=new BinaryReader(new MemoryStream(current));
 rd.ReadByte();rd.ReadInt32();rd.ReadInt32();rd.ReadInt32();rd.ReadInt32();rd.ReadString();rd.ReadUInt16();rd.ReadByte();rd.ReadInt32();
 int at=(int)rd.BaseStream.Position+LightSettings.EncodedLength+12;
 var pre=current.Take(at).Concat(current.Skip(at+1)).ToArray();pre[0]=14;return pre;
}
uint PriorHash(int seed,int index){
 uint h=unchecked((uint)seed+0x9e3779b9u*(uint)(index+1));h^=h>>16;h*=0x7feb352du;h^=h>>15;h*=0x846ca68bu;return h^(h>>16);
}
var migrated14=Wire.Load(Legacy14(mixedRecord)).Single();
Require(migrated14.Options==mixedRecord.Options&&migrated14.Bulbs.SequenceEqual(mixedRecord.Bulbs),"v14 mixed appearance changed");
foreach(byte variation in new byte[]{0,10,30,50}){
 var o=mixOptions with{BulbSizeVariation=variation};
 for(int i=0;i<256;i++){
  uint h=PriorHash(o.Seed,i);
  float old=o.Lights.Size/100f*(1f+variation/100f*((h>>8)/16777215f*2f-1f));
  Require(BulbGeometry.ShapeAt(o,i)==(BulbShape)(h&3u)&&BitConverter.SingleToInt32Bits(BulbGeometry.SizeAt(o,i))==BitConverter.SingleToInt32Bits(old),"v14 visual pattern changed");
 }
}
for(byte mask=1;mask<=15;mask++){
 var o=mixOptions with{BulbShapeMask=mask,BulbSizeVariation=200};
 var chosen=Enumerable.Range(0,256).Select(i=>BulbGeometry.ShapeAt(o,i)).Distinct().ToArray();
 Require(chosen.All(shape=>(mask&(1<<(int)shape))!=0)&&chosen.Length==System.Numerics.BitOperations.PopCount((uint)mask),"Selected-shape palette leakage/omission");
 var r=rec with{Options=o};var restored=Wire.Load(Wire.Save([r])).Single();
 Require(restored.Options==o&&restored.Paid==r.Paid&&restored.Bulbs.SequenceEqual(r.Bulbs),"Shape palette roundtrip");
 Require(Enumerable.Range(0,256).All(i=>BulbGeometry.ShapeAt(o,i)==BulbGeometry.ShapeAt(restored.Options,i)),"Shape selection not stable");
 var off=o with{MixedBulbs=false};Require(Enumerable.Range(0,16).All(i=>BulbGeometry.ShapeAt(off,i)==off.Shape),"Disabled palette changed single design");
}
Require(BulbGeometry.SetShape(1,BulbShape.Classic,false)==1&&BulbGeometry.SetShape(1,BulbShape.Round,true)==3&&BulbGeometry.SetShape(15,BulbShape.Oval,false)==11,"Palette selection guard");
foreach(byte variation in new byte[]{0,50,100,150,200}){
 var o=mixOptions with{BulbSizeVariation=variation};
 float baseScale=o.Lights.Size/100f;
 var sizes=Enumerable.Range(0,256).Select(i=>BulbGeometry.SizeAt(o,i)/baseScale).ToArray();
 Require(sizes.All(x=>float.IsFinite(x)&&x>=.09999f&&x<=1+variation/100f+.0001f),"Extended variation must be finite and positive");
 if(variation==200)Require(sizes.Min()<.2f&&sizes.Max()>2.9f,"Expanded variation does not reach upper/lower sizes");
}
foreach(byte invalid in new byte[]{0,16,255}){
 var o=mixOptions with{BulbShapeMask=invalid};
 Require(!o.Valid,"Invalid palette accepted");
 bool rejected=false;try{Wire.Load(Wire.Save([rec with{Options=o}]));}catch(InvalidDataException){rejected=true;}
 Require(rejected,"Invalid palette decoded");
}
Require(Wire.Load(Legacy14(routeRecord)).Single().Span==routeRecord.Span,"v14 saved string migration");
Console.WriteLine("PASS all 15 bulb design palettes, single-shape fallback, last-design protection, 0-200% size variation, v14 exact visual preservation, and v15 validation/persistence.");

// Rendering-limit update: the wire format of individual saved records is not
// changed. Nearby synchronization is bounded independently of world storage.
Require(Wire.NearbyLimit(4)==64&&Wire.NearbyLimit(64)==64&&Wire.NearbyLimit(256)==256&&Wire.NearbyLimit(65535)==512,"Nearby limit clamp");
TreeRecord[] DecodeNearby(byte[] data){
 using var reader=new BinaryReader(new MemoryStream(data));Require(reader.ReadByte()==2,"Nearby response tag");
 return Wire.ReadNearbySnapshot(reader);
}
var manyRegistry=new TreeRegistry();
for(int i=0;i<600;i++){
 var small=rec with{Root=root.Add(i%25,0,i/25),Options=rec.Options with{Count=1},Bulbs=[rec.Bulbs[0]],Paid=1,Revision=i+1};
 Require(manyRegistry.Put(small),"Could not create dense nearby test");
}
var nearestMany=manyRegistry.Near(root,128,Wire.MaxNearbyRecords);
Require(nearestMany.Length==512,"Spatial index still limited to 64");
var packet512=Wire.NearbySnapshot(nearestMany,512);var received512=DecodeNearby(packet512);
Require(received512.Length==512&&received512.Select(r=>r.Key).SequenceEqual(nearestMany.Select(r=>r.Key)),"512 decoration snapshot roundtrip");
Require(DecodeNearby(Wire.NearbySnapshot(nearestMany,256)).Length==256&&DecodeNearby(Wire.NearbySnapshot(nearestMany,64)).Length==64,"Independent client limit");
var largeRecords=nearestMany.Select(r=>r with{Options=r.Options with{Count=256},Bulbs=Enumerable.Repeat(r.Bulbs[0],256).ToArray(),Paid=256}).ToArray();
var densePacket=Wire.NearbySnapshot(largeRecords,512);var denseReceived=DecodeNearby(densePacket);
Require(densePacket.Length<=Wire.MaxNearbyPacketBytes&&denseReceived.Length>64&&denseReceived.Length<512,"Dense snapshot byte cap");
Require(denseReceived.Select(r=>r.Key).SequenceEqual(largeRecords.Take(denseReceived.Length).Select(r=>r.Key))&&denseReceived.All(r=>r.Bulbs.Length==256&&r.Paid==256),"Dense snapshot clipped partial record or lost nearest ordering");
var oversizedNearby=new byte[Wire.MaxNearbyPacketBytes+1];oversizedNearby[0]=2;
foreach(var bad in new[]{new byte[]{2,1,2},packet512.Concat(new byte[]{1}).ToArray(),Wire.NearbySnapshot([nearestMany[0],nearestMany[0]],512),oversizedNearby}){
 bool rejected=false;try{DecodeNearby(bad);}catch(InvalidDataException){rejected=true;}catch(EndOfStreamException){rejected=true;}
 Require(rejected,"Malformed or duplicate nearby packet accepted");
}
config.ResetTechnical();Require(config.MaximumRenderedTrees==64,"Default decoration budget changed");
config.AutoTechnical();Require(config.MaximumRenderedTrees==48,"Auto decoration budget changed");
Require(Wire.Save([rec])[0]==15,"World save format changed");
Console.WriteLine($"PASS 512 nearest decorations roundtrip; 64/256/512 per-client limits; dense snapshot safely capped at {densePacket.Length} bytes / {denseReceived.Length} complete records; malformed packets rejected; defaults and save format unchanged.");
