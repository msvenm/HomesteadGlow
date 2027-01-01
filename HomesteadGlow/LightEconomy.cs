using Vintagestory.API.Common;
namespace HomesteadGlow;

public readonly record struct LightPlan(int Cost,int Refund,int Paid);
public static class LightEconomy
{
    // Paid lights are tracked separately from legacy or creative-mode lights.
    // Reducing the total retires paid lights first, returning only paid materials in survival.
    public static LightPlan Plan(int oldCount,int paid,int newCount,bool creative)
    {
        if(oldCount<0||paid<0||paid>oldCount||newCount<0)throw new ArgumentOutOfRangeException();
        int added=Math.Max(0,newCount-oldCount),removed=Math.Min(paid,Math.Max(0,oldCount-newCount));
        int cost=creative?0:added;
        return new(cost,creative?0:removed,paid+cost-removed);
    }
}
public static class LightInventory
{
    public static AssetLocation Code=>new("homesteadglow:treelight");
    public static AssetLocation RoofCode=>new("homesteadglow:rooflight");
    public static AssetLocation FrameCode=>new("homesteadglow:framelight");
    public static AssetLocation FenceCode=>new("homesteadglow:fencelight");
    public static AssetLocation CeilingCode=>new("homesteadglow:ceilinglight");
    public static AssetLocation HangingCode=>new("homesteadglow:hanginglight");
    public static AssetLocation StringCode=>new("homesteadglow:stringlight");
    public static AssetLocation CodeFor(string group)=>StringModel.IsString(group)?StringCode:group==SurfaceBlocks.Ceiling?CeilingCode:SurfaceBlocks.IsHanging(group)?HangingCode:group==RoofBlocks.Group?RoofCode:group==FrameBlocks.Fence?FenceCode:FrameBlocks.IsFrame(group)?FrameCode:Code;
    public static bool Creative(IPlayer p)=>p.WorldData.CurrentGameMode==EnumGameMode.Creative;
    public static IEnumerable<ItemSlot> Slots(IPlayer p)
    {
        foreach(string name in new[]{"hotbar","backpack"}){
            var inv=p.InventoryManager.GetOwnInventory(name);
            if(inv==null)continue;
            for(int i=0;i<inv.Count;i++)if(inv[i] is {} slot)yield return slot;
        }
    }
    private static bool IsLight(ItemSlot slot,AssetLocation code)=>slot.Itemstack?.Collectible is Item item&&item.Code.Equals(code);
    public static int Count(IEnumerable<ItemSlot> slots,AssetLocation? code=null)=>slots.Where(s=>IsLight(s,code??Code)).Sum(s=>s.Itemstack!.StackSize);
    public static bool TryTake(IEnumerable<ItemSlot> slots,Item item,int quantity)
    {
        if(quantity<=0)return true;
        var candidates=slots.Where(s=>IsLight(s,item.Code)&&s.Itemstack!.Collectible.Id==item.Id&&s.CanTake()).Distinct().ToArray();
        if(candidates.Sum(s=>s.Itemstack!.StackSize)<quantity)return false;
        var touched=new List<(ItemSlot Slot,ItemStack Original)>();
        try{
            int left=quantity;
            foreach(var slot in candidates){
                if(left==0)break;
                touched.Add((slot,slot.Itemstack!.Clone()));
                var removed=slot.TakeOut(Math.Min(left,slot.Itemstack!.StackSize));
                left-=removed?.StackSize??0;slot.MarkDirty();
            }
            if(left==0)return true;
        }catch{
            foreach(var (slot,original) in touched){slot.Itemstack=original;slot.MarkDirty();}
            throw;
        }
        foreach(var (slot,original) in touched){slot.Itemstack=original;slot.MarkDirty();}
        return false;
    }
    public static void Return(IWorldAccessor world,IPlayer p,Item item,int quantity)
    {
        // Give back one item at a time: an unsuccessful insertion cannot be partially successful.
        // Any lights that don't fit are dropped at the player's feet.
        while(quantity>0){
            var stack=new ItemStack(item,1);
            if(!p.InventoryManager.TryGiveItemstack(stack,true)&&stack.StackSize>0)break;
            quantity--;
        }
        while(quantity>0){
            int n=Math.Min(item.MaxStackSize,quantity);
            world.SpawnItemEntity(new ItemStack(item,n),p.Entity.Pos.XYZ);
            quantity-=n;
        }
    }
}
