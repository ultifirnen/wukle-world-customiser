using BepInEx.Configuration;
using UnityEngine;

public sealed partial class WorldCustomizer
{
    ConfigEntry<bool> rain;
    ConfigEntry<float> rainAmount,rainSpeed,rainLength,rainWind;
    ConfigEntry<Color> rainTint;
    ParticleSystem shower;
    ParticleSystemRenderer streaks;
    Material rainMaterial;
    bool nativeRain;
    Texture rainTexture;
    M_Region rainRegion;
    Vector3 rainTravel;
    readonly ParticleSystem.Particle[] drops=new ParticleSystem.Particle[480];
    bool showingRain;
    float rainStretch=-1;
    const float DropWidth=.032f;

    void BindRain()
    {
        rain=Config.Bind("Rain","Enabled",true,"Visual rainfall during runs");
        rainAmount=Range("Rain","Density",290,30,480);
        rainSpeed=Range("Rain","Speed",14,5,24);
        rainLength=Range("Rain","Length",.36f,.08f,.75f);
        rainWind=Range("Rain","Wind",.6f,-5,5);
        rainTint=Config.Bind("Rain","Tint",new Color(.70f,.83f,.96f),"Drop color");
    }

    void RainTexture()
    {
        // Borrow only the loaded drop texture. Leave wetness, sound and collisions to the game.
        rainRegion=region;
        nativeRain=false;
        foreach(var mat in Resources.FindObjectsOfTypeAll<Material>())
        {
            if(!mat || !mat.name.StartsWith("Particle_Rain",System.StringComparison.OrdinalIgnoreCase) ||
                mat.name.StartsWith("Particle_Rain_Hit",System.StringComparison.OrdinalIgnoreCase) ||
                !mat.HasProperty("_MainTex")) continue;
            var tex=mat.GetTexture("_MainTex");
            if(!tex || tex==Texture2D.whiteTexture) continue;
            rainMaterial.mainTexture=rainTexture=tex;
            nativeRain=true;
            return;
        }
        rainMaterial.mainTexture=rainTexture=SoftSpot();
    }

    void UpdateRain(Camera cam)
    {
        if(!rain.Value || !inRun || !cam)
        {
            if(showingRain && streaks) streaks.enabled=false;
            showingRain=false;
            return;
        }
        try
        {
            if(!shower)
            {
                var shader=Shader.Find("Sprites/Default");
                if(!shader || !shader.isSupported) throw new System.InvalidOperationException("Rain shader missing");
                rainMaterial=new Material(shader);
                var go=new GameObject("WC / Rain");
                DontDestroyOnLoad(go);
                shower=go.AddComponent<ParticleSystem>();
                shower.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var main=shower.main;
                main.simulationSpace=ParticleSystemSimulationSpace.World;
                main.maxParticles=drops.Length;
                // Positions are integrated below. Do not advance drops twice.
                main.loop=true;
                main.simulationSpeed=0;
                for(int i=0;i<drops.Length;i++)
                {
                    drops[i].startLifetime=drops[i].remainingLifetime=10;
                    drops[i].startSize=DropWidth;
                }
                var emission=shower.emission;
                emission.enabled=false;
                streaks=go.GetComponent<ParticleSystemRenderer>();
                streaks.renderMode=ParticleSystemRenderMode.Stretch;
                streaks.velocityScale=0;
                streaks.sharedMaterial=rainMaterial;
                RainTexture();
                shower.Play(false);
                Logger.LogInfo("Rain created on "+cam.name+" native="+nativeRain+" density="+rainAmount.Value);
                rainStretch=-1;
            }
            else if((!nativeRain && rainRegion!=region) || !rainTexture) RainTexture();
            if(!showingRain) { streaks.enabled=true; showingRain=true; }
            if(rainStretch!=rainLength.Value)
            {
                rainStretch=rainLength.Value;
                streaks.lengthScale=rainStretch/DropWidth;
            }
            Vector3 eye=cam.transform.position,forward=cam.transform.forward;
            shower.transform.position=eye;
            if((cam.cullingMask & (1<<shower.gameObject.layer))==0 && cam.cullingMask!=0)
            {
                int layer=0;
                while((cam.cullingMask & (1<<layer))==0) layer++;
                shower.gameObject.layer=layer;
            }
            Vector3 velocity=new Vector3(rainWind.Value+weatherWind,-rainSpeed.Value*(.75f+.25f*weatherRain),0);
            rainTravel+=velocity*Time.deltaTime;
            rainTravel.x=Mathf.Repeat(rainTravel.x,14);
            rainTravel.y=Mathf.Repeat(rainTravel.y,14);
            int n=0,count=Mathf.RoundToInt(rainAmount.Value*weatherRain);
            Color c=rainTint.Value;
            // Reduce the camera translation once. Seed coordinates are all between zero and fourteen.
            Vector3 origin=rainTravel-eye;
            origin.x=Mathf.Repeat(origin.x+7,14)-7;
            origin.y=Mathf.Repeat(origin.y+7,14)-7;
            origin.z=Mathf.Repeat(origin.z+7,14)-7;
            for(int i=0;i<count;i++)
            {
                Vector3 p=seeds[599-i]+origin;
                if(p.x>=7) p.x-=14;
                if(p.y>=7) p.y-=14;
                if(p.z>=7) p.z-=14;
                float d2=p.sqrMagnitude;
                if(d2<.64f || d2>49 || Vector3.Dot(p,forward)<-.7f) continue;
                float d=Mathf.Sqrt(d2);
                c.a=.7f*Mathf.Clamp01(d-.8f)*Mathf.Clamp01(7-d);
                drops[n].position=eye+p;
                drops[n].velocity=velocity;
                drops[n].startColor=c;
                n++;
            }
            shower.SetParticles(drops,n);
        }
        catch(System.Exception ex) { rain.Value=false; ClearRain(); Logger.LogError(ex); }
    }

    void ClearRain()
    {
        if(shower) Destroy(shower.gameObject);
        if(rainMaterial) Destroy(rainMaterial);
        nativeRain=false;
        rainTexture=null;
        rainRegion=null;
        showingRain=false;
    }
}
