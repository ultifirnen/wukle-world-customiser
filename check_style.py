from pathlib import Path
import tempfile, subprocess
root=Path(__file__).parent
style=(root/'HandStyle.cs').read_text()
fields=style.split('ConfigEntryBase[] extra={')[1].split('}')[0].split(',')
assert len(fields)==9 and len(set(fields))==9
# Run the actual preset parser with integer placeholders for the settings.
src=(root/'Presets.cs').read_text()
src=src[:src.index('    void Presets()')].replace('using UnityEngine;', 'using System;')
src=src[:src.index('    string Snapshot()')]+src[src.index('    static string[] Migrate'):]
src+="""
    class Setting {
        public Type SettingType=typeof(int);
        public object BoxedValue=-1;
        public Setting Description {get{return this;}}
        public Setting AcceptableValues {get{return null;}}
        public bool IsValid(object x){return true;}
    }
    class Color {}
    class ColorUtility {public static bool TryParseHtmlString(string s,out Color c){c=null;return false;}}
    class Mathf {public static int Min(int a,int b){return Math.Min(a,b);}}
    object picking;
    Setting[] options=new Setting[87];
    static void Main(){
        var w=new WorldCustomizer();
        for(int i=0;i<87;i++)w.options[i]=new Setting();
        foreach(int version in new[]{8,9,10}){
            int n=version==8?63:version==9?78:87;
            string code="WK"+version+":";
            for(int i=0;i<n;i++) code+=(i==0?"":"|")+(i+version);
            if(w.ApplyPreset(code+"|0",false) || w.ApplyPreset(code.Substring(0,code.LastIndexOf('|')),false)
               || !w.ApplyPreset(code,false)) throw new Exception(code);
            for(int i=0;i<87;i++) if((int)w.options[i].BoxedValue!=(i<n?i+version:-1)) throw new Exception("wrong index");
        }
        Console.WriteLine("WK8/9/10 field order, lengths and preservation passed.");
    }
}
"""
with tempfile.TemporaryDirectory() as d:
    Path(d,'Parser.cs').write_text(src)
    subprocess.run(['mcs','-nowarn:0414','Parser.cs'],cwd=d,check=True)
    subprocess.run(['mono','Parser.exe'],cwd=d,check=True)
