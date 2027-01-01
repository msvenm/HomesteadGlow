using Vintagestory.API.Common;
namespace HomesteadGlow;
internal static class TreeBlocks
{
    internal static TreeCell? Read(IBlockAccessor acc,CellPos p)
    {
        var b=acc.GetBlockOrNull(p.X,p.Y,p.Z,BlockLayersAccess.Solid);
        if(b==null)return null;
        if(b.BlockId==0)return new("",TreeKind.None,true,false,SurfaceBox.Full);
        var group=Group(b,out var kind,out var vertical);
        var box=kind is TreeKind.Branchy or TreeKind.Foliage?SurfaceBox.Foliage:SurfaceBox.Full;
        if(kind is TreeKind.Wood or TreeKind.Stem){
            var boxes=b.GetSelectionBoxes(acc,p.BlockPos);
            if(boxes is {Length:>0}){
                var biggest=boxes.OrderByDescending(c=>(c.X2-c.X1)*(c.Y2-c.Y1)*(c.Z2-c.Z1)).First();
                static byte Q(float x)=>(byte)Math.Clamp((int)Math.Round(x*255),0,255);
                box=new(Q(biggest.X1),Q(biggest.Y1),Q(biggest.Z1),Q(biggest.X2),Q(biggest.Y2),Q(biggest.Z2));
            }
        }
        return new(group,kind,false,vertical,box);
    }
    internal static string Group(Block? block,out TreeKind kind,out bool vertical)
    {
        kind=TreeKind.None;vertical=false;
        if(block?.Code==null||block.BlockId==0)return "";
        string path=block.Code.Path;
        string type=block.Variant.TryGetValue("type",out var v)?v:"";
        if(type=="placed"||path.Contains("-placed-"))return "";
        string wood=block.Variant.TryGetValue("wood",out var w)?w:"";
        string group=block.Attributes?["treeFellingGroupCode"].AsString("")??"";
        group=group.TrimStart('0','1','2','3','4','5','6','7','8','9');
        if(group.Contains('{'))group=wood;
        if(path.StartsWith("fruittree-",StringComparison.Ordinal)&&type is "stem" or "branch"){
            kind=type=="stem"?TreeKind.Stem:TreeKind.Wood;vertical=type=="stem";return block.Code.Domain+":fruittree";
        }
        if(string.IsNullOrEmpty(group)&&type.StartsWith("grown")&&wood.Length>0)group=wood;
        if(group.Length==0)return "";
        if(block.BlockMaterial==EnumBlockMaterial.Wood){
            kind=TreeKind.Wood;
            vertical=!block.Variant.TryGetValue("rotation",out var rotation)||rotation=="ud";
        }else if(block.BlockMaterial==EnumBlockMaterial.Leaves){
            kind=path.Contains("branchy")||block.Attributes?["treeFellingGroupSpreadIndex"].AsInt(0)==1?TreeKind.Branchy:TreeKind.Foliage;
        }
        if(kind==TreeKind.None)return "";
        // Match engine tree-felling group across compatible mod domains.
        return group.ToLowerInvariant();
    }
    internal static bool Matches(IBlockAccessor acc,CellPos p,string group,uint signature=0)
    {
        var b=acc.GetBlockOrNull(p.X,p.Y,p.Z,BlockLayersAccess.Solid);
        if(SurfaceBlocks.IsSurface(group))return SurfaceBlocks.Candidate(b)&&(signature==0||SurfaceBlocks.Signature(b!)==signature);
        if(group==RoofBlocks.Group)return RoofBlocks.IsRoof(b)&&(signature==0||RoofBlocks.Signature(b!)==signature);
        if(FrameBlocks.IsStructure(group))return FrameBlocks.Matches(acc,p,group,signature);
        return b!=null&&Group(b,out var k,out _)==group&&k!=TreeKind.None;
    }
    internal static bool IsLoaded(IBlockAccessor acc,CellPos p)=>acc.GetBlockOrNull(p.X,p.Y,p.Z,BlockLayersAccess.Solid)!=null;
}
