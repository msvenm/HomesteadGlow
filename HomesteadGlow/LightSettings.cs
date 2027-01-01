namespace HomesteadGlow;

public readonly record struct LightSettings(LightMode Mode,SyncMode Sync,byte Group,byte Speed,byte Brightness,ushort Colors=0,byte Size=100,bool Reverse=false,LightSchedule Schedule=LightSchedule.Always,AnimationAxis Axis=AnimationAxis.Sequence,byte TrailLength=0,byte TrailStrength=70,byte ShaftStrength=0,byte ShaftLength=60,byte GodrayStrength=50)
{
    public const int EncodedLength=17;
    public const int ModeCount=15;
    public static LightSettings Default=>new(LightMode.Pulse,SyncMode.Individual,0,100,75);
    public bool Valid=>(byte)Mode<ModeCount&&(byte)Sync<=2&&Group<=7&&Speed is >=25 and <=200&&Speed%25==0&&Brightness<=100&&Colors<=LightPalette.All&&Size is >=50 and <=200&&Size%25==0&&(byte)Schedule<=2&&(byte)Axis<=3&&TrailLength<=100&&TrailLength%10==0&&TrailStrength<=100&&TrailStrength%10==0&&ShaftStrength<=100&&ShaftStrength%10==0&&ShaftLength is >=10 and <=100&&ShaftLength%10==0&&GodrayStrength<=100&&GodrayStrength%10==0;
    public static LightSettings Sanitize(int mode,int sync,int group,int speed,int brightness,int colors=0)=>
        new((LightMode)Math.Clamp(mode,0,ModeCount-1),(SyncMode)Math.Clamp(sync,0,2),(byte)Math.Clamp(group,0,7),(byte)(Math.Clamp((int)Math.Round(speed/25d),1,8)*25),(byte)Math.Clamp(brightness,0,100),LightPalette.Sanitize(colors));
    public byte[] Encode()
    {
        if(!Valid)throw new InvalidDataException("Invalid light settings");
        return [6,(byte)Mode,(byte)Sync,Group,Speed,Brightness,(byte)(Colors&255),(byte)(Colors>>8),Size,Reverse?(byte)1:(byte)0,(byte)Schedule,(byte)Axis,TrailLength,TrailStrength,ShaftStrength,ShaftLength,GodrayStrength];
    }
    public static bool TryDecode(byte[]? bytes,out LightSettings result)
    {
        result=Default;
        if(bytes==null||bytes.Length<6)return false;
        if((bytes[0]==1&&bytes.Length==6)||(bytes[0]==2&&bytes.Length==7)){
            if(bytes[1]>4||(bytes.Length==7&&bytes[6]>15))return false;
            result=new((LightMode)bytes[1],(SyncMode)bytes[2],bytes[3],bytes[4],bytes[5],bytes.Length==7?bytes[6]:(ushort)0);
        }else if(((bytes[0]==3&&bytes.Length==12)||(bytes[0]==4&&bytes.Length==14)||(bytes[0]==5&&bytes.Length==16)||(bytes[0]==6&&bytes.Length==EncodedLength))&&bytes[9]<=1){
            result=new((LightMode)bytes[1],(SyncMode)bytes[2],bytes[3],bytes[4],bytes[5],(ushort)(bytes[6]|bytes[7]<<8),bytes[8],bytes[9]==1,(LightSchedule)bytes[10],(AnimationAxis)bytes[11],bytes.Length>=14?bytes[12]:(byte)0,bytes.Length>=14?bytes[13]:(byte)70,bytes.Length>=16?bytes[14]:(byte)0,bytes.Length>=16?bytes[15]:(byte)60,bytes.Length==EncodedLength?bytes[16]:(byte)50);
        }else return false;
        if(!result.Valid){result=Default;return false;}
        return true;
    }
    public float Phase(int x,int y,int z,int dim)
    {
        if(Sync==SyncMode.Global)return 0f;
        if(Sync==SyncMode.Group)return Group/8f;
        int n=(x*-1640531535)^(y*-2048144777)^(z*-1028477379)^(dim*668265263);
        int h=(n^(n>>>16))*2146121005;
        return (uint)((h^(h>>>15))&0xFFFFFF)/16777216f;
    }
    // A soft transition centred on the astronomical horizon, shared by every
    // nearby decoration. Never a real block-light source.
    public float SolarFactor(float altitude)
    {
        if(Schedule==LightSchedule.Always||!float.IsFinite(altitude))return 1;
        float day=Math.Clamp((altitude+.04f)/.08f,0,1);
        day=day*day*(3-2*day);
        return Schedule==LightSchedule.Day?day:1-day;
    }
}
