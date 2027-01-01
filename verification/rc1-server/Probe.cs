using HomesteadGlow;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using System.Reflection;

// Dedicated server probe for the disposable 0.3.7 integration fixture.
public class Probe:ModSystem{
    ICoreServerAPI api=null!; long listener; int cx,cz,y,attempts;
    const BindingFlags lookup=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    public override void StartServerSide(ICoreServerAPI api){this.api=api;api.Event.ServerRunPhase(EnumServerRunPhase.RunGame,Start);}
    void Start(){
        try{
            var prior=Wire.Load(LegacyMigration.SelectSave(api.WorldManager.SaveGame.GetData,out _)!);
            var first=prior.First(r=>r.Span!=null);
            cx=first.Root.X>>5;cz=first.Root.Z>>5;y=first.Root.Y;
            foreach(var chunk in prior.SelectMany(StringModel.Hosts).Select(p=>(p.X>>5,p.Z>>5)).Distinct())
                api.WorldManager.LoadChunkColumn(chunk.Item1,chunk.Item2,true);
            listener=api.Event.RegisterGameTickListener(Tick,500,500);
        }catch(Exception e){api.Logger.Error("HGPROBE_FAIL "+e.Message);}
    }
    static void Check(bool good,string message){if(!good)throw new Exception(message);}
    void Tick(float dt){
        try{
            if(++attempts>100)throw new Exception("Test chunk not loaded");
            if(api.WorldManager.GetChunk(cx,y/32,cz)==null)return;
            var server=typeof(HomesteadGlowSystem).GetField("server",lookup)!.GetValue(api.ModLoader.GetModSystem<HomesteadGlowSystem>())!;
            var registry=(TreeRegistry)server.GetType().GetField("registry",lookup)!.GetValue(server)!;
            var records=registry.All.ToArray();
            var save=LegacyMigration.SelectSave(api.WorldManager.SaveGame.GetData,out bool renamedWorld)!;
            Check(save[0]==(renamedWorld?9:13)||(!renamedWorld&&(save[0]==14||save[0]==15)),"Expected migrated or original fixture");
            // IDs from the disposable pre-rename world's saved ItemIDs table,
            // not inferred from numbers chosen by the renamed mod.
            var oldItems=new Dictionary<string,int>{{"treelight",4805},{"rooflight",4806},{"framelight",4807},{"fencelight",4808},{"hanginglight",4821},{"ceilinglight",4822},{"stringlight",4823}};
            foreach(var pair in oldItems){
                var code=new AssetLocation("homesteadglow:"+pair.Key);
                var item=api.World.GetItem(code);
                Check(item!=null&&item.Id==pair.Value,"Native item ID remap failed for "+code+" old "+pair.Value+" now "+item?.Id);
                var oldIdStack=new ItemStack(pair.Value,EnumItemClass.Item,17,new Vintagestory.API.Datastructures.TreeAttribute(),api.World);
                var loadedStack=new ItemStack(oldIdStack.ToBytes());
                Check(loadedStack.ResolveBlockOrItem(api.World)&&loadedStack.Collectible.Code.Equals(code)&&loadedStack.StackSize==17,"Stored inventory stack failed: "+code);
            }
            api.Logger.Notification("HGPROBE all seven renamed items retain exact prior world item IDs; numerical inventory stack round-trip PASS");
            var recipes=api.World.GridRecipes.Where(r=>r.Output.Code?.Domain=="homesteadglow").ToArray();
            Check(recipes.Length==7,"Expected seven loaded HomesteadGlow crafting recipes; found "+recipes.Length);
            foreach(var pair in oldItems){
                var matching=recipes.Where(r=>r.Output.Code?.Path==pair.Key).ToArray();
                Check(matching.Length==1&&matching[0].Output.ResolvedItemStack?.StackSize==16,
                    "Unresolved or duplicate recipe for "+pair.Key);
            }
            api.Logger.Notification("HGPROBE all seven crafting recipes registered and resolve to stacks of 16 PASS");

            var expected=Wire.Load(api.WorldManager.SaveGame.GetData("bg037-expected"));
            Check(records.Length==10&&expected.Length==10&&expected.All(r=>registry.TryGet(r.Key,out var a)&&a!.Options==r.Options&&a.Paid==r.Paid&&a.Span==r.Span&&a.Bulbs.SequenceEqual(r.Bulbs)),"Original geometry/settings/payment altered");
            server.GetType().GetMethod("Save",lookup)!.Invoke(server,null);
            var current=api.WorldManager.SaveGame.GetData(LegacyMigration.SaveKey);
            Check(current!=null&&current[0]==15&&Wire.Load(current).Length==records.Length,"New save key not stored");
            Check(LegacyMigration.SelectSave(api.WorldManager.SaveGame.GetData,out bool stillLegacy)!.SequenceEqual(current!)&&!stillLegacy,"New save not preferred");
            // Exercise the new snapshot codec inside the actual server runtime,
            // without touching the test world's real registry.
            var sample=records.First(r=>r.Span==null&&r.Bulbs.Length>0);
            var synthetic=new TreeRegistry();
            for(int index=0;index<600;index++){
                var test=sample with{Root=sample.Root.Add(index%25,0,index/25),Options=sample.Options with{Count=1},Bulbs=[sample.Bulbs[0]],Paid=0,Revision=index+1};
                Check(synthetic.Put(test),"Synthetic nearby record failed");
            }
            var nearest=synthetic.Near(sample.Root,128,Wire.MaxNearbyRecords);
            byte[] snapshot=Wire.NearbySnapshot(nearest,512);
            using(var reader=new BinaryReader(new MemoryStream(snapshot))){
                Check(reader.ReadByte()==2,"Nearby tag");
                var nearby=Wire.ReadNearbySnapshot(reader);
                Check(nearby.Length==512&&nearby.Select(r=>r.Key).SequenceEqual(nearest.Select(r=>r.Key)),"Expanded nearby snapshot failed");
            }
            api.Logger.Notification("HGPROBE actual server runtime: 512-decoration nearby snapshot roundtrip PASS");

            api.Logger.Notification("HGPROBE "+(renamedWorld?"first startup migrated old decoration key":"second startup used new decoration key")+"; exact settings and payment PASS");
            Check(records.All(r=>r.Options.Lights.ShaftStrength==0&&r.Options.Lights.GodrayStrength==50),"Unexpected old decoration ray migration");
            foreach(var r in records.Where(r=>r.Span!=null)){
                Check(StringModel.Clear(api.World.BlockAccessor,r.Span!.Value,r.Options.CableSag),"Persisted string obstruction");
                Check(registry.AtHost(r.Span.Value.B.Host).Any(q=>q.Key==r.Key),"Far support lost from index");
            }
            // Build an isolated, exposed arch in this disposable world's loaded test column.
            var origin=new CellPos((cx<<5)+8,Math.Min(y+28,api.World.BlockAccessor.MapSizeY-10),(cz<<5)+8);
            var positions=new[]{origin,origin.Add(2,2,0),origin.Add(4,2,0),origin.Add(6,0,0)};
            var acc=api.World.BlockAccessor;
            var rock=api.World.GetBlock(new AssetLocation("game:rock-granite"));
            Check(rock!=null&&rock.BlockId>0,"Test support block missing");
            var anchors=new List<StringAnchor>();
            foreach(var pos in positions){acc.SetBlock(rock!.BlockId,pos.BlockPos);Check(StringModel.TryAnchor(acc,pos,4,128,128,0,out var anchor),"Real arch anchor snapping failed");anchors.Add(anchor);}
            var route=new StringSpan(origin,anchors,new byte[]{0,0,0});
            Check(route.Valid&&StringModel.Clear(acc,route,0),"Real multi-anchor arch clearance failed");
            Check(!StringModel.Clear(acc,route,0,pos=>pos!=positions[2]),"Intermediate support claim bypass");
            var routeOpts=StringModel.InitialOptions(route,0);
            var routeRecord=new TreeRecord(origin,StringModel.NewGroup(),routeOpts,StringModel.Choose(route,routeOpts),999,routeOpts.Count,route);
            var routeLoad=Wire.Load(Wire.Save([routeRecord])).Single();
            Check(routeLoad.Span==route&&routeLoad.Paid==routeRecord.Paid&&routeLoad.Bulbs.SequenceEqual(routeRecord.Bulbs),"Real arch record roundtrip");
            var routeRegistry=new TreeRegistry();routeRegistry.Put(routeLoad);
            Check(routeRegistry.AtHost(positions[1]).Length==1,"Guide host editing index missing");
            acc.SetBlock(0,positions[1].BlockPos);
            Check(!StringModel.SupportsPresent(acc,route)&&!StringModel.Clear(acc,route,0),"Removed intermediate support not detected");
            api.Logger.Notification("HGPROBE multi-anchor arch: real support snapping, collision/claim validation, guide indexing, persistence and missing-support detection PASS");
            // Real pine log and inset cypress collision shapes, all side directions.
            var trunk=origin.Add(12,0,10);
            var pine=api.World.GetBlock(new AssetLocation("game:log-grown-pine-ud"));
            var narrow=api.World.GetBlock(new AssetLocation("game:lognarrow-grown-cypress-ud"));
            Check(pine!=null&&pine.BlockId>0&&narrow!=null&&narrow.BlockId>0,"Real log variants unavailable");
            int tested=0;
            foreach(var log in new[]{pine,narrow}){
                short low=log==pine?(short)0:(short)54,high=log==pine?(short)256:(short)202;
                for(int h=0;h<5;h++)for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
                  acc.SetBlock(x==0&&z==0?log!.BlockId:0,trunk.Add(x,h,z).BlockPos);
                StringAnchor FaceAt(byte f,int h){
                    Check(StringModel.TryAnchor(acc,trunk.Add(0,h,0),f,
                      f==0?low:f==1?high:(short)128,128,f==4?low:f==5?high:(short)128,out var a),"Real log anchor snap "+f);
                    return a;
                }
                foreach(byte f1 in new byte[]{0,1,4,5})
                foreach(byte f2 in new byte[]{0,1,4,5}.Where(f=>f!=f1))
                foreach(int h in new[]{0,2}){
                    var direct=new StringSpan(FaceAt(f1,0),FaceAt(f2,h));
                    Check(!StringModel.Clear(acc,direct,0),"Direct line unexpectedly clear "+f1+"/"+f2);
                    var result=StringCornerRouting.ResolveLast(acc,direct,new byte[]{0});
                    Check(result.HasValue&&result.Value.Span.WrapAt(0).Count==(f1/2==f2/2?2:1)&&StringModel.Clear(acc,result.Value.Span,0),
                      "Real log outside corner failed "+log.Code+"/"+f1+"/"+f2+"/"+h);
                    tested++;
                }
                // Follow a real spiral by accepting one new anchor at a time.
                var points=new[]{FaceAt(4,0),FaceAt(1,1),FaceAt(5,2),FaceAt(0,3),FaceAt(4,4)};
                var resolved=StringCornerRouting.ResolveLast(acc,new StringSpan(points[0],points[1]),new byte[]{0})!.Value.Span;
                for(int i=2;i<points.Length;i++)resolved=StringCornerRouting.ResolveLast(acc,resolved.Append(points[i]),new byte[]{0})!.Value.Span;
                Check(resolved.Count==5&&resolved.Wraps.All(w=>w.Count==1)&&StringModel.Clear(acc,resolved,0),"Five-anchor ascending spiral failed");
                var opt=StringModel.InitialOptions(resolved,0);
                var spiralRec=new TreeRecord(resolved.Root,StringModel.NewGroup(),opt,StringModel.Choose(resolved,opt),1000,opt.Count,resolved);
                Check(Wire.Load(Wire.Save([spiralRec])).Single().Span==resolved,"Real spiral persistence");
                var newPoint=FaceAt(5,3);
                var edited=StringCornerRouting.ResolveEdit(acc,resolved.Edit(2,0,newPoint),0,2,0);
                Check(edited.Valid&&edited.WrapAt(0)==resolved.WrapAt(0)&&edited.WrapAt(3)==resolved.WrapAt(3)&&StringModel.Clear(acc,edited,0),"Anchor edit wrap failed");
                // Deny the north face outside the full log; no wrapped cable may cross its claim.
                if(log==pine){
                    var pair=new StringSpan(FaceAt(1,0),FaceAt(4,0));
                    Check(!StringCornerRouting.ResolveLast(acc,pair,new byte[]{0},p=>p.Z>=trunk.Z).HasValue,"Corner crossed denied path");
                    var opposite=new StringSpan(FaceAt(0,0),FaceAt(1,0));
                    var free=StringCornerRouting.ResolveLast(acc,opposite,new byte[]{0})!.Value.Span;
                    // Place an obstacle on whichever side the shortest route used.
                    int side=free.WrapAt(0).First.Z<0?-1:1;
                    acc.SetBlock(rock!.BlockId,trunk.Add(0,0,side).BlockPos);
                    var alternative=StringCornerRouting.ResolveLast(acc,opposite,new byte[]{0});
                    Check(alternative.HasValue&&alternative.Value.Span.WrapAt(0)!=free.WrapAt(0),"Opposite side fallback did not avoid obstacle");
                    acc.SetBlock(0,trunk.Add(0,0,side).BlockPos);
                }
            }
            api.Logger.Notification("HGPROBE "+tested+" real log wrap cases: full pine + narrow cypress, adjacent/opposite, both directions, helices, route editing, permissions and alternate side PASS");
            var profiles=new RoofGeometry(api);
            var sampled=new HashSet<string>();
            foreach(var r in records.Where(r=>r.Span==null)){
                var ghost=r.Bulbs.Take(32).Select(b=>SurfacePlacement.Sample(api.World.BlockAccessor,profiles,r.Root.Add(b.Host),b.Face,LightInventory.CodeFor(r.Group),PreviewQuality.Balanced))
                    .FirstOrDefault(g=>g is {Blocked:false}&&g.Bulbs.Length>0);
                Check(ghost!=null&&ghost.Bulbs.Length<=SurfacePlacement.Budget(PreviewQuality.Balanced),"No local preview for "+r.Group);
                sampled.Add(r.Group);
            }
            api.Logger.Notification("HGPROBE local surface previews: "+string.Join(", ",sampled));
            var lease=(EditorSessions)server.GetType().GetField("sessions",lookup)!.GetValue(server)!;
            var record=records.First(r=>r.Span!=null);
            var layout=new TreeLayout(record.Root,record.Group,[],false,record.Span);
            long now=1000;lease.Open("homesteadglow-probe",100,record.Root,layout,now,record.Revision,false,true);
            for(long t=now+EditorSessions.HeartbeatMs;t<=now+120*60_000;t+=EditorSessions.HeartbeatMs)Check(lease.Renew("homesteadglow-probe",100,t),"Long-running editor expired");
            lease.Open("homesteadglow-probe",101,record.Root,layout,now+120*60_000,record.Revision,false,true);
            Check(!lease.Close("homesteadglow-probe",100)&&lease.Find("homesteadglow-probe",101,now+120*60_000,out _)==EditSessionFailure.None,"Old close invalidated new editor");
            lease.Remove("homesteadglow-probe");
            var newLight=record.Options.Lights with{ShaftStrength=60,ShaftLength=80,GodrayStrength=0};
            var migrated=records.Select(r=>r.Key==record.Key?r with{Options=r.Options with{Lights=newLight,MixedBulbs=true,BulbSizeVariation=200,BulbShapeMask=10}}:r).ToArray();
            byte[] updated=Wire.Save(migrated);var loaded=Wire.Load(updated);
            Check(updated[0]==15&&loaded.Length==10&&loaded.All(r=>migrated.Any(m=>m.Key==r.Key&&m.Options==r.Options&&m.Paid==r.Paid&&m.Span==r.Span&&m.Bulbs.SequenceEqual(r.Bulbs))),"Format-15 native and radial god rays roundtrip");
            Check(loaded.Count(r=>r.Options.MixedBulbs&&r.Options.BulbSizeVariation==200&&r.Options.BulbShapeMask==10)==1,"Mixed design not isolated");
            Check(loaded.Count(r=>r.Options.Lights.ShaftStrength>0)==1&&loaded.Count(r=>r.Options.Lights.GodrayStrength==0)==1,"Ray appearance affected unrelated decorations");
            api.Logger.Notification("HGPROBE_PASS_PERSIST 10 exact previous records: complete mod rename and v9 to v15, native rays default 50%, radial rays unchanged, independently disabled native and enabled radial on one decoration, exact geometry/payment, server-held leases intact");
            api.Event.UnregisterGameTickListener(listener);
        }catch(Exception e){api.Event.UnregisterGameTickListener(listener);api.Logger.Error("HGPROBE_FAIL {0}",e);}
    }
}
