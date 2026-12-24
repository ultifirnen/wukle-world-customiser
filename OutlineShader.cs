using UnityEngine;
using System.IO;
public sealed partial class WorldCustomizer
{
    Shader gpuOutline;
    bool attemptedBundle;
    Shader OutlineProgram()
    {
        if(!attemptedBundle)
        {
            attemptedBundle=true;
            AssetBundle bundle=null;
            try
            {
                string file=Path.Combine(Path.GetDirectoryName(Info.Location),"wc-outline.bundle");
                if(File.Exists(file))
                {
                    bundle=AssetBundle.LoadFromFile(file);
                    var program=bundle?bundle.LoadAsset<Shader>("Assets/HandEdge.shader"):null;
                    if(program && program.isSupported) gpuOutline=program;
                }
            }
            catch(System.Exception ex) { Logger.LogWarning(ex.Message); }
            finally { if(bundle) bundle.Unload(false); }
            Logger.LogInfo(gpuOutline?"GPU hand outline":"Using cached sprite outlines");
        }
        return gpuOutline?gpuOutline:Shader.Find("Sprites/Default");
    }
}
