"""Run mod projection code against a camera double, without loading the game."""
from pathlib import Path
import tempfile,subprocess,re
root=Path(__file__).parent
sky=(root/'Sky.cs').read_text()
assert 'BindSky();' in (root/'Atmosphere.cs').read_text()
extra=re.search(r'ConfigEntryBase\[\] extra=\{([^}]+)\}',sky)[1].split(',')
assert len(extra)==len(set(extra))==15
assert 'wk8?63:wk9?78:options.Length' in (root/'Presets.cs').read_text()
assert 'Bind("Weather","Lightning",false' in sky
panel=(root/'WorldCustomizer.cs').read_text()
assert 'if(expanded==cam) RestoreProjection();' in panel and panel.count('RestoreProjection();')>=3
assert 'StretchWorld(cam);' in panel
projection=sky[sky.index('    Camera expanded;'):sky.index('    Look previousLook')]
test='''
using System;
struct Vector2 {public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;}}
static class Mathf {public static float Min(float a,float b){return Math.Min(a,b);} public static float Abs(float x){return Math.Abs(x);}}
struct Matrix4x4 {
 public float a,b;
 public float GetRow(int row){return row==0?a:b;}
 public void SetRow(int row,float val){if(row==0)a=val;else b=val;}
 public static bool operator ==(Matrix4x4 x,Matrix4x4 y){return x.a==y.a && x.b==y.b;}
 public static bool operator !=(Matrix4x4 x,Matrix4x4 y){return !(x==y);}
 public override bool Equals(object o){return o is Matrix4x4 && this==(Matrix4x4)o;}
 public override int GetHashCode(){return a.GetHashCode();}
}
enum CameraType {Game,Other}
class Camera {
 public static implicit operator bool(Camera c){return c!=null;}
 public bool orthographic=false,stereoEnabled=false;
 public CameraType cameraType=CameraType.Game;
 public int pixelWidth,pixelHeight;
 public Matrix4x4 projectionMatrix;
 public void ResetProjectionMatrix(){projectionMatrix=new Matrix4x4{a=1,b=1};}
}
class Setting<T>{public T Value;}
class Trial {
 Setting<bool> active=new Setting<bool>{Value=true},stretchView=new Setting<bool>{Value=true};
 Setting<float> viewRatio=new Setting<float>();
 bool inRun=true;
 Camera world=new Camera();
 bool IsWorld(Camera cam){return cam==world;}
'''+projection+'''
 void Run(){
 int n=0;
 foreach(int w in new[]{800,1024,1280,1366,1920,2560,3440,3840})
 foreach(int h in new[]{450,720,768,1080,1440,2160})
 foreach(float target in new[]{1f,1.25f,4f/3,1.6f,16f/9,21f/9,2.6f})
 foreach(bool custom in new[]{true,false}){
 world.pixelWidth=w; world.pixelHeight=h; viewRatio.Value=target;
 var initial=new Matrix4x4{a=custom?.7f:1,b=custom?1.1f:1};
 world.projectionMatrix=initial;
 StretchWorld(world);
 var x=world.projectionMatrix.a/initial.a; var y=world.projectionMatrix.b/initial.b;
 if(x>1.00001f || y>1.00001f || x<=0 || y<=0 || Math.Abs((float)w/h*y/x-target)>.0011f) throw new Exception("Crop or aspect error");
 RestoreProjection();
 if(world.projectionMatrix!=initial || expanded) throw new Exception("Restore error");
 n++;
 }
 world.orthographic=true; StretchWorld(world); if(expanded) throw new Exception("UI");
 world.orthographic=false; StretchWorld(new Camera{pixelHeight=800,pixelWidth=900}); if(expanded) throw new Exception("Other camera");
 inRun=false; StretchWorld(world); if(expanded) throw new Exception("Paused");
 Console.WriteLine(n+" aspect and restore cases passed; unrelated and paused cameras untouched.");
 }
 public static void Main(){new Trial().Run();}
}
'''
timer=sky[sky.index('    sealed class StormClock'):sky.index('    float RandomRange')]
test=test.replace('    Camera expanded;', timer+'    Camera expanded;').replace(' int n=0;', """
 var clock=new StormClock();
 if(clock.Step(2,90)||clock.Step(0,90)||!clock.Step(1,90)) throw new Exception("first strike");
 if(clock.Step(60,90)||clock.Step(0,90)||clock.Remaining(90)!=30||!clock.Step(30,90)) throw new Exception("pause");
 clock.Preview();
 if(clock.Step(2,90)||!clock.Step(1,90)) throw new Exception("preview spacing");
 clock.Reset(); clock.Preview();
 if(!clock.Step(.5f,90)) throw new Exception("preview after reset");
 Console.WriteLine("Storm timing, pause and preview passed.");
 int n=0;""")
with tempfile.TemporaryDirectory() as folder:
    (Path(folder)/'projection.cs').write_text(test)
    subprocess.run(['mcs','projection.cs'],cwd=folder,check=True)
    subprocess.run(['mono','projection.exe'],cwd=folder,check=True)
