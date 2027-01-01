using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Config;
namespace HomesteadGlow;
internal sealed class HomesteadGlowClient:IDisposable
{
    private readonly ICoreClientAPI api;
    private readonly IClientNetworkChannel channel;
    private readonly TreeRenderer renderer;
    private readonly ClientConfig config;
    private readonly RoofGeometry placementProfiles;
    private SettingsDialog? settings;
    private (CellPos Host,byte Face,string Item,int BlockId,PreviewQuality Quality)? sampleKey;
    private SurfaceGhost? sampleGhost;
    private long sampleChangedAt;
    private bool samplePending;
    private const string ConfigFile="homesteadglow-client.json";
    private readonly LightPresetConfig presets;
    private LightSettings? clipboard;
    private const string PresetFile="homesteadglow-presets.json";
    private TreeDialog? dialog;
    private sealed record RouteDraft(long Token,TreeLayout Layout,TreeOptions Options,TreeRecord? Existing,byte Operation,int Index);
    private RouteDraft? routeDraft;
    private StringAnchor? editAim;
    private StringSpan? editPreview;
    private long editAimChanged;
    private bool editAimResolved;
    private LocatorDialog? locator;
    private const string LocatorHotkey="homesteadglow-locate";
    private readonly StringPlacementState placement=new();
    private long placementTick;
    private long tick;private bool ready,disposed,waiting;
    private long waitingUntil,heartbeatAt;
    private int previousVisibility=-1,previousNearbyLimit=-1;
    private long nextNearby;
    private bool technicalDirty;
    private long technicalSaveAt;
    private (int X,int Z,int Dim) previous=(int.MinValue,int.MinValue,int.MinValue);
    public HomesteadGlowClient(ICoreClientAPI api)
    {
        this.api=api;
        config=new ClientConfig();
        try{config=LegacyMigration.ReadConfig<ClientConfig>(api,ConfigFile,out _)??config;config.Normalize();api.StoreModConfig(config,ConfigFile);}catch{config.Normalize();}
        try{presets=LegacyMigration.ReadConfig<LightPresetConfig>(api,PresetFile,out bool migrated)??new();presets.Normalize();if(migrated)try{api.StoreModConfig(presets,PresetFile);}catch(Exception e){api.Logger.Warning("[HomesteadGlow] Could not store migrated presets: {0}",e.Message);}}
        catch{presets=new();}
        renderer=new(api,config);placementProfiles=new(api);
        channel=api.Network.RegisterChannel("homesteadglow-v19").RegisterMessageType<ClientMessage>().RegisterMessageType<ServerMessage>().SetMessageHandler<ServerMessage>(Received);
        LegacyMigration.CopyKeyBindings(api);
        api.Input.RegisterHotKey(LocatorHotkey,Lang.Get("homesteadglow:locator-hotkey"),GlKeys.L,HotkeyType.GUIOrOtherControls,false,true,true);
        api.Input.SetHotKeyHandler(LocatorHotkey,_=>Locate());
        api.Input.RegisterHotKey("homesteadglow-string-undo",Lang.Get("homesteadglow:string-undo-hotkey"),GlKeys.BackSpace,HotkeyType.GUIOrOtherControls,false,false,true);
        api.Input.SetHotKeyHandler("homesteadglow-string-undo",_=>{
            if(routeDraft!=null&&!waiting){RestoreRoute(routeDraft.Layout);return true;}
            if(!placement.Start.HasValue||!api.Input.MouseGrabbed||dialog?.EditorActive==true||api.World.Player?.InventoryManager.ActiveHotbarSlot?.Itemstack?.Collectible is not Item i||!i.Code.Equals(LightInventory.StringCode))return false;
            Begin(Request.StringUndo);return true;
        });
        api.Event.MouseDown+=MouseDown;api.Event.LevelFinalize+=Level;api.Event.BlockChanged+=PlacementBlockChanged;
        tick=api.Event.RegisterGameTickListener(Tick,750);
        placementTick=api.Event.RegisterGameTickListener(UpdatePlacement,80);
    }
    private void Level(){routeDraft=null;placement.Confirm(null,0,Environment.TickCount64);ResetPlacement();ready=true;nextNearby=0;previousVisibility=previousNearbyLimit=-1;previous=(int.MinValue,int.MinValue,int.MinValue);Tick(0);}
    private void Send(Request type,Action<BinaryWriter>? write=null)
    {
        if(channel.Connected)channel.SendPacket(new ClientMessage{Data=Wire.Packet((byte)type,write)});
    }
    private void Tick(float dt)
    {
        if(!ready||disposed)return;
        var entity=api.World.Player?.Entity;if(entity==null)return;
        var pos=entity.Pos;
        var cell=((int)Math.Floor(pos.X)>>5,(int)Math.Floor(pos.Z)>>5,pos.Dimension);
        int nearbyLimit=Wire.NearbyLimit(config.MaximumRenderedTrees);
        if((cell!=previous||previousVisibility!=config.GlowDistanceBlocks||previousNearbyLimit!=nearbyLimit)&&channel.Connected&&Environment.TickCount64>=nextNearby){
            previous=cell;previousVisibility=config.GlowDistanceBlocks;previousNearbyLimit=nearbyLimit;nextNearby=Environment.TickCount64+750;
            Send(Request.Nearby,w=>{w.Write((ushort)config.GlowDistanceBlocks);w.Write((ushort)nearbyLimit);});
        }
        long now=Environment.TickCount64;
        if(technicalDirty&&now>=technicalSaveAt)FlushTechnicalSettings();
        if(waiting&&now>waitingUntil){waiting=false;if(routeDraft!=null)RestoreRoute(routeDraft.Layout);}
        if(dialog is {EditorActive:true} editor&&channel.Connected&&now>=heartbeatAt){
            heartbeatAt=now+EditorSessions.HeartbeatMs;
            Send(Request.KeepEditor,w=>w.Write(editor.SessionToken));
        }
        if(routeDraft is {} draft&&channel.Connected&&now>=heartbeatAt){heartbeatAt=now+EditorSessions.HeartbeatMs;Send(Request.KeepEditor,w=>w.Write(draft.Token));}
        renderer.CheckSome();
    }
    private static short Q(double v)=>(short)Math.Clamp((int)Math.Round(v*256),-64,512);
    private void ResetPlacement(){
        sampleKey=null;sampleGhost=null;samplePending=false;placement.ResetAim();renderer.SetStringPlacement(null);
    }
    private void PlacementBlockChanged(BlockPos pos,Block old){
        if(pos.dimension!=0||sampleKey is not {} key)return;
        var p=CellPos.From(pos);if(key.Host.Dist2(p)<=16)sampleKey=null;
    }
    private static byte Face(BlockSelection? sel)=>sel?.Face?.Code switch{"west"=>0,"east"=>1,"down"=>2,"up"=>3,"north"=>4,_=>5};
    private void UpdatePlacement(float dt)
    {
        if(disposed||!ready)return;
        try{
            var player=api.World.Player;var e=player?.Entity;
            if(!channel.Connected){placement.Confirm(null,0,Environment.TickCount64);ResetPlacement();return;}
            if(routeDraft is {} route){
                if(e==null||e.Pos.Dimension!=0||!api.Input.MouseGrabbed||waiting)return;
                StringAnchor? aimRoute=null;var selection=player!.CurrentBlockSelection;
                if(selection?.Position!=null&&selection.Position.dimension==0&&selection.HitPosition!=null&&selection.Face!=null){
                    var host=CellPos.From(selection.Position);
                    if(EditorSessions.InRange(e.Pos.X,e.Pos.Y,e.Pos.Z,host,EditorSessions.PlacementReach)&&StringModel.TryAnchor(api.World.BlockAccessor,host,Face(selection),Q(selection.HitPosition.X),Q(selection.HitPosition.Y),Q(selection.HitPosition.Z),out var point))aimRoute=point;
                }
                var span=route.Layout.Span!.Value;var target=span.At(route.Index);
                // Highlight the selected anchor and the currently aimed replacement.
                if(config.PlacementPreviews){
                    long now=Environment.TickCount64;
                    if(!StringPlacementState.Equivalent(editAim,aimRoute)){
                        editAim=aimRoute;editAimChanged=now;editAimResolved=false;editPreview=null;
                        if(editAim is {} aimPoint){var edited=span.Edit(route.Index,route.Operation,aimPoint);if(edited.Valid)editPreview=edited;}
                    }
                    if(editAim is {} settled&&!editAimResolved&&now-editAimChanged>=StringPlacementState.SettleMs){
                        editAimResolved=true;
                        var edited=StringCornerRouting.ResolveEdit(api.World.BlockAccessor,span.Edit(route.Index,route.Operation,settled),route.Options.CableSag,route.Index,route.Operation);
                        editPreview=edited.Valid?edited:null;
                    }
                    renderer.SetStringPlacement(new(target,editAim,editAim.HasValue&&editPreview==null?PlacementTarget.Blocked:PlacementTarget.Candidate,route.Options.CableSag,null,true,editPreview));
                }
                return;
            }
            if(dialog?.EditorActive==true)return;
            if(!config.PlacementPreviews||e==null||e.Pos.Dimension!=0||!api.Input.MouseGrabbed||locator?.IsOpened()==true||settings?.IsOpened()==true||
                player!.InventoryManager.ActiveHotbarSlot?.Itemstack?.Collectible is not Item item||!DecorationSelection.IsLight(item.Code)){
                ResetPlacement();return;
            }
            if(waiting)return; // Freeze the selected point until the server replies.
            var sel=player.CurrentBlockSelection;StringAnchor? aim=null;
            bool stringItem=item.Code.Equals(LightInventory.StringCode);
            if(!stringItem){
                placement.ResetAim();
                if(sel?.Position==null||sel.Position.dimension!=0||sel.Face==null){ResetPlacement();return;}
                var host=CellPos.From(sel.Position);
                if(!EditorSessions.InRange(e.Pos.X,e.Pos.Y,e.Pos.Z,host,EditorSessions.PlacementReach)){ResetPlacement();return;}
                byte face=SurfacePlacement.PlacementFace(item.Code,Face(sel),sel.HitPosition?.X??.5,sel.HitPosition?.Z??.5);
                var acc=api.World.BlockAccessor;var block=SurfaceBlocks.Read(acc,host);
                if(block==null){ResetPlacement();return;}
                var key=(host,face,item.Code.ToString(),block.BlockId,config.PreviewQuality);
                long now=Environment.TickCount64;
                if(sampleKey!=key){
                    sampleKey=key;sampleChangedAt=now;samplePending=true;sampleGhost=null;
                }
                // A short settle delay avoids resolving distinct modded shape
                // profiles while sweeping the cursor across a building.
                if(samplePending&&now-sampleChangedAt>=120){
                    samplePending=false;
                    sampleGhost=SurfacePlacement.Sample(acc,placementProfiles,host,face,item.Code,config.PreviewQuality);
                }
                renderer.SetSurfacePlacement(sampleGhost);return;
            }
            sampleKey=null;sampleGhost=null;samplePending=false;
            if(sel?.Position!=null&&sel.Position.dimension==0&&sel.Face!=null&&sel.HitPosition!=null){
                var host=CellPos.From(sel.Position);
                if(EditorSessions.InRange(e.Pos.X,e.Pos.Y,e.Pos.Z,host,EditorSessions.PlacementReach)&&
                    StringModel.TryAnchor(api.World.BlockAccessor,host,Face(sel),Q(sel.HitPosition.X),Q(sel.HitPosition.Y),Q(sel.HitPosition.Z),out var a))aim=a;
            }
            var raw=api.Input.KeyboardKeyStateRaw;
            bool guide=raw[(int)GlKeys.LShift]||raw[(int)GlKeys.RShift];
            StringCornerRouting.Resolved? Resolve(StringSpan span)=>StringCornerRouting.ResolveLast(api.World.BlockAccessor,span,guide||placement.AnchorCount>1?new byte[]{0}:new byte[]{40,20,0});
            renderer.SetStringPlacement(placement.Update(aim,Environment.TickCount64,guide:guide,resolve:Resolve));
        }catch{ResetPlacement();}
    }
    internal ClientConfig Settings=>config;
    internal const string EditingHotkey=LocatorHotkey;
    internal string EditingBinding=>api.Input.GetHotKeyByCode(LocatorHotkey)?.CurrentMapping?.ToString()??Lang.Get("homesteadglow:settings-unbound");
    internal string? Rebind(KeyCombination mapping){
        try{
            var own=api.Input.GetHotKeyByCode(EditingHotkey);
            if(own==null)return Lang.Get("homesteadglow:settings-unbound");
            foreach(var pair in api.Input.HotKeys){
                var other=pair.Value;var m=other.CurrentMapping;
                if(pair.Key==EditingHotkey||m==null)continue;
                if(m.KeyCode==mapping.KeyCode&&m.SecondKeyCode==mapping.SecondKeyCode&&m.Ctrl==mapping.Ctrl&&m.Shift==mapping.Shift&&m.Alt==mapping.Alt)
                    return Lang.Get("homesteadglow:settings-conflict",other.Name);
            }
            // Public native client settings API, same mapping as Controls.
            // Never replace another game's binding or write a duplicate config.
            var native=Vintagestory.Client.NoObf.ClientSettings.Inst;
            if(native==null)return Lang.Get("homesteadglow:settings-rebind-failed");
            own.CurrentMapping=mapping.Clone();native.SetKeyMapping(EditingHotkey,own.CurrentMapping);
            bool saved=native.Save(false);
            return saved?null:Lang.Get("homesteadglow:settings-save-pending");
        }catch(Exception e){
            api.Logger.Warning("[HomesteadGlow] Native keybinding change failed: {0}",e.Message);
            return Lang.Get("homesteadglow:settings-rebind-failed");
        }
    }
    internal void AutoTechnicalSettings(){
        int view=128;
        try{
            var data=api.World.Player?.WorldData;
            if(data!=null){
                int actual=data.LastApprovedViewDistance,desired=data.DesiredViewDistance;
                view=actual>0&&desired>0?Math.Min(actual,desired):Math.Max(actual,desired);
            }
        }catch{/* An unavailable game view distance uses the safe preset. */}
        config.AutoTechnical(view);SaveTechnicalSettings();
    }
    internal void SaveTechnicalSettings(){config.Normalize();technicalDirty=true;technicalSaveAt=Environment.TickCount64+400;}
    private void FlushTechnicalSettings(){
        if(!technicalDirty)return;technicalDirty=false;
        try{api.StoreModConfig(config,ConfigFile);}catch(Exception e){api.Logger.Warning("[HomesteadGlow] Could not store technical settings: {0}",e.Message);}
    }
    internal void SaveSettings(){
        config.Normalize();ResetPlacement();
        try{api.StoreModConfig(config,ConfigFile);}catch(Exception e){api.Logger.Warning("[HomesteadGlow] Could not store client settings: {0}",e.Message);}
    }
    internal void OpenSettings(){
        if(disposed)return;CloseSettings();
        settings=new SettingsDialog(api,this);
        if(!settings.TryOpen())CloseSettings();else ResetPlacement();
    }
    private void CloseSettings(){var old=settings;settings=null;if(old!=null){try{old.TryClose();old.Dispose();}catch{}}}
    private bool Begin(Request type,Action<BinaryWriter>? data=null){
        if(!channel.Connected){api.TriggerIngameError(this,"homesteadglow-network","HomesteadGlow is not available on this server.");return false;}
        if(waiting||dialog?.EditorActive==true)return false;
        waiting=true;waitingUntil=Environment.TickCount64+15_000;Send(type,data);return true;
    }
    private bool Locate(){
        if(disposed||!ready||!api.Input.MouseGrabbed||dialog?.EditorActive==true||locator?.IsOpened()==true||settings?.IsOpened()==true||api.World.Player?.Entity?.Pos.Dimension!=0)return false;
        if(waiting||routeDraft!=null)return true;
        if(TryEditAimed(null))return true;
        return Begin(Request.Locate);
    }
    internal bool Edit(DecorationChoice choice){
        CloseLocator();
        return Begin(Request.Edit,w=>{Wire.Key(w,choice.Record.Key);Wire.Pos(w,choice.Host);});
    }
    private void ShowChoices(DecorationChoice[] choices){
        CloseDialog();CloseLocator();ResetPlacement();
        locator=new LocatorDialog(api,this,choices);
        if(!locator.TryOpen())CloseLocator();else locator.Highlight();
    }
    // Explicit aim editing is shared by the configurable native hotkey and
    // optional mouse shortcut. The nearest rendered geometry wins; stacked
    // decorations on the same host are offered as a choice.
    private bool TryEditAimed(AssetLocation? filterHeld){
        var player=api.World.Player;var entity=player?.Entity;
        if(entity==null||entity.Pos.Dimension!=0||waiting)return false;
        var sel=player!.CurrentBlockSelection;var eye=entity.CameraPos;
        bool selected=sel?.Position!=null&&sel.Position.dimension==0;
        var hit=selected?CellPos.From(sel!.Position):default;byte face=Face(sel);
        double x=sel?.HitPosition?.X??.5,z=sel?.HitPosition?.Z??.5;
        bool Eligible(TreeRecord r,CellPos p){
            if(filterHeld!=null&&!DecorationSelection.HoldsFor(filterHeld,r.Group))return false;
            return EditorSessions.InRange(entity.Pos.X,entity.Pos.Y,entity.Pos.Z,p,DecorationSelection.Reach)&&
                (r.Span!=null||TreeBlocks.Matches(api.World.BlockAccessor,p,r.Group));
        }
        DecorationChoice? choice=null;
        if(eye!=null){
            var v=entity.Pos.GetViewVector();var dir=new Vec3d(v.X,v.Y,v.Z);
            double distance=DecorationSelection.Reach;
            if(selected&&sel!.HitPosition!=null){
                dir=new Vec3d(hit.X+sel.HitPosition.X-eye.X,hit.Y+sel.HitPosition.Y-eye.Y,hit.Z+sel.HitPosition.Z-eye.Z);
                distance=Math.Min(distance,Math.Sqrt(dir.X*dir.X+dir.Y*dir.Y+dir.Z*dir.Z)+.16);
            }
            choice=DecorationSelection.Aim(renderer.Records,eye,dir,distance,Eligible);
        }
        if(choice==null&&!selected)return false;
        var host=choice?.Host??hit;
        var candidates=renderer.AtHost(host).Where(r=>Eligible(r,host)&&(!selected||host!=hit||DecorationSelection.FaceMatches(r,host,face,x,z)))
            .Select(r=>new DecorationChoice(r,host)).ToList();
        if(choice!=null&&!candidates.Any(c=>c.Record.Key==choice.Record.Key))candidates.Insert(0,choice);
        if(candidates.Count==0)return false;
        ResetPlacement();
        if(candidates.Count==1)Edit(candidates[0]);else ShowChoices(candidates.Take(DecorationSelection.MaxChoices).ToArray());
        return true;
    }
    private void MouseDown(MouseEvent e)
    {
        if(disposed||!ready||e.Handled||e.Button!=EnumMouseButton.Right||!api.Input.MouseGrabbed||dialog?.EditorActive==true||locator?.IsOpened()==true||settings?.IsOpened()==true)return;
        var player=api.World.Player;var entity=player?.Entity;
        if(entity==null||entity.Pos.Dimension!=0)return;
        var keys=api.Input.KeyboardKeyStateRaw;
        bool Down(GlKeys k)=>(int)k>=0&&(int)k<keys.Length&&keys[(int)k];
        bool modifier=(Down(GlKeys.LControl)||Down(GlKeys.RControl))&&(Down(GlKeys.LShift)||Down(GlKeys.RShift));
        if(Down(GlKeys.LAlt)||Down(GlKeys.RAlt))return;
        if(routeDraft is {} route){
            e.Handled=true;if(waiting)return;
            if(modifier){RestoreRoute(route.Layout);return;}
            var selection=player!.CurrentBlockSelection;
            if(selection?.Position==null||selection.Position.dimension!=0||selection.HitPosition==null||selection.Face==null)return;
            SendRouteEdit(route,CellPos.From(selection.Position),Face(selection),Q(selection.HitPosition.X),Q(selection.HitPosition.Y),Q(selection.HitPosition.Z));return;
        }
        var held=player!.InventoryManager.ActiveHotbarSlot?.Itemstack?.Collectible is Item item?item.Code:null;
        bool hasLight=DecorationSelection.IsLight(held),stringItem=LightInventory.StringCode.Equals(held);
        // Mouse editing is strictly opt-in for the modifier chord. Even with
        // it disabled, a held string can cancel its pending first attachment.
        if(modifier){
            if(stringItem&&placement.Start.HasValue){e.Handled=true;Begin(Request.StringCancel);return;}
            if(config.MouseEditing&&TryEditAimed(null)){e.Handled=true;return;}
            return;
        }
        if(!hasLight)return;
        var sel=player.CurrentBlockSelection;
        bool selected=sel?.Position!=null&&sel.Position.dimension==0;
        var hit=selected?CellPos.From(sel!.Position):default;
        byte face=Face(sel);
        double x=sel?.HitPosition?.X??.5,z=sel?.HitPosition?.Z??.5;
        if(stringItem){
            if(!selected)return;
            e.Handled=true;double y=sel?.HitPosition?.Y??.5;
            if(!waiting)UpdatePlacement(0);
            Begin(Request.StringPoint,w=>{Wire.Pos(w,hit);w.Write(face);w.Write(Q(x));w.Write(Q(y));w.Write(Q(z));w.Write(Down(GlKeys.LShift)||Down(GlKeys.RShift));});return;
        }
        if(TryEditAimed(held)){e.Handled=true;return;}
        if(!selected)return;
        face=SurfacePlacement.PlacementFace(held,face,x,z);
        var group=DecorationSelection.PlacementGroup(api.World.BlockAccessor,hit,face,held);
        if(group=="")return;
        e.Handled=true;
        if(Begin(Request.Open,w=>{Wire.Pos(w,hit);w.Write(face);}))
            api.ShowChatMessage(Lang.Get(group==SurfaceBlocks.Ceiling?"homesteadglow:discovering-ceiling":SurfaceBlocks.IsHanging(group)?"homesteadglow:discovering-hanging":group==RoofBlocks.Group?"homesteadglow:discovering-roof":FrameBlocks.IsStructure(group)?"homesteadglow:discovering-structure":"homesteadglow:discovering"));
    }
    private void Received(ServerMessage msg)
    {
        if(disposed)return;
        // Parse on the client main thread to keep GUI and mesh state single-threaded.
        api.Event.EnqueueMainThreadTask(()=>{
            if(disposed)return;
            try{
                using var r=Wire.Reader(msg.Data,500_000);var type=(Response)r.ReadByte();
                switch(type){
                    case Response.Layout:{
                        var token=r.ReadInt64();var layout=Wire.Layout(r);var opts=Wire.Options(r);
                        TreeRecord? existing=r.ReadBoolean()?Wire.Record(r):null;bool locked=r.ReadBoolean();Wire.End(r);waiting=false;placement.Confirm(null,0,Environment.TickCount64);ResetPlacement();
                        CloseDialog();CloseLocator();dialog=new TreeDialog(api,this,token,layout,opts,existing,locked);heartbeatAt=Environment.TickCount64+EditorSessions.HeartbeatMs;if(!dialog.TryOpen())CloseDialog();
                        break;}
                    case Response.Choices:{
                        int n=r.ReadUInt16();if(n>DecorationSelection.MaxChoices)throw new InvalidDataException("Too many decoration choices");
                        var choices=new DecorationChoice[n];
                        for(int i=0;i<n;i++){var host=Wire.Pos(r);var record=Wire.Record(r);if(!DecorationSelection.ContainsHost(record,host))throw new InvalidDataException("Invalid decoration host");choices[i]=new(record,host);}
                        Wire.End(r);waiting=false;ShowChoices(choices);break;
                    }
                    case Response.Nearby:{
                        renderer.Replace(Wire.ReadNearbySnapshot(r));break;}
                    case Response.StringStatus:{
                        string status=r.ReadString();bool error=r.ReadBoolean();int count=r.ReadByte();
                        if(count>=StringSpan.MaxAnchors)throw new InvalidDataException("Too many pending anchors");
                        var points=new StringAnchor[count];for(int i=0;i<count;i++)points[i]=Wire.Anchor(r);
                        var sags=Wire.Sags(r);var wraps=Wire.Wraps(r);int remaining=r.ReadInt32();
                        if(sags.Length!=Math.Max(0,count-1)||wraps.Length!=sags.Length||remaining<0||remaining>StringPlacementState.LeaseMs||count>0&&remaining==0)throw new InvalidDataException("Invalid placement lease");
                        Wire.End(r);waiting=false;placement.ConfirmRoute(points,sags,remaining,Environment.TickCount64,wraps);
                        if(error)api.TriggerIngameError(this,"homesteadglow-string",status);else api.ShowChatMessage(status);
                        UpdatePlacement(0);break;}
                    case Response.Error:{string error=r.ReadString();Wire.End(r);waiting=false;dialog?.RequestFailed();api.TriggerIngameError(this,"homesteadglow",error);break;}
                    case Response.RouteEdited:{
                        long token=r.ReadInt64();var layout=Wire.Layout(r);Wire.End(r);
                        if(routeDraft is {} draft&&draft.Token==token&&draft.Layout.Root==layout.Root&&draft.Layout.Group==layout.Group)RestoreRoute(layout);
                        break;}
                    case Response.EditorError:{long token=r.ReadInt64();string error=r.ReadString();Wire.End(r);
                        if(routeDraft is {} route&&route.Token==token){RestoreRoute(route.Layout);api.TriggerIngameError(this,"homesteadglow-editor",error);break;}
                        if(dialog is {EditorActive:true} active&&active.SessionToken==token){active.RequestFailed();api.TriggerIngameError(this,"homesteadglow-editor",error);}break;}
                    case Response.GroupApplied:{
                        long groupToken=r.ReadInt64();int changed=r.ReadUInt16(),skipped=r.ReadUInt16();Wire.End(r);if(dialog?.SessionToken!=groupToken||dialog.EditorActive!=true)break;CloseDialog();
                        api.ShowChatMessage(Lang.Get("homesteadglow:group-result",changed,skipped));break;}
                    case Response.Applied:{long appliedToken=r.ReadInt64();Wire.Pos(r);Wire.End(r);if(dialog?.SessionToken!=appliedToken||dialog.EditorActive!=true)break;CloseDialog();api.ShowChatMessage(Lang.Get("homesteadglow:saved"));break;}
                }
            }catch(Exception e){waiting=false;CloseDialog();CloseLocator();api.Logger.Warning("[HomesteadGlow] Client packet/dialog rejected: {0}",e.Message);}
        },"homesteadglow-message");
    }
    internal void CloseEditor(long token){if(!disposed)Send(Request.CloseEditor,w=>w.Write(token));}
    internal void Preview(TreeRecord? r){renderer.Preview(r);if(r==null)renderer.SetStringPlacement(null);}
    internal void HighlightAnchor(StringAnchor? anchor)=>renderer.SetStringPlacement(config.PlacementPreviews&&anchor.HasValue?new(anchor,null,PlacementTarget.Candidate,0,null,true):null);
    internal void Apply(long token,TreeOptions options,StringSpan? span)=>Send(Request.Apply,w=>{w.Write(token);Wire.Options(w,options);Wire.Sags(w,span?.Overrides??[]);w.Write((byte)(span?.Count??0));if(span is {} route)foreach(var a in route.Anchors)Wire.Anchor(w,a);Wire.Wraps(w,span?.Wraps??[]);});
    internal void BeginRouteEdit(TreeDialog editor,TreeLayout layout,TreeOptions options,TreeRecord? existing,byte op,int index){
        if(routeDraft!=null||dialog!=editor)return;
        routeDraft=new(editor.SessionToken,layout,options,existing,op,index);editAim=null;editPreview=null;editAimResolved=false;
        editor.SuspendForRoute();CloseDialog();
        if(op==2)SendRouteEdit(routeDraft,default,0,0,0,0);
        else api.ShowChatMessage(Lang.Get("homesteadglow:route-aim",index+1));
    }
    private void SendRouteEdit(RouteDraft route,CellPos hit,byte face,short x,short y,short z){
        if(!Begin(Request.RouteEdit,w=>{w.Write(route.Token);w.Write(route.Operation);w.Write((byte)route.Index);Wire.Sags(w,route.Layout.Span!.Value.Overrides);w.Write(route.Options.CableSag);
            if(route.Operation<2){Wire.Pos(w,hit);w.Write(face);w.Write(x);w.Write(y);w.Write(z);}}))
            RestoreRoute(route.Layout);
    }
    private void RestoreRoute(TreeLayout layout){
        if(routeDraft is not {} draft)return;
        routeDraft=null;waiting=false;ResetPlacement();
        dialog=new TreeDialog(api,this,draft.Token,layout,draft.Options,draft.Existing,false,Math.Clamp(draft.Index+(draft.Operation==1&&layout.Span?.Count>draft.Layout.Span?.Count?1:0),0,(layout.Span?.Count??1)-1));
        heartbeatAt=Environment.TickCount64+EditorSessions.HeartbeatMs;
        if(!dialog.TryOpen())CloseDialog();
    }
    internal bool HasClipboard=>clipboard.HasValue;
    internal void Copy(LightSettings light)=>clipboard=light;
    internal LightSettings? Paste()=>clipboard;
    internal bool TryPreset(int slot,out LightSettings light)=>presets.TryLoad(slot,out light);
    internal bool SavePreset(int slot,LightSettings light){
        if(!presets.Store(slot,light))return false;
        try{api.StoreModConfig(presets,PresetFile);return true;}
        catch(Exception e){api.Logger.Warning("[HomesteadGlow] Could not store presets: {0}",e.Message);return false;}
    }
    internal void ApplyGroup(long token,int radius,LightSettings settings)=>Send(Request.ApplyGroup,w=>{w.Write(token);w.Write((byte)radius);w.Write(settings.Encode());});
    internal void Remove(long token)=>Send(Request.Remove,w=>w.Write(token));
    private void CloseLocator(){var old=locator;locator=null;if(old!=null){try{old.TryClose();old.Dispose();}catch{}renderer.Preview(null);}}
    private void CloseDialog(){var old=dialog;dialog=null;if(old!=null){try{old.TryClose();old.Dispose();}catch{}}renderer.Preview(null);}
    public void Dispose()
    {
        FlushTechnicalSettings();
        if(disposed)return;disposed=true;api.Event.MouseDown-=MouseDown;api.Event.LevelFinalize-=Level;api.Event.BlockChanged-=PlacementBlockChanged;CloseSettings();api.Event.UnregisterGameTickListener(tick);api.Event.UnregisterGameTickListener(placementTick);CloseLocator();CloseDialog();if(routeDraft is {} draft)CloseEditor(draft.Token);routeDraft=null;renderer.Dispose();
    }
}
