using System.Numerics;
using Vintagestory.API.Client;
namespace HomesteadGlow;

// Pure, transient state: never a TreeRecord, inventory transaction, or world write.
public enum PlacementTarget:byte { Candidate, Pending, Clear, Blocked }
public readonly record struct StringPlacementGhost(StringAnchor? Start,StringAnchor? Target,PlacementTarget State,byte Sag,StringSpan? Fixed=null,bool MarkersOnly=false,StringSpan? DraftRoute=null)
{
    public CellPos Root=>DraftRoute?.Root??Start?.Host??Target?.Host??default;
    public StringSpan? Span{
        get{
            if(DraftRoute is {} draft)return draft;
            if(MarkersOnly)return null;
            if(Start is not {} a||Target is not {} b)return Fixed;
            var span=Fixed is {} f?f.Append(b):new StringSpan(a,b);
            return span.Valid?span:Fixed;
        }
    }
}
public sealed class StringPlacementState
{
    public const int LeaseMs=120_000,SettleMs=320;
    public StringAnchor? Start{get;private set;}
    private StringAnchor? target;
    private StringSpan? fixedRoute,resolvedRoute;
    public int AnchorCount=>fixedRoute?.Count??(Start.HasValue?1:0);
    private bool guideMode;
    private long expires,changedAt;
    private PlacementTarget state;
    private byte sag=40;
    public void Confirm(StringAnchor? anchor,int remaining,long now){
        fixedRoute=null;Start=anchor is {Valid:true}&&remaining>0?anchor:null;
        expires=now+Math.Clamp(remaining,0,LeaseMs);ResetAim();
    }
    public void ConfirmRoute(StringAnchor[] points,byte[] sags,int remaining,long now,StringWrap[]? wraps=null){
        Confirm(points.Length>0?points[0]:null,remaining,now);
        if(Start.HasValue&&points.Length>1){var route=new StringSpan(points[0].Host,points,sags,wraps);if(!route.Valid)throw new InvalidDataException("Invalid placement route");fixedRoute=route;}
    }
    public void ResetAim(){target=null;resolvedRoute=null;changedAt=0;state=PlacementTarget.Candidate;sag=40;}
    public StringPlacementGhost? Update(StringAnchor? aim,long now,Func<StringSpan,byte?>? settledCheck=null,bool guide=false,Func<StringSpan,StringCornerRouting.Resolved?>? resolve=null){
        if(Start.HasValue&&now>=expires)Confirm(null,0,now);
        // Keep sub-1/32-block mouse jitter from uploading identical-looking meshes.
        if(!Equivalent(target,aim)||guideMode!=guide){
            guideMode=guide;target=aim;resolvedRoute=null;changedAt=now;sag=guide||fixedRoute.HasValue?(byte)0:(byte)40;
            state=Start.HasValue&&target.HasValue?PlacementTarget.Pending:PlacementTarget.Candidate;
        }
        if(Start is {} a&&target is {} b){
            var span=fixedRoute is {} f?f.Append(b):new StringSpan(a,b);
            if(!span.Valid&&(resolve==null||!StringCornerRouting.CanWrapLast(span)))state=PlacementTarget.Blocked;
            else if(state==PlacementTarget.Pending&&now-changedAt>=SettleMs&&(settledCheck!=null||resolve!=null)){
                // Exactly one bounded clearance check per settled aim. Server
                // still checks reach, claims, support, path and inventory.
                var solution=resolve?.Invoke(span);resolvedRoute=solution?.Span;
                byte? clear=resolve!=null?solution?.Sag:settledCheck!(span);state=clear.HasValue?PlacementTarget.Clear:PlacementTarget.Blocked;
                sag=clear??(guide||fixedRoute.HasValue?(byte)0:(byte)40);
            }
        }
        return Start.HasValue||target.HasValue?new(Start,target,state,sag,fixedRoute,false,resolvedRoute):null;
    }
    internal static bool Equivalent(StringAnchor? a,StringAnchor? b){
        if(!a.HasValue||!b.HasValue)return a==b;
        var x=a.Value;var y=b.Value;
        return x.Host==y.Host&&x.Face==y.Face&&x.Signature==y.Signature&&Math.Abs(x.X-y.X)<=8&&Math.Abs(x.Y-y.Y)<=8&&Math.Abs(x.Z-y.Z)<=8;
    }
}

public static class StringPlacementGeometry
{
    public const int WireKind=-1,StartKind=-2,TargetKind=-3,BlockedKind=-4,PendingKind=-5,GuideKind=-6;
    public static MeshData Build(StringPlacementGhost ghost,bool markers=true){
        var span=ghost.Span;
        var segments=span is {} route?StringModel.Segments(route,ghost.Sag):[];
        var opts=span is {} chosen?StringModel.InitialOptions(chosen,ghost.Sag):TreeOptions.Default;
        var bulbs=span is {} selected?StringModel.Choose(selected,opts):[];
        var shape=BulbGeometry.Template(opts.Shape);
        int markerCount=markers?2+(ghost.Fixed?.Count??0):0;
        int cableCount=segments.Length+markerCount*6;
        var mesh=new MeshData(Math.Max(1,cableCount*8+bulbs.Length*shape.Vertices.Length),Math.Max(1,cableCount*CableGeometry.FlatIndices.Length+bulbs.Length*shape.Indices.Length),false,true,false,false){XyzStatic=true,UvStatic=true,IndicesStatic=true};
        void Cable(Vector3 a,Vector3 b,float width,int kind){
            Span<Vector3> corners=stackalloc Vector3[8];
            if(!CableGeometry.Vertices(new(a,b),CableStyle.Flat,width,corners))return;
            int first=mesh.VerticesCount;
            foreach(var v in corners)mesh.AddVertex(v.X,v.Y,v.Z,0,kind);
            foreach(int i in CableGeometry.FlatIndices)mesh.AddIndex(first+i);
        }
        void Marker(StringAnchor anchor,int kind){
            var c=anchor.Local(ghost.Root);var n=StringModel.Normal(anchor.Face);
            var u=Math.Abs(n.X)>.5f?Vector3.UnitZ:Vector3.UnitX;
            var v=Vector3.Cross(n,u);
            var p=c+u*.16f;var q=c+v*.16f;var r=c-u*.16f;var s=c-v*.16f;
            Cable(p,q,.017f,kind);Cable(q,r,.017f,kind);Cable(r,s,.017f,kind);Cable(s,p,.017f,kind);
            Cable(c-u*.048f,c+u*.048f,.013f,kind);Cable(c-v*.048f,c+v*.048f,.013f,kind);
        }
        try{
            if(span.HasValue){
                foreach(var seg in segments)Cable(seg.A,seg.B,.009f,WireKind);
                foreach(var b in bulbs){
                    var center=new Vector3(b.Host.X+b.X/255f,b.Host.Y+b.Y/255f,b.Host.Z+b.Z/255f);
                    int first=mesh.VerticesCount;
                    foreach(var vert in shape.Vertices){
                        var v=center+vert*(.035f*opts.Lights.Size/100f);mesh.AddVertex(v.X,v.Y,v.Z,0,b.Slot);
                    }
                    foreach(int i in shape.Indices)mesh.AddIndex(first+i);
                }
            }
            if(markers&&ghost.Start is {} start)Marker(start,StartKind);
            if(markers&&ghost.Fixed is {} fixedRoute)for(int i=1;i<fixedRoute.Count;i++)Marker(fixedRoute.At(i),GuideKind);
            if(markers&&ghost.Target is {} target&&ghost.Start!=target)Marker(target,ghost.State switch{PlacementTarget.Blocked=>BlockedKind,PlacementTarget.Pending=>PendingKind,_=>TargetKind});
            return mesh;
        }catch{mesh.Dispose();throw;}
    }
}
