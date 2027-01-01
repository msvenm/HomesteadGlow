using System.Numerics;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
namespace HomesteadGlow;

public enum PreviewQuality:byte { Low,Balanced,Detailed }
public sealed record SurfaceGhost(CellPos Root,string Group,byte Face,Vector3[] Bulbs,CableSpan[] Cords,Vector3 Marker,bool Blocked);

// A bounded, illustrative sample of the selected tile, not a discovery job.
// Full connected geometry, clearance and permissions are resolved on click.
public static class SurfacePlacement
{
    public static int Budget(PreviewQuality quality)=>quality switch{PreviewQuality.Low=>4,PreviewQuality.Detailed=>16,_=>8};
    public static byte PlacementFace(AssetLocation? item,byte face,double x,double z)=>
        LightInventory.HangingCode.Equals(item)&&face is 2 or 3?DecorationSelection.NearestEdge(x,z):face;
    public static Vector3[] FaceSamples(Vector3 lo,Vector3 hi,byte face,int count){
        var points=new List<Vector3>();
        var normal=StringModel.Normal(face);
        int n=(int)Math.Ceiling(Math.Sqrt(count));
        for(int i=0;i<n;i++)for(int j=0;j<n;j++){
            float u=(i+.5f)/n,v=(j+.5f)/n;
            var p=lo+(hi-lo)*new Vector3(u,v,u);
            if(face is 0 or 1){p.X=face==0?lo.X:hi.X;p.Z=lo.Z+(hi.Z-lo.Z)*u;}
            else if(face is 2 or 3){p.Y=face==2?lo.Y:hi.Y;p.Z=lo.Z+(hi.Z-lo.Z)*v;}
            else p.Z=face==4?lo.Z:hi.Z;
            points.Add(p+normal*.065f);
        }
        return Limit(points,count);
    }
    public static Vector3[] FrameSamples(FrameInfo info,byte face,int count){
        // Draw the same stationary frame plane used by full discovery.
        float c=MathF.Cos(info.Angle),s=MathF.Sin(info.Angle);
        Vector3 normal=new(s,0,c);
        bool front=Vector3.Dot(normal,StringModel.Normal(face))>=0;
        float depth=(front?info.High:info.Low)+(front?.055f:-.055f);
        Vector3 At(float u,float y)=>new(.5f+c*(u-.5f)+s*(depth-.5f),y,.5f-s*(u-.5f)+c*(depth-.5f));
        var points=new List<Vector3>();int n=Math.Max(1,count/4);
        for(int i=0;i<n;i++){
            float t=(i+.5f)/n;
            points.Add(At(.055f,t));points.Add(At(.945f,t));points.Add(At(t,.055f));points.Add(At(t,.945f));
        }
        return Limit(points,count);
    }
    public static Vector3[] Limit(IEnumerable<Vector3> samples,int count){
        var all=samples.Where(p=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z)).ToArray();
        int n=Math.Min(Math.Max(0,count),all.Length);
        return n==0?[]:Enumerable.Range(0,n).Select(i=>all[(int)((i+.5)*all.Length/n)]).ToArray();
    }
    public static SurfaceGhost? Sample(IBlockAccessor acc,RoofGeometry profiles,CellPos pos,byte face,AssetLocation item,PreviewQuality quality)
    {
        string group=DecorationSelection.PlacementGroup(acc,pos,face,item);
        if(group=="")return null;
        var block=SurfaceBlocks.Read(acc,pos);if(block==null)return null;
        int count=Budget(quality);
        Vector3[] bulbs=[];CableSpan[] cords=[];
        if(SurfaceBlocks.IsHanging(group)){
            // At most five short vertical columns of already-loaded collision data.
            var sites=SurfaceBlocks.HangingSites(block,acc,pos,face,profiles,_=>true);
            var anchors=sites.Select(s=>new Vector3(s.Box.X0/255f+SurfaceBlocks.XOffset(face),s.Box.Y0/255f,s.Box.Z0/255f+SurfaceBlocks.ZOffset(face))).ToArray();
            int n=Math.Min(sites.Length,quality==PreviewQuality.Low?2:quality==PreviewQuality.Balanced?3:5);
            var drops=new List<CableSpan>();
            for(int i=0;i<n;i++){
                int k=(int)((i+.5)*sites.Length/n);var a=anchors[k];
                float len=Math.Min(sites[k].Clearance/16f,1.0f);
                drops.Add(new(a,a-Vector3.UnitY*len));
            }
            cords=drops.ToArray();bulbs=cords.Select(s=>s.B).ToArray();
        }else if(group==SurfaceBlocks.Ceiling){
            bulbs=Limit(SurfaceBlocks.Underside(block,acc,pos,profiles).Where(p=>SurfaceBlocks.FreeDepth(acc,pos,2,p.X,p.Y,p.Z,_=>true,4)>=2).Select(p=>new Vector3(p.X/255f,p.Y/255f-.065f,p.Z/255f)),count);
        }else if(group==RoofBlocks.Group||group==FrameBlocks.Fence){
            bool roof=group==RoofBlocks.Group;
            var model=roof&&SurfaceBlocks.Read(acc,pos.Add(0,1,0)) is not {BlockId:0}?[]:profiles.Profile(block,acc,pos);
            if(!roof)model=model.Where(p=>p.X==128||p.Z==128).ToArray();
            bulbs=Limit(model.Select(p=>new Vector3(p.X/255f,p.Y/127.5f+.065f,p.Z/255f)),count);
        }else if(FrameBlocks.IsFrame(group)){
            if(FrameBlocks.Describe(acc,pos,face) is {} info)
                bulbs=FrameSamples(info,face,count);
        }else if(TreeBlocks.Read(acc,pos) is {} tree){
            var b=tree.Box;
            bulbs=FaceSamples(new(b.X0/255f,b.Y0/255f,b.Z0/255f),new(b.X1/255f,b.Y1/255f,b.Z1/255f),face,count);
        }
        // A red marker for a recognized host with no usable local sample.
        var marker=bulbs.Length>0?bulbs[0]:new Vector3(.5f)+StringModel.Normal(face)*.565f;
        return new(pos,group,face,bulbs,cords,marker,bulbs.Length==0);
    }
    public static MeshData Build(SurfaceGhost ghost,bool markers=true){
        var mesh=new MeshData(256,1024,false,true,false,false){XyzStatic=true,UvStatic=true,IndicesStatic=true};
        void Cable(Vector3 a,Vector3 b,float width,int kind){
            Span<Vector3> corners=stackalloc Vector3[8];
            if(!CableGeometry.Vertices(new(a,b),CableStyle.Flat,width,corners))return;
            int first=mesh.VerticesCount;
            foreach(var v in corners)mesh.AddVertex(v.X,v.Y,v.Z,0,kind);
            foreach(int i in CableGeometry.FlatIndices)mesh.AddIndex(first+i);
        }
        try{
            foreach(var cord in ghost.Cords)Cable(cord.A,cord.B,.009f,StringPlacementGeometry.WireKind);
            var shape=BulbGeometry.Template(BulbShape.Classic);
            for(int i=0;i<ghost.Bulbs.Length;i++){
                int first=mesh.VerticesCount;
                foreach(var vert in shape.Vertices){
                    var v=ghost.Bulbs[i]+vert*.035f;mesh.AddVertex(v.X,v.Y,v.Z,0,i&3);
                }
                foreach(int index in shape.Indices)mesh.AddIndex(first+index);
            }
            if(markers){
                var p=ghost.Marker;var n=StringModel.Normal(ghost.Face);var u=Math.Abs(n.X)>.5f?Vector3.UnitZ:Vector3.UnitX;var v=Vector3.Cross(n,u);
                var a=p+u*.16f;var b=p+v*.16f;var c=p-u*.16f;var d=p-v*.16f;
                int k=ghost.Blocked?StringPlacementGeometry.BlockedKind:StringPlacementGeometry.TargetKind;
                Cable(a,b,.014f,k);Cable(b,c,.014f,k);Cable(c,d,.014f,k);Cable(d,a,.014f,k);
            }
            return mesh;
        }catch{mesh.Dispose();throw;}
    }
}
