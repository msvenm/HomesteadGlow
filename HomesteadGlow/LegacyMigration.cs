using Vintagestory.API.Common;
using Vintagestory.API.Client;
using Vintagestory.API.Server;
using Vintagestory.API.Datastructures;

namespace HomesteadGlow;

/// <summary>One-way compatibility bridge for worlds upgraded from the former
/// mod ID. The old identifiers are not registered or written by this mod.</summary>
public static class LegacyMigration
{
    private const string PreviousDomain="boughglimmer";
    public const string SaveKey="homesteadglow:trees-v1";
    public static string NormalizeSavedGroup(string group)
    {
        string prefix=PreviousDomain+":";
        return group.StartsWith(prefix,StringComparison.Ordinal)?"homesteadglow:"+group[prefix.Length..]:group;
    }
    // Never resurrect retired legacy decorations when a new save already
    // exists (including an empty decoration registry). Corruption fails closed.
    public static byte[]? SelectSave(System.Func<string,byte[]?> read,out bool migrated)
    {
        var current=read(SaveKey);
        if(current!=null){migrated=false;return current;}
        var old=read(PreviousDomain+":trees-v1");
        migrated=old!=null;return old;
    }
    internal static T? ReadConfig<T>(ICoreClientAPI api,string name,out bool migrated) where T:class
    {
        migrated=false;
        var current=api.LoadModConfig<T>(name);
        if(current!=null)return current;
        var old=api.LoadModConfig<T>(PreviousDomain+name["homesteadglow".Length..]);
        migrated=old!=null;return old;
    }
    internal static JsonObject? Attribute(JsonObject? attributes,string suffix)
    {
        var value=attributes?["homesteadglow"+suffix];
        return value?.Exists==true?value:attributes?[PreviousDomain+suffix];
    }
    internal static void CopyKeyBindings(ICoreClientAPI api)
    {
        try{
            var native=Vintagestory.Client.NoObf.ClientSettings.Inst;
            if(native==null)return;
            bool changed=false;
            foreach(string suffix in new[]{"-locate","-string-undo"}){
                string key="homesteadglow"+suffix;
                if(native.GetKeyMapping(key)!=null)continue;
                var old=native.GetKeyMapping(PreviousDomain+suffix);
                if(old==null)continue;
                native.SetKeyMapping(key,old.Clone());changed=true;
            }
            if(changed)native.Save(false);
        }catch(Exception e){api.Logger.Warning("[HomesteadGlow] Could not copy previous hotkey settings: {0}",e.Message);}
    }
}
