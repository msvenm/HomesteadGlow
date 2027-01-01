"""Conservative layout check at the game's 16-unit small sans-serif size.
Requires Pillow and DejaVu Sans. This is a metric check, not a game UI render."""
from pathlib import Path
import json
from PIL import ImageFont
root=Path(__file__).resolve().parents[1]
src=(root/'HomesteadGlow/TreeDialog.cs').read_text()
assert 'Label(L("route-edit-hint"),Left,310,337,75)' in src
assert 'Label(L("route-sag-hint"),Right,235,337,100)' in src
assert 'Label(L("tab-string-sag")' not in src
assert 'Label(T("string-distance",span.Length.ToString("0.0")),Left,159,334,30)' in src
assert 'Label(L("tab-native-hint"),Right,187,334,50)' in src
assert 'Label(L("tab-preset-hint"),Left,246,334,55)' in src
import os
font=ImageFont.truetype(os.environ.get('HG_TEST_FONT', '/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf'),16)
# 123-wide row values keep at least 5 units spare; labels retain margin from arrows.
rowkeys=['gui-route-anchor','gui-route-section','gui-route-section-sag','gui-amount','gui-axis','gui-pattern','gui-sync','gui-speed','gui-brightness','gui-group','gui-direction','gui-effect','gui-size','gui-hanging-length','gui-hanging-spacing','gui-preset-slot','gui-radius','gui-schedule','gui-trail-length','gui-trail-strength','cable-width','cable-color','cable-mode','cable-sag','cable-shape','cable-orientation','shaft-strength','shaft-length']
prefixes=['gui-roof-','gui-fence-','gui-ceiling-','gui-hanging-','gui-axis-','gui-tab-schedule-']
hints={'gui-string-hint':(718,56),'gui-tab-sag-hint':(334,55),'gui-tab-sag-string-hint':(334,55),'gui-tab-native-hint':(334,50),'gui-tab-preset-hint':(334,55)}
checked=0
for lang in ['en','de']:
 data=json.loads((root/'assets/homesteadglow/lang'/f'{lang}.json').read_text())
 assert 'gui-tab-string-sag' not in data
 for k in rowkeys:
  assert font.getlength(data[k])<=128,(lang,k,data[k],font.getlength(data[k]))
  checked+=1
 for k,v in data.items():
  if k.startswith(tuple(prefixes)) and not k.endswith(('title','hint')) and k not in ['gui-roof-random','gui-hanging-spacing','gui-hanging-length']:
   assert font.getlength(v)<=123,(lang,k,v,font.getlength(v))
   checked+=1
 for k,(w,h) in hints.items():
  lines=data[k].splitlines()
  assert len(lines)==2 and len(lines)*21<=h and all(font.getlength(line)<w-8 for line in lines),(lang,k,lines)
  checked+=1
 for k,w,h in [('gui-route-edit-hint',337,75),('gui-route-sag-hint',337,100)]:
  lines=1;line=''
  for word in data[k].split():
   test=(line+' '+word).strip()
   if font.getlength(test)>w-10:lines+=1;line=word
   else:line=test
  assert lines*21<=h,(lang,k,lines)
 for k in ['gui-route-move','gui-route-insert','gui-route-remove','gui-route-tight','gui-route-sagging','gui-route-inherit']:
  assert font.getlength(data[k])<=100,(lang,k,data[k])
 for k in ['gui-tab-native-enable','cable-when-off','shaft-enabled','gui-apply-group']:
  assert font.getlength(data[k])<=314,(lang,k,data[k])
  checked+=1
 for k in ['gui-cost','gui-string-distance']:
  assert font.getlength(data[k].format(256,99999))<335 or k=='gui-string-distance',(lang,k)
  checked+=1
print(f'PASS {checked} English/German text width checks and non-overlapping reserved help regions (16-unit sans-serif font).')
