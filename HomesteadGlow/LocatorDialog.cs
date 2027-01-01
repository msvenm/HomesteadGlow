using Vintagestory.API.Client;
using Vintagestory.API.Config;
namespace HomesteadGlow;

internal sealed class LocatorDialog:GuiDialogGeneric
{
    private readonly HomesteadGlowClient client;
    private readonly DecorationChoice[] choices;
    private int index;
    private static string L(string key)=>Lang.Get("homesteadglow:locator-"+key);
    private static string T(string key,params object[] args)=>Lang.Get("homesteadglow:locator-"+key,args);
    public LocatorDialog(ICoreClientAPI api,HomesteadGlowClient client,DecorationChoice[] choices):base(L("title"),api)
    {
        this.client=client;this.choices=choices;
        var font=CairoFont.WhiteSmallText();
        var c=api.Gui.CreateCompo("homesteadglow-locator",ElementBounds.FixedSize(420,247).WithAlignment(EnumDialogArea.LeftMiddle))
            .AddShadedDialogBG(ElementBounds.Fixed(0,0,420,247),true,5,.75f)
            .AddDialogTitleBar(L("title"),()=>TryClose());
        c.AddStaticText(L("hint"),font,ElementBounds.Fixed(15,38,390,42));
        c.AddDynamicText("",font,ElementBounds.Fixed(15,88,390,28),"name");
        c.AddDynamicText("",font,ElementBounds.Fixed(15,118,390,28),"info");
        c.AddSmallButton("‹",()=>Move(-1),ElementBounds.Fixed(15,153,75,31),(EnumButtonStyle)2);
        c.AddDynamicText("",font,ElementBounds.Fixed(113,157,200,25),"index");
        c.AddSmallButton("›",()=>Move(1),ElementBounds.Fixed(330,153,75,31),(EnumButtonStyle)2);
        c.AddSmallButton(L("close"),()=>TryClose(),ElementBounds.Fixed(15,202,130,32),(EnumButtonStyle)2);
        c.AddSmallButton(L("settings"),()=>{TryClose();capi.Event.EnqueueMainThreadTask(client.OpenSettings,"homesteadglow-settings");return true;},ElementBounds.Fixed(152,202,100,32),(EnumButtonStyle)2);
        if(choices.Length>0)c.AddSmallButton(L("edit"),()=>{var selected=choices[index];TryClose();capi.Event.EnqueueMainThreadTask(()=>client.Edit(selected),"homesteadglow-locator-edit");return true;},ElementBounds.Fixed(259,202,146,32),(EnumButtonStyle)2);
        SingleComposer=c.Compose(true);
    }
    private bool Move(int delta){if(choices.Length==0)return true;index=(index+delta+choices.Length)%choices.Length;Highlight();return true;}
    internal void Highlight(){
        if(choices.Length==0){
            SingleComposer.GetDynamicText("name").SetNewText(L("empty"),false,false,false);
            SingleComposer.GetDynamicText("info").SetNewText("",false,false,false);
            SingleComposer.GetDynamicText("index").SetNewText("0 / 0",false,false,false);
            return;
        }
        var choice=choices[index];var r=choice.Record;
        var title=Lang.Get("homesteadglow:gui-"+FrameBlocks.Title(r.Group));
        if(SurfaceBlocks.IsHanging(r.Group))title+=" · "+L(r.Group.Split('-').Last());
        var pos=capi.World.Player?.Entity?.Pos;
        double dist=pos==null?0:Math.Sqrt(Math.Pow(pos.X-choice.Host.X-.5,2)+Math.Pow(pos.Y-choice.Host.Y-.5,2)+Math.Pow(pos.Z-choice.Host.Z-.5,2));
        SingleComposer.GetDynamicText("name").SetNewText(title,false,false,false);
        SingleComposer.GetDynamicText("info").SetNewText(T("info",r.Bulbs.Length,dist.ToString("0.0")),false,false,false);
        SingleComposer.GetDynamicText("index").SetNewText(T("index",index+1,choices.Length),false,false,false);
        // Temporary local preview: selected decoration stands out even if it
        // was turned off or scheduled for another time. No packets or saves.
        client.Preview(r with{Options=r.Options with{Lights=r.Options.Lights with{Mode=LightMode.Pulse,Colors=32,Size=200,Brightness=100,Speed=75,Schedule=LightSchedule.Always,TrailLength=0}}});
    }
    public override void OnGuiClosed(){client.Preview(null);base.OnGuiClosed();}
}
