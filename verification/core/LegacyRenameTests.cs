using HomesteadGlow;
internal static class LegacyRenameTests
{
    private const string OldDomain="boughglimmer";
    private static void Check(bool good,string message){if(!good)throw new Exception(message);}
    private static byte[] PreviousName(TreeRecord record){
        var bytes=Wire.Save([record]);
        using var r=new BinaryReader(new MemoryStream(bytes));
        r.BaseStream.Position=17; // save version + record count + three root coordinates
        var group=r.ReadString();
        if(!group.StartsWith("homesteadglow:",StringComparison.Ordinal))return bytes;
        int offset=(int)r.BaseStream.Position;
        using var ms=new MemoryStream();using(var w=new BinaryWriter(ms,System.Text.Encoding.UTF8,true)){
            w.Write(bytes,0,17);w.Write(OldDomain+group["homesteadglow".Length..]);w.Write(bytes,offset,bytes.Length-offset);
        }
        return ms.ToArray();
    }
    public static void Run(TreeRecord[] records){
        foreach(var record in records){
            var legacy=PreviousName(record);
            var upgraded=Wire.Load(legacy).Single();
            Check(upgraded.Key==record.Key&&upgraded.Span==record.Span&&upgraded.Options==record.Options&&upgraded.Paid==record.Paid&&upgraded.Revision==record.Revision&&upgraded.Bulbs.SequenceEqual(record.Bulbs),"Renamed save altered decorations");
            Check(!System.Text.Encoding.UTF8.GetString(Wire.Save([upgraded])).Contains(OldDomain+":"),"Old group written to current save");
        }
        byte[] previous=PreviousName(records[^1]);var kv=new Dictionary<string,byte[]>{{OldDomain+":trees-v1",previous}};
        byte[]? Read(string key)=>kv.GetValueOrDefault(key);
        Check(ReferenceEquals(LegacyMigration.SelectSave(Read,out bool migrated),previous)&&migrated,"Old save not selected");
        var empty=Wire.Save([]);kv[LegacyMigration.SaveKey]=empty;
        Check(ReferenceEquals(LegacyMigration.SelectSave(Read,out migrated),empty)&&!migrated,"Deleted decorations resurrected");
        kv[LegacyMigration.SaveKey]=[];
        Check(LegacyMigration.SelectSave(Read,out migrated)!.Length==0&&!migrated,"Corrupt new save overwritten with old data");
        Check(LegacyMigration.NormalizeSavedGroup("foreignmod:roof")=="foreignmod:roof","Another mod renamed");
        Console.WriteLine("PASS rename migration: old world key fallback, exact legacy groups/records including wrapped and multi-anchor strings, new empty/corrupt save takes precedence, no old identifiers written.");
    }
}
