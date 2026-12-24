using UnityEditor;
using System.IO;
public static class BuildOutline
{
    public static void Run()
    {
        const string asset="Assets/HandEdge.shader";
        string output=Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath,"../../build"));
        Directory.CreateDirectory(output);
        var shader=AssetDatabase.LoadAssetAtPath<UnityEngine.Shader>(asset);
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new System.Exception("HandEdge shader compilation failed");
        var bundle=new AssetBundleBuild{assetBundleName="wc-outline.bundle",assetNames=new[]{asset}};
        var result=BuildPipeline.BuildAssetBundles(output,new[]{bundle},BuildAssetBundleOptions.ChunkBasedCompression,BuildTarget.StandaloneWindows64);
        if(!result) throw new System.Exception("Bundle build failed");
    }
}
