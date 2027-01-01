using Vintagestory.API.Client;
using Vintagestory.API.Config;
namespace HomesteadGlow;

// Native Controls owns the binding; this dialog uses the same public native
// mapping and save APIs rather than storing a second shortcut.
internal sealed class SettingsDialog:GuiDialogGeneric
{
    private readonly HomesteadGlowClient client;
    private bool composing=true,capturing,closed;
    private int page;
    private static string L(string key)=>Lang.Get("homesteadglow:settings-"+key);
    public SettingsDialog(ICoreClientAPI api,HomesteadGlowClient client):base(L("title"),api)
    {
        this.client=client;ComposePage();
    }
    private void SelectPage(int selected){
        if(composing||closed||selected==page||selected<0||selected>1)return;
        capi.Event.EnqueueMainThreadTask(()=>{if(!closed){page=selected;capturing=false;ComposePage();}},"homesteadglow-settings-tab");
    }
    private void ComposePage(){
        composing=true;var cfg=client.Settings;
        var font=CairoFont.WhiteSmallText();
        var c=capi.Gui.CreateCompo("homesteadglow-client-settings-"+page,ElementBounds.FixedSize(748,486).WithAlignment(EnumDialogArea.RightMiddle))
            .AddShadedDialogBG(ElementBounds.Fixed(0,0,748,486),true,5,.75f)
            .AddDialogTitleBar(L("title"),()=>TryClose());
        c.AddHorizontalTabs([new GuiTab{Name=L("controls"),DataInt=0},new GuiTab{Name=TechnicalPage.L("title"),DataInt=1}],ElementBounds.Fixed(15,40,718,30),SelectPage,font,CairoFont.WhiteSmallText().WithColor(new double[]{1,.84,.56,1}),"settings-tabs");
        System.Action? init=null;
        if(page==1)init=TechnicalPage.Compose(c,client,15,382,85);
        else{
        void Text(string text,int x,int y,int w,int h=25)=>c.AddStaticText(text,font,ElementBounds.Fixed(x,y,w,h));
        void Toggle(string key,int y,Action<bool> apply){
            c.AddToggleButton(L(key),font,on=>{if(!composing){apply(on);client.SaveSettings();}},ElementBounds.Fixed(15,y,440,30),key);
        }
        Text(L("controls"),15,85,440);
        Text(L("binding"),15,114,210);
        c.AddDynamicText(client.EditingBinding,font,ElementBounds.Fixed(225,114,138,28),"binding");
        c.AddSmallButton(L("change"),()=>{capturing=true;Status(L("press-key"));return true;},ElementBounds.Fixed(365,110,90,30),(EnumButtonStyle)2);
        Text(L("rebind-hint"),15,146,440,52);
        c.AddDynamicText("",font,ElementBounds.Fixed(15,199,440,38),"status");
        Toggle("mouse-edit",245,v=>cfg.MouseEditing=v);
        Toggle("previews",284,v=>cfg.PlacementPreviews=v);
        Toggle("markers",323,v=>cfg.AttachmentMarkers=v);
        Text(L("opacity"),15,366,180);
        c.AddSlider(v=>{if(!composing){cfg.PreviewOpacity=v;client.SaveSettings();}return true;},ElementBounds.Fixed(197,361,258,30),"opacity");
        Text(L("quality"),15,406,180);
        c.AddDropDown(["0","1","2"],[L("low"),L("balanced"),L("detailed")],(int)cfg.PreviewQuality,(code,on)=>{
            if(!composing&&on&&byte.TryParse(code,out byte value)&&value<=2){cfg.PreviewQuality=(PreviewQuality)value;client.SaveSettings();}
        },ElementBounds.Fixed(197,400,258,30),font,"quality");
        }
        c.AddSmallButton(L("close"),()=>TryClose(),ElementBounds.Fixed(604,447,129,30),(EnumButtonStyle)2);
        var old=SingleComposer;SingleComposer=c.Compose(true);
        if(old!=null&&old!=SingleComposer)old.Dispose();
        SingleComposer.GetHorizontalTabs("settings-tabs").SetValue(page,false);
        init?.Invoke();
        if(page==0){
        SingleComposer.GetToggleButton("mouse-edit").SetValue(cfg.MouseEditing);
        SingleComposer.GetToggleButton("previews").SetValue(cfg.PlacementPreviews);
        SingleComposer.GetToggleButton("markers").SetValue(cfg.AttachmentMarkers);
        SingleComposer.GetSlider("opacity").SetValues(cfg.PreviewOpacity,20,100,10);
        }
        composing=false;
    }
    private void Status(string text){
        SingleComposer.GetDynamicText("status").SetNewText(text,false,false,false);
        SingleComposer.GetDynamicText("binding").SetNewText(client.EditingBinding,false,false,false);
    }
    public override void OnKeyDown(KeyEvent e){
        if(!capturing){base.OnKeyDown(e);return;}
        e.Handled=true;
        var key=(GlKeys)e.KeyCode;
        if(key==GlKeys.Escape){capturing=false;Status("");return;}
        if(key is GlKeys.LControl or GlKeys.RControl or GlKeys.LShift or GlKeys.RShift or GlKeys.LAlt or GlKeys.RAlt)return;
        if(e.AltPressed){Status(L("no-alt"));return;}
        if(!Enum.IsDefined(key)){Status(L("press-key"));return;}
        var mapping=new KeyCombination{KeyCode=e.KeyCode,Ctrl=e.CtrlPressed,Shift=e.ShiftPressed,Alt=false};
        string? error=client.Rebind(mapping);capturing=false;
        Status(error??L("binding-saved"));
    }
    public override void OnGuiClosed(){capturing=false;closed=true;base.OnGuiClosed();}
}
