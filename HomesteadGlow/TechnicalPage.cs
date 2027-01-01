using Vintagestory.API.Client;
using Vintagestory.API.Config;
namespace HomesteadGlow;

// The same local-only technical page is available in both the editor and
// Mod Settings. Sliders never modify or submit a world decoration.
internal static class TechnicalPage
{
    internal static string L(string key)=>Lang.Get("homesteadglow:tech-"+key);
    internal static Action Compose(GuiComposer c,HomesteadGlowClient client,int left,int right,int y)
    {
        var cfg=client.Settings;var font=CairoFont.WhiteSmallText();
        var refresh=new List<Action>();bool updating=true;
        void Text(string key,int x,int top,int width,int h=25)=>c.AddStaticText(L(key),font,ElementBounds.Fixed(x,top,width,h));
        void Slider(string key,int x,int top,int min,int max,int step,Func<int> get,Action<int> set){
            Text(key,x,top+4,166);string id="tech-"+key;
            c.AddSlider(v=>{if(!updating){set(v);client.SaveTechnicalSettings();}return true;},ElementBounds.Fixed(x+167,top,167,30),id);
            refresh.Add(()=>c.GetSlider(id).SetValues(get(),min,max,step));
        }
        void Toggle(string key,int x,int top,Func<bool> get,Action<bool> set){
            string id="tech-"+key;
            c.AddToggleButton(L(key),font,v=>{if(!updating){set(v);client.SaveTechnicalSettings();}},ElementBounds.Fixed(x,top,334,30),id);
            refresh.Add(()=>c.GetToggleButton(id).SetValue(get()));
        }
        void Sync(){updating=true;try{foreach(var action in refresh)action();}finally{updating=false;}}
        Text("ranges",left,y,334);Text("budgets",right,y,334);
        int a=y+27;
        Slider("visibility",left,a,32,256,8,()=>cfg.GlowDistanceBlocks,v=>cfg.GlowDistanceBlocks=v);
        Slider("full-detail",left,a+37,8,256,8,()=>cfg.FullDetailBlocks,v=>cfg.FullDetailBlocks=v);
        Slider("cable-range",left,a+74,0,256,8,()=>cfg.CableDistanceBlocks,v=>cfg.CableDistanceBlocks=v);
        Slider("shaft-range",left,a+111,0,256,8,()=>cfg.ShaftDistanceBlocks,v=>cfg.ShaftDistanceBlocks=v);
        Slider("native-range",left,a+148,0,256,8,()=>cfg.NativeRayDistanceBlocks,v=>cfg.NativeRayDistanceBlocks=v);
        Slider("decorations",right,a,4,Wire.MaxNearbyRecords,4,()=>cfg.MaximumRenderedTrees,v=>cfg.MaximumRenderedTrees=v);
        Slider("bulbs",right,a+37,256,16384,256,()=>cfg.MaximumRenderedBulbs,v=>cfg.MaximumRenderedBulbs=v);
        Slider("shafts",right,a+74,0,ShaftGeometry.MaximumAll,32,()=>cfg.MaximumRenderedShafts,v=>cfg.MaximumRenderedShafts=v);
        Slider("fade-width",right,a+111,4,64,4,()=>cfg.FadeBlocks,v=>cfg.FadeBlocks=v);
        Text("zero-off",right,a+150,334,35);
        Toggle("lod",left,a+190,()=>cfg.AutomaticLod,v=>cfg.AutomaticLod=v);
        Toggle("fade",right,a+190,()=>cfg.SmoothFade,v=>cfg.SmoothFade=v);
        c.AddSmallButton(L("auto"),()=>{client.AutoTechnicalSettings();Sync();return true;},ElementBounds.Fixed(right,a+230,160,30),(EnumButtonStyle)2);
        c.AddSmallButton(L("reset"),()=>{cfg.ResetTechnical();client.SaveTechnicalSettings();Sync();return true;},ElementBounds.Fixed(right+174,a+230,160,30),(EnumButtonStyle)2);
        Text("hint",left,a+228,334,65);
        return Sync;
    }
}
