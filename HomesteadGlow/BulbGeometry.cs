using System.Numerics;
namespace HomesteadGlow;
public enum BulbShape:byte { Classic,Round,Oval,Candle }
public enum BulbOrientation:byte { Surface,Upright,Downward }
public sealed record BulbMesh(Vector3[] Vertices,int[] Indices);
public static class BulbGeometry
{
    private static readonly Vector3[] Normals=[-Vector3.UnitX,Vector3.UnitX,-Vector3.UnitY,Vector3.UnitY,-Vector3.UnitZ,Vector3.UnitZ];
    private static readonly BulbMesh Classic=new(Enumerable.Range(0,8).Select(j=>new Vector3((j&1)==0?-1:1,(j&2)==0?-1:1,(j&4)==0?-1:1)).ToArray(),
        [0,2,1,1,2,3,4,5,6,5,7,6,0,1,4,1,5,4,2,6,3,3,6,7,0,4,2,2,4,6,1,3,5,3,7,5]);
    // Six-sided low-poly bulbs: cap at each end, two rings, 24 triangles.
    private static BulbMesh Profile(float lowerY,float lowerR,float upperY,float upperR,float bottom,float top){
        const int sides=6;var v=new Vector3[2*sides+2];var idx=new List<int>(72);
        v[0]=new(0,bottom,0);v[^1]=new(0,top,0);
        for(int i=0;i<sides;i++){
            float a=i*MathF.Tau/sides,c=MathF.Cos(a),s=MathF.Sin(a);
            v[1+i]=new(c*lowerR,lowerY,s*lowerR);v[1+sides+i]=new(c*upperR,upperY,s*upperR);
            int j=(i+1)%sides,l=1+i,m=1+j,u=1+sides+i,w=1+sides+j;
            idx.AddRange([0,l,m,l,u,m,m,u,w,u,v.Length-1,w]);
        }
        return new(v,idx.ToArray());
    }
    private static readonly BulbMesh Round=Profile(-.48f,.87f,.48f,.87f,-1,1);
    private static readonly BulbMesh Oval=Profile(-.68f,.78f,.68f,.78f,-1.45f,1.45f);
    private static readonly BulbMesh Candle=Profile(-.9f,.56f,.62f,.49f,-1.15f,1.65f);
    public static BulbMesh Template(BulbShape shape)=>shape switch{BulbShape.Round=>Round,BulbShape.Oval=>Oval,BulbShape.Candle=>Candle,_=>Classic};
    // Stable variation uses saved seed and bulb index, never frame timing or random state.
    private static uint Mix(int seed,int index){
        uint h=unchecked((uint)seed+0x9e3779b9u*(uint)(index+1));
        h^=h>>16;h*=0x7feb352du;h^=h>>15;h*=0x846ca68bu;return h^(h>>16);
    }
    // A nonempty mask represents the four available designs in enum order.
    // The full palette keeps the v14 hash-to-shape mapping exactly unchanged.
    public static byte SetShape(byte mask,BulbShape shape,bool enabled){
        if(mask==0||mask>TreeOptions.AllBulbShapes||(byte)shape>3)return TreeOptions.AllBulbShapes;
        int bit=1<<(int)shape;int next=enabled?mask|bit:mask&~bit;
        return next==0?mask:(byte)next;
    }
    public static BulbShape ShapeAt(TreeOptions options,int index){
        if(!options.MixedBulbs)return options.Shape;
        uint mask=(uint)(options.BulbShapeMask&TreeOptions.AllBulbShapes);
        if(mask==0)return options.Shape;
        uint rank=Mix(options.Seed,index)%(uint)BitOperations.PopCount(mask);
        for(int i=0;i<4;i++)if((mask&(1u<<i))!=0){if(rank==0)return (BulbShape)i;rank--;}
        return options.Shape;
    }
    public static float SizeAt(TreeOptions options,int index){
        float random=(Mix(options.Seed,index)>>8)/16777215f*2f-1f;
        float variation=options.BulbSizeVariation/100f;
        // Beyond 90%, expand the upper range without creating zero or
        // negative-sized bulbs. Keep every previously valid size unchanged.
        float spread=random<0?Math.Min(variation,.9f):variation;
        return options.Lights.Size/100f*(1f+spread*random);
    }
    public static readonly BulbMesh Distant=new([Vector3.UnitX,-Vector3.UnitX,Vector3.UnitY,-Vector3.UnitY,Vector3.UnitZ,-Vector3.UnitZ],
        [0,2,4,4,2,1,1,2,5,5,2,0,0,4,3,4,1,3,1,5,3,5,0,3]);
    public static Vector3 LocalVertex(TreeRecord record,Bulb bulb,Vector3 vertex)=>LocalVertex(record,bulb,vertex,record.Options.Shape);
    public static Vector3 LocalVertex(TreeRecord record,Bulb bulb,Vector3 vertex,BulbShape shape){
        // Keep legacy classic cube geometry exactly unchanged; orientation
        // changes asymmetrical styles without relocating the saved bulb.
        if(shape==BulbShape.Classic)return vertex;
        Vector3 axis=record.Options.Orientation switch{
            BulbOrientation.Upright=>Vector3.UnitY,
            BulbOrientation.Downward=>-Vector3.UnitY,
            _=>SurfaceBlocks.IsHanging(record.Group)?-Vector3.UnitY:Normals[bulb.Face]
        };
        Vector3 tangent=Math.Abs(axis.X)>.5f?Vector3.UnitZ:Vector3.UnitX;
        Vector3 binormal=Vector3.Cross(tangent,axis);
        return tangent*vertex.X+axis*vertex.Y+binormal*vertex.Z;
    }
}
