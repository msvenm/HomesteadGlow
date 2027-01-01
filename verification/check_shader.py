"""Headless Mesa OpenGL shader compile/link and independent palette pixel tests."""
import ctypes as C, pathlib, sys, os
os.environ.setdefault("EGL_PLATFORM","surfaceless")
E=C.CDLL("libEGL.so.1")
G=C.CDLL("libGL.so.1")
I=C.c_int; U=C.c_uint; P=C.c_void_p; F=C.c_float; B=C.c_ubyte
def fn(lib,name,restype,*types):
 f=getattr(lib,name);f.restype=restype;f.argtypes=types;return f
getdisp=fn(E,"eglGetDisplay",P,P); d=getdisp(None)
init=fn(E,"eglInitialize",U,P,C.POINTER(I),C.POINTER(I)); a=I();b=I();assert init(d,C.byref(a),C.byref(b))
assert fn(E,"eglBindAPI",U,U)(0x30A2)
cfg=P(); n=I()
attrs=(I*15)(0x3033,1,0x3040,8,0x3024,8,0x3023,8,0x3022,8,0x3021,8,0x3025,24,0x3038)
assert fn(E,"eglChooseConfig",U,P,C.POINTER(I),C.POINTER(P),I,C.POINTER(I))(d,attrs,C.byref(cfg),1,C.byref(n)) and n.value
sur=fn(E,"eglCreatePbufferSurface",P,P,P,C.POINTER(I))(d,cfg,(I*5)(0x3057,128,0x3056,128,0x3038))
ctx=fn(E,"eglCreateContext",P,P,P,P,C.POINTER(I))(d,cfg,None,(I*7)(0x3098,3,0x30FB,3,0x30FD,1,0x3038))
assert sur and ctx and fn(E,"eglMakeCurrent",U,P,P,P,P)(d,sur,sur,ctx)
print("GL:",fn(G,"glGetString",C.c_char_p,U)(0x1F02).decode(),fn(G,"glGetString",C.c_char_p,U)(0x1F01).decode())
root=pathlib.Path(sys.argv[1])
def shader(kind,path):
 sh=fn(G,"glCreateShader",U,U)(kind)
 src=path.read_bytes(); sp=C.c_char_p(src)
 fn(G,"glShaderSource",None,U,I,C.POINTER(C.c_char_p),C.POINTER(I))(sh,1,C.byref(sp),None)
 fn(G,"glCompileShader",None,U)(sh)
 ok=I();fn(G,"glGetShaderiv",None,U,U,C.POINTER(I))(sh,0x8B81,C.byref(ok))
 if not ok.value:
  log=C.create_string_buffer(8192);fn(G,"glGetShaderInfoLog",None,U,I,C.POINTER(I),P)(sh,len(log),None,log);raise RuntimeError(log.value)
 return sh
def program(name):
 p=fn(G,"glCreateProgram",U)()
 for kind,ext in ((0x8B31,"vsh"),(0x8B30,"fsh")):
  fn(G,"glAttachShader",None,U,U)(p,shader(kind,root/(name+"."+ext)))
 fn(G,"glLinkProgram",None,U)(p);ok=I();fn(G,"glGetProgramiv",None,U,U,C.POINTER(I))(p,0x8B82,C.byref(ok))
 if not ok.value:
  log=C.create_string_buffer(8192);fn(G,"glGetProgramInfoLog",None,U,I,C.POINTER(I),P)(p,len(log),None,log);raise RuntimeError(log.value)
 print("PASS compile/link",name);return p
p=program("homesteadglowlights")
fn(G,"glUseProgram",None,U)(p)
loc=lambda name:fn(G,"glGetUniformLocation",I,U,C.c_char_p)(p,name.encode())
iv=lambda name,v:fn(G,"glUniform1i",None,I,I)(loc(name),v)
fv=lambda name,v:fn(G,"glUniform1f",None,I,F)(loc(name),v)
ident=(F*16)(1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1)
for name in ("projectionMatrix","viewMatrix"):fn(G,"glUniformMatrix4fv",None,I,I,B,C.POINTER(F))(loc(name),1,0,ident)
fn(G,"glUniform3f",None,I,F,F,F)(loc("origin"),0,0,0)
for name,v in (("animationTime",0.),("speed",1.),("phase",0.),("brightness",1.)):fv(name,v)
iv("effect",1)
vao=U();vb=U()
fn(G,"glGenVertexArrays",None,I,C.POINTER(U))(1,C.byref(vao));fn(G,"glBindVertexArray",None,U)(vao)
fn(G,"glGenBuffers",None,I,C.POINTER(U))(1,C.byref(vb));fn(G,"glBindBuffer",None,U,U)(0x8892,vb)
N=12
verts=[]
for i in range(N):
 x=i*2./N-1;y=x+2./N
 for vx,vy in ((x,-1),(y,-1),(y,1),(x,-1),(y,1),(x,1)):verts += [vx,vy,0,i/(N-1),i*4+(i&3)]
v=(F*len(verts))(*verts)
fn(G,"glBufferData",None,U,C.c_ssize_t,P,U)(0x8892,C.sizeof(v),v,0x88E4)
for k,count,offset in ((0,3,0),(1,2,12)):
 fn(G,"glEnableVertexAttribArray",None,U)(k)
 fn(G,"glVertexAttribPointer",None,U,I,U,B,I,P)(k,count,0x1406,0,20,P(offset))
fn(G,"glViewport",None,I,I,I,I)(0,0,N,1)
palette=((1,.24,.14),(1,.78,.31),(.31,1,.55),(.58,.8,1),(1,.89,.65),(.90,.96,1),(.78,.35,1),(1,.44,.12),(.22,1,.92))
def setpal(m):
 selection=[i for i in range(9) if (m or 15)&(1<<i)]
 packed=sum(selection[i]<<(4*i) for i in range(min(8,len(selection))))
 iv("paletteLow",packed);iv("paletteHigh",selection[8] if len(selection)>8 else 0);iv("paletteCount",len(selection))
 return selection
def draw(effect=1,t=0.,reverse=0):
 iv("effect",effect);fv("animationTime",t);iv("reverseDirection",reverse)
 fn(G,"glClearColor",None,F,F,F,F)(0,0,0,0)
 fn(G,"glClear",None,U)(0x4000)
 fn(G,"glDrawArrays",None,U,I,I)(4,0,N*6)
 pixels=(B*(N*4))();fn(G,"glReadPixels",None,I,I,I,I,U,U,P)(0,0,N,1,0x1908,0x1401,pixels)
 return [tuple(pixels[4*i:4*i+4]) for i in range(N)]
for m in range(512):
 selection=setpal(m);pixels=draw()
 for i,pix in enumerate(pixels):
  index=i&3 if len(selection)<=4 else i
  expected=palette[selection[index%len(selection)]]
  assert all(abs(pix[j]-round(expected[j]*255))<=1 for j in range(3)),(m,i,pix,expected)
  assert pix[3]==255
print("PASS",512*N,"shader palette pixels: all 512 masks across twelve bulbs")
# Distance fade affects only mod fragment alpha.
setpal(15);fv("distanceFade",.5);pixels=draw();assert all(abs(px[3]-128)<=1 for px in pixels),pixels
fv("distanceFade",0.);assert all(px[3]==0 for px in draw())
fv("distanceFade",1.);print("PASS distance fade pixel alpha")
# A low individual range clips the outer pixels of a single multi-bulb mesh.
fv("visibilityRange",1.1);fv("fadeWidth",0.);pixels=draw()
assert any(px[3]==0 for px in pixels) and any(px[3]>0 for px in pixels),pixels
fv("fadeWidth",.5);faded=draw();assert any(0<px[3]<255 for px in faded),faded
fv("visibilityRange",0.);fv("fadeWidth",0.);print("PASS individual distance clipping and gradual fade within a single mesh")

setpal(1)
for effect in (2,4,6,8,10):
 for t in (0.,.11,.29,.61,.89):
  normal=draw(effect,t,0);back=draw(effect,t,1)
  assert all(all(abs(a-b)<=2 for a,b in zip(p,q)) for p,q in zip(normal,reversed(back))), (effect,t,normal,back)
print("PASS 5 directional effects reverse their spatial animation")
assert all(p==(0,0,0,0) for p in draw(0,0))
for effect in range(2,15):
 setpal(511)
 samples=[draw(effect,t) for t in (0.,.12,.31,.7,1.3,2.1,3.8,5.1)]
 assert len(set(tuple(s) for s in samples))>1,("effect does not animate",effect)
setpal((1<<0)|(1<<3))
red=draw(12,0)[0];blue=draw(12,2)[0]
assert red[:3]!=blue[:3]
print("PASS every animated effect changes across sampled time; off discards; color fade rotates selected colors")
setpal(1)
fv("trailLength",0.);fv("trailStrength",1.);base=draw(4,.55)
fv("trailLength",.5);trail=draw(4,.55)
assert any(q[3]>p[3] for p,q in zip(base,trail)),(base,trail)
assert any(q[3]==p[3] for p,q in zip(base,trail))
reverse=draw(4,.55,1)
assert all(all(abs(a-b)<=2 for a,b in zip(p,q)) for p,q in zip(trail,reversed(reverse)))
fv("trailStrength",0.);assert draw(4,.55)==base
print("PASS adjustable trail raises only selected alpha, reverses direction, and zero strength exactly restores original effect")
# Representative vertices carry the reserved negative cable UV. Confirm the
# cable shader is independent of all bulb effects and can be disabled or
# displayed with the bulbs switched off.
for i in range(4,len(verts),5):verts[i]=-1.
wire=(F*len(verts))(*verts)
fn(G,"glBufferData",None,U,C.c_ssize_t,P,U)(0x8892,C.sizeof(wire),wire,0x88E4)
fn(G,"glUniform3f",None,I,F,F,F)(loc("cableColor"),.13,.105,.07)
iv("cableVisible",1)
wire_on=draw(4,.55);wire_off=draw(0,.55)
assert wire_on==wire_off
assert all(abs(p[0]-round(.13*255))<=1 and abs(p[1]-round(.105*255))<=1 and abs(p[2]-round(.07*255))<=1 and abs(p[3]-round(.85*255))<=1 for p in wire_on)
fn(G,"glUniform3f",None,I,F,F,F)(loc("cableColor"),.10,.19,.095)
assert draw(0,0)!=wire_off
fv("cableRange",1.1);limited=draw(0,0);assert any(px[3]==0 for px in limited) and any(px[3]>0 for px in limited)
fv("cableRange",-1.);iv("cableVisible",0)
assert all(p==(0,0,0,0) for p in draw(1,0))
print("PASS cable color, legacy brown, independent cable visibility when bulbs are off, no pixels with cables disabled")

# Shaft pass: real GPU sprite vertices use packed corner + original bulb ID.
# Test normal rendering unaffected, optional local rays follow exactly the
# animated alpha/color, have finite bounds and respect foreground depth.
V=96
fn(G,"glViewport",None,I,I,I,I)(0,0,V,V)
rays=[]
for c in (0,1,2,0,2,3):rays.extend((0,0,.8,0.,c*1024+0))
buf=(F*len(rays))(*rays)
fn(G,"glBufferData",None,U,C.c_ssize_t,P,U)(0x8892,C.sizeof(buf),buf,0x88E4)
iv("shaftPass",1);fv("shaftRadius",.65);fv("shaftStrength",1.);setpal(1)
def render_rays(mode=1,t=0.,strength=1.,radius=.65,depth=1.):
 iv("effect",mode);fv("animationTime",t);fv("shaftStrength",strength);fv("shaftRadius",radius)
 fn(G,"glClearColor",None,F,F,F,F)(0,0,0,0)
 fn(G,"glEnable",None,U)(0x0B71)
 fn(G,"glClearDepth",None,C.c_double)(depth)
 fn(G,"glClear",None,U)(0x4000|0x0100)
 fn(G,"glDepthMask",None,B)(0)
 fn(G,"glDrawArrays",None,U,I,I)(4,0,6)
 pixels=(B*(V*V*4))();fn(G,"glReadPixels",None,I,I,I,I,U,U,P)(0,0,V,V,0x1908,0x1401,pixels)
 fn(G,"glDepthMask",None,B)(1)
 return [tuple(pixels[4*i:4*i+4]) for i in range(V*V)]
on=render_rays()
assert max(p[3] for p in on)>20 and max(p[3] for p in on)<150
assert all(p==(0,0,0,0) for i,p in enumerate(on) if ((i%V+.5-V/2)**2+(i//V+.5-V/2)**2)**.5>V*.65/2+1)
assert all(p[:3]==(255,61,36) for p in on if p[3]>0)
assert not any(p[3] for p in render_rays(strength=0.))
assert not any(p[3] for p in render_rays(mode=0))
assert not any(p[3] for p in render_rays(depth=.25))
assert sum(p[3]>0 for p in render_rays(radius=.25))<sum(p[3]>0 for p in on)
assert sum(p[3] for p in render_rays(strength=.5))<sum(p[3] for p in on)
assert sum(p[3] for p in render_rays(mode=2,t=.5))<sum(p[3] for p in render_rays(mode=2,t=0.))
setpal(9)
assert render_rays(mode=12,t=0.)!=render_rays(mode=12,t=2.)
# Simulate a 30-block-deep bulb while retaining the same camera projection.
distant_view=(F*16)(*ident);distant_view[14]=-30
fn(G,"glUniformMatrix4fv",None,I,I,B,C.POINTER(F))(loc("viewMatrix"),1,0,distant_view)
fn(G,"glUniform3f",None,I,F,F,F)(loc("origin"),0,0,30)
fv("shaftDistance",24.);assert not any(px[3] for px in render_rays())
fv("shaftDistance",64.);assert any(px[3] for px in render_rays())
fv("shaftDistance",24.);fn(G,"glUniformMatrix4fv",None,I,I,B,C.POINTER(F))(loc("viewMatrix"),1,0,ident)
fn(G,"glUniform3f",None,I,F,F,F)(loc("origin"),0,0,0)
print("PASS adjustable shaft distance changes actual far shaft visibility")
print("PASS optional localized shaft shader: alpha/color animation, off/zero invisible, adjustable size/strength, finite radius, opaque foreground depth occlusion")

# Test the genuine native god-ray output in a two-target primary framebuffer.
# This uses OpenGL's normal alpha blending, exactly the relevant RGB/mask
# contract: target 0 is the scene; target 1 green is the game god-ray mask.
fbo=U();fn(G,"glGenFramebuffers",None,I,C.POINTER(U))(1,C.byref(fbo))
fn(G,"glBindFramebuffer",None,U,U)(0x8D40,fbo)
textures=(U*2)();fn(G,"glGenTextures",None,I,C.POINTER(U))(2,textures)
for i,tex in enumerate(textures):
 fn(G,"glBindTexture",None,U,U)(0x0DE1,tex)
 fn(G,"glTexImage2D",None,U,I,I,I,I,I,U,U,P)(0x0DE1,0,0x8058,V,V,0,0x1908,0x1401,None)
 for prm,value in [(0x2801,0x2601),(0x2800,0x2601),(0x2802,0x812F),(0x2803,0x812F)]:
  fn(G,"glTexParameteri",None,U,U,I)(0x0DE1,prm,value)
 fn(G,"glFramebufferTexture2D",None,U,U,U,U,I)(0x8D40,0x8CE0+i,0x0DE1,tex,0)
buffers=(U*2)(0x8CE0,0x8CE1);fn(G,"glDrawBuffers",None,I,C.POINTER(U))(2,buffers)
assert fn(G,"glCheckFramebufferStatus",U,U)(0x8D40)==0x8CD5
fn(G,"glDisable",None,U)(0x0B71)
fn(G,"glEnable",None,U)(0x0BE2)
fn(G,"glBlendFunc",None,U,U)(0x0302,0x0303)
def fill_vertices(data):
 v=(F*len(data))(*data);fn(G,"glBufferData",None,U,C.c_ssize_t,P,U)(0x8892,C.sizeof(v),v,0x88E4)
def target_pixels(attachment):
 fn(G,"glReadBuffer",None,U)(0x8CE0+attachment)
 pixels=(B*(V*V*4))();fn(G,"glReadPixels",None,I,I,I,I,U,U,P)(0,0,V,V,0x1908,0x1401,pixels)
 return [tuple(pixels[4*i:4*i+4]) for i in range(V*V)]
quad=[]
for x,y in ((-.055,-.055),(.055,-.055),(.055,.055),(-.055,-.055),(.055,.055),(-.055,.055)):quad.extend((x,y,.8,0.,0.))
def primary(godray,mode=1,brightness=1.,seed=(0.,0.,0.,0.),kind="bulb"):
 fn(G,"glBindFramebuffer",None,U,U)(0x8D40,fbo)
 fn(G,"glEnable",None,U)(0x0BE2)
 fn(G,"glClearBufferfv",None,U,I,C.POINTER(F))(0x1800,0,(F*4)(.02,.02,.02,1.))
 fn(G,"glClearBufferfv",None,U,I,C.POINTER(F))(0x1800,1,(F*4)(*seed))
 iv("shaftPass",int(kind=="radial"));iv("cableVisible",1);fv("shaftStrength",.9);fv("shaftRadius",.65)
 fv("nativeGodray",godray);iv("effect",mode);fv("brightness",brightness);fv("animationTime",0.)
 if kind=="radial":fill_vertices(rays)
 elif kind=="cable":fill_vertices([(-1. if i%5==4 else v) for i,v in enumerate(quad)])
 elif isinstance(kind,int):fill_vertices([(float(kind) if i%5==4 else v) for i,v in enumerate(quad)])
 else:fill_vertices(quad)
 fn(G,"glDrawArrays",None,U,I,I)(4,0,6)
 return target_pixels(0),target_pixels(1)
setpal(2)
offc,offg=primary(0.)
midc,midg=primary(.5)
onc,ong=primary(1.)
center=V//2*V+V//2
assert offc==midc==onc,"Native strength changed visible bulb colors"
assert offg[center][1]==0 and 126<=midg[center][1]<=129 and ong[center][1]==255
fv("nativeRayRange",.5);limitedc,limitedg=primary(1.)
assert limitedc==onc and limitedg[center][1]==0,"Native ray distance affected bulbs or leaked mask"
fv("nativeRayRange",2.);assert primary(1.)== (onc,ong)
fv("nativeRayRange",-1.);print("PASS native ray cutoff preserves bulb color")
assert all(g[1]==0 for i,g in enumerate(ong) if abs(i%V-V/2)>4 or abs(i//V-V/2)>4)
seed=(.2,.3,.4,.7)
_,masked=primary(0.,seed=seed);assert masked[0]==tuple(round(v*255) for v in seed) or all(abs(a-round(v*255))<=1 for a,v in zip(masked[0],seed))
assert masked[center][1]==0
_,dim=primary(1.,brightness=.25);assert 62<=dim[center][1]<=66
_,disabled=primary(1.,mode=0);assert not any(g[1] for g in disabled)
_,cabled=primary(1.,kind="cable");assert not any(g[1] for g in cabled)
_,radial=primary(1.,kind="radial",seed=seed);assert all(all(abs(a-round(v*255))<=1 for a,v in zip(g,seed)) for g in radial)
print("PASS native green glow mask: 0/50/100%, unaffected scene color, preserved non-bulb background, dimming, off, cables and radial sprite isolation")

# Every temporary bulb, cable and endpoint marker must preserve the native
# game's mask exactly even when the real-bulb strength is 100%.
iv("placementPreview",1)
fv("previewOpacity",.6)
colors_preview=[]
for kind in (0,-1,-2,-3,-4,-5,-6):
 c,g=primary(1.,mode=0,seed=seed,kind=kind)
 assert c[center]!=c[0],("Invisible preview",kind)
 assert all(all(abs(a-round(v*255))<=1 for a,v in zip(pixel,seed)) for pixel in g),("Preview alters native mask",kind)
 colors_preview.append(c[center])
assert len(set(colors_preview))==7
fv("previewOpacity",.2); dim_preview,dim_mask=primary(1.,mode=0,seed=seed,kind=0)
fv("previewOpacity",1.); bright_preview,bright_mask=primary(1.,mode=0,seed=seed,kind=0)
assert bright_preview[center]!=dim_preview[center] and bright_mask==dim_mask
print("PASS preview opacity changes visible ghost only, preserving the existing glow mask")
iv("placementPreview",0)
assert primary(1.)==(onc,ong),"Normal drawing changed after preview"
print("PASS seven visible placement ghost types, unchanged existing native light mask, normal shader restored")

# Optional integration with the installed game's ORIGINAL god-ray program:
# not a copied or recreated postprocessing shader. Verify a bright mask emits
# a long view-dependent ray outside the tiny bulb, and disabling its mask
# removes that contribution.
if len(sys.argv)>2:
 def make_mask(strength):
  primary(strength)
  fn(G,"glBindFramebuffer",None,U,U)(0x8D40,0)
  fn(G,"glDisable",None,U)(0x0BE2)
 # Save the HomesteadGlow program then compile native postprocess from the
 # local game installation. Shader source stays in the installation.
 glowProgram=p
 oldroot=root;root=pathlib.Path(sys.argv[2]);native=program("godrays");root=oldroot
 def native_ray(strength,sun_x):
  global p
  p=glowProgram;fn(G,"glUseProgram",None,U)(p);make_mask(strength)
  p=native;fn(G,"glUseProgram",None,U)(p)
  for i,name in enumerate(("inputTexture","glowParts")):
   fn(G,"glActiveTexture",None,U)(0x84C0+i);fn(G,"glBindTexture",None,U,U)(0x0DE1,textures[i]);iv(name,i)
  for name,vals in (("sunPosScreenIn",(sun_x,.4,0.)),("sunPos3dIn",(0.,0.,1.)),("playerViewVector",(0.,0.,1.))):
   fn(G,"glUniform3f",None,I,F,F,F)(loc(name),*vals)
  iv("dusk",1);fv("iGlobalTimeIn",0.)
  fn(G,"glClearColor",None,F,F,F,F)(0,0,0,1);fn(G,"glClear",None,U)(0x4000)
  fn(G,"glDrawArrays",None,U,I,I)(4,0,3)
  pixels=(B*(V*V*4))();fn(G,"glReadPixels",None,I,I,I,I,U,U,P)(0,0,V,V,0x1908,0x1401,pixels)
  return [tuple(pixels[4*i:4*i+4]) for i in range(V*V)]
none=native_ray(0.,.9)
r=native_ray(1.,.9);l=native_ray(1.,-.9)
assert not any(max(p[:3])>1 for p in none),"Disabled bulb leaked native beam"
far=lambda arr:sum(1 for i,pix in enumerate(arr) if abs(i%V-V/2)>8 and max(pix[:3])>2)
assert far(r)>5 and far(l)>5 and r!=l,(far(r),far(l))
print("PASS actual installed Vintage Story god-ray shader: long native streak outside bulb, changes with sun/view direction, zero emitted mask removes bulb's streak")
