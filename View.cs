using BepInEx.Configuration;
using UnityEngine;

public sealed partial class WorldCustomizer
{
    ConfigEntry<bool> regional;
    ConfigEntry<int> zoneChoice;
    ConfigEntry<Color> customTop,customBottom,customTint;
    ConfigEntry<float> customDensity,customBrightness;
    string regionLabel="Вне забега";
    M_Region region;
    ENT_Player actor;
    bool inRun,playerReady;
    readonly System.Collections.Generic.List<ParticleSystemRenderer> hiddenTitleParticles =
        new System.Collections.Generic.List<ParticleSystemRenderer>();
    float titleParticleScan;

    void RestoreTitleParticles()
    {
        foreach(var renderer in hiddenTitleParticles)
            if(renderer) renderer.forceRenderingOff=false;
        hiddenTitleParticles.Clear();
        titleParticleScan=0;
    }

    void UpdateTitleParticles()
    {
        if(!active.Value || !titleRoot || !titleRoot.isActiveAndEnabled || (actor && WorldLoader.isLoaded))
        {
            if(titleParticleScan!=0) RestoreTitleParticles();
            return;
        }
        if(Time.unscaledTime<titleParticleScan) return;
        titleParticleScan=Time.unscaledTime+2;
        foreach(var renderer in Object.FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None))
        {
            if(!renderer || renderer.forceRenderingOff) continue;
            renderer.forceRenderingOff=true;
            hiddenTitleParticles.Add(renderer);
        }
    }

    bool IsWorld(Camera cam)
    {
        return actor && cam && (cam==actor.cam || (cam!=actor.inventoryCam && cam!=actor.overlayCam && cam==Camera.main));
    }

    void BindView()
    {
        regional=Config.Bind("Environment","Regional",true,"Use saved region palettes during runs");
    }

    struct Look
    {
        public Color top,bottom,light;
        public float haze,gain;
        public Look(Color a,Color b,Color c,float d,float e)
        { top=a; bottom=b; light=c; haze=d; gain=e; }
    }
    static readonly Look[] themes={
        new Look(new Color(.35f,.83f,.91f),new Color(.035f,.09f,.17f),new Color(.77f,.95f,1),.85f,1.08f),
        new Look(new Color(1,.54f,.24f),new Color(.18f,.04f,.035f),new Color(1,.81f,.65f),1.16f,1.07f),
        new Look(new Color(.74f,.43f,1),new Color(.08f,.04f,.2f),new Color(.88f,.76f,1),.93f,1.14f)
    };
    Look look;
    int ZoneIndex { get { return region && zoneChoice!=null ? zoneChoice.Value : 0; } }
    bool UseZone { get { return playerReady && regional.Value && ZoneIndex!=0; } }

    void UpdateContext()
    {
        var manager=CL_GameManager.gMan;
        actor=manager?manager.localPlayer:null;
        playerReady=actor && actor.gameObject.activeInHierarchy;
        // A pause canvas can stay active even while its contents are hidden.
        // Keep visual previews live when the run is paused.
        inRun=playerReady && !manager.isPaused &&
            (!titleRoot || !titleRoot.isActiveAndEnabled || WorldLoader.isLoaded);
        var next=actor?CL_EventManager.currentRegion:null;
        if(!next)
        {
            region=null; zoneChoice=null;
            regionLabel=actor?"Зона ещё не загружена":"Вне забега";
        }
        else if(region!=next)
        {
            region=next;
            regionLabel=string.IsNullOrEmpty(region.regionName)?region.name:region.regionName;
            string section="Zone."+System.BitConverter.ToString(System.Text.Encoding.UTF8.GetBytes(regionLabel)).Replace("-","");
            zoneChoice=Config.Bind(section,"Palette",0,new ConfigDescription(regionLabel,new AcceptableValueRange<int>(0,4)));
            customTop=Config.Bind(section,"Upper",upper.Value,"Fog top");
            customBottom=Config.Bind(section,"Lower",lower.Value,"Fog bottom");
            customTint=Config.Bind(section,"Tint",tint.Value,"Light color");
            customBrightness=Range(section,"Brightness",brightness.Value,0,2);
            customDensity=Range(section,"Density",density.Value,0,3);
        }
        int index=UseZone?ZoneIndex:0;
        Look target=index==0?new Look(upper.Value,lower.Value,tint.Value,density.Value,brightness.Value):
             index==4?new Look(customTop.Value,customBottom.Value,customTint.Value,customDensity.Value,customBrightness.Value):
             themes[index-1];
        BlendZone(target,index);
    }

    void SaveZone()
    {
        if(!region || zoneChoice==null) return;
        customTop.Value=upper.Value; customBottom.Value=lower.Value;
        customTint.Value=tint.Value; customBrightness.Value=brightness.Value;
        customDensity.Value=density.Value;
        zoneChoice.Value=4;
        fog.Value=light.Value=true;
        regional.Value=true;
        Config.Save();
    }
}
