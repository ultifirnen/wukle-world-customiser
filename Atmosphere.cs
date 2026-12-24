using BepInEx.Configuration;
using UnityEngine;

public sealed partial class WorldCustomizer
{
    ConfigEntry<bool> particles;
    ConfigEntry<int> kind, amount;
    ConfigEntry<float> size, drift;
    ConfigEntry<Color> particleColor;
    ConfigEntryBase[] options;
    readonly ConfigEntry<string>[] slots = new ConfigEntry<string>[3];
    readonly ParticleSystem.Particle[] points = new ParticleSystem.Particle[600];
    readonly Vector3[] seeds = new Vector3[600];
    ParticleSystem dust;
    Material dustMaterial;
    Texture2D sprite;
    int previousKind = -1;
    bool missingDust;
    bool particlesRunning;

    ConfigEntry<float> Range(string section, string name, float initial, float low, float high)
    {
        return Config.Bind(section,name,initial,new ConfigDescription(name,new AcceptableValueRange<float>(low,high)));
    }

    void BindExtras()
    {
        particles = Config.Bind("Particles","Enabled",false,"World particles");
        kind = Config.Bind("Particles","Type",0,new ConfigDescription("Snow, ash, stars, fireflies",new AcceptableValueRange<int>(0,3)));
        amount = Config.Bind("Particles","Count",240,new ConfigDescription("Particle budget",new AcceptableValueRange<int>(10,600)));
        size = Range("Particles","Size",.085f,.02f,.35f);
        drift = Range("Particles","Speed",1,0,3);
        particleColor = Config.Bind("Particles","Color",Color.white,"Particle tint");
        solid=Config.Bind("Particles","3D",true,"Volumetric geometry");
        radiance=Range("Particles","Bloom",1.3f,0,6);
        spread=Range("Particles","Radius",3.5f,1,9);
        BindArt();
        BindRain();
        BindBracelets();
        options = new ConfigEntryBase[]{active,fog,upper,lower,density,rainbow,speed,light,brightness,tint,filter,
            particles,kind,amount,size,drift,particleColor,solid,radiance,spread,
            ornament,style,artRadius,artSpeed,artPower,artColor,customTitle,menuTint,motion,
            regional,rain,rainAmount,rainSpeed,rainLength,rainTint,rainWind,
            wrist,wristTint,wristSize,wristOffset,wristSpin,wristGlow,wristPower,wristPulse,wristHalo};
        // Keep WK5 offsets in their original order and append the camera adjustments.
        int first=options.Length;
        System.Array.Resize(ref options,first+placement.Length);
        for(int i=0;i<3;i++) for(int j=0;j<3;j++)
            options[first+i*3+j]=placement[i,j];
        for(int i=0;i<3;i++) for(int j=0;j<2;j++)
            options[first+9+i*2+j]=placement[i,j+3];
        for(int i=0;i<3;i++) options[first+15+i]=placement[i,5];
        BindSky();
        BindHandStyle();
        for(int i=0;i<slots.Length;i++) slots[i]=Config.Bind("Presets","Slot"+(i+1),"","Saved visual settings");
        var rng = new System.Random(812);
        for(int i=0;i<seeds.Length;i++)
            seeds[i]=new Vector3((float)rng.NextDouble(),(float)rng.NextDouble(),(float)rng.NextDouble())*14;
    }

    void MakeSprite(int mode)
    {
        if (!sprite) sprite = new Texture2D(48,48,TextureFormat.RGBA32,false);
        for(int y=0;y<48;y++) for(int x=0;x<48;x++)
        {
            float a=Mathf.Abs(x-23.5f)/24, b=Mathf.Abs(y-23.5f)/24;
            float radius=Mathf.Sqrt(a*a+b*b);
            float alpha=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.42f,1,radius));
            if(mode==1) alpha=Mathf.Clamp01(3-4*a-1.6f*b);
            if(mode==2) alpha=Mathf.Clamp01(1-2*Mathf.Sqrt(a*b)-Mathf.Max(a,b));
            if(mode==3) alpha=Mathf.Exp(-5*radius*radius);
            sprite.SetPixel(x,y,new Color(1,1,1,alpha));
        }
        sprite.Apply();
        dustMaterial.mainTexture=sprite;
        previousKind=mode;
    }

    float phase;
    void TickParticles(Camera cam)
    {
        if(!dust)
        {
            Shader sh=Shader.Find("Sprites/Default");
            if(!sh || !sh.isSupported) sh=Shader.Find("Particles/Standard Unlit");
            if(!sh || !sh.isSupported) { missingDust=true; Logger.LogWarning("No particle shader"); return; }
            var go=new GameObject("WC / Particles");
            DontDestroyOnLoad(go);
            dust=go.AddComponent<ParticleSystem>();
            dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=dust.main;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=points.Length;
            var emission=dust.emission;
            emission.enabled=false;
            dustMaterial=new Material(sh);
            dustMaterial.renderQueue=3000;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial=dustMaterial;
            dust.Play();
        }
        int mode=kind.Value;
        if(previousKind!=mode || wasSolid!=solid.Value) ChangeGeometry(mode);
        Vector3 eye=cam.transform.position;
        dust.transform.position=eye;
        phase+=Time.deltaTime*drift.Value;
        int n=0, count=amount.Value;
        bool mesh=solid.Value;
        float baseSize=size.Value*(mode>=2?2:1);
        Color baseColor=particleColor.Value;
        Vector3 forward=cam.transform.forward;
        float margin=baseSize*(radiance.Value>0?spread.Value:1);
        for(int i=0;i<count;i++)
        {
            Vector3 p=seeds[i];
            float t=phase+i*2.4f, wave=mode==1?0:Mathf.Sin(t);
            float pulse=1;
            if(mode==0) { p.y-=phase*(.8f+p.x*.045f); p.x+=wave*.4f; }
            if(mode==1) { p.y+=phase*.65f; p.x+=Mathf.Sin(t*.6f); }
            if(mode==2) pulse=.55f+.45f*wave;
            if(mode==3) { p.x+=wave; p.z+=Mathf.Cos(t*.85f); p.y+=Mathf.Sin(t*.7f); pulse=.65f+.35f*Mathf.Sin(2*t); }
            // Wrap a world-aligned field around the camera without dragging it along.
            p.x=Mathf.Repeat(p.x-eye.x+7,14)-7;
            p.y=Mathf.Repeat(p.y-eye.y+7,14)-7;
            p.z=Mathf.Repeat(p.z-eye.z+7,14)-7;
            float d2=p.sqrMagnitude;
            if(d2<.16f || d2>49 || Vector3.Dot(p,forward)<-margin) continue;
            float d=Mathf.Sqrt(d2);
            Color c=baseColor;
            c.a=pulse*Mathf.Clamp01(d-.4f)*Mathf.Clamp01(7-d);
            points[n].position=eye+p;
            points[n].startLifetime=points[n].remainingLifetime=10;
            points[n].startColor=c;
            points[n].startSize=baseSize*(.7f+seeds[i].z*.05f);
            points[n].rotation3D=mesh ? new Vector3(t*24,i*49+phase*35,t*40) : new Vector3(0,0,mode==1?t*40:0);
            n++;
        }
        dust.SetParticles(points,n);
        DrawGlow(n);
    }

    void TickAtmosphere()
    {
        Camera cam=active.Value && (particles.Value || rain.Value || ornament.Value) ? Camera.main : null;
        TickArt(cam);
        if(cam && inRun && particles.Value && !missingDust)
        {
            try { if(!particlesRunning && dust) dust.Play(true); particlesRunning=true; TickParticles(cam); }
            catch(System.Exception ex)
            {
                missingDust=true;
                particles.Value=false;
                Logger.LogError(ex);
            }
        }
        else if(particlesRunning)
        {
            if(dust) dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            haloVisible=false;
            particlesRunning=false;
        }
        UpdateRain(cam);
        UpdateBracelets();
        UpdateTraces();
    }

    void ReleaseExtras()
    {
        ClearRain();
        ClearBracelets();
        ClearTraces();
        lastPower=-1;
        particlesRunning=false;
        maskGeneration++;
        reading.Clear();
        alphaCache.Clear();
        ClearHands();
        ClearTitle();
        if(dust) Destroy(dust.gameObject);
        if(dustMaterial) Destroy(dustMaterial);
        if(sprite) Destroy(sprite);
        if(soft) Destroy(soft);
        if(jewel) Destroy(jewel);
        if(haloMat) Destroy(haloMat);
        if(palette) Destroy(palette);
        if(spectrum) Destroy(spectrum);
        previousKind=-1;
    }
}
