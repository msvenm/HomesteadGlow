namespace HomesteadGlow;

public enum LightMode : byte
{
    Off, Steady, Pulse, Blink, Chase,
    Twinkle, Wave, Alternating, DoubleChase, Breathe, PingPong,
    Sparkle, ColorCycle, ColorWave, Firefly
}
public enum LightSchedule:byte { Always, Night, Day }
public enum AnimationAxis:byte { Sequence, Height, EastWest, NorthSouth }
