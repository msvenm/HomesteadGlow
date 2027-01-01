#version 330 core
flat in vec2 bulb;
in vec2 shaftUV;
flat in float shaftFade;
in float cameraDistance;
uniform int shaftPass;
uniform int placementPreview;
uniform float previewOpacity;
uniform float shaftStrength;
uniform float nativeGodray;
uniform float animationTime;
uniform float speed;
uniform float phase;
uniform float brightness;
uniform int effect;
uniform int paletteLow;
uniform int paletteHigh;
uniform int paletteCount;
uniform int reverseDirection;
uniform float trailLength;
uniform float trailStrength;
uniform vec3 cableColor;
uniform int cableVisible;
layout(location = 0) out vec4 outColor;
layout(location = 1) out vec4 outGlow;
uniform float distanceFade = 1.0;
uniform float visibilityRange = 0.0;
uniform float fadeWidth = 0.0;
uniform float cableRange = -1.0;
uniform float nativeRayRange = -1.0;
const float TAU=6.28318530718;
const vec3 colors[9]=vec3[9](
 vec3(1.,.24,.14), vec3(1.,.78,.31), vec3(.31,1.,.55), vec3(.58,.8,1.),
 vec3(1.,.89,.65), vec3(.90,.96,1.), vec3(.78,.35,1.), vec3(1.,.44,.12), vec3(.22,1.,.92)
);
float wave(float x){return .5+.5*cos(TAU*x);}
float hash(float n){return fract(sin(n*12.9898+78.233)*43758.5453);}
int paletteAt(int slot){
 int index=slot%max(paletteCount,1);
 return index<8?int((uint(paletteLow)>>uint(index*4))&15u):(paletteHigh&15);
}
vec3 colorAt(int slot){return colors[clamp(paletteAt(slot),0,8)];}
void main(){
 if(placementPreview!=0){
   // Local, translucent construction ghost; preserve the game's existing glow mask.
   vec3 tint;float alpha;
   if(bulb.y>=-.5){tint=colorAt(int(bulb.y+.5)&3);alpha=.72;}
   else if(bulb.y< -5.5){tint=vec3(.25,.65,1.);alpha=.95;}
   else if(bulb.y< -4.5){tint=vec3(1.,.72,.22);alpha=.95;}
   else if(bulb.y< -3.5){tint=vec3(1.,.21,.17);alpha=.95;}
   else if(bulb.y< -2.5){tint=vec3(.20,1.,.75);alpha=.95;}
   else if(bulb.y< -1.5){tint=vec3(1.,.82,.20);alpha=1.;}
   else{tint=vec3(.65,.85,.85);alpha=.46;}
   if(bulb.y>=-.5||bulb.y> -1.5)alpha*=previewOpacity;
   outColor=vec4(tint,alpha);outGlow=vec4(0.);return;
 }
 float fade=distanceFade;
 if(visibilityRange>0.){
   if(cameraDistance>visibilityRange)discard;
   if(fadeWidth>0.)fade*=1.-smoothstep(max(0.,visibilityRange-fadeWidth),visibilityRange,cameraDistance);
 }
 if(bulb.y<-.5){if(cableVisible==0||(cableRange>=0.&&cameraDistance>cableRange))discard;outColor=vec4(cableColor,.85*fade);outGlow=vec4(0.,0.,0.,.85*fade);return;}
 if(effect==0)discard;
 int encoded=int(bulb.y+.5);
 int legacySlot=encoded&3;
 int index=encoded>>2;
 float id=float(index);
 float x=reverseDirection!=0?1.-bulb.x:bulb.x;
 float t=animationTime*speed+phase;
 float k=1.;
 // The first five effects intentionally retain their original formulas.
 if(effect==2) k=.16+.84*wave(t+x);
 if(effect==3) k=step(.5,fract(t+(reverseDirection!=0?-1.:1.)*float(legacySlot)*.25));
 if(effect==4) k=.12+.88*pow(wave(t-x),12.);
 if(effect==5){ // Slow, softly interpolated independent twinkle
   float tt=t*1.35+hash(id+7.)*17.;
   float a=hash(id*4.73+floor(tt)*3.11), b=hash(id*4.73+(floor(tt)+1.)*3.11);
   k=.12+.88*pow(mix(a,b,smoothstep(0.,1.,fract(tt))),2.);
 }
 if(effect==6) k=.10+.90*pow(wave(t-x*2.),2.);
 if(effect==7) k=mod(floor(t*2.)+float(index%2),2.)<1.?1.:.09;
 if(effect==8) k=.12+.88*pow(wave(t*2.-x*2.),12.);
 if(effect==9) k=.12+.88*wave(t*.5);
 if(effect==10){float p=1.-abs(2.*fract(t*.5)-1.);k=.08+.92*exp(-48.*(p-x)*(p-x));}
 if(effect==11){ // Short random flashes over a low base
   float tt=t*3.+hash(id+11.)*11.;
   float r=hash(id*9.17+floor(tt)*2.21);
   k=.09+.91*step(.76,r)*pow(max(0.,1.-fract(tt)),2.);
 }
 if(effect==14){float q=hash(id+19.);k=.07+.93*pow(wave(t*(.22+.28*q)+q),4.);}
 // Directional persistence is an analytic shader envelope, not extra
 // particles, light sources, accumulated frames or CPU work per bulb.
 if(trailLength>0.001&&trailStrength>0.001){
   float d=-1.;
   if(effect==2)d=fract(t+x);
   if(effect==4)d=fract(t-x);
   if(effect==6)d=fract(t-x*2.);
   if(effect==8)d=fract(t*2.-x*2.);
   if(effect==10){float f=fract(t*.5);float p=1.-abs(2.*f-1.);d=(p-x)*(f<.5?1.:-1.);}
   if(d>=0.){float tail=clamp(1.-d/max(.01,trailLength*.95),0.,1.);k=max(k,trailStrength*tail*tail);}
 }
 // Preserve four-slot colors exactly for existing palettes. For five or
 // more colors, all selected colors participate rather than truncating.
 int baseSlot=paletteCount<=4?legacySlot:index;
 vec3 color=colorAt(baseSlot);
 if(effect==12||effect==13){
   float direction=reverseDirection!=0?-1.:1.;
   float p=t*.5*(effect==12?direction:1.)+(effect==13?-x*float(paletteCount):0.);
   float cycle=mod(p,float(max(paletteCount,1)));
   int n=int(floor(cycle));float f=smoothstep(0.,1.,fract(cycle));
   color=mix(colorAt(n),colorAt(n+1),f);
 }
 float a=k*brightness*fade;
 if(a<.008)discard;
 if(shaftPass!=0){
   // Local soft radial shafts, not a screen-wide or volumetric postprocess.
   // Narrow tapered rays with an asymmetric long vertical/horizontal streak.
   float radius=length(shaftUV);
   if(radius>=1.||shaftStrength<=0.)discard;
   float angle=atan(shaftUV.y,shaftUV.x)+.17*hash(id+23.);
   float spokes=pow(.5+.5*cos(angle*8.),18.);
   float lengthMask=1.-smoothstep(.18,1.,radius);
   float rays=spokes*lengthMask*lengthMask;
   float halo=.23*exp(-19.*radius*radius)*(1.-smoothstep(.75,1.,radius));
   a*=shaftStrength*shaftFade*(.32*rays+halo);
   if(a<.004)discard;
 }
 // The primary scene's second colour attachment is Vintage Story's
 // existing glow mask. Its green channel is sampled by the native god-ray
 // pass. Only real bulb fragments contribute; preserve background glow
 // under the separate translucent radial sprites.
 outGlow=shaftPass==0?vec4(0.,nativeRayRange>=0.&&cameraDistance>nativeRayRange?0.:nativeGodray,0.,a):vec4(0.);
 outColor=vec4(color,a);
}
