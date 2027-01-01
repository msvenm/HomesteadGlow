using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
namespace HomesteadGlow;
public sealed class HomesteadGlowSystem:ModSystem
{
    private HomesteadGlowClient? client;private HomesteadGlowServer? server;
    public override void StartClientSide(ICoreClientAPI api){client=new(api);}
    public override void StartServerSide(ICoreServerAPI api){server=new(api);}
    public override void Dispose(){client?.Dispose();server?.Dispose();base.Dispose();}
}
