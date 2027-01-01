using System.Numerics;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
namespace HomesteadGlow;

public sealed class ClientConfig
{
    public int GlowDistanceBlocks{get;set;}=128;
    public bool AutomaticLod{get;set;}=true;
    public bool SmoothFade{get;set;}=true;
    public int FullDetailBlocks{get;set;}=64;
    public int CableDistanceBlocks{get;set;}=96;
    public int ShaftDistanceBlocks{get;set;}=24;
    public int NativeRayDistanceBlocks{get;set;}=64;
    public int FadeBlocks{get;set;}=16;
    public void ResetTechnical(){
        GlowDistanceBlocks=128;AutomaticLod=true;SmoothFade=true;FullDetailBlocks=64;CableDistanceBlocks=96;ShaftDistanceBlocks=24;NativeRayDistanceBlocks=64;FadeBlocks=16;
        MaximumRenderedTrees=64;MaximumRenderedBulbs=8192;MaximumRenderedShafts=512;
    }
    public void AutoTechnical(int gameViewDistance=128){
        ResetTechnical();GlowDistanceBlocks=Math.Clamp(gameViewDistance>0?gameViewDistance/8*8:128,32,128);
        FullDetailBlocks=Math.Min(48,GlowDistanceBlocks);CableDistanceBlocks=Math.Min(80,GlowDistanceBlocks);
        ShaftDistanceBlocks=Math.Min(24,GlowDistanceBlocks);NativeRayDistanceBlocks=Math.Min(48,GlowDistanceBlocks);
        MaximumRenderedTrees=48;MaximumRenderedBulbs=6144;MaximumRenderedShafts=256;
    }
    public float Fade(double distance){
        if(!SmoothFade)return 1f;
        double t=Math.Clamp((GlowDistanceBlocks-distance)/Math.Max(1,Math.Min(FadeBlocks,GlowDistanceBlocks)),0,1);
        return (float)(t*t*(3-2*t));
    }
    public int MaximumRenderedTrees{get;set;}=64;
    public int MaximumRenderedBulbs{get;set;}=8192;
    public int MaximumRenderedShafts{get;set;}=512;
    public bool PlacementPreviews{get;set;}=true;
    public int PreviewOpacity{get;set;}=60;
    public bool AttachmentMarkers{get;set;}=true;
    public PreviewQuality PreviewQuality{get;set;}=PreviewQuality.Balanced;
    public bool MouseEditing{get;set;}=true;
    public void Normalize(){PreviewOpacity=Math.Clamp(PreviewOpacity,20,100);if((byte)PreviewQuality>2)PreviewQuality=PreviewQuality.Balanced;GlowDistanceBlocks=Math.Clamp(GlowDistanceBlocks,32,256);FullDetailBlocks=Math.Clamp(FullDetailBlocks,8,256);CableDistanceBlocks=Math.Clamp(CableDistanceBlocks,0,256);ShaftDistanceBlocks=Math.Clamp(ShaftDistanceBlocks,0,256);NativeRayDistanceBlocks=Math.Clamp(NativeRayDistanceBlocks,0,256);FadeBlocks=Math.Clamp(FadeBlocks,4,64);MaximumRenderedTrees=Math.Clamp(MaximumRenderedTrees,4,Wire.MaxNearbyRecords);MaximumRenderedBulbs=Math.Clamp(MaximumRenderedBulbs,256,16384);MaximumRenderedShafts=Math.Clamp(MaximumRenderedShafts,0,ShaftGeometry.MaximumAll);}
}
internal sealed class TreeRenderer:IRenderer,IDisposable
{
    private sealed class Cache(TreeRecord record)
    {
        public TreeRecord Record=record;
        public (int MinX,int MinY,int MinZ,int MaxX,int MaxY,int MaxZ) Bounds=GetBounds(record);
        private static (int,int,int,int,int,int) GetBounds(TreeRecord r)
        {
            if(r.Span!=null){
                var cells=StringModel.Hosts(r).Select(p=>p.Minus(r.Root)).ToArray();
                return (cells.Min(p=>p.X),cells.Min(p=>p.Y)-1,cells.Min(p=>p.Z),cells.Max(p=>p.X)+1,cells.Max(p=>p.Y)+1,cells.Max(p=>p.Z)+1);
            }
            if(r.Bulbs.Length==0)return (0,0,0,1,1,1);
            return (r.Bulbs.Min(b=>b.Host.X),r.Bulbs.Min(b=>b.Host.Y-(b.Drop+15)/16),r.Bulbs.Min(b=>b.Host.Z),
                r.Bulbs.Max(b=>b.Host.X)+1,r.Bulbs.Max(b=>b.Host.Y)+(FrameBlocks.TallCoordinates(r.Group)?2:1),r.Bulbs.Max(b=>b.Host.Z)+1);
        }
        public void Set(TreeRecord r){if(!GeometryEqual(Record,r)){Invalidate();Bounds=GetBounds(r);}Record=r;}
        public MeshRef? Mesh,LowMesh,CableMesh;
        public bool FullBuilt,LowBuilt,ShaftBuilt,CableBuilt;
        public float[] Phases=[];
        public MeshRef? ShaftMesh;
        public int ShaftCount;
        public bool Built;
        public bool RootPresent;
        public bool[] Valid=[];
        public int Cursor;
        public HashSet<CellPos> CableCells=[];
        public (CellPos Pos,int BlockId)[] StringWatch=[];
        public void Invalidate(){Mesh?.Dispose();Mesh=null;LowMesh?.Dispose();LowMesh=null;CableMesh?.Dispose();CableMesh=null;FullBuilt=LowBuilt=ShaftBuilt=CableBuilt=false;Phases=[];ShaftMesh?.Dispose();ShaftMesh=null;ShaftCount=0;Built=false;Valid=[];Cursor=0;CableCells.Clear();StringWatch=[];}
    }
    private readonly ICoreClientAPI api;
    private readonly ClientConfig cfg;
    private readonly RoofGeometry cableProfiles;
    private readonly Dictionary<DecorationKey,Cache> trees=new();
    private Dictionary<CellPos,HashSet<DecorationKey>> hosts=new();
    private Cache[] checkList=[];
    private int checkIndex;
    private Cache? preview;
    private StringPlacementGhost? placementGhost;
    private SurfaceGhost? surfaceGhost;
    private MeshRef? placementMesh;
    private bool placementDirty;
    private IShaderProgram? shader;
    private bool disposed,ready,logged;
    private float solarAltitude=float.NaN;
    private readonly List<(Cache Cache,double Dist)> visible=new();
    private readonly int[] shaftStarts=[0],shaftSizes=[0];
    public double RenderOrder=>0.99;
    public int RenderRange=>384;
    public TreeRenderer(ICoreClientAPI api,ClientConfig cfg)
    {
        this.api=api;this.cfg=cfg;cableProfiles=new(api);
        api.Event.ReloadShader+=LoadShader;api.Event.LevelFinalize+=FinalizeLevel;
        api.Event.BlockChanged+=BlockChanged;
        api.Event.RegisterRenderer(this,(EnumRenderStage)3,"homesteadglow");
        LoadShader();
    }
    private void FinalizeLevel()=>ready=true;
    private bool LoadShader()
    {
        try{
            shader=api.Shader.NewShaderProgram();shader.AssetDomain="homesteadglow";
            api.Shader.RegisterFileShaderProgram("homesteadglowlights",shader);
            bool ok=shader.Compile();if(!ok)api.Logger.Error("[HomesteadGlow] Light shader failed to compile.");return ok;
        }catch(Exception e){api.Logger.Error("[HomesteadGlow] Shader unavailable: {0}",e.Message);shader=null;return false;}
    }
    private static bool GeometryEqual(TreeRecord a,TreeRecord b)=>a.Group==b.Group&&a.Span==b.Span&&(a.Span==null||a.Options.CableSag==b.Options.CableSag)&&(a.Options.Lights.ShaftStrength>0)==(b.Options.Lights.ShaftStrength>0)&&a.Options.Lights.Size==b.Options.Lights.Size&&a.Options.Lights.Axis==b.Options.Lights.Axis&&a.Options.Shape==b.Options.Shape&&a.Options.MixedBulbs==b.Options.MixedBulbs&&(!a.Options.MixedBulbs||a.Options.BulbShapeMask==b.Options.BulbShapeMask)&&a.Options.BulbSizeVariation==b.Options.BulbSizeVariation&&(!(a.Options.MixedBulbs||a.Options.BulbSizeVariation>0)||a.Options.Seed==b.Options.Seed)&&a.Options.Orientation==b.Options.Orientation&&a.Options.EffectiveCable(a.Group)==b.Options.EffectiveCable(b.Group)&&(a.Options.EffectiveCable(a.Group)==CableStyle.Off||(a.Options.CableWidth==b.Options.CableWidth&&a.Options.CableSag==b.Options.CableSag&&a.Options.Zones==b.Options.Zones))&&a.Bulbs.AsSpan().SequenceEqual(b.Bulbs);
    private void IndexHosts(TreeRecord r){
        foreach(var p in StringModel.Hosts(r)){
            if(!hosts.TryGetValue(p,out var roots))hosts[p]=roots=new();
            roots.Add(r.Key);
        }
    }
    private void UnindexHosts(TreeRecord r){
        foreach(var p in StringModel.Hosts(r)){
            if(!hosts.TryGetValue(p,out var roots))continue;
            roots.Remove(r.Key);if(roots.Count==0)hosts.Remove(p);
        }
    }
    public void Replace(TreeRecord[] records)
    {
        if(disposed)return;
        // Nearby snapshots often repeat most of the same records as players
        // move. Only touch the host index and meshes of changed records.
        var keep=new HashSet<DecorationKey>(records.Select(r=>r.Key));bool membershipChanged=false;
        foreach(var k in trees.Keys.ToArray())if(!keep.Contains(k)){
            var old=trees[k];UnindexHosts(old.Record);old.Invalidate();trees.Remove(k);membershipChanged=true;
        }
        foreach(var r in records){
            if(trees.TryGetValue(r.Key,out var c)){
                if(c.Record.Revision==r.Revision)continue;
                // Appearance-only edits may still update the cache, but
                // only actual host/route changes require reindexing.
                bool moved=c.Record.Span!=r.Span||(r.Span!=null&&c.Record.Options.CableSag!=r.Options.CableSag)||!c.Record.Bulbs.AsSpan().SequenceEqual(r.Bulbs);
                if(moved)UnindexHosts(c.Record);
                c.Set(r);if(moved)IndexHosts(r);
            }else{trees[r.Key]=new Cache(r);IndexHosts(r);membershipChanged=true;}
        }
        if(membershipChanged){checkList=trees.Values.ToArray();checkIndex=checkList.Length==0?0:checkIndex%checkList.Length;}
    }
    internal IEnumerable<TreeRecord> Records=>trees.Values.Select(c=>c.Record);
    internal TreeRecord[] AtHost(CellPos pos)=>hosts.TryGetValue(pos,out var keys)?keys.Select(k=>trees[k].Record).ToArray():[];
    public void Preview(TreeRecord? record)
    {
        if(record==null){preview?.Invalidate();preview=null;return;}
        if(preview!=null&&preview.Record.Key==record.Key){
            preview.Set(record);
        }else{preview?.Invalidate();preview=new Cache(record);}
    }
    public void SetStringPlacement(StringPlacementGhost? ghost){
        if(placementGhost==ghost&&surfaceGhost==null)return;
        surfaceGhost=null;
        placementGhost=ghost;placementDirty=true;
        if(ghost==null){placementMesh?.Dispose();placementMesh=null;}
    }
    public void SetSurfacePlacement(SurfaceGhost? ghost){
        if(ReferenceEquals(surfaceGhost,ghost)&&placementGhost==null)return;
        placementGhost=null;surfaceGhost=ghost;placementDirty=true;
        if(ghost==null){placementMesh?.Dispose();placementMesh=null;}
    }
    private void DrawStringPlacement(Vec3d cam){
        if(placementGhost==null&&surfaceGhost==null)return;
        try{
            if(placementDirty){
                placementDirty=false;placementMesh?.Dispose();placementMesh=null;
                var mesh=placementGhost is {} ghost?StringPlacementGeometry.Build(ghost,cfg.AttachmentMarkers):SurfacePlacement.Build(surfaceGhost!,cfg.AttachmentMarkers);
                try{if(mesh.VerticesCount>0)placementMesh=api.Render.UploadMesh(mesh);}finally{mesh.Dispose();}
            }
            if(placementMesh==null)return;
            var p=placementGhost?.Root??surfaceGhost!.Root;
            shader!.Uniform("origin",(float)(p.X-cam.X),(float)(p.Y-cam.Y),(float)(p.Z-cam.Z));
            shader.Uniform("shaftPass",0);shader.Uniform("placementPreview",1);shader.Uniform("previewOpacity",cfg.PreviewOpacity/100f);
            var palette=LightPalette.Pack(LightSettings.Default.Colors);
            shader.Uniform("paletteLow",palette.Low);shader.Uniform("paletteHigh",palette.High);shader.Uniform("paletteCount",palette.Count);
            api.Render.RenderMesh(placementMesh);
        }catch(Exception e){
            api.Logger.Debug("[HomesteadGlow] Optional placement preview skipped: {0}",e.Message);
            placementMesh?.Dispose();placementMesh=null;placementDirty=false;
        }finally{shader!.Uniform("placementPreview",0);}
    }
    private void BlockChanged(BlockPos pos,Block old)
    {
        if(disposed||pos.dimension!=0)return;
        var key=CellPos.From(pos);
        if(hosts.TryGetValue(key,out var roots))
            foreach(var root in roots)if(trees.TryGetValue(root,out var c))c.Invalidate();
        foreach(var c in trees.Values)if(c.CableCells.Contains(key))c.Invalidate();
        if(preview!=null&&(DecorationSelection.ContainsHost(preview.Record,key)||preview.CableCells.Contains(key)))preview.Invalidate();
    }
    // A fixed small budget catches decay, tools and chunk unload/load even when
    // the engine does not emit a player BlockChanged event. No terrain traversal.
    public void CheckSome()
    {
        if(!ready||disposed)return;
        solarAltitude=(float)api.World.Calendar.SunPositionNormalized.Y;
        if(checkList.Length==0)return;
        // Preserve the earlier validation cadence as the nearby set grows,
        // with at most eight cached decorations per client tick.
        int budget=Math.Min(8,Math.Max(1,(checkList.Length+63)/64));
        for(int i=0;i<budget;i++){
            var c=checkList[checkIndex];checkIndex=(checkIndex+1)%checkList.Length;
            CheckOne(c);
        }
    }
    private void CheckOne(Cache c){
        if(!c.Built)return;
        var acc=api.World.BlockAccessor;
        if(c.Record.Span is {} span){
            if(StringModel.SupportsPresent(acc,span)!=c.RootPresent){c.Invalidate();return;}
            // Reuse the existing bounded validator. A few cached path-cell IDs,
            // not a new scan of the string or any surrounding chunk.
            for(int i=0;i<Math.Min(8,c.StringWatch.Length);i++){
                var test=c.StringWatch[c.Cursor++%c.StringWatch.Length];
                if(ReadId(acc,test.Pos)!=test.BlockId){c.Invalidate();return;}
            }
            return;
        }
        bool root=TreeBlocks.Matches(acc,c.Record.Root,c.Record.Group);
        if(root!=c.RootPresent){c.Invalidate();return;}
        if(!root||c.Valid.Length==0)return;
        int n=Math.Min(24,c.Record.Bulbs.Length);
        for(int i=0;i<n;i++){
            int idx=c.Cursor++%c.Record.Bulbs.Length;
            bool valid=VisibleHost(acc,c.Record,c.Record.Bulbs[idx]);
            if(valid!=c.Valid[idx]){c.Invalidate();return;}
        }
    }
    private static int ReadId(IBlockAccessor acc,CellPos p)=>p.Y<0||p.Y>=acc.MapSizeY?-1:acc.GetBlockOrNull(p.X,p.Y,p.Z,BlockLayersAccess.Solid)?.BlockId??-1;
    private static bool VisibleHost(IBlockAccessor acc,TreeRecord record,Bulb bulb)
    {
        var p=record.Root.Add(bulb.Host);
        if(!TreeBlocks.Matches(acc,p,record.Group,bulb.Signature))return false;
        // An open gate temporarily hides the lights on its moving wing, but
        // does not change the stored decoration or consume additional items.
        return record.Group!=FrameBlocks.Fence||!FrameBlocks.GateOpen(acc.GetBlockOrNull(p.X,p.Y,p.Z,BlockLayersAccess.Solid));
    }
    private void Build(Cache cache)
    {
        cache.Built=true;var r=cache.Record;var acc=api.World.BlockAccessor;cache.RootPresent=r.Span is {} span?StringModel.SupportsPresent(acc,span):TreeBlocks.Matches(acc,r.Root,r.Group);
        cache.Valid=new bool[r.Bulbs.Length];
        if(r.Span is {} hangingSpan){
            var hostCells=StringModel.Hosts(r).ToArray();
            cache.CableCells.UnionWith(hostCells);
            cache.CableCells.UnionWith(hostCells.Select(p=>p.Add(0,-1,0)));
            cache.StringWatch=cache.CableCells.Select(p=>(p,ReadId(acc,p))).ToArray();
            if(!cache.RootPresent||!StringModel.Clear(acc,hangingSpan,r.Options.CableSag))return;
        }
        if(!cache.RootPresent||r.Bulbs.Length==0)return;
        for(int i=0;i<r.Bulbs.Length;i++)cache.Valid[i]=r.Span!=null||VisibleHost(acc,r,r.Bulbs[i]);
        cache.Phases=AnimationCoordinates.Build(r);
    }
    private void BuildCables(Cache cache){
        cache.CableBuilt=true;var r=cache.Record;
        if(!cache.RootPresent||cache.Phases.Length!=r.Bulbs.Length||r.Bulbs.Length==0)return;
        var acc=api.World.BlockAccessor;var style=r.Options.EffectiveCable(r.Group);
        CableSpan[] cables=[];
        if(style!=CableStyle.Off){
            try{
                if(r.Span!=null)cables=CableGeometry.Build(r,cache.Valid);
                else{
                    var clearance=new CableClearance(api,acc,r,cableProfiles);
                    cables=CableGeometry.Build(r,cache.Valid,clearance.Clear,clearance.Follow);
                    cache.CableCells.UnionWith(clearance.Dependencies.Select(r.Root.Add));
                }
            }catch(Exception e){
                // A custom block may have unsupported collision geometry.
                // Keep the bulbs visible; only the optional cables are omitted.
                api.Logger.Debug("[HomesteadGlow] Cable layout skipped: {0}",e.Message);
            }
        }
        var indices=style==CableStyle.Flat?CableGeometry.FlatIndices:CableGeometry.SolidIndices;
        if(cables.Length>0){
            var mesh=new MeshData(cables.Length*8,cables.Length*indices.Length,false,true,false,false){XyzStatic=true,UvStatic=true,IndicesStatic=true};
            try{
            Span<Vector3> corners=stackalloc Vector3[8];
            foreach(var cable in cables){
                if(!CableGeometry.Vertices(cable,style,.009f*r.Options.CableWidth/100f,corners))continue;
                int first=mesh.VerticesCount;
                foreach(var v in corners)mesh.AddVertex(v.X,v.Y,v.Z,0,-1);
                foreach(int idx in indices)mesh.AddIndex(first+idx);
            }
            if(mesh.VerticesCount>0)cache.CableMesh=api.Render.UploadMesh(mesh);
            }finally{mesh.Dispose();}
        }
    }
    private void BuildBulbs(Cache cache,bool low){
        if(low)cache.LowBuilt=true;else cache.FullBuilt=true;
        var r=cache.Record;if(!cache.RootPresent||cache.Phases.Length!=r.Bulbs.Length||r.Bulbs.Length==0)return;
        var mesh=new MeshData(r.Bulbs.Length*(low?6:14),r.Bulbs.Length*(low?24:72),false,true,false,false){XyzStatic=true,UvStatic=true,IndicesStatic=true};
        try{
        for(int i=0;i<r.Bulbs.Length;i++){
            var b=r.Bulbs[i];if(!cache.Valid[i])continue;
            var shape=BulbGeometry.ShapeAt(r.Options,i);
            var template=low?BulbGeometry.Distant:BulbGeometry.Template(shape);
            float size=.035f*BulbGeometry.SizeAt(r.Options,i);
            var (x,y,z)=DecorationSelection.LocalCenter(r,b);int first=mesh.VerticesCount;
            foreach(var v in template.Vertices){
                var q=(low?v:BulbGeometry.LocalVertex(r,b,v,shape))*size;
                mesh.AddVertex(x+q.X,y+q.Y,z+q.Z,cache.Phases[i],i*4+b.Slot);
            }
            foreach(int idx in template.Indices)mesh.AddIndex(first+idx);
        }
        if(mesh.VerticesCount>0){if(low)cache.LowMesh=api.Render.UploadMesh(mesh);else cache.Mesh=api.Render.UploadMesh(mesh);}
        }finally{mesh.Dispose();}
    }
    private void BuildShafts(Cache cache){
        cache.ShaftBuilt=true;var r=cache.Record;
        if(!cache.RootPresent||cache.Phases.Length!=r.Bulbs.Length||r.Options.Lights.ShaftStrength==0)return;
        MeshData? rays=null;
        try{
            var picked=ShaftGeometry.Select(cache.Valid);
            if(picked.Length>0){
                rays=new MeshData(picked.Length*4,picked.Length*6,false,true,false,false){XyzStatic=true,UvStatic=true,IndicesStatic=true};
                foreach(int i in picked){
                    var b=r.Bulbs[i];var (x,y,z)=DecorationSelection.LocalCenter(r,b);
                    int first=rays.VerticesCount;
                    for(int corner=0;corner<4;corner++)rays.AddVertex(x,y,z,cache.Phases[i],ShaftGeometry.Encode(i,b.Slot,corner));
                    rays.AddIndex(first);rays.AddIndex(first+1);rays.AddIndex(first+2);
                    rays.AddIndex(first);rays.AddIndex(first+2);rays.AddIndex(first+3);
                }
                cache.ShaftMesh=api.Render.UploadMesh(rays);cache.ShaftCount=picked.Length;
            }
        }catch(Exception e){api.Logger.Debug("[HomesteadGlow] Optional light shafts skipped: {0}",e.Message);}
        finally{rays?.Dispose();}
    }
    private static double Distance(Cache c,Vec3d cam)
    {
        var root=c.Record.Root;
        var b=c.Bounds;
        static double Axis(double camera,int min,int max)=>camera<min?min-camera:Math.Max(0,camera-max);
        double dx=Axis(cam.X,root.X+b.MinX,root.X+b.MaxX),
            dy=Axis(cam.Y,root.Y+b.MinY,root.Y+b.MaxY),
            dz=Axis(cam.Z,root.Z+b.MinZ,root.Z+b.MaxZ);
        return dx*dx+dy*dy+dz*dz;
    }
    private bool BulbsOn(TreeRecord r,bool isPreview=false)=>r.Options.Lights.Mode!=LightMode.Off&&r.Options.Lights.Brightness>0&&(isPreview||r.Options.Lights.SolarFactor(solarAltitude)>=.008f);
    private bool CablesOn(TreeRecord r,bool isPreview=false)=>r.Options.EffectiveCable(r.Group)!=CableStyle.Off&&(r.Options.CableWhenOff||BulbsOn(r,isPreview));
    public void OnRenderFrame(float dt,EnumRenderStage stage)
    {
        if(disposed||!ready||shader==null||shader.LoadError||shader.Disposed||(int)stage!=3)return;
        var player=api.World?.Player?.Entity;var cam=player?.CameraPos;if(player==null||cam==null||player.Pos.Dimension!=0)return;
        visible.Clear();double max2=cfg.GlowDistanceBlocks*(double)cfg.GlowDistanceBlocks;
        foreach(var c in trees.Values){
            if(preview?.Record.Key==c.Record.Key)continue;
            if(!BulbsOn(c.Record)&&!CablesOn(c.Record))continue;
            double d=Distance(c,cam);if(d<=max2)visible.Add((c,d));
        }
        if(preview is {} pr&&(BulbsOn(pr.Record,true)||CablesOn(pr.Record,true)))visible.Add((pr,-1));
        if(visible.Count==0&&placementGhost==null&&surfaceGhost==null)return;
        visible.Sort((a,b)=>a.Dist.CompareTo(b.Dist));
        var render=api.Render;var previous=render.CurrentActiveShader;bool active=false;
        try{
            shader.Use();active=true;shader.Uniform("placementPreview",0);
            render.GLEnableDepthTest();render.GLDepthMask(false);render.GlDisableCullFace();render.GlToggleBlend(true,(EnumBlendMode)0);
            shader.UniformMatrix("projectionMatrix",render.CurrentProjectionMatrix);shader.UniformMatrix("viewMatrix",render.CameraMatrixOriginf);
            shader.Uniform("animationTime",(float)((api.World!.ElapsedMilliseconds%4096000)/1000d));
            bool uploaded=false;int used=0,bulbs=0,shafts=0;
            foreach(var pair in visible){
                var c=pair.Cache;var r=c.Record;var light=r.Options.Lights;
                if(used>=cfg.MaximumRenderedTrees)break;
                if(bulbs+r.Bulbs.Length>cfg.MaximumRenderedBulbs)continue;
                bool editing=c==preview;
                double distance=editing?0:Math.Sqrt(pair.Dist);
                bool low=!editing&&cfg.AutomaticLod&&distance>cfg.FullDetailBlocks;
                bool cables=CablesOn(r,editing)&&(editing||cfg.CableDistanceBlocks>0&&distance<=cfg.CableDistanceBlocks);
                bool wantsShafts=light.ShaftStrength>0&&BulbsOn(r,editing)&&cfg.MaximumRenderedShafts>0&&(editing||cfg.ShaftDistanceBlocks>0&&distance<=cfg.ShaftDistanceBlocks);
                bool newGeometry=!c.Built||!(low?c.LowBuilt:c.FullBuilt);
                if(newGeometry){if(uploaded)continue;uploaded=true;if(!c.Built)Build(c);BuildBulbs(c,low);}
                bool thisUpload=newGeometry;
                if(cables&&!c.CableBuilt&&(!uploaded||thisUpload)){BuildCables(c);uploaded=true;thisUpload=true;}
                if(wantsShafts&&!c.ShaftBuilt&&(!uploaded||thisUpload)){BuildShafts(c);uploaded=true;}
                var bulbMesh=low?c.LowMesh:c.Mesh;
                if(bulbMesh==null&&(!cables||c.CableMesh==null))continue;
                var p=r.Root;
                shader.Uniform("origin",(float)(p.X-cam.X),(float)(p.Y-cam.Y),(float)(p.Z-cam.Z));
                shader.Uniform("effect",BulbsOn(r,c==preview)?(int)light.Mode:0);shader.Uniform("speed",light.Speed/100f);
                var wireColor=CablePalette.Rgb(r.Options.CableColor);
                shader.Uniform("cableColor",wireColor.R,wireColor.G,wireColor.B);
                shader.Uniform("cableVisible",cables?1:0);
                shader.Uniform("distanceFade",1f);
                shader.Uniform("visibilityRange",editing?0f:(float)cfg.GlowDistanceBlocks);
                shader.Uniform("fadeWidth",editing||!cfg.SmoothFade?0f:(float)Math.Min(cfg.FadeBlocks,cfg.GlowDistanceBlocks));
                shader.Uniform("cableRange",editing?-1f:(float)cfg.CableDistanceBlocks);
                shader.Uniform("nativeRayRange",editing?-1f:(float)cfg.NativeRayDistanceBlocks);
                shader.Uniform("brightness",light.Brightness/100f*(c==preview?1:light.SolarFactor(solarAltitude)));shader.Uniform("phase",light.Phase(p.X,p.Y,p.Z,0));
                var palette=LightPalette.Pack(light.Colors);
                shader.Uniform("paletteLow",palette.Low);shader.Uniform("paletteHigh",palette.High);shader.Uniform("paletteCount",palette.Count);
                shader.Uniform("reverseDirection",light.Reverse?1:0);
                shader.Uniform("nativeGodray",editing||cfg.NativeRayDistanceBlocks>0&&distance<=cfg.NativeRayDistanceBlocks?light.GodrayStrength/100f:0f);
                shader.Uniform("trailLength",light.TrailLength/100f);shader.Uniform("trailStrength",light.TrailStrength/100f);
                // Draw depth-tested soft rays behind the original bulbs, with the
                // exact same animation, palette, brightness and schedule uniforms.
                // No world postprocess, engine light source, or terrain update.
                int drawCount=Math.Min(c.ShaftCount,cfg.MaximumRenderedShafts-shafts);
                bool drawShafts=wantsShafts&&c.ShaftMesh!=null&&drawCount>0;
                if(drawShafts){
                    shader.Uniform("shaftPass",1);
                    shader.Uniform("shaftStrength",light.ShaftStrength/100f);
                    shader.Uniform("shaftDistance",editing?24f:(float)cfg.ShaftDistanceBlocks);
                    shader.Uniform("shaftRadius",ShaftGeometry.Radius(light.ShaftLength));
                    if(drawCount==c.ShaftCount)render.RenderMesh(c.ShaftMesh!);else{shaftSizes[0]=drawCount*6;render.RenderMesh(c.ShaftMesh!,shaftStarts,shaftSizes,1);}
                    shafts+=drawCount;
                }
                shader.Uniform("shaftPass",0);
                // Preserve the legacy cable/bulb order. No cable draw call beyond its independent range.
                bool legacy=r.Options.Cable==CableStyle.Legacy;
                if(!legacy&&cables&&c.CableMesh!=null)render.RenderMesh(c.CableMesh);
                if(bulbMesh!=null)render.RenderMesh(bulbMesh);
                if(legacy&&cables&&c.CableMesh!=null)render.RenderMesh(c.CableMesh);
                used++;bulbs+=r.Bulbs.Length;
            }
            DrawStringPlacement(cam);
        }catch(Exception e){
            if(!logged){logged=true;api.Logger.Error("[HomesteadGlow] Lights suspended safely: {0}",e.Message);}ready=false;
        }finally{
            if(active)try{shader.Stop();render.GLDepthMask(true);render.GlEnableCullFace();render.GLEnableDepthTest();render.GlToggleBlend(true,(EnumBlendMode)0);if(previous!=null&&previous!=shader&&!previous.Disposed)previous.Use();}catch{}
        }
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;api.Event.UnregisterRenderer(this,(EnumRenderStage)3);
        api.Event.ReloadShader-=LoadShader;api.Event.LevelFinalize-=FinalizeLevel;api.Event.BlockChanged-=BlockChanged;
        SetStringPlacement(null);foreach(var c in trees.Values)c.Invalidate();trees.Clear();preview?.Invalidate();preview=null;hosts.Clear();checkList=[];
    }
}
