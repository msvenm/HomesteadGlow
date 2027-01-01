using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
namespace HomesteadGlow;

/// <summary>One editor session and draft across all tabs. Only the active
/// page is composed; switching tabs never closes the session or saves it.</summary>
internal sealed class TreeDialog : GuiDialogGeneric
{
    private readonly HomesteadGlowClient client;
    private readonly long token;
    private TreeLayout layout;
    private readonly TreeRecord? existing;
    private readonly bool locked;
    private TreeOptions options;
    private TreeOptions? lastPreviewOptions;
    private StringSpan? lastPreviewSpan;
    private int anchorIndex,sectionIndex;
    private bool suspended;
    private Bulb[] previewBulbs=[];
    private bool refreshing,pending,closed,groupArmed;
    private long pendingUntil;
    private int page,requestedPage,presetIndex,radiusIndex=2;
    private string presetStatus="",groupMessage="";
    private List<Action> repaint=new();
    private const int Left=15,Right=382,Width=748,Height=522;
    private static string L(string key)=>Lang.Get("homesteadglow:gui-"+key);
    private static string T(string key,params object[] args)=>Lang.Get("homesteadglow:gui-"+key,args);
    private static string C(string key)=>Lang.Get("homesteadglow:cable-"+key);
    private static string S(string key)=>Lang.Get("homesteadglow:shaft-"+key);
    private static string Pct(byte n)=>n+" %";
    private bool StringLight=>StringModel.IsString(layout.Group);
    private bool Roof=>layout.Group==RoofBlocks.Group;
    private bool Frame=>FrameBlocks.IsFrame(layout.Group);
    private bool Fence=>layout.Group==FrameBlocks.Fence;
    private bool Ceiling=>layout.Group==SurfaceBlocks.Ceiling;
    private bool Hanging=>SurfaceBlocks.IsHanging(layout.Group);

    public TreeDialog(ICoreClientAPI api,HomesteadGlowClient client,long token,TreeLayout layout,TreeOptions initial,TreeRecord? existing,bool locked=false,int selectedAnchor=0)
        :base(L(FrameBlocks.Title(layout.Group)),api)
    {
        this.client=client;this.token=token;this.layout=layout;options=initial;this.existing=existing;this.locked=locked;anchorIndex=selectedAnchor;
        ComposePage();
    }
    private void SelectPage(int selected)
    {
        if(selected<0||selected>4||closed||refreshing)return;
        requestedPage=selected;
        // The tab itself still handles the current mouse event. Replace the
        // composer only after the event has completed, never inside it.
        capi.Event.EnqueueMainThreadTask(()=>{
            if(closed||page==requestedPage)return;
            page=requestedPage;groupArmed=false;groupMessage="";
            try{ComposePage();}
            catch(Exception e){capi.Logger.Warning("[HomesteadGlow] Editor tab failed: {0}",e.Message);TryClose();}
        },"homesteadglow-editor-tab");
    }
    private void ComposePage()
    {
        var font=CairoFont.WhiteSmallText();
        var outer=ElementBounds.FixedSize(Width,Height).WithAlignment(EnumDialogArea.LeftMiddle);
        var c=capi.Gui.CreateCompo("homesteadglow-editor-tab-"+page,outer)
            .AddShadedDialogBG(ElementBounds.Fixed(0,0,Width,Height),true,5,.75f)
            .AddDialogTitleBar(L(FrameBlocks.Title(layout.Group)),()=>TryClose());
        var tabs=new[]{"tab-placement","tab-appearance","tab-effects","tab-presets","tab-technical"}.Select((key,i)=>new GuiTab{Name=L(key),DataInt=i}).ToArray();
        c.AddHorizontalTabs(tabs,ElementBounds.Fixed(Left,40,Width-30,30),SelectPage,font,CairoFont.WhiteSmallText().WithColor(new double[]{1,.84,.56,1}),"tabs");
        var paint=new List<Action>();
        Action? initTechnical=null;
        void Label(string label,int x,int y,int width=337,int height=25)=>c.AddStaticText(label,font,ElementBounds.Fixed(x,y,width,height));
        void Button(string label,int x,int y,int width,Func<bool> action)=>c.AddSmallButton(label,()=>action(),ElementBounds.Fixed(x,y,width,30),(EnumButtonStyle)2);
        void Dynamic(string key,Func<string> value,int x,int y,int width=337,int height=25){
            c.AddDynamicText("",font,ElementBounds.Fixed(x,y,width,height),key);
            paint.Add(()=>SingleComposer.GetDynamicText(key).SetNewText(value(),false,false,false));
        }
        void Row(string key,string label,int x,int y,Func<string> value,Action<int> change){
            Label(label,x,y+4,133);
            Button("−",x+135,y,32,()=>{Change(()=>change(-1));return true;});
            Dynamic(key,value,x+174,y+4,123);
            Button("+",x+302,y,32,()=>{Change(()=>change(1));return true;});
        }
        void Toggle(string key,string label,int x,int y,int width,Func<bool> value,Action<bool> change){
            c.AddToggleButton(label,font,on=>Change(()=>change(on)),ElementBounds.Fixed(x,y,width,30),key);
            paint.Add(()=>SingleComposer.GetToggleButton(key).SetValue(value()));
        }
        void Drop(string key,string label,int x,int y,string[] names,Func<int> get,Action<int> set){
            Label(label,x,y+4,133);
            var codes=Enumerable.Range(0,names.Length).Select(i=>i.ToString()).ToArray();
            c.AddDropDown(codes,names,Math.Clamp(get(),0,names.Length-1),(code,on)=>{
                if(on&&int.TryParse(code,out int selected)&&selected>=0&&selected<names.Length)Change(()=>set(selected));
            },ElementBounds.Fixed(x+135,y,199,31),font,key);
            paint.Add(()=>SingleComposer.GetDropDown(key).SetSelectedIndex(Math.Clamp(get(),0,names.Length-1)));
        }
        void Light(System.Func<LightSettings,LightSettings> change)=>options=options with{Lights=change(options.Lights)};
        switch(page){
        case 0:
            Label(L("placement-header"),Left,85);
            if(locked){
                Label(L("locked-layout"),Left,112,Width-30);
                Label(L("locked-appearance"),Left,140,Width-30);
                break;
            }
            Label(L("amount"),Left,114,135);
            c.AddSlider(n=>{Change(()=>options=options with{Count=n});return true;},ElementBounds.Fixed(Left+135,109,199,30),"amount");
            if(StringLight){
                var span=layout.Span!.Value;
                Label(T("string-distance",span.Length.ToString("0.0")),Left,159,334,30);
                Label(T("route-count",span.Count),Left,197,334,30);
                Row("anchor",""+L("route-anchor"),Left,231,()=>T("route-index",anchorIndex+1,layout.Span!.Value.Count),n=>anchorIndex=(anchorIndex+n+span.Count)%span.Count);
                Button(L("route-move"),Left,270,105,()=>{RouteEdit(0);return true;});
                Button(L("route-insert"),Left+114,270,105,()=>{RouteEdit(1);return true;});
                Button(L("route-remove"),Left+228,270,105,()=>{RouteEdit(2);return true;});
                Label(L("route-edit-hint"),Left,310,337,75);
                Label(L("route-style"),Right,85);
                Button(L("route-tight"),Right,112,105,()=>{Change(()=>Style(0));return true;});
                Button(L("route-sagging"),Right+114,112,105,()=>{Change(()=>Style(40));return true;});
                Button(L("route-inherit"),Right+228,112,105,()=>{Change(()=>SetSag(StringSpan.Inherit));return true;});
                Row("section",L("route-section"),Right,153,()=>T("route-section-index",sectionIndex+1,sectionIndex+2),n=>sectionIndex=(sectionIndex+n+span.Count-1)%(span.Count-1));
                Row("section-sag",L("route-section-sag"),Right,194,()=>layout.Span!.Value.Override(sectionIndex)==StringSpan.Inherit?L("route-auto"):Pct(layout.Span.Value.Override(sectionIndex)),n=>{
                    var value=layout.Span!.Value.SagAt(sectionIndex,options.CableSag);SetSag((byte)Math.Clamp(value+10*n,0,100));
                });
                Label(L("route-sag-hint"),Right,235,337,100);
            }else{
                Label(L(Roof?"roof-pattern-hint":Fence?"fence-pattern-hint":Ceiling?"ceiling-pattern-hint":Hanging?"hanging-pattern-hint":Frame?"frame-border":"sections"),Right,85);
                if(Roof||Fence||Ceiling||Hanging){
                    int patterns=(Roof||Ceiling)?7:4;
                    Row("pattern",L("pattern"),Right,112,PatternName,n=>options=options with{Zones=(TreeZones)(((int)options.Zones-1+n+patterns)%patterns+1)});
                    if(Hanging){
                        Row("drop",L("hanging-length"),Right,153,()=>T("blocks-value",(options.DropLength/16f).ToString("0.00")),n=>options=options with{DropLength=(byte)Math.Clamp(options.DropLength+n*4,4,48)});
                        Row("spacing",L("hanging-spacing"),Right,194,()=>T("blocks-value",(options.Spacing/5f).ToString("0.0")),n=>options=options with{Spacing=(byte)Math.Clamp(options.Spacing+n,1,10)});
                    }
                }else if(Frame){
                    string[] names=["left","right","top","bottom","front","back"];
                    for(int i=0;i<6;i++){
                        var bit=(FrameMask)(1<<i);
                        Toggle("frame-"+i,L("frame-"+names[i]),Right+(i%3)*112,112+(i/3)*36,108,()=>((FrameMask)options.Zones&bit)!=0,on=>{
                            var m=(FrameMask)options.Zones;m=on?m|bit:m&~bit;
                            if((m&FrameMask.Border)!=0&&(m&FrameMask.Faces)!=0)options=options with{Zones=(TreeZones)m};
                        });
                    }
                }else{
                    var zones=new[]{TreeZones.Trunk,TreeZones.Branches,TreeZones.Canopy};
                    string[] names=["trunk","branches","canopy"];
                    for(int i=0;i<3;i++){
                        var bit=zones[i];
                        Toggle("zone-"+i,L(names[i]),Right+i*112,112,108,()=> (options.Zones&bit)!=0,on=>{
                            var next=on?options.Zones|bit:options.Zones&~bit;
                            if(next!=TreeZones.None)options=options with{Zones=next};
                        });
                    }
                }
                Button(L(Roof||Fence||Frame||Ceiling||Hanging?"roof-random":"random"),Left,160,334,()=>{
                    Change(()=>options=options with{Seed=Frame||Hanging||(Ceiling&&(CeilingPattern)options.Zones!=CeilingPattern.Random)||(Roof&&(RoofPattern)options.Zones!=RoofPattern.Random)||(Fence&&(FencePattern)options.Zones!=FencePattern.Random)?unchecked(options.Seed+1):Random.Shared.Next(int.MinValue,int.MaxValue)});return true;
                });
            }
            break;
        case 1:
            Label(L("colors"),Left,85);
            for(int i=0;i<LightPalette.Names.Length;i++){
                int bit=1<<i;
                Toggle("color-"+i,L(LightPalette.Names[i]),Left+(i%3)*112,111+(i/3)*35,108,()=>(LightPalette.Active(options.Lights.Colors)&bit)!=0,on=>{
                    int mask=LightPalette.Active(options.Lights.Colors);mask=on?mask|bit:mask&~bit;
                    if(mask!=0)Light(l=>l with{Colors=(ushort)mask});
                });
            }
            Label(L("tab-bulbs"),Left,222);
            Row("size",L("size"),Left,247,()=>Pct(options.Lights.Size),n=>Light(l=>l with{Size=(byte)Math.Clamp(l.Size+25*n,50,200)}));
            Drop("shape",C("shape"),Left,281,Enumerable.Range(0,4).Select(i=>C(((BulbShape)i).ToString().ToLowerInvariant())).ToArray(),()=>(int)options.Shape,n=>options=options with{Shape=(BulbShape)n});
            Drop("orientation",C("orientation"),Left,315,Enumerable.Range(0,3).Select(i=>C(((BulbOrientation)i).ToString().ToLowerInvariant())).ToArray(),()=>(int)options.Orientation,n=>options=options with{Orientation=(BulbOrientation)n});
            Toggle("mixed-bulbs",L("mixed-bulbs"),Left,349,334,()=>options.MixedBulbs,on=>options=options with{MixedBulbs=on});
            // The four design selectors behave like the color palette. Keep
            // the stored palette even when mixing is temporarily disabled.
            for(int i=0;i<4;i++){
                var shape=(BulbShape)i;int bit=1<<i;
                Toggle("mix-shape-"+i,L("mix-"+shape.ToString().ToLowerInvariant()),Left+i*84,382,80,
                    ()=>(options.BulbShapeMask&bit)!=0,on=>options=options with{BulbShapeMask=BulbGeometry.SetShape(options.BulbShapeMask,shape,on)});
            }
            Row("bulb-variation",L("bulb-variation"),Left,416,()=>Pct(options.BulbSizeVariation),n=>options=options with{BulbSizeVariation=(byte)Math.Clamp(options.BulbSizeVariation+10*n,0,TreeOptions.MaxBulbSizeVariation)});
            Label(L("tab-cables"),Right,85);
            Drop("cable-mode",C("mode"),Right,111,[C("off"),C("flat"),C("solid")],()=>(int)options.EffectiveCable(layout.Group)-1,n=>options=options with{Cable=(CableStyle)(n+1)});
            Row("width",C("width"),Right,150,()=>Pct(options.CableWidth),n=>options=options with{CableWidth=(byte)Math.Clamp(options.CableWidth+25*n,50,250)});
            Drop("cable-color",C("color"),Right,189,Enumerable.Range(0,6).Select(i=>C(((CableColor)i).ToString().ToLowerInvariant())).ToArray(),()=>(int)options.CableColor,n=>options=options with{CableColor=(CableColor)n});
            Toggle("when-off",C("when-off"),Right,228,334,()=>options.CableWhenOff,on=>options=options with{CableWhenOff=on});
            if(!locked||!StringLight)
                Row("sag",C("sag"),Right,267,()=>Pct(options.CableSag),n=>options=options with{CableSag=(byte)Math.Clamp(options.CableSag+10*n,0,100)});
            else Label(L("tab-locked-sag"),Right,272,334);
            Label(L(StringLight?"tab-sag-string-hint":"tab-sag-hint"),Right,312,334,55);
            Label(L("mix-hint"),Right,373,334,65);
            break;
        case 2:
            Label(L("animation-header"),Left,85);
            Drop("effect",L("effect"),Left,111,Enumerable.Range(0,LightSettings.ModeCount).Select(n=>L(((LightMode)n).ToString().ToLowerInvariant())).ToArray(),()=>(int)options.Lights.Mode,n=>Light(l=>l with{Mode=(LightMode)n}));
            Row("direction",L("direction"),Left,148,()=>L(options.Lights.Reverse?"reverse":"forward"),_=>Light(l=>l with{Reverse=!l.Reverse}));
            Row("axis",L("axis"),Left,185,()=>L("axis-"+options.Lights.Axis.ToString().ToLowerInvariant()),n=>Light(l=>l with{Axis=(AnimationAxis)(((int)l.Axis+n+4)%4)}));
            Row("speed",L("speed"),Left,222,()=>Pct(options.Lights.Speed),n=>Light(l=>l with{Speed=(byte)Math.Clamp(l.Speed+25*n,25,200)}));
            Row("brightness",L("brightness"),Left,259,()=>Pct(options.Lights.Brightness),n=>Light(l=>l with{Brightness=(byte)Math.Clamp(l.Brightness+5*n,0,100)}));
            Row("schedule",L("schedule"),Left,296,()=>L("tab-schedule-"+options.Lights.Schedule.ToString().ToLowerInvariant()),n=>Light(l=>l with{Schedule=(LightSchedule)(((int)l.Schedule+n+3)%3)}));
            Row("trail-length",L("trail-length"),Left,333,()=>Pct(options.Lights.TrailLength),n=>Light(l=>l with{TrailLength=(byte)Math.Clamp(l.TrailLength+n*10,0,100)}));
            Row("trail-strength",L("trail-strength"),Left,370,()=>Pct(options.Lights.TrailStrength),n=>Light(l=>l with{TrailStrength=(byte)Math.Clamp(l.TrailStrength+n*10,0,100)}));
            Label(L("tab-native-godrays"),Right,85);
            Toggle("native-enabled",L("tab-native-enable"),Right,111,334,()=>options.Lights.GodrayStrength>0,on=>Light(l=>l with{GodrayStrength=on?(byte)50:(byte)0}));
            Row("native-strength",S("strength"),Right,148,()=>Pct(options.Lights.GodrayStrength),n=>Light(l=>l with{GodrayStrength=(byte)Math.Clamp(l.GodrayStrength+n*10,0,100)}));
            Label(L("tab-native-hint"),Right,187,334,50);
            Label(L("tab-radial-rays"),Right,245);
            Toggle("radial",S("enabled"),Right,271,334,()=>options.Lights.ShaftStrength>0,on=>Light(l=>l with{ShaftStrength=on?(byte)60:(byte)0}));
            Row("radial-strength",S("strength"),Right,308,()=>Pct(options.Lights.ShaftStrength),n=>Light(l=>l with{ShaftStrength=(byte)Math.Clamp(l.ShaftStrength+n*10,0,100)}));
            Row("radial-length",S("length"),Right,345,()=>Pct(options.Lights.ShaftLength),n=>Light(l=>l with{ShaftLength=(byte)Math.Clamp(l.ShaftLength+n*10,10,100)}));
            break;
        case 3:
            Label(L("presets-header"),Left,85);
            Row("preset-slot",L("preset-slot"),Left,112,()=>T("preset-value",presetIndex+1,client.TryPreset(presetIndex,out _)?L("preset-used"):L("preset-unused")),n=>{presetIndex=(presetIndex+n+LightPresetConfig.Slots)%LightPresetConfig.Slots;presetStatus="";});
            Button(L("preset-save"),Left,154,80,()=>{if(!Pending()){presetStatus=L(client.SavePreset(presetIndex,options.Lights)?"preset-saved":"preset-failed");Update();}return true;});
            Button(L("preset-load"),Left+84,154,80,()=>{Change(()=>{if(client.TryPreset(presetIndex,out var light)){options=options with{Lights=light};presetStatus=L("preset-loaded");}else presetStatus=L("preset-empty");});return true;});
            Button(L("copy"),Left+168,154,80,()=>{if(!Pending()){client.Copy(options.Lights);presetStatus=L("copied");Update();}return true;});
            Button(L("paste"),Left+252,154,82,()=>{Change(()=>{if(client.Paste() is {} light){options=options with{Lights=light};presetStatus=L("pasted");}else presetStatus=L("clipboard-empty");});return true;});
            Dynamic("preset-status",()=>presetStatus,Left,193,334,44);
            Label(L("tab-preset-hint"),Left,246,334,55);
            Label(L("master-header"),Right,85);
            Row("sync",L("sync"),Right,112,()=>L(options.Lights.Sync==SyncMode.Group?"grouped":options.Lights.Sync.ToString().ToLowerInvariant()),n=>Light(l=>l with{Sync=(SyncMode)(((int)l.Sync+n+3)%3)}));
            Row("group",L("group"),Right,150,()=>((char)('A'+options.Lights.Group)).ToString(),n=>Light(l=>l with{Group=(byte)((l.Group+n+8)%8)}));
            Row("radius",L("radius"),Right,188,()=>T("radius-value",GroupLighting.Radii[radiusIndex]),n=>radiusIndex=(radiusIndex+n+GroupLighting.Radii.Length)%GroupLighting.Radii.Length);
            Button(L("apply-group"),Right,230,334,()=>{
                if(Pending())return true;
                if(options.Lights.Sync!=SyncMode.Group){groupArmed=false;Update(false,L("group-select"));return true;}
                if(!groupArmed){groupArmed=true;Update(false);return true;}
                groupArmed=false;StartPending();client.ApplyGroup(token,GroupLighting.Radii[radiusIndex],options.Lights);Update(false,L("group-working"));return true;
            });
            Dynamic("group-status",()=>groupMessage.Length>0?groupMessage:groupArmed?L("group-confirm"):T("group-scope",(char)('A'+options.Lights.Group),GroupLighting.Radii[radiusIndex]),Right,269,334,60);
            break;
        case 4:
            initTechnical=TechnicalPage.Compose(c,client,Left,Right,85);
            break;
        }
        // Every page has the same preview counts, material balance and actions.
        c.AddDynamicText("",font,ElementBounds.Fixed(Left,449,340,25),"actual");
        c.AddDynamicText("",font,ElementBounds.Fixed(Right,449,345,25),"cost");
        if(existing!=null)Button(L("remove"),Left,483,145,()=>{if(!Pending()){StartPending();client.Remove(token);}return true;});
        Button(L("mod-settings"),180,483,145,()=>{capi.Event.EnqueueMainThreadTask(client.OpenSettings,"homesteadglow-settings");return true;});
        Button(L("cancel"),475,483,115,()=>{TryClose();return true;});
        Button(L("apply"),604,483,115,()=>{if(!Pending()){StartPending();client.Apply(token,options,layout.Span);}return true;});
        var old=SingleComposer;
        SingleComposer=c.Compose(true);
        repaint=paint;
        if(old!=null&&old!=SingleComposer)old.Dispose();
        refreshing=true;
        try{
            SingleComposer.GetHorizontalTabs("tabs").SetValue(page,false);
            initTechnical?.Invoke();
            if(page==0&&!locked)SingleComposer.GetSlider("amount").SetValues(options.Count,1,TreeOptions.MaxBulbs,1);
        }finally{refreshing=false;}
        Update(false);
    }
    private void SetSag(byte value){
        var span=layout.Span!.Value;var sags=span.Overrides.ToArray();sags[sectionIndex]=value;layout=layout with{Span=span.WithOverrides(sags)};
    }
    private void Style(byte sag){
        var span=layout.Span!.Value;layout=layout with{Span=span.WithOverrides(Enumerable.Repeat(StringSpan.Inherit,span.Count-1))};options=options with{CableSag=sag};
    }
    private void RouteEdit(byte op){
        if(Pending()||locked||closed||!StringLight)return;
        var span=layout.Span!.Value;
        if(op==1&&span.Count>=StringSpan.MaxAnchors||op==2&&span.Count<=2)return;
        // Don't dispose the composer during its active button event.
        capi.Event.EnqueueMainThreadTask(()=>{if(!closed)client.BeginRouteEdit(this,layout,options,existing,op,anchorIndex);},"homesteadglow-route-edit");
    }
    internal void SuspendForRoute(){suspended=true;}
    private string PatternName()=>Roof?L((RoofPattern)options.Zones==RoofPattern.Random?"roof-randompattern":"roof-"+((RoofPattern)options.Zones).ToString().ToLowerInvariant()):Fence?L("fence-"+((FencePattern)options.Zones).ToString().ToLowerInvariant()):Ceiling?L("ceiling-"+((CeilingPattern)options.Zones).ToString().ToLowerInvariant()):L("hanging-"+((HangingPattern)options.Zones).ToString().ToLowerInvariant());
    private void Change(Action change){
        if(refreshing||closed)return;
        if(Pending()){Update(false);return;}
        change();Update();
    }
    internal long SessionToken=>token;
    internal bool EditorActive=>!closed&&IsOpened();
    private bool Pending()=>pending&&Environment.TickCount64<pendingUntil;
    private void StartPending(){pending=true;pendingUntil=Environment.TickCount64+15_000;}
    internal void RequestFailed(){pending=false;groupArmed=false;Update();}
    private void Update(bool resetArm=true,string? groupStatus=null)
    {
        if(refreshing||closed)return;
        if(resetArm){groupArmed=false;groupMessage="";}
        if(groupStatus!=null)groupMessage=groupStatus;
        refreshing=true;
        try{
            if(lastPreviewOptions==null||lastPreviewSpan!=layout.Span||!HomesteadGlowServer.SameLayout(lastPreviewOptions.Value,options,layout.Group)){
                previewBulbs=existing!=null&&existing.Span==layout.Span&&HomesteadGlowServer.SameLayout(existing.Options,options,layout.Group)?existing.Bulbs:TreeDistribution.Choose(layout,options);
                lastPreviewOptions=options;lastPreviewSpan=layout.Span;
            }
            client.Preview(new(layout.Root,layout.Group,options,previewBulbs,long.MinValue,0,layout.Span));
            client.HighlightAnchor(page==0&&layout.Span is {} route?route.At(anchorIndex):null);
            SingleComposer.GetDynamicText("actual").SetNewText(T("preview",previewBulbs.Length,options.Count)+(layout.Limited?" · "+L("limited"):""),false,false,false);
            var plan=LightEconomy.Plan(existing?.Bulbs.Length??0,existing?.Paid??0,previewBulbs.Length,LightInventory.Creative(capi.World.Player));
            int available=LightInventory.Count(LightInventory.Slots(capi.World.Player),LightInventory.CodeFor(layout.Group));
            SingleComposer.GetDynamicText("cost").SetNewText(LightInventory.Creative(capi.World.Player)?L("creative"):plan.Cost>0?T("cost",plan.Cost,available):plan.Refund>0?T("refund",plan.Refund):L("free"),false,false,false);
            foreach(var refresh in repaint)refresh();
        }catch(Exception e){capi.Logger.Warning("[HomesteadGlow] Preview error: {0}",e.Message);TryClose();}
        finally{refreshing=false;}
    }
    public override void OnGuiClosed(){if(!closed&&!suspended)client.CloseEditor(token);closed=true;repaint.Clear();client.Preview(null);base.OnGuiClosed();}
}
