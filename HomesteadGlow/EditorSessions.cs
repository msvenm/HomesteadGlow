namespace HomesteadGlow;

public enum EditSessionFailure { None, Missing, Replaced, Expired, Changed, TooFar, Permission }
public sealed record EditSession(long Token,CellPos Hit,TreeLayout Layout,long Expiry,long BaseRevision,bool Locked,bool Existing);

/// <summary>One renewable lease per player. Heartbeats only touch this table;
/// no terrain reads, claim scans, rediscovery, or changes to saved decorations.</summary>
public sealed class EditorSessions
{
    public const long IdleMs=15*60_000,HeartbeatMs=30_000;
    public const int PlacementReach=7,EditReach=12;
    private readonly Dictionary<string,EditSession> sessions=new();
    public void Open(string player,long token,CellPos hit,TreeLayout layout,long now,long revision,bool locked,bool existing)
        =>sessions[player]=new(token,hit,layout,now+IdleMs,revision,locked,existing);
    public EditSessionFailure Find(string player,long token,long now,out EditSession? session)
    {
        if(!sessions.TryGetValue(player,out session))return EditSessionFailure.Missing;
        if(session.Token!=token){session=null;return EditSessionFailure.Replaced;}
        if(now>session.Expiry){session=null;return EditSessionFailure.Expired;}
        return EditSessionFailure.None;
    }
    public bool ReplaceLayout(string player,long token,TreeLayout layout,CellPos hit,long now){
        if(Find(player,token,now,out var s)!=EditSessionFailure.None)return false;
        sessions[player]=s! with{Layout=layout,Hit=hit,Expiry=now+IdleMs};return true;
    }
    public bool Renew(string player,long token,long now)
    {
        if(Find(player,token,now,out var session)!=EditSessionFailure.None)return false;
        // A replayed/very frequent heartbeat does not repeatedly allocate.
        if(session!.Expiry-now<=IdleMs-HeartbeatMs/2)sessions[player]=session with{Expiry=now+IdleMs};
        return true;
    }
    public bool Close(string player,long token)
    {
        if(!sessions.TryGetValue(player,out var session)||session.Token!=token)return false;
        return sessions.Remove(player);
    }
    public void Remove(string player)=>sessions.Remove(player);
    public void Clear()=>sessions.Clear();
    public static bool InRange(double x,double y,double z,CellPos p,int reach)
    {
        double dx=x-p.X-.5,dy=y-p.Y-.5,dz=z-p.Z-.5;
        return dx*dx+dy*dy+dz*dz<=reach*(double)reach;
    }
    public static bool IsNear(EditSession session,TreeRecord? current,Func<CellPos,int,bool> within,Func<CellPos,bool> allowed)
    {
        if(within(session.Hit,session.Existing?EditReach:PlacementReach))return true;
        return session.Layout.Span is {} draft&&StringModel.SupportsAndPath(draft,0).Any(host=>within(host,PlacementReach)&&allowed(host))||session.Existing&&current!=null&&StringModel.Hosts(current).Any(host=>within(host,PlacementReach)&&allowed(host));
    }
    public static EditSessionFailure CheckContext(EditSession session,TreeRecord? current,bool near,bool permitted)
    {
        if(session.Existing!=(current!=null)||(current?.Revision??0)!=session.BaseRevision)return EditSessionFailure.Changed;
        if(!near)return EditSessionFailure.TooFar;
        if(!permitted)return EditSessionFailure.Permission;
        return EditSessionFailure.None;
    }
    public static string Message(EditSessionFailure failure,bool existing)=>failure switch{
        EditSessionFailure.Missing=>"This light editor is no longer open on the server. Close it and open the decoration again.",
        EditSessionFailure.Replaced=>"A different light editor was opened. Close this window and reopen the decoration.",
        EditSessionFailure.Expired=>"The light editor was inactive for 15 minutes. Reopen it.",
        EditSessionFailure.Changed=>"Someone or something changed these lights while you were editing. Reopen the decoration to refresh it.",
        EditSessionFailure.TooFar=>existing?"Move closer to these lights (within 12 blocks of the original selection, or 7 blocks of another attachment). Your settings are still in the editor.":"Move within 7 blocks of the selected placement point, then Apply again. Your settings are still in the editor.",
        EditSessionFailure.Permission=>"Build permission for this decoration has changed or is no longer available.",
        _=>"Light editor request rejected."
    };
}

/// <summary>Small per-player completion receipt. Retried operations receive
/// the previous result without purchasing/refunding lights a second time.</summary>
public sealed record EditReceipt(long Token,byte Operation,long Expires,byte[] Data);
public sealed class EditReceipts
{
    public const long RetainMs=2*60_000;
    private readonly Dictionary<string,EditReceipt> receipts=new();
    public void Put(string player,long token,byte operation,long now,byte[] data)=>receipts[player]=new(token,operation,now+RetainMs,data);
    public byte[]? Replay(string player,long token,byte operation,long now)
    {
        if(!receipts.TryGetValue(player,out var prior))return null;
        if(now>prior.Expires){receipts.Remove(player);return null;}
        return prior.Token==token&&prior.Operation==operation?prior.Data:null;
    }
    public void Remove(string player)=>receipts.Remove(player);
    public void Clear()=>receipts.Clear();
}
