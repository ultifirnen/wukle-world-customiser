using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

[BepInPlugin("ult.whiteknuckle.world", "World Customizer", "0.16.0")]
public sealed partial class WorldCustomizer : BaseUnityPlugin
{
    const string Top = "_FOGCOLORTOP", Bottom = "_FOGCOLORBOTTOM",
        Density = "_FOGMULT", Lightmap = "_LIGHTMAPMULT";
    ConfigEntry<bool> active, rainbow, fog, light, filter;
    ConfigEntry<float> density, brightness, speed;
    ConfigEntry<Color> upper, lower, tint;
    bool open, visible, appliedFog, appliedLight;
    CursorLockMode cursor;
    Camera rendering;
    Color oldTop, oldBottom;
    Vector4 oldFogVector;
    float oldNoFog;
    HarmonyLib.Harmony cameraPatch;
    static WorldCustomizer instance;
    bool reportedFX;

    // The game's camera component can write the same globals after Camera.onPreRender.
    // Re-read the game's final values, so repeated callbacks never multiply our own settings.
    static void AfterGameFX(Camera __0)
    {
        if(!instance || !instance.isActiveAndEnabled || !__0 || !instance.active.Value) return;
        if(instance.rendering==__0)
        {
            instance.rendering=null;
            instance.appliedFog=instance.appliedLight=false;
        }
        instance.Before(__0);
        if(!instance.reportedFX && instance.IsWorld(__0))
        {
            instance.reportedFX=true;
            instance.Logger.LogInfo("World FX: "+__0.name+", fog="+instance.oldDensity+
                ", lightmap="+instance.oldBrightness+", region="+instance.regionLabel);
        }
    }
    struct LampState
    {
        public Light lamp;
        public Color color;
        public float intensity;
    }
    readonly System.Collections.Generic.List<LampState> changed =
        new System.Collections.Generic.List<LampState>();
    Light[] lamps;
    Camera lampCamera;
    float nextScan;
    Material overlay;
    bool shaderMissing, reported;
    int lampCount;
    float oldDensity, oldBrightness;
    Rect panel = new Rect(0,0,804,450);

    void Awake()
    {
        Config.SaveOnConfigSet = false;
        active = Config.Bind("Main", "Enabled", false, "Enable visual overrides");
        fog = Config.Bind("Fog", "Enabled", true, "Override fog");
        light = Config.Bind("Light", "Enabled", false, "Override lighting");
        filter = Config.Bind("Light", "ScreenTint", false, "Tint the whole main camera, including baked surfaces and fog");
        upper = Config.Bind("Fog", "Upper", new Color(.52f,.34f,.93f), "Upper fog RGB");
        lower = Config.Bind("Fog", "Lower", new Color(.09f,.05f,.22f), "Lower fog RGB");
        tint = Config.Bind("Light", "Color", Color.white, "Light tint");
        density = Config.Bind("Fog", "Density", 1f, new ConfigDescription("Relative density", new AcceptableValueRange<float>(0,3)));
        brightness = Config.Bind("Light", "Brightness", 1f, new ConfigDescription("Relative brightness", new AcceptableValueRange<float>(0,2)));
        rainbow = Config.Bind("Fog", "Rainbow", false, "Cycle hue");
        speed = Config.Bind("Fog", "Speed", .08f, new ConfigDescription("Cycles per second", new AcceptableValueRange<float>(.01f,.5f)));
        BindView();
        BindExtras();
        BindMenu();
        BindHud();
    }

    void OnEnable()
    {
        instance=this;
        try
        {
            cameraPatch=new HarmonyLib.Harmony("ult.whiteknuckle.world.camera");
            var target=typeof(FXManager).GetMethod("CameraFX",new[]{typeof(Camera)});
            var after=typeof(WorldCustomizer).GetMethod("AfterGameFX",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            if(target!=null) cameraPatch.Patch(target,null,new HarmonyLib.HarmonyMethod(after),null,null,null);
            else Logger.LogWarning("CameraFX not found; using Unity camera callbacks");
        }
        catch(System.Exception ex) { Logger.LogWarning("CameraFX fallback: "+ex.Message); }
        Camera.onPreCull += BeforeCull;
        Camera.onPreRender += Before;
        Camera.onPostRender += After;
    }

    void BeforeCull(Camera cam)
    {
        StretchWorld(cam);
        PlaceSigils(cam);
        if (!active.Value || !light.Value || lampCamera != null || cam.cameraType != CameraType.Game) return;
        Color factor=lampTint;
        factor.a = 1;
        bool neutral=factor==Color.white && look.gain==1;
        if(neutral && !open) return;
        if (lamps == null || Time.unscaledTime >= nextScan)
        {
            lamps = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            nextScan = Time.unscaledTime + (lamps.Length==0?2f:1f);
        }
        lampCamera = cam;
        lampCount = 0;
        foreach (Light lamp in lamps)
        {
            if (!lamp || !lamp.isActiveAndEnabled) continue;
            lampCount++;
            if (neutral) continue;
            var state = new LampState { lamp = lamp, color = lamp.color, intensity = lamp.intensity };
            changed.Add(state);
            lamp.color = state.color * factor;
            lamp.intensity = state.intensity * look.gain;
        }
    }

    void RestoreLamps()
    {
        foreach (var state in changed)
        {
            if (!state.lamp) continue;
            state.lamp.color = state.color;
            state.lamp.intensity = state.intensity;
        }
        changed.Clear();
        lampCamera = null;
    }

    void DrawTint()
    {
        if (shaderMissing) return;
        if (!overlay)
        {
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (!shader || !shader.isSupported)
            {
                shaderMissing = true;
                Logger.LogWarning("Screen tint shader unavailable");
                return;
            }
            overlay = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            overlay.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.DstColor);
            overlay.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
            overlay.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            overlay.SetInt("_ZWrite", 0);
            overlay.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
        }
        GL.PushMatrix();
        try
        {
            GL.LoadOrtho();
            if (!overlay.SetPass(0)) return;
            Color c=screenTint;
            c.a = 1;
            GL.Begin(GL.QUADS);
            GL.Color(c);
            GL.Vertex3(0,0,0); GL.Vertex3(1,0,0);
            GL.Vertex3(1,1,0); GL.Vertex3(0,1,0);
            GL.End();
        }
        finally { GL.PopMatrix(); }
    }

    void Before(Camera cam)
    {
        if (!active.Value || rendering != null || cam.cameraType != CameraType.Game) return;
        rendering = cam;
        appliedFog = fog.Value;
        appliedLight = light.Value;
        if (appliedFog)
        {
            oldTop = Shader.GetGlobalColor(Top);
            oldBottom = Shader.GetGlobalColor(Bottom);
            oldDensity = Shader.GetGlobalFloat(Density);
            oldFogVector=Shader.GetGlobalVector("_FOG");
            oldNoFog=Shader.GetGlobalFloat("_NOFOG");
            Color a=look.top,b=look.bottom;
            a.a = oldTop.a;
            b.a = oldBottom.a;
            Shader.SetGlobalColor(Top, a);
            Shader.SetGlobalColor(Bottom, b);
            float strength=(oldDensity>0?oldDensity:1f)*look.haze;
            Shader.SetGlobalFloat(Density,strength);
            Shader.SetGlobalVector("_FOG",new Vector4(b.r,b.g,b.b,strength));
            Shader.SetGlobalFloat("_NOFOG",strength>0?0:1);
        }
        if (appliedLight)
        {
            oldBrightness = Shader.GetGlobalFloat(Lightmap);
            Shader.SetGlobalFloat(Lightmap, oldBrightness * look.gain);
            if (!reported && cam == Camera.main)
            {
                Logger.LogInfo("Lighting: camera=" + cam.name + ", lights=" + lampCount + ", lightmap=" + oldBrightness);
                reported = true;
            }
        }
    }

    void After(Camera cam)
    {
        bool draw = rendering == cam && appliedLight && screenTint!=Color.white && (IsWorld(cam) || (!actor && cam==Camera.main));
        if (rendering == cam) Restore();
        if (lampCamera == cam) RestoreLamps();
        if(expanded==cam) RestoreProjection();
        if (draw) DrawTint();
    }

    void Restore()
    {
        if (appliedFog)
        {
            Shader.SetGlobalColor(Top, oldTop);
            Shader.SetGlobalColor(Bottom, oldBottom);
            Shader.SetGlobalFloat(Density, oldDensity);
            Shader.SetGlobalVector("_FOG",oldFogVector);
            Shader.SetGlobalFloat("_NOFOG",oldNoFog);
        }
        if (appliedLight)
        {
            Shader.SetGlobalFloat(Lightmap, oldBrightness);
        }
        rendering = null;
        appliedFog = appliedLight = false;
    }

    void LateUpdate()
    {
        RestoreProjection();
        RestoreLamps();
        Restore(); // Recover if a camera skipped its post-render callback.
        UpdateContext();
        try { TickSky(); }
        catch(System.Exception ex) { weather.Value=shafts.Value=false; ClearSky(); Logger.LogError(ex); }
        MeasureFrames();
        TickHud();
        TickAtmosphere();
        try { StyleTitle(); UpdateTitleParticles(); }
        catch(System.Exception ex) { customTitle.Value=false; ClearTitle(); Logger.LogError(ex); }
        if (open)
        {
            if(Cursor.lockState!=CursorLockMode.None) Cursor.lockState=CursorLockMode.None;
            if(!Cursor.visible) Cursor.visible=true;
        }
    }

    void Close()
    {
        if (!open) return;
        open = false;
        drag = 0;
        Cursor.lockState = cursor;
        Cursor.visible = visible;
        Config.Save();
    }

    void OnDisable()
    {
        instance=null;
        sampling=false;
        if(cameraPatch!=null) { cameraPatch.UnpatchSelf(); cameraPatch=null; }
        Camera.onPreCull -= BeforeCull;
        RestoreLamps();
        if (overlay) Destroy(overlay);
        Camera.onPreRender -= Before;
        Camera.onPostRender -= After;
        Restore();
        RestoreTitleParticles();
        RestoreProjection();
        ClearSky();
        ReleaseExtras();
        Close();
    }

}
