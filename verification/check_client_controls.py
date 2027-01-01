"""Static client controls, localized settings layout, and preliminary budget checks."""
import json,re,pathlib
from PIL import ImageFont
root=pathlib.Path(__file__).resolve().parents[1]
client=(root/'HomesteadGlow/HomesteadGlowClient.cs').read_text()
dialog=(root/'HomesteadGlow/SettingsDialog.cs').read_text()
locator=(root/'HomesteadGlow/LocatorDialog.cs').read_text()
assert 'RegisterHotKey(LocatorHotkey' in client
assert 'TryEditAimed(null)' in client and 'return Begin(Request.Locate)' in client
assert 'if(!hasLight)return;' in client and 'config.MouseEditing&&TryEditAimed(null)' in client
assert 'native.SetKeyMapping(EditingHotkey,own.CurrentMapping)' in client and 'native.Save(false)' in client
assert 'm.KeyCode==mapping.KeyCode' in client and 'm.Ctrl==mapping.Ctrl' in client
assert 'samplePending&&now-sampleChangedAt>=120' in client
assert 'SurfacePlacement.Sample(acc,placementProfiles,host,face,item.Code,config.PreviewQuality)' in client
assert 'if(!config.PlacementPreviews' in client and 'if(choices.Length>0)c.AddSmallButton(L("edit")' in locator
assert 'L("settings")' in locator and 'client.OpenSettings' in (root/'HomesteadGlow/TreeDialog.cs').read_text()
assert 'e.Handled=true' in dialog and 'if(e.AltPressed)' in dialog and 'key==GlKeys.Escape' in dialog
import os
font=ImageFont.truetype(os.environ.get('HG_TEST_FONT', '/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf'),16)
def line_count(text,width):
 lines=1;line=''
 for w in text.split():
  n=(line+' '+w).strip()
  if font.getlength(n)>width:lines+=1;line=w
  else:line=n
 return lines
for lang in ['en','de']:
 d=json.loads((root/'assets/homesteadglow/lang'/f'{lang}.json').read_text())
 for k in re.findall(r'(?<![.])\bL\("([^"]+)"\)',dialog):assert 'settings-'+k in d,(lang,k)
 for k in ('mouse-edit','previews','markers'):assert font.getlength(d['settings-'+k])<425
 for k in ('binding','opacity','quality'):assert font.getlength(d['settings-'+k])<205
 assert line_count(d['settings-rebind-hint'],440)<=2
 for k in ('press-key','no-alt','binding-saved','rebind-failed','save-pending'):assert line_count(d['settings-'+k],440)<=2
print('PASS native registered control + direct-aim/fallback, same native binding persistence, exact conflict/capture guards, global settings from both dialogs, stable-target preview budget, EN/DE settings layout.')
