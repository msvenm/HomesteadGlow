using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.MathTools;
namespace HomesteadGlow;

internal sealed class HomesteadGlowServer : IDisposable
{
    private const string SaveKey=LegacyMigration.SaveKey;
    private readonly ICoreServerAPI api;
    private readonly IServerNetworkChannel channel;
    private readonly TreeRegistry registry=new();
    private readonly RoofGeometry roofGeometry;
    private readonly EditorSessions sessions=new();
    private readonly EditReceipts receipts=new();
    private readonly Dictionary<string,(StringAnchor[] Anchors,byte[] Sags,StringWrap[] Wraps,long Expires)> stringStarts=new();
    private readonly Dictionary<string,int> viewRanges=new(),nearbyLimits=new();
    private readonly Dictionary<string,long> lastOpen=new(),lastSync=new(),lastLocate=new();
    private readonly Dictionary<string,Job> jobs=new();
    private readonly Dictionary<string,GroupJob> groupJobs=new();
    private sealed class GroupJob(IServerPlayer player,EditSession session,int radius,LightSettings settings,TreeRecord[] targets){
        public readonly IServerPlayer Player=player;
        public readonly EditSession Session=session;
        public CellPos Center=>Session.Layout.Root;
        public CellPos Hit=>Session.Hit;
        public readonly int Radius=radius;
        public readonly LightSettings Settings=settings;
        public readonly TreeRecord[] Targets=targets;
        public int Index,Changed,Skipped;
    }
    private long revision=DateTime.UtcNow.Ticks;
    private bool ready=false,disposed=false,dirty=false,storageFailed=false;
    private sealed record Job(IServerPlayer Player,CellPos Hit,Func<TreeLayout?> Result,Func<string> Error,IEnumerator<int> Steps,bool Surface=false,DecorationKey? Exact=null,long ExpectedRevision=0);
    private long scanTick,groupTick;
    public HomesteadGlowServer(ICoreServerAPI api)
    {
        this.api=api;roofGeometry=new(api);
        channel=api.Network.RegisterChannel("homesteadglow-v19").RegisterMessageType<ClientMessage>().RegisterMessageType<ServerMessage>().SetMessageHandler<ClientMessage>(Received);
        api.Event.SaveGameLoaded+=Load;
        api.Event.GameWorldSave+=Save;
        api.Event.PlayerDisconnect+=Disconnected;
        api.Event.DidBreakBlock+=Broken;
        api.Event.DidPlaceBlock+=Placed;
        api.Event.ServerRunPhase(EnumServerRunPhase.RunGame,()=>{if(!ready)Load();});
    }
    private void Load()
    {
        if(ready)return;
        try{
            var data=LegacyMigration.SelectSave(api.WorldManager.SaveGame.GetData,out bool migrated);
            if(data!=null){
                foreach(var r in Wire.Load(data)){
                    if(registry.TryGet(r.Key,out _)||!registry.Put(r))throw new InvalidDataException("Duplicate or excess saved decorations");
                    revision=Math.Max(revision,r.Revision);
                }
            }
            if(data!=null&&data[0]<15)dirty=true;
            if(migrated){dirty=true;api.Logger.Notification("[HomesteadGlow] Migrated {0} existing decorations to the new mod ID.",registry.Count);}
            ready=true;api.Logger.Notification("[HomesteadGlow] Loaded {0} decorated trees.",registry.Count);
        }catch(Exception e){storageFailed=true;ready=true;api.Logger.Error("[HomesteadGlow] Saved decoration data could not be read; refusing to overwrite it: {0}",e.Message);}
    }
    private void Save()
    {
        if(!ready||storageFailed||!dirty)return;
        try{api.WorldManager.SaveGame.StoreData(SaveKey,Wire.Save(registry.All));dirty=false;}
        catch(Exception e){api.Logger.Error("[HomesteadGlow] Save failed: {0}",e.Message);}
    }
    private static long Now=>Environment.TickCount64;
    private static CellPos PlayerPos(IServerPlayer p)=>new((int)Math.Floor(p.Entity.Pos.X),(int)Math.Floor(p.Entity.Pos.Y),(int)Math.Floor(p.Entity.Pos.Z));
    private bool Range(IServerPlayer p,CellPos pos,int reach=EditorSessions.PlacementReach)=>p.Entity!=null&&p.Entity.Pos.Dimension==0&&
        Math.Abs((long)pos.X)<30_000_000&&Math.Abs((long)pos.Z)<30_000_000&&pos.Y>=0&&pos.Y<api.World.BlockAccessor.MapSizeY&&
        EditorSessions.InRange(p.Entity.Pos.X,p.Entity.Pos.Y,p.Entity.Pos.Z,pos,reach);
    private bool Allowed(IServerPlayer p,CellPos pos)=>api.World.Claims.TestAccess(p,pos.BlockPos,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted;
    private void Send(IServerPlayer p,Response type,Action<BinaryWriter>? write=null)
    {
        if(!disposed)channel.SendPacket(new ServerMessage{Data=Wire.Packet((byte)type,write)},p);
    }
    private void Error(IServerPlayer p,string message)=>Send(p,Response.Error,w=>w.Write(message));
    private void EditorError(IServerPlayer p,long token,string message)=>Send(p,Response.EditorError,w=>{w.Write(token);w.Write(message);});
    private bool Replay(IServerPlayer p,long token,Request operation)
    {
        var data=receipts.Replay(p.PlayerUID,token,(byte)operation,Now);
        if(data==null)return false;
        if(!disposed)channel.SendPacket(new ServerMessage{Data=data},p);
        return true;
    }
    private void Complete(IServerPlayer p,long token,Request operation,Response response,Action<BinaryWriter> payload)
    {
        var data=Wire.Packet((byte)response,w=>{w.Write(token);payload(w);});
        receipts.Put(p.PlayerUID,token,(byte)operation,Now,data);
        if(!disposed)channel.SendPacket(new ServerMessage{Data=data},p);
    }
    private bool Throttle(Dictionary<string,long> dict,string uid,int ms)
    {
        long now=Now;if(dict.TryGetValue(uid,out long prev)&&now-prev<ms)return false;dict[uid]=now;return true;
    }
    private void Received(IServerPlayer player,ClientMessage msg)
    {
        if(disposed||!ready||player.Entity==null)return;
        long editorToken=0;
        try{
            using var r=Wire.Reader(msg.Data,1024);var request=(Request)r.ReadByte();
            if(request==Request.Nearby){int distance=Math.Clamp((int)r.ReadUInt16(),32,256),limit=Wire.NearbyLimit(r.ReadUInt16());Wire.End(r);if(Throttle(lastSync,player.PlayerUID,500)){viewRanges[player.PlayerUID]=distance;nearbyLimits[player.PlayerUID]=limit;Nearby(player);}return;}
            if(request==Request.KeepEditor||request==Request.CloseEditor){
                long token=r.ReadInt64();Wire.End(r);
                if(request==Request.KeepEditor)sessions.Renew(player.PlayerUID,token,Now);
                else sessions.Close(player.PlayerUID,token);
                return;
            }
            if(storageFailed){Error(player,"Saved tree lights could not be loaded. Contact the server owner.");return;}
            switch(request){
                case Request.Open:{var hit=Wire.Pos(r);byte face=r.ReadByte();if(face>5)throw new InvalidDataException("Invalid surface selection");Wire.End(r);OpenNew(player,hit,face);break;}
                case Request.Edit:{var key=Wire.Key(r);var host=Wire.Pos(r);Wire.End(r);OpenExisting(player,key,host);break;}
                case Request.Locate:{Wire.End(r);Locate(player);break;}
                case Request.StringPoint:{
                    var hit=Wire.Pos(r);byte face=r.ReadByte();short x=r.ReadInt16(),y=r.ReadInt16(),z=r.ReadInt16();bool guide=r.ReadBoolean();Wire.End(r);
                    SelectStringPoint(player,hit,face,x,y,z,guide);break;}
                case Request.StringCancel:{Wire.End(r);stringStarts.Remove(player.PlayerUID);StringStatus(player,"String placement cancelled.");break;}
                case Request.StringUndo:{Wire.End(r);UndoString(player);break;}
                case Request.Apply:{long token=r.ReadInt64();editorToken=token;var options=Wire.Options(r);var sags=Wire.Sags(r);int n=r.ReadByte();if(n>StringSpan.MaxAnchors)throw new InvalidDataException("Too many anchors");var points=new StringAnchor[n];for(int i=0;i<n;i++)points[i]=Wire.Anchor(r);var wraps=Wire.Wraps(r);Wire.End(r);Apply(player,token,options,sags,points,wraps);break;}
                case Request.RouteEdit:{
                    long token=r.ReadInt64();editorToken=token;byte op=r.ReadByte(),index=r.ReadByte();var sags=Wire.Sags(r);byte sag=r.ReadByte();if(sag>100||sag%10!=0)throw new InvalidDataException("Invalid sag");
                    CellPos hit=default;byte face=0;short x=0,y=0,z=0;
                    if(op<2){hit=Wire.Pos(r);face=r.ReadByte();x=r.ReadInt16();y=r.ReadInt16();z=r.ReadInt16();}
                    Wire.End(r);EditRoute(player,token,op,index,sags,sag,hit,face,x,y,z);break;}

                case Request.Remove:{long token=r.ReadInt64();editorToken=token;Wire.End(r);Remove(player,token);break;}
                case Request.ApplyGroup:{
                    long token=r.ReadInt64();editorToken=token;int radius=r.ReadByte();
                    if(!LightSettings.TryDecode(r.ReadBytes(LightSettings.EncodedLength),out var light))throw new InvalidDataException("Invalid group light settings");
                    Wire.End(r);StartGroup(player,token,radius,light);break;
                }
            }
        }catch(Exception e){api.Logger.Warning("[HomesteadGlow] Tree-light request rejected: {0}",e.Message);if(editorToken>0)EditorError(player,editorToken,"Light editor request rejected.");else Error(player,"Tree light request rejected.");}
    }
    private AssetLocation? Held(IServerPlayer p)=>p.InventoryManager.ActiveHotbarSlot?.Itemstack?.Collectible is Item item?item.Code:null;
    private void StringStatus(IServerPlayer p,string message,bool error=false){
        long now=Now;StringAnchor[] anchors=[];byte[] sags=[];StringWrap[] wraps=[];int remaining=0;
        if(stringStarts.TryGetValue(p.PlayerUID,out var start)){
            if(start.Expires>now){anchors=start.Anchors;sags=start.Sags;wraps=start.Wraps;remaining=(int)Math.Min(StringPlacementState.LeaseMs,start.Expires-now);}
            else stringStarts.Remove(p.PlayerUID);
        }
        Send(p,Response.StringStatus,w=>{w.Write(message);w.Write(error);w.Write((byte)anchors.Length);foreach(var a in anchors)Wire.Anchor(w,a);Wire.Sags(w,sags);Wire.Wraps(w,wraps);w.Write(remaining);});
    }
    private void UndoString(IServerPlayer p){
        if(!stringStarts.TryGetValue(p.PlayerUID,out var start)||start.Expires<=Now||Held(p)?.Equals(LightInventory.StringCode)!=true){StringStatus(p,"No pending string point to undo.",true);return;}
        if(start.Anchors.Length<=1)stringStarts.Remove(p.PlayerUID);
        else stringStarts[p.PlayerUID]=(start.Anchors[..^1],start.Sags[..^1],start.Wraps[..^1],Now+StringPlacementState.LeaseMs);
        StringStatus(p,"Last string point removed.");
    }
    private void SelectStringPoint(IServerPlayer p,CellPos hit,byte face,short x,short y,short z,bool guide)
    {
        if(!Throttle(lastOpen,p.PlayerUID,300)){StringStatus(p,"Please wait a moment before selecting the next point.",true);return;}
        if(Held(p)?.Equals(LightInventory.StringCode)!=true||!Range(p,hit)||!Allowed(p,hit)){StringStatus(p,"Hold String Lights and select a nearby permitted support.",true);return;}
        if(jobs.ContainsKey(p.PlayerUID)||groupJobs.ContainsKey(p.PlayerUID)){StringStatus(p,"Finish the current light operation first.",true);return;}
        var acc=api.World.BlockAccessor;
        if(!StringModel.TryAnchor(acc,hit,face,x,y,z,out var anchor)){StringStatus(p,"Select an exposed block face for the string attachment.",true);return;}
        if(!stringStarts.TryGetValue(p.PlayerUID,out var start)||Now>=start.Expires){
            stringStarts[p.PlayerUID]=([anchor],[],[],Now+StringPlacementState.LeaseMs);sessions.Remove(p.PlayerUID);
            StringStatus(p,"Start selected. Shift+right-click adds guide points; right-click finishes. Shift+Backspace undoes; Ctrl+Shift+right-click cancels.");return;
        }
        if(guide&&start.Anchors.Length>=StringSpan.MaxAnchors-1){StringStatus(p,"15 points selected. Right-click to choose the final support.",true);return;}
        var points=start.Anchors.Append(anchor).ToArray();
        var span=new StringSpan(points[0].Host,points,start.Sags.Append(StringSpan.Inherit),start.Wraps.Append(default(StringWrap)));
        if(!span.Valid&&!StringCornerRouting.CanWrapLast(span)){StringStatus(p,"Each section must be 0.5–32 blocks; the whole route may be up to 60 blocks.",true);return;}
        if(!StringModel.SupportsPresent(acc,span)||start.Anchors.Any(a=>!Allowed(p,a.Host))){StringStatus(p,"A support is missing or unavailable. Undo or cancel the route.",true);return;}
        var resolved=StringCornerRouting.ResolveLast(acc,span,guide||start.Anchors.Length>1?new byte[]{0}:new byte[]{40,20,0},pos=>Allowed(p,pos));
        if(resolved is not {} result){StringStatus(p,"The route is blocked, too long, unloaded or crosses land you cannot build on. Choose another support.",true);return;}
        span=result.Span;byte sag=result.Sag;
        if(guide){
            stringStarts[p.PlayerUID]=(points,start.Sags.Append(sag).ToArray(),span.Wraps.ToArray(),Now+StringPlacementState.LeaseMs);
            StringStatus(p,$"Guide point {points.Length} selected. Shift+right-click adds another; right-click finishes.");return;
        }
        if(registry.Count>=TreeRegistry.MaxRecords){StringStatus(p,"Server decoration limit reached.",true);return;}
        // Confirmed guides are tight by default; inherit global sag after placement.
        span=span.WithOverrides(Enumerable.Repeat(StringSpan.Inherit,span.Count-1));
        var group=StringModel.NewGroup();var layout=new TreeLayout(span.Root,group,[],false,span);
        var opts=StringModel.InitialOptions(span,sag) with{Seed=Random.Shared.Next()};
        stringStarts.Remove(p.PlayerUID);OpenLayout(p,hit,layout,null,false,opts);
    }
    private void EditRoute(IServerPlayer p,long token,byte op,int index,byte[] sags,byte sag,CellPos hit,byte face,short x,short y,short z){
        if(!GetSession(p,token,out var session))return;
        var l=session!.Layout;
        if(session.Locked||l.Span is not {} span||op>2||index>=span.Count||sags.Length!=span.Count-1||
           op==1&&span.Count>=StringSpan.MaxAnchors||op==2&&span.Count<=2){EditorError(p,token,"This route edit is unavailable.");return;}
        registry.TryGet(l.Root,l.Group,out var existing);
        if(existing!=null&&StringModel.Hosts(existing).Any(pos=>!Allowed(p,pos))){EditorError(p,token,"You no longer have permission for all these lights.");return;}
        StringAnchor anchor=default;
        if(op<2&&(!Range(p,hit)||!Allowed(p,hit)||!StringModel.TryAnchor(api.World.BlockAccessor,hit,face,x,y,z,out anchor))){
            EditorError(p,token,"Select a nearby permitted exposed support.");return;
        }
        span=StringCornerRouting.ResolveEdit(api.World.BlockAccessor,span.WithOverrides(sags).Edit(index,op,anchor),sag,index,op,pos=>Allowed(p,pos));
        if(!span.Valid){EditorError(p,token,"Route exceeds the section or total distance limit.");return;}
        l=l with{Span=span};sessions.ReplaceLayout(p.PlayerUID,token,l,op<2?hit:session.Hit,Now);
        Send(p,Response.RouteEdited,w=>{w.Write(token);Wire.Layout(w,l);});
    }
    private void OpenNew(IServerPlayer p,CellPos hit,byte face)
    {
        if(!Range(p,hit)||!Allowed(p,hit)){Error(p,"Move closer to a surface you can build on.");return;}
        string group=DecorationSelection.PlacementGroup(api.World.BlockAccessor,hit,face,Held(p));
        if(group==""){Error(p,"Hold the correct HomesteadGlow light item to place new lights.");return;}
        // The server, not a client-supplied mode, determines which type may be placed.
        Open(p,hit,face,group,null);
    }
    private void OpenExisting(IServerPlayer p,DecorationKey key,CellPos host)
    {
        if(!Range(p,host)||!registry.TryGet(key,out var record)||record==null||
            !DecorationSelection.ContainsHost(record,host)||!Allowed(p,host)||!Allowed(p,record.Root)){
            Error(p,"This decoration is no longer nearby or you do not have permission. Use the nearby lights locator again.");return;
        }
        if(record.Span is {} span){
            if(!Throttle(lastOpen,p.PlayerUID,400)){Error(p,"Please wait a moment before editing lights again.");return;}
            if(jobs.ContainsKey(p.PlayerUID)||groupJobs.ContainsKey(p.PlayerUID)){Error(p,"Finish the current light operation first.");return;}
            stringStarts.Remove(p.PlayerUID);
            OpenLayout(p,host,new(record.Root,record.Group,[],false,span),record,false);return;
        }
        byte face=SurfaceBlocks.IsHanging(record.Group)?SurfaceBlocks.Face(record.Group):record.Group==SurfaceBlocks.Ceiling?(byte)2:
            record.Bulbs.FirstOrDefault(b=>record.Root.Add(b.Host)==host).Face;
        Open(p,host,face,record.Group,record);
    }
    private void Locate(IServerPlayer p)
    {
        if(!Throttle(lastLocate,p.PlayerUID,900)){Error(p,"Please wait a moment before locating lights again.");return;}
        if(p.Entity.Pos.Dimension!=0){Send(p,Response.Choices,w=>w.Write((ushort)0));return;}
        var options=DecorationSelection.Nearby(registry,PlayerPos(p),pos=>Range(p,pos),(r,pos)=>Allowed(p,pos)&&Allowed(p,r.Root));
        Send(p,Response.Choices,w=>{w.Write((ushort)options.Length);foreach(var choice in options){Wire.Pos(w,choice.Host);Wire.Record(w,choice.Record);}});
    }
    private void Open(IServerPlayer p,CellPos hit,byte face,string group,TreeRecord? exact)
    {
        if(!Throttle(lastOpen,p.PlayerUID,400)){Error(p,"Please wait a moment before editing lights again.");return;}
        if(!Range(p,hit)||!Allowed(p,hit)){Error(p,"Move closer to a decoration you can build on.");return;}
        if(groupJobs.ContainsKey(p.PlayerUID)){Error(p,"Group lighting update is still running.");return;}
        if(jobs.ContainsKey(p.PlayerUID)){Error(p,"Light discovery is still running.");return;}
        if(jobs.Count>=4){Error(p,"Light discovery is busy. Try again shortly.");return;}
        var acc=api.World.BlockAccessor;
        Block? ReadRoof(CellPos pos)=>pos.Y<0||pos.Y>=acc.MapSizeY?null:acc.GetBlockOrNull(pos.X,pos.Y,pos.Z,BlockLayersAccess.Solid);
        // Even a disconnected, obstructed or changed surface must be removable.
        // If the clicked anchor is gone, skip discovery and open exact saved data.
        if(exact!=null&&!TreeBlocks.Matches(acc,hit,exact.Group)){
            OpenLayout(p,hit,new(exact.Root,exact.Group,[],true),exact,true);return;
        }
        Job job;
        if(SurfaceBlocks.IsSurface(group)){
            bool hanging=SurfaceBlocks.IsHanging(group);
            face=hanging?SurfaceBlocks.Face(group):(byte)2;
            var scan=new SurfaceDiscovery();
            var roots=registry.Near(hit,SurfaceDiscovery.MaxSpan*2,TreeRegistry.MaxRecords,r=>r.Group==group).Select(r=>r.Root).ToArray();
            Site[] ReadSurface(CellPos pos){
                var block=ReadRoof(pos);
                if(!SurfaceBlocks.Candidate(block))return [];
                if(hanging)return SurfaceBlocks.HangingSites(block!,acc,pos,face,roofGeometry,n=>Allowed(p,n));
                return SurfaceBlocks.Underside(block!,acc,pos,roofGeometry).Where(pt=>
                    SurfaceBlocks.FreeDepth(acc,pos,2,pt.X,pt.Y,pt.Z,n=>Allowed(p,n),4)>=2).Select(pt=>
                    new Site(pos,TreeZones.Trunk,2,new(pt.X,pt.Y,pt.Z,pt.X,pt.Y,pt.Z),SurfaceBlocks.Signature(block!))).ToArray();
            }
            job=new(p,hit,()=>scan.Result,()=>scan.Error,scan.Scan(hit,group,ReadSurface,pos=>Allowed(p,pos),roots).GetEnumerator(),true);
        }else if(group==RoofBlocks.Group){
            var scan=new RoofDiscovery();
            var roots=registry.Near(hit,RoofDiscovery.MaxSpan*2,TreeRegistry.MaxRecords).Where(r=>r.Group==RoofBlocks.Group).Select(r=>r.Root).ToArray();
            job=new(p,hit,()=>scan.Result,()=>scan.Error,scan.Scan(hit,ReadRoof,pos=>Allowed(p,pos),(block,pos)=>roofGeometry.Profile(block,acc,pos),roots).GetEnumerator());
        }else if(FrameBlocks.IsStructure(group)){
            string structure=group;
            var scan=new FrameDiscovery();
            var roots=registry.Near(hit,FrameDiscovery.MaxSpan*2,TreeRegistry.MaxRecords,r=>r.Group==structure).Select(r=>r.Root).ToArray();
            // Reuse the plane of a previously decorated full glass opening
            // when the user clicks from an adjacent side.
            var prior=exact??registry.AtHost(hit).FirstOrDefault(r=>r.Group==structure);
            if(FrameBlocks.IsFrame(structure)&&prior?.Bulbs.FirstOrDefault() is {} bulb&&prior.Bulbs.Length>0)face=bulb.Face;
            byte hitFace=face;
            RoofPoint[] FenceProfile(CellPos pos){var block=ReadRoof(pos);if(block==null)return [];return roofGeometry.Profile(FrameBlocks.ClosedGate(api.World,block),acc,pos);}
            job=new(p,hit,()=>scan.Result,()=>scan.Error,scan.Scan(hit,pos=>FrameBlocks.Describe(acc,pos,hitFace),pos=>Allowed(p,pos),FenceProfile,roots).GetEnumerator());
        }else{
            var scan=new TreeDiscovery();
            job=new(p,hit,()=>scan.Result,()=>scan.Error,scan.Scan(hit,pos=>TreeBlocks.Read(acc,pos),pos=>Allowed(p,pos)).GetEnumerator());
        }
        jobs[p.PlayerUID]=job with{Exact=exact?.Key,ExpectedRevision=exact?.Revision??0};sessions.Remove(p.PlayerUID);
        if(scanTick==0)scanTick=api.Event.RegisterGameTickListener(ScanTick,20);
    }
    private void ScanTick(float dt)
    {
        // Global budget: at most 18 cooperative scan steps per server tick.
        int budget=18;
        foreach(var j in jobs.Values.ToArray()){
            if(budget<=0)break;
            int share=Math.Min(j.Surface?3:18,Math.Max(1,budget/jobs.Count));
            bool more=true;
            try{
                if(!Range(j.Player,j.Hit)){more=false;Error(j.Player,"Tree selection is no longer nearby.");}
                else{
                    for(int i=0;i<share&&more;i++){more=j.Steps.MoveNext();budget--;}
                    if(!more){
                        var l=j.Result();
                        if(j.Exact is {} key){
                            if(!registry.TryGet(key,out var existing)||existing==null||existing.Revision!=j.ExpectedRevision){
                                Error(j.Player,"The selected decoration changed. Locate it again.");
                            }else{
                                // Never accidentally create or edit a different decoration
                                // when a connected roof/ceiling/edge changed since placement.
                                bool locked=l==null||l.Root!=key.Root||l.Group!=key.Group;
                                OpenLayout(j.Player,j.Hit,locked?new(key.Root,key.Group,[],true):l!,existing,locked);
                            }
                        }else if(l==null)Error(j.Player,j.Error());
                        else{
                            registry.TryGet(l.Root,l.Group,out var existing);
                            if(existing==null&&!DecorationSelection.HoldsFor(Held(j.Player),l.Group))Error(j.Player,"Hold the correct light item to create this decoration.");
                            else OpenLayout(j.Player,j.Hit,l,existing,false);
                        }
                    }
                }
            }catch(Exception e){
                more=false;api.Logger.Warning("[HomesteadGlow] Light discovery failed: {0}",e.Message);
                if(j.Exact is {} key&&Range(j.Player,j.Hit)&&registry.TryGet(key,out var existing)&&existing!=null&&existing.Revision==j.ExpectedRevision)
                    OpenLayout(j.Player,j.Hit,new(key.Root,key.Group,[],true),existing,true);
                else Error(j.Player,"Could not discover this decoration.");
            }
            if(!more){j.Steps.Dispose();jobs.Remove(j.Player.PlayerUID);}
        }
        if(jobs.Count==0&&scanTick!=0){api.Event.UnregisterGameTickListener(scanTick);scanTick=0;}
    }
    private void OpenLayout(IServerPlayer p,CellPos hit,TreeLayout layout,TreeRecord? existing,bool locked,TreeOptions? initial=null)
    {
        if(!Allowed(p,layout.Root)){Error(p,"You do not have permission for this decoration.");return;}
        var opts=existing?.Options??initial??(layout.Group==SurfaceBlocks.Ceiling?TreeOptions.Default with{Count=64,Zones=(TreeZones)CeilingPattern.RowsEW}:
            SurfaceBlocks.IsHanging(layout.Group)?TreeOptions.Default with{Count=64,Zones=(TreeZones)HangingPattern.Even}:
            layout.Group==RoofBlocks.Group?TreeOptions.Default with{Zones=(TreeZones)RoofPattern.Random}:
            FrameBlocks.IsFrame(layout.Group)?TreeOptions.Default with{Count=32,Zones=(TreeZones)FrameMask.All}:
            layout.Group==FrameBlocks.Fence?TreeOptions.Default with{Count=32,Zones=(TreeZones)FencePattern.TopLine}:TreeOptions.Default);
        if(existing==null&&initial==null)opts=opts with{Cable=SurfaceBlocks.IsHanging(layout.Group)?CableStyle.Flat:CableStyle.Off};
        if(!FrameBlocks.IsExtended(layout.Group)&&!layout.Sites.Any(s=>(s.Zone&opts.Zones)!=0)&&!locked)
            opts=opts with{Zones=layout.Sites.Select(s=>s.Zone).Aggregate(TreeZones.None,(a,b)=>a|b)};
        long token=Random.Shared.NextInt64(1,long.MaxValue);
        stringStarts.Remove(p.PlayerUID);
        sessions.Open(p.PlayerUID,token,hit,layout,Now,existing?.Revision??0,locked,existing!=null);
        Send(p,Response.Layout,w=>{w.Write(token);Wire.Layout(w,layout);Wire.Options(w,opts);w.Write(existing!=null);if(existing!=null)Wire.Record(w,existing);w.Write(locked);});
    }
    private bool EditorNear(IServerPlayer p,EditSession session,TreeRecord? current){
        // Creation retains strict initial reach. Existing decorations may be
        // edited while the player drifts a few blocks or moves along the same
        // long string/roof. Editing does not authorize another decoration.
        return EditorSessions.IsNear(session,current,(host,reach)=>Range(p,host,reach),host=>Allowed(p,host));
    }
    private bool GetSession(IServerPlayer p,long token,out EditSession? session)
    {
        var status=sessions.Find(p.PlayerUID,token,Now,out session);
        if(status!=EditSessionFailure.None){EditorError(p,token,EditorSessions.Message(status,false));return false;}
        var s=session!;
        registry.TryGet(s.Layout.Root,s.Layout.Group,out var current);
        status=EditorSessions.CheckContext(s,current,EditorNear(p,s,current),Allowed(p,s.Hit)&&Allowed(p,s.Layout.Root));
        if(status!=EditSessionFailure.None){
            EditorError(p,token,EditorSessions.Message(status,s.Existing));
            return false;
        }
        sessions.Renew(p.PlayerUID,token,Now);
        return true;
    }
    private void Apply(IServerPlayer p,long token,TreeOptions opts,byte[] sags,StringAnchor[] points,StringWrap[] wraps)
    {
        if(Replay(p,token,Request.Apply)||!GetSession(p,token,out var session))return;
        var l=session!.Layout;var acc=api.World.BlockAccessor;
        if(!opts.ValidFor(l.Group)){EditorError(p,token,"Invalid decoration settings.");return;}
        registry.TryGet(l.Root,l.Group,out var existing);
        bool isString=l.Span!=null&&StringModel.IsString(l.Group);
        if(isString){
            if(sags.Length!=l.Span!.Value.Count-1||!l.Span.Value.Anchors.SequenceEqual(points)||!l.Span.Value.Wraps.SequenceEqual(wraps)){EditorError(p,token,"The draft route changed. Reopen this decoration before applying.");return;}
            l=l with{Span=l.Span.Value.WithOverrides(sags)};
            if(existing!=null&&StringModel.Hosts(existing).Any(pos=>!Allowed(p,pos))){EditorError(p,token,"You no longer have permission for all these lights.");return;}
        }else if(sags.Length!=0||points.Length!=0||wraps.Length!=0){EditorError(p,token,"Invalid section settings.");return;}
        bool unchanged=existing!=null&&SameLayout(existing.Options,opts,l.Group)&&existing.Span==l.Span;
        if(isString){
            if(existing==null&&Held(p)?.Equals(LightInventory.StringCode)!=true){EditorError(p,token,"Keep String Lights selected to place the new string.");return;}
            if(!StringModel.Clear(acc,l.Span!.Value,opts.CableSag,pos=>Allowed(p,pos))){EditorError(p,token,"The string path or support is blocked, unloaded, or outside your permissions. Adjust sag, or remove and replace it.");return;}
        }
        if(session.Locked&&!unchanged){EditorError(p,token,"The original layout cannot be rediscovered. Edit appearance or remove the decoration.");return;}
        if(!isString&&!unchanged&&!TreeBlocks.Matches(acc,l.Root,l.Group)){EditorError(p,token,"The surface changed. Reopen it.");return;}
        if(existing!=null&&existing.Group!=l.Group){EditorError(p,token,"The selected decoration changed. Reopen it.");return;}
        var bulbs=unchanged?existing!.Bulbs:TreeDistribution.Choose(l,opts);
        if(bulbs.Length==0&&!unchanged){EditorError(p,token,"Choose a tree part containing light locations.");return;}
        if(!isString)foreach(var bulb in bulbs.GroupBy(b=>b.Host).Select(g=>g.First())){
            var host=l.Root.Add(bulb.Host);
            if(!Allowed(p,host)||!unchanged&&!TreeBlocks.Matches(acc,host,l.Group,bulb.Signature)){EditorError(p,token,"The surface or land permissions changed. Reopen it.");return;}
        }
        if(!unchanged&&SurfaceBlocks.IsHanging(l.Group)){
            // Clearance is revalidated against live loaded collision geometry
            // and claim permissions on the complete vertical strand.
            foreach(var strand in bulbs.GroupBy(b=>(b.Host,b.Face,b.X,b.Y,b.Z))){
                var k=strand.Key;byte max=strand.Max(b=>b.Drop);
                if(SurfaceBlocks.FreeDepth(acc,l.Root.Add(k.Host),k.Face,k.X,k.Y,k.Z,pos=>Allowed(p,pos),max)<max){
                    EditorError(p,token,"A hanging strand is obstructed or outside your permissions. Reopen or shorten it.");return;
                }
            }
        }
        // Reject overlaps if another editor saved a newly merged roof while this
        // session was open. Old tree records never participate in roof accounting.
        if(!isString&&!unchanged&&FrameBlocks.IsExtended(l.Group)){
            var selected=bulbs.Select(b=>l.Root.Add(b.Host)).ToHashSet();
            if(selected.Any(host=>registry.AtHost(host).Any(r=>r.Group==l.Group&&r.Root!=l.Root))){
                EditorError(p,token,"Another decorated structure overlaps these locations. Reopen it.");return;
            }
        }
        if(existing==null&&registry.Count>=TreeRegistry.MaxRecords){EditorError(p,token,"Server decoration limit reached.");return;}
        bool creative=LightInventory.Creative(p);
        var plan=LightEconomy.Plan(existing?.Bulbs.Length??0,existing?.Paid??0,bulbs.Length,creative);
        var item=api.World.GetItem(LightInventory.CodeFor(l.Group));
        if(item==null){EditorError(p,token,"Tree Light item is unavailable. Check the mod installation.");return;}
        if(!LightInventory.TryTake(LightInventory.Slots(p),item,plan.Cost)){
            EditorError(p,token,$"You need {plan.Cost} {(isString?"String Lights":l.Group==SurfaceBlocks.Ceiling?"Ceiling Lights":SurfaceBlocks.IsHanging(l.Group)?"Hanging Lights":l.Group==RoofBlocks.Group?"Roof Lights":l.Group==FrameBlocks.Fence?"Fence Lights":FrameBlocks.IsFrame(l.Group)?"Frame Lights":"Tree Lights")} in your hotbar or backpack.");return;
        }
        var record=new TreeRecord(l.Root,l.Group,opts,bulbs,++revision,plan.Paid,l.Span);
        if(!registry.Put(record)){LightInventory.Return(api.World,p,item,plan.Cost);EditorError(p,token,"Server decoration limit reached.");return;}
        dirty=true;sessions.Remove(p.PlayerUID);
        LightInventory.Return(api.World,p,item,plan.Refund);
        Complete(p,token,Request.Apply,Response.Applied,w=>Wire.Pos(w,l.Root));BroadcastNearby(l.Root,p,FrameBlocks.IsExtended(l.Group));
    }
    private void StartGroup(IServerPlayer p,long token,int radius,LightSettings light)
    {
        if(Replay(p,token,Request.ApplyGroup)||groupJobs.TryGetValue(p.PlayerUID,out var active)&&active.Session.Token==token||!GetSession(p,token,out var session))return;
        if(!light.Valid||light.Sync!=SyncMode.Group||!GroupLighting.Radii.Contains(radius)){
            EditorError(p,token,"Choose Group synchronization and a valid control radius.");return;
        }
        if(groupJobs.ContainsKey(p.PlayerUID)||groupJobs.Count>=4){EditorError(p,token,"A group update is still running. Try again shortly.");return;}
        var targets=GroupLighting.Targets(registry,session!.Layout.Root,radius,light.Group);
        if(targets.Length==0){EditorError(p,token,"No already-decorated lights assigned to this group within the radius.");return;}
        if(targets.Length>GroupLighting.MaxTargets){EditorError(p,token,"More than 32 decorations match. Reduce the control radius.");return;}
        // This is an appearance-only operation, never a purchase or placement.
        sessions.Remove(p.PlayerUID);
        groupJobs[p.PlayerUID]=new(p,session,radius,light,targets);
        if(groupTick==0)groupTick=api.Event.RegisterGameTickListener(GroupTick,20);
    }
    private void GroupTick(float dt)
    {
        // At most one existing decoration per server tick globally. No terrain
        // traversal, no re-indexing every bulb, and only one broadcast at completion.
        var job=groupJobs.Values.FirstOrDefault();
        if(job==null){StopGroupTick();return;}
        try{
            registry.TryGet(job.Session.Layout.Root,job.Session.Layout.Group,out var origin);
            if(!EditorNear(job.Player,job.Session,origin)||!Allowed(job.Player,job.Hit)||!Allowed(job.Player,job.Center)){
                job.Skipped+=job.Targets.Length-job.Index;job.Index=job.Targets.Length;
            }else if(job.Index<job.Targets.Length){
                var r=job.Targets[job.Index++];
                bool permitted=registry.TryGet(r.Key,out var current)&&current!.Revision==r.Revision&&
                    current.Options.Lights.Sync==SyncMode.Group&&current.Options.Lights.Group==job.Settings.Group&&
                    Allowed(job.Player,r.Root)&&StringModel.Hosts(r).All(pos=>Allowed(job.Player,pos));
                if(permitted&&registry.UpdateLights(r.Key,r.Revision,job.Settings,++revision)){job.Changed++;dirty=true;}
                else job.Skipped++;
            }
        }catch(Exception e){
            api.Logger.Warning("[HomesteadGlow] Group update interrupted: {0}",e.Message);
            job.Skipped=job.Targets.Length-job.Changed;job.Index=job.Targets.Length;
        }
        if(job.Index<job.Targets.Length)return;
        FinishGroup(job,true);
    }
    private void FinishGroup(GroupJob job,bool notify)
    {
        groupJobs.Remove(job.Player.PlayerUID);
        if(notify)Complete(job.Player,job.Session.Token,Request.ApplyGroup,Response.GroupApplied,w=>{w.Write((ushort)job.Changed);w.Write((ushort)job.Skipped);});
        if(job.Changed>0){
            foreach(var p in api.World.AllOnlinePlayers.OfType<IServerPlayer>()){
                long radius=ViewRange(p)+128L+job.Radius;
                if(p.Entity!=null&&p.Entity.Pos.Dimension==0&&PlayerPos(p).Hdist2(job.Center)<=radius*radius)Nearby(p);
            }
        }
        if(groupJobs.Count==0)StopGroupTick();
    }
    private void StopGroupTick(){if(groupTick!=0){api.Event.UnregisterGameTickListener(groupTick);groupTick=0;}}
    internal static bool SameLayout(TreeOptions a,TreeOptions b,string group="")=>(!StringModel.IsString(group)||a.CableSag==b.CableSag)&&a.Count==b.Count&&a.Zones==b.Zones&&a.Seed==b.Seed&&a.DropLength==b.DropLength&&a.Spacing==b.Spacing;
    private void Remove(IServerPlayer p,long token)
    {
        if(Replay(p,token,Request.Remove)||!GetSession(p,token,out var session))return;
        var root=session!.Layout.Root;
        registry.TryGet(root,session.Layout.Group,out var existing);
        if(existing==null||existing.Group!=session.Layout.Group){EditorError(p,token,"The selected decoration changed. Reopen it.");return;}
        if(existing!=null&&StringModel.Hosts(existing).Any(pos=>!Allowed(p,pos))){EditorError(p,token,"You no longer have permission for all these lights.");return;}
        int refund=LightEconomy.Plan(existing?.Bulbs.Length??0,existing?.Paid??0,0,LightInventory.Creative(p)).Refund;
        var item=api.World.GetItem(LightInventory.CodeFor(session.Layout.Group));
        if(refund>0&&item==null){EditorError(p,token,"Tree Light item is unavailable. Check the mod installation.");return;}
        registry.Remove(new DecorationKey(root,session.Layout.Group));dirty=true;sessions.Remove(p.PlayerUID);
        if(item!=null)LightInventory.Return(api.World,p,item,refund);
        Complete(p,token,Request.Remove,Response.Applied,w=>Wire.Pos(w,root));BroadcastNearby(root,p,FrameBlocks.IsExtended(session.Layout.Group));
    }
    private int ViewRange(IServerPlayer p)=>viewRanges.GetValueOrDefault(p.PlayerUID,48);
    private void Nearby(IServerPlayer p)
    {
        if(p.Entity==null||p.Entity.Pos.Dimension!=0){Send(p,Response.Nearby,w=>w.Write((ushort)0));return;}
        var center=PlayerPos(p);
        int range=ViewRange(p);long normal=range+64L;
        int limit=nearbyLimits.GetValueOrDefault(p.PlayerUID,Wire.DefaultNearbyRecords);
        var records=registry.Near(center,range+128,limit,r=>FrameBlocks.IsExtended(r.Group)||r.Root.Hdist2(center)<=normal*normal);
        var valid=new List<TreeRecord>(records.Length);
        foreach(var r in records){
            if(r.Span==null&&TreeBlocks.IsLoaded(api.World.BlockAccessor,r.Root)&&!TreeBlocks.Matches(api.World.BlockAccessor,r.Root,r.Group)){registry.Remove(r.Key);dirty=true;continue;}
            valid.Add(r);
        }
        if(!disposed)channel.SendPacket(new ServerMessage{Data=Wire.NearbySnapshot(valid,limit)},p);
    }
    private void BroadcastNearby(CellPos root,IServerPlayer? editor=null,bool roof=false)
    {
        foreach(var p in api.World.AllOnlinePlayers.OfType<IServerPlayer>())
            {long radius=ViewRange(p)+(roof?128L:64L);if(p.Entity!=null&&p.Entity.Pos.Dimension==0&&(p==editor||PlayerPos(p).Hdist2(root)<=radius*radius))Nearby(p);}
    }
    private void Broken(IServerPlayer player,int oldId,BlockSelection sel)=>BlockUpdated(sel);
    private void Placed(IServerPlayer player,int oldId,BlockSelection sel,ItemStack stack)=>BlockUpdated(sel);
    private void BlockUpdated(BlockSelection sel)
    {
        if(sel?.Position==null||sel.Position.dimension!=0||registry.Count==0)return;
        var pos=CellPos.From(sel.Position);
        foreach(var r in registry.AtHost(pos)){
            // Obstructions or missing supports hide the entire string on the client;
            // retain its paid record for removal or when the support is restored.
            if(r.Span!=null)continue;
            if(pos==r.Root&&!TreeBlocks.Matches(api.World.BlockAccessor,r.Root,r.Group)){registry.Remove(r.Key);dirty=true;BroadcastNearby(r.Root,roof:FrameBlocks.IsExtended(r.Group));continue;}
            var rel=pos.Minus(r.Root);
            if(r.Bulbs.Any(b=>b.Host==rel&&!TreeBlocks.Matches(api.World.BlockAccessor,pos,r.Group,b.Signature))){
                var remaining=r.Bulbs.Where(b=>b.Host!=rel||TreeBlocks.Matches(api.World.BlockAccessor,pos,r.Group,b.Signature)).ToArray();
                registry.Put(r with{Bulbs=remaining,Paid=LightEconomy.Plan(r.Bulbs.Length,r.Paid,remaining.Length,true).Paid,Revision=++revision});dirty=true;BroadcastNearby(r.Root,roof:FrameBlocks.IsExtended(r.Group));
            }
        }
    }
    private void Disconnected(IServerPlayer p)
    {
        if(jobs.Remove(p.PlayerUID,out var job))job.Steps.Dispose();if(groupJobs.TryGetValue(p.PlayerUID,out var gj))FinishGroup(gj,false);sessions.Remove(p.PlayerUID);receipts.Remove(p.PlayerUID);lastOpen.Remove(p.PlayerUID);lastSync.Remove(p.PlayerUID);viewRanges.Remove(p.PlayerUID);nearbyLimits.Remove(p.PlayerUID);lastLocate.Remove(p.PlayerUID);stringStarts.Remove(p.PlayerUID);
    }
    public void Dispose()
    {
        if(disposed)return;Save();disposed=true;
        api.Event.SaveGameLoaded-=Load;api.Event.GameWorldSave-=Save;api.Event.PlayerDisconnect-=Disconnected;
        api.Event.DidBreakBlock-=Broken;api.Event.DidPlaceBlock-=Placed;
        if(scanTick!=0)api.Event.UnregisterGameTickListener(scanTick);
        StopGroupTick();groupJobs.Clear();
        foreach(var j in jobs.Values)j.Steps.Dispose();jobs.Clear();sessions.Clear();receipts.Clear();stringStarts.Clear();
    }
}
