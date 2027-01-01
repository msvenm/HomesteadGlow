"""Static editor field/localization coverage; this is not an interactive GUI test."""
import json,re,pathlib
root=pathlib.Path(__file__).resolve().parents[1]
s=(root/'HomesteadGlow/TreeDialog.cs').read_text()
groups={
    'placement':['Count','Zones','Seed','DropLength','Spacing'],
    'appearance':['Colors','Size','Shape','Orientation','MixedBulbs','BulbSizeVariation','BulbShapeMask','Cable','CableWidth','CableColor','CableWhenOff','CableSag'],
    'effects':['Mode','Reverse','Axis','Speed','Brightness','Schedule','TrailLength','TrailStrength','ShaftStrength','ShaftLength','GodrayStrength'],
    'presets/groups':['Sync','Group','ApplyGroup','SavePreset','TryPreset','Copy','Paste'],
}
for name,keys in groups.items():
    for key in keys:assert re.search(r'\b'+key+r'\b',s),(name,key)
for lang in ['en','de']:
    data=json.loads((root/'assets/homesteadglow/lang'/f'{lang}.json').read_text())
    for prefix,pattern in [('gui-',r'\bL\("([^"]+)"\)'),('cable-',r'\bC\("([^"]+)"\)'),('shaft-',r'\bS\("([^"]+)"\)')]:
        for key in re.findall(pattern,s):assert prefix+key in data,(lang,prefix+key)
    for k in ('tab-placement','tab-appearance','tab-effects','tab-presets','tab-technical','tab-native-godrays','tab-radial-rays'):
        assert 'gui-'+k in data
assert 'EnqueueMainThreadTask' in s and 'SessionToken=>token' in s
assert 'if(old!=null&&old!=SingleComposer)old.Dispose()' in s
print('PASS tab page field coverage, literal localization keys EN/DE, deferred tab switch, same token and disposal of previous composer.')
