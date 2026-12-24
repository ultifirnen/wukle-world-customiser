"""Exercise the actual HUD visibility, FPS window and layout without Unity."""
from pathlib import Path
import tempfile, subprocess

hud=(Path(__file__).parent/'Hud.cs').read_text()
def part(start,end):
    return hud[hud.index(start):hud.index(end,hud.index(start))]

source="""
using System;
class Entry {public bool Value=true;}
class Slider {public float Value;}
class Test {
    Entry hudGrip=new Entry(), hudZone=new Entry(), hudFps=new Entry(),
          hudOn=new Entry(), active=new Entry();
    Slider hudX=new Slider(), hudY=new Slider(), hudScale=new Slider();
    bool inRun=true, open=false, actor=true;
    static class Application {public static bool isFocused=true;}
    static class Time {public static float unscaledDeltaTime=.01f;}
    static class Screen {public static int width,height;}
    static class Mathf {
        public static float Clamp(float x,float lo,float hi){return Math.Max(lo,Math.Min(hi,x));}
        public static float Min(float a,float b){return Math.Min(a,b);}
        public static int RoundToInt(float x){return (int)Math.Round(x);}
    }
""" + part('    int hudFrames;', '    void BindHud') + part('    bool HudVisible()', '    float HandEnergy') + part('    float HudWidth','    void HudContents') + part('    void DrawHud()', '        Matrix4x4 old') + """
        if(x<15 || y<15 || x+HudWidth*scale>Screen.width-15 || y+HudHeight*scale>Screen.height-15)
            throw new Exception("HUD clipped");
        drawn++;
    }
    int drawn;
    void Run(){
        for(int i=0;i<51;i++) TickHud();
        if(hudRate!="100 FPS") throw new Exception("wrong rate");
        open=true; TickHud();
        if(hudRate!=null || HudVisible()) throw new Exception("menu");
        open=false; inRun=false; if(HudVisible()) throw new Exception("pause");
        inRun=true; active.Value=false; if(HudVisible()) throw new Exception("disabled");
        active.Value=true; Application.isFocused=false; if(HudVisible()) throw new Exception("focus");
        Application.isFocused=true;
        foreach(int w in new[]{320,800,1024,1920,3440,3840})
        foreach(int h in new[]{240,450,768,1080,1440,2160})
        foreach(float s in new[]{.7f,1f,1.6f})
        foreach(float u in new[]{0f,.5f,1f})
        foreach(float v in new[]{0f,.5f,1f})
        for(int flags=0;flags<8;flags++){
            Screen.width=w; Screen.height=h;
            hudScale.Value=s; hudX.Value=u; hudY.Value=v;
            hudGrip.Value=(flags&1)!=0; hudZone.Value=(flags&2)!=0; hudFps.Value=(flags&4)!=0;
            int before=drawn;
            DrawHud();
            if(drawn-before!=(flags==0?0:1)) throw new Exception("visibility");
        }
        Console.WriteLine("HUD layout passed for "+drawn+" visible cases. FPS and visibility passed.");
    }
    static void Main(){new Test().Run();}
}
"""
with tempfile.TemporaryDirectory() as d:
    Path(d,'HudTest.cs').write_text(source)
    subprocess.run(['mcs','HudTest.cs'],cwd=d,check=True)
    subprocess.run(['mono','HudTest.exe'],cwd=d,check=True)
