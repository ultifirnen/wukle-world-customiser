"""Offline checks for v0.13. Does not launch Unity or measure game FPS."""
import math, random, shutil, subprocess, tempfile
from pathlib import Path
root=Path(__file__).parent
rain=(root/'Rain.cs').read_text()
assert rain.count('shower.Play(')==1 and 'shower.isPlaying' not in rain
assert 'streaks.enabled=false' in rain and 'streaks.enabled=true' in rain
assert 'drops[n].velocity=velocity' in rain
rng=random.Random(137)
for _ in range(50000):
    seed=rng.random()*14
    off=rng.uniform(-10000,10000)
    old=(seed+off+7)%14-7
    new=seed+((off+7)%14-7)
    if new>=7: new-=14
    assert abs(old-new)<1e-8
print('Rain wrap matches previous positions for 50000 inputs.')
# Test the fixed prefix plus moving star, including strokes split at the hand.
assert "RuneDepth=.85f*.62f" in (root/"Bracelets.cs").read_text()
limit=int((root/'Bracelets.cs').read_text().split('const int Capacity=')[1].split(';')[0])
peak=0
for yaw in range(360):
    h=math.radians(yaw)
    def side(angle):
        a=math.radians(angle)
        return math.cos(a)*.85*.62*math.cos(h)-math.sin(a)*math.sin(h)<0
    def add(parts,a,b):
        parts[side(a)]+=1
        if side(a)!=side(b): parts[side(b)]+=1
    base=[0,19]
    for i in range(64): add(base,i*5.625,(i+1)*5.625)
    # Worst case for other shapes: every segment touches the same half.
    ring=max(base[0],base[1]-19)
    for count in (16,32,6):
        assert ring+count<=limit
    for spin in range(72):
        cur=base.copy()
        for i in range(5):
            a=spin+72*i
            add(cur,a,a+144)
            add(cur,a,a)
        peak=max(peak,*cur)
assert peak<=limit
print('Sigil max strokes:',peak,'of',limit)
with tempfile.TemporaryDirectory() as tmp:
    path=Path(tmp)
    frame=(root/'Performance.cs').read_text().split('public sealed partial class')[0].replace('using UnityEngine;','using System;')
    code=frame+'''
class Test {
    static void Main(){
        var x=new WCFrameWindow();
        if(x.Add(0)||x.Add(-1)||x.Add(float.NaN)||x.Add(float.PositiveInfinity)) throw new Exception();
        for(int i=0;i<900;i++) if(x.Add(1f/60)!=(i==899)) throw new Exception();
        if(Math.Abs(x.Fps-60)>.001 || Math.Abs(x.Average-1000.0/60)>.001 || Math.Abs(x.P95-1000.0/60)>.001) throw new Exception();
        x.Reset();
        for(int i=0;i<1000;i++) if(x.Add(i<900?.015f:.021f)) break;
        if(Math.Abs(x.P95-21)>.001) throw new Exception();
        Console.WriteLine("Frame statistics passed for steady and uneven frames.");
    }
}
'''
    (path/'test.cs').write_text(code)
    subprocess.run(['mcs','test.cs'],cwd=tmp,check=True)
    subprocess.run(['mono','test.exe'],cwd=tmp,check=True)
    if shutil.which('glslangValidator') and shutil.which('spirv-val'):
        src=(root/'ShaderProject/Assets/HandEdge.shader').read_text()
        fragment=src[src.index('float4 _MainTex_TexelSize;'):src.index('ENDCG')]
        # Unity supplies these declarations at bundle build time.
        (path/'test.frag.hlsl').write_text('''
struct v2f {float2 texcoord : TEXCOORD0; float4 color : COLOR0;};
Texture2D<float4> image;
SamplerState samp;
float4 SampleSpriteTexture(float2 uv){return image.Sample(samp,uv);}
'''+fragment)
        subprocess.run(['glslangValidator','-D','-V','-S','frag','-e','OutlineFragment','test.frag.hlsl','-o','test.spv'],cwd=tmp,check=True)
        subprocess.run(['spirv-val','test.spv'],cwd=tmp,check=True)
        print('Standalone fragment syntax and SPIR-V validation passed.')
