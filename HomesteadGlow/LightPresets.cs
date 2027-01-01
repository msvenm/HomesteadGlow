namespace HomesteadGlow;

/// <summary>Client-only reusable appearance presets, not world geometry or inventory.</summary>
public sealed class LightPresetConfig
{
    public const int Slots=6;
    public string?[] Saved{get;set;}=new string?[Slots];
    public void Normalize(){
        var valid=new string?[Slots];
        for(int i=0;i<Math.Min(Saved?.Length??0,Slots);i++)
            if(TryRead(Saved![i],out var light))valid[i]=Convert.ToBase64String(light.Encode());
        Saved=valid;
    }
    private static bool TryRead(string? encoded,out LightSettings light){
        light=LightSettings.Default;
        if(string.IsNullOrEmpty(encoded)||encoded.Length>40)return false;
        try{return LightSettings.TryDecode(Convert.FromBase64String(encoded),out light);}catch(FormatException){return false;}
    }
    public bool TryLoad(int slot,out LightSettings light){
        light=LightSettings.Default;
        return slot>=0&&slot<Slots&&slot<Saved.Length&&TryRead(Saved[slot],out light);
    }
    public bool Store(int slot,LightSettings light){
        if(slot<0||slot>=Slots||!light.Valid)return false;
        Normalize();Saved[slot]=Convert.ToBase64String(light.Encode());return true;
    }
}
public static class GroupLighting
{
    public const int MaxTargets=32;
    public static readonly int[] Radii=[16,32,48,64];
    public static TreeRecord[] Targets(TreeRegistry registry,CellPos center,int radius,byte group){
        if(!Radii.Contains(radius)||group>7)return [];
        return registry.Near(center,radius,MaxTargets+1,r=>r.Root.Dist2(center)<=radius*(long)radius&&r.Options.Lights.Sync==SyncMode.Group&&r.Options.Lights.Group==group);
    }
}
