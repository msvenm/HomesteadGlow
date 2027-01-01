import json
from pathlib import Path
from PIL import ImageFont
root=Path(__file__).resolve().parents[1]
src=(root/'HomesteadGlow/TechnicalPage.cs').read_text()
import re
import os
font=ImageFont.truetype(os.environ.get('HG_TEST_FONT', '/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf'),16)
for lang in ['en','de']:
 d=json.loads((root/'assets/homesteadglow/lang'/f'{lang}.json').read_text())
 for k in re.findall(r'Slider\("([^"]+)"',src):
  assert font.getlength(d['tech-'+k])<=161,(lang,k,d['tech-'+k],font.getlength(d['tech-'+k]))
 for k in ('lod','fade'):
  assert font.getlength(d['tech-'+k])<=314
 for k in ('reset','auto'):
  assert font.getlength(d['tech-'+k])<=145
 assert font.getlength(d['gui-bulb-variation'])<=128
 assert font.getlength(d['gui-mixed-bulbs'])<=314
 for shape in ('classic','round','oval','candle'):
  assert font.getlength(d['gui-mix-'+shape])<=70,(lang,shape)
 words=d['gui-mix-hint'].split();lines_mix=1;line_mix=''
 for word in words:
  n=(line_mix+' '+word).strip()
  if font.getlength(n)>324:lines_mix+=1;line_mix=word
  else:line_mix=n
 assert lines_mix*21<=65,(lang,lines_mix)
 hint=d['tech-hint'];lines=1;text=''
 for word in hint.split():
  n=(text+' '+word).strip()
  if font.getlength(n)>324:lines+=1;text=word
  else:text=n
 assert lines*21<=65,(lang,lines,hint)
 tabs=['tab-placement','tab-appearance','tab-effects','tab-presets','tab-technical']
 assert sum(font.getlength(d['gui-'+k])+24 for k in tabs)<718
 assert 'TechnicalPage.Compose' in (root/'HomesteadGlow/TreeDialog.cs').read_text()
 assert 'TechnicalPage.Compose' in (root/'HomesteadGlow/SettingsDialog.cs').read_text()
assert 'Left+i*84,382,80' in (root/'HomesteadGlow/TreeDialog.cs').read_text()
assert 'Left,416' in (root/'HomesteadGlow/TreeDialog.cs').read_text()
assert 'Fixed(Left,449,340,25)' in (root/'HomesteadGlow/TreeDialog.cs').read_text()
print('PASS technical labels, tab width, hint and mixed bulb rows in both locales; shared editor and settings page.')

assert 'Slider("decorations",right,a,4,Wire.MaxNearbyRecords,4' in src
client=(root/'HomesteadGlow/HomesteadGlowClient.cs').read_text()
server=(root/'HomesteadGlow/HomesteadGlowServer.cs').read_text()
renderer=(root/'HomesteadGlow/TreeRenderer.cs').read_text()
assert 'previousNearbyLimit!=nearbyLimit' in client and 'w.Write((ushort)nearbyLimit)' in client
assert 'nearbyLimits[player.PlayerUID]=limit' in server and 'Wire.NearbySnapshot(valid,limit)' in server
assert 'Wire.ReadNearbySnapshot(r)' in client and '4,Wire.MaxNearbyRecords' in renderer
assert 'if(c.Record.Revision==r.Revision)continue;' in renderer and 'UnindexHosts(old.Record)' in renderer
print('PASS 512 decoration slider, live sync request, clamped per-player snapshot and incremental host index wiring.')
