"""Static package and compatibility checks. Does not launch Unity."""
from pathlib import Path
import os, re, subprocess, sys, tempfile
root=Path(__file__).parent.resolve()
common=Path(os.environ.get("STEAM_COMMON",Path.home()/".local/share/Steam/steamapps/common"))/"White Knuckle"
build=(root/'build.sh').read_text()
sources=[p.name for p in root.glob('*.cs')]
for file in sources:
    assert build.count(file)>=2,file
    text=(root/file).read_text()
    assert text.count('{')==text.count('}') and text.count('(')==text.count(')'),file
    assert not re.search(r'breakmode|injector|lyrics',text,re.I),file
def options(folder):
    text=(folder/'Atmosphere.cs').read_text()
    return re.sub(r'\s','',text.split('new ConfigEntryBase[]{')[1].split('};')[0]).split(',')
current=options(root)
assert len(current)==45 and current[29]=='regional'
assert current[30:]==['rain','rainAmount','rainSpeed','rainLength','rainTint','rainWind',
    'wrist','wristTint','wristSize','wristOffset','wristSpin','wristGlow','wristPower','wristPulse','wristHalo']
for p in (root/'backup').glob('*'):
    if not (p/'Atmosphere.cs').is_file(): continue
    old=options(p)
    if old==current:
        continue
    if len(old) in (37,39): old=old[:30]
    if len(old) in (42,45): old=old[:30]+old[39:42]
    if len(old) in (36,40) and not p.name.startswith("0.8."): old=old[:33]
    kept=old[:17]+old[21:33]+old[39:40]
    assert kept==current[:len(kept)],p
menu=(root/'Menu.cs').read_text()
order=list(map(int,re.search(r'int\[\] layout=\{([\d,]+)\}',menu)[1].split(',')))
assert sorted(order)==list(range(12)) and order[:3]==[0,1,7]
assert 'case 7:' in menu and 'rainAmount.Value=Bar' in menu
assert 'Config.Bind("Rain","Enabled",true' in (root/'Rain.cs').read_text()
cuffs=(root/'Bracelets.cs').read_text()
assert 'DrawPentagram(sigil,' in cuffs and 'RunePoint(a+144' in cuffs
assert 'Clasp(' not in cuffs and 'CuffHalf(' not in cuffs
assert 'sigil.lines[j%2].mesh' in cuffs and 'PlaceSigils(cam)' in (root/'WorldCustomizer.cs').read_text()
assert all('case ' +str(i)+':' in menu for i in range(12))
presets=(root/'Presets.cs').read_text()
assert all('"WK%d:"'%i in presets for i in (1,2,3,4,5,6,7,8,9,10))
assert 'wk2?40:52' in presets and 'kept[29]=values[39]' in presets
assert 'new int[12]' in menu and 'new ConfigEntry<KeyCode>[12]' in menu
for file in sources:
    assert not re.search(r'PostProcessLayer|PostProcessVolume|CL_Handhold|Item_Object|fieldOfView|ShiftVisual|TickMarks', (root/file).read_text()),file
assert "wk4?45:wk5?54:wk6?60:wk8?63:wk9?78:options.Length" in presets
assert "options[first+i*3+j]=placement[i,j]" in (root/"Atmosphere.cs").read_text()
assert all("placement[target,"+str(i)+"]" in menu for i in range(6))
panel=(root/'WorldCustomizer.cs').read_text()
width,height=map(int,re.search(r'Rect panel = new Rect\(0,0,(\d+),(\d+)\)',panel).groups())
assert (width,height)==(804,450)
assert '18+260*column,62+6*(1-enter),248,326' in menu
for i in range(3):
    left=18+260*i
    assert left+248<=width-18 and 62+6+326<=403
cards=menu.split("switch(id)",1)[1].split("GUI.EndGroup()",1)[0]
xyz=cards.split("case 3:",1)[1].split("case 4:",1)[0]
assert order[3]==3 and '"Позиция XYZ"' in menu and "positionPage" not in menu
assert xyz.count(".Value=Bar(")==6 and all('"'+letter+' · ' in xyz for letter in "XYZ")
assert "options[first+9+i*2+j]=placement[i,j+3]" in (root/"Atmosphere.cs").read_text()
assert "cam.transform.forward-cam.transform.up" in cuffs and "Quaternion.AngleAxis(pitch,cam.transform.right)" in cuffs
assert 'carouselSpeed' not in menu+cuffs and 'carouselAngle' not in cuffs
assert 'options[first+15+i]=placement[i,5]' in (root/'Atmosphere.cs').read_text()
assert 'float yaw=placement[0,5].Value+placement[i+1,5].Value;' in cuffs
assert 'System.Array.Resize(ref values,60)' in presets
assert 'Quaternion.AngleAxis(sigils[index].yaw,Vector3.up)' in cuffs
assert "modal=4" in xyz and "else if(modal==4)" in menu
variants=[]
for section in re.split(r'case \d+:',cards)[1:]:
    variants.extend(section.split("else") if "if(particleDetails)" in section else [section])
for card in variants:
    rects=[]
    for control,y in re.findall(r'\b(Bar|Switch|Swatch)\((\d+),',card):
        y=int(y)
        rects.append((y,y+dict(Bar=34 if card==xyz else 41,Switch=29,Swatch=32)[control]))
    if card==xyz: assert rects[0][0]>=81 and rects[-1][1]<=290
    assert all(46<=a<b<=326 for a,b in rects)
    assert all(a[1]<=b[0] for a,b in zip(rects,rects[1:]))
for w,h in [(800,450),(1024,576),(1280,720),(1366,768),(1920,1080),(2560,1440),(3840,2160)]:
    scale=min(max(1,min(1.25,h/1080)),w/(width+24),h/(height+24))
    assert 464<=width and 416<=height and width*scale<w and height*scale<h
print("Compact layout checks passed at 7 resolutions.")
with tempfile.TemporaryDirectory() as tmp:
    path=Path(tmp)/'config'
    script=build.split("<<'PYCFG'\n")[1].split('\nPYCFG')[0]
    for accent,expected in [(b'9170FFFF',b'6EE0C2FF'),(b'111122FF',b'111122FF')]:
        path.write_bytes(b'[Menu]\r\n# Default value: 9170FFFF\r\nAccent = '+accent+b'\r\n[Injector]\r\nEnabled = true\r\n[Effects]\r\nEnabled = true\r\n[View]\r\nFOV = 100\r\n[Holds]\r\nEnabled = true\r\n[Items]\r\nEnabled = true\r\n[Keys]\r\nModule3 = J\r\nModule5 = U\r\nModule11 = K\r\nRain = K\r\n[Presets]\r\nSlot1 = demo\r\n')
        for _ in range(2): subprocess.run([sys.executable,'-c',script,str(path)],check=True)
        assert b'Accent = '+expected in path.read_bytes() and b'Injector' not in path.read_bytes() and b'Slot1 = demo' in path.read_bytes()
        assert b'Module5 = U' in path.read_bytes() and b'Rain = K' in path.read_bytes()
        for token in (b'[Effects]',b'[View]',b'[Holds]',b'[Items]',b'Module3 =',b'Module11 ='):
            assert token not in path.read_bytes()
libs=re.search(r'for lib in (.*); do',build)[1].split()
d=b''.join((common/'White Knuckle_Data/Managed'/(x+'.dll')).read_bytes() for x in libs)
for symbol in 'GetGripStrengthPercent currentRegion regionName isPaused pauseMenu localPlayer handModel hands inventoryCam overlayCam set_forceRenderingOff SetNextControlName TextClipping get_center set_center GetNameOfFocusedControl IsChildOf TransformDirection LoadFromFile LoadAsset Unload'.split():
    assert symbol.encode()+b'\0' in d,symbol
print('Static checks passed: source list, module layout, preset fields, config migration, assembly symbols.')
# Camera and hand APIs in the installed game and its Harmony runtime.
for sym in ['CameraFX','handSprite','handForegroundSprite','WorldToViewportPoint','ViewportToWorldPoint','GetGlobalVector','SetGlobalVector']:
    assert sym.encode()+b'\0' in d,sym
harmony=(common/'BepInEx/core/0Harmony.xml').read_text()
assert 'Harmony.Patch(System.Reflection.MethodBase'+',HarmonyLib.HarmonyMethod'*5+')' in harmony
assert 'HarmonyMethod.#ctor(System.Reflection.MethodInfo)' in harmony
assert 'Harmony.UnpatchSelf' in harmony
print("Camera and Harmony API checks passed.")

for symbol in 'get_lengthScale set_lengthScale set_velocityScale Stretch set_velocity SetPixels32 SpriteRenderer handSprite FindObjectsOfTypeAll GetTexture SetPropertyBlock MeshRenderer set_sharedMesh set_shadowCastingMode set_receiveShadows'.split():
    assert symbol.encode()+b'\0' in d,symbol
print('Rain and bracelet symbols present.')
