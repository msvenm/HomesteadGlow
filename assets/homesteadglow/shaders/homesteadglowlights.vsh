#version 330 core
layout(location=0) in vec3 vertexPosition;
layout(location=1) in vec2 uv;
uniform mat4 projectionMatrix;
uniform mat4 viewMatrix;
uniform vec3 origin;
uniform int shaftPass;
uniform float shaftRadius;
uniform float shaftDistance = 24.0;
out float cameraDistance;
flat out vec2 bulb;
out vec2 shaftUV;
flat out float shaftFade;
void main(){
 bulb=uv; shaftUV=vec2(0.); shaftFade=0.;
 cameraDistance=length(vertexPosition+origin);
 if(shaftPass==0){gl_Position=projectionMatrix*viewMatrix*vec4(vertexPosition+origin,1.0);return;}
 // Each vertex shares the exact bulb centre. Pack corner separately from its
 // original phase/slot so the glow uses exactly the same animation.
 int packedId=int(uv.y+.5);
 int corner=packedId/1024;
 bulb.y=float(packedId%1024);
 shaftUV=vec2((corner==1||corner==2)?1.:-1.,corner>=2?1.:-1.);
 vec4 view=viewMatrix*vec4(vertexPosition+origin,1.);
 float distance=cameraDistance;
 shaftFade=(1.-smoothstep(max(.001,shaftDistance*.5),max(.002,shaftDistance),distance))*smoothstep(.20,.65,distance);
 view.xy+=shaftUV*shaftRadius;
 gl_Position=projectionMatrix*view;
}
