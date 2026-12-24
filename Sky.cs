using BepInEx.Configuration;
using UnityEngine;

public sealed partial class WorldCustomizer
{
    ConfigEntry<bool> weather,lightning,shafts,stretchView;
    ConfigEntry<float> weatherCycle,stormStrength,flashStrength,flashDelay,fadeSeconds,
        rayPower,rayWidth,rayLength,raySlant,viewRatio;
    ConfigEntry<Color> rayTint;
    readonly System.Random skyRng=new System.Random();
    readonly string[] formats={"4:3","5:4","16:10","16:9","21:9"};
    readonly float[] ratios={4f/3,1.25f,1.6f,16f/9,21f/9};

    void BindSky()
    {
        weather=Config.Bind("Weather","Enabled",false,"Variable rain, wind and haze");
        weatherCycle=Range("Weather","Cycle",55,15,180);
        stormStrength=Range("Weather","Variation",.7f,0,1);
        lightning=Config.Bind("Weather","Lightning",false,"Occasional lightning");
        flashStrength=Range("Weather","Flash",.4f,0,1);
        flashDelay=Range("Weather","Interval",30,10,90);
        fadeSeconds=Range("Environment","Transition",2,0,8);
        shafts=Config.Bind("Shafts","Enabled",false,"Local light shafts");
        rayTint=Config.Bind("Shafts","Color",new Color(.72f,.86f,1),"Ray tint");
        rayPower=Range("Shafts","Strength",.36f,0,1);
        rayWidth=Range("Shafts","Width",1.3f,.4f,3);
        rayLength=Range("Shafts","Length",9,3,16);
        raySlant=Range("Shafts","Slant",18,-50,50);
        stretchView=Config.Bind("Screen","Stretch",false,"Keep the original frustum visible");
        viewRatio=Range("Screen","Ratio",4f/3,1,2.6f);
        ConfigEntryBase[] extra={weather,weatherCycle,stormStrength,lightning,flashStrength,flashDelay,
            fadeSeconds,shafts,rayTint,rayPower,rayWidth,rayLength,raySlant,stretchView,viewRatio};
        int start=options.Length;
        System.Array.Resize(ref options,start+extra.Length);
        extra.CopyTo(options,start);
    }

    Camera expanded;
    Matrix4x4 initialProjection,expandedProjection;

    static Vector2 FrustumScale(float native,float target)
    {
        float ratio=target/native;
        return new Vector2(Mathf.Min(1,1/ratio),Mathf.Min(1,ratio));
    }

    void StretchWorld(Camera cam)
    {
        if(!active.Value || !stretchView.Value || !inRun || expanded || cam.cameraType!=CameraType.Game ||
            cam.orthographic || cam.stereoEnabled || !IsWorld(cam) || cam.pixelHeight<=0 || cam.pixelWidth<=0) return;
        float native=(float)cam.pixelWidth/cam.pixelHeight;
        if(Mathf.Abs(viewRatio.Value-native)<.001f) return;
        var scale=FrustumScale(native,viewRatio.Value);
        initialProjection=cam.projectionMatrix;
        expandedProjection=initialProjection;
        // Only shrink clip coordinates. Every original point in the frustum stays visible.
        expandedProjection.SetRow(0,initialProjection.GetRow(0)*scale.x);
        expandedProjection.SetRow(1,initialProjection.GetRow(1)*scale.y);
        expanded=cam;
        cam.projectionMatrix=expandedProjection;
    }

    void RestoreProjection()
    {
        Camera cam=expanded;
        expanded=null;
        if(!cam || cam.projectionMatrix!=expandedProjection) return;
        cam.ResetProjectionMatrix();
        if(cam.projectionMatrix!=initialProjection) cam.projectionMatrix=initialProjection;
    }

    Look previousLook,baseLook;
    int lastZone;
    M_Region lastRegion;
    float blendTime,blendDuration;
    Color screenTint=Color.white,lampTint=Color.white;
    Color oldScreenTint,oldLampTint;
    bool lookReady;
    void BlendZone(Look target,int index)
    {
        if(index==0 && rainbow.Value)
        {
            float h=Mathf.Repeat(Time.unscaledTime*speed.Value,1);
            target.top=Color.HSVToRGB(h,.7f,1);
            target.bottom=Color.HSVToRGB(Mathf.Repeat(h+.12f,1),.85f,.35f);
        }
        bool wholeScene=(filter.Value || index!=0) && !shaderMissing;
        Color nextScreen=wholeScene?target.light:Color.white;
        Color nextLamp=wholeScene?Color.white:target.light;
        if(!playerReady || !active.Value || !regional.Value)
        {
            lookReady=false;
            blendTime=0;
        }
        else if(lookReady && (lastRegion!=region || lastZone!=index))
        {
            previousLook=baseLook;
            oldScreenTint=screenTint;
            oldLampTint=lampTint;
            blendTime=blendDuration=fadeSeconds.Value;
        }
        lastZone=index;
        lastRegion=region;
        lookReady=playerReady && active.Value && regional.Value;
        blendTime=Mathf.Max(0,blendTime-Time.unscaledDeltaTime);
        if(blendTime>0 && fadeSeconds.Value>0)
        {
            float t=Mathf.SmoothStep(0,1,1-blendTime/blendDuration);
            screenTint=Color.Lerp(oldScreenTint,nextScreen,t);
            lampTint=Color.Lerp(oldLampTint,nextLamp,t);
            baseLook=new Look(Color.Lerp(previousLook.top,target.top,t),Color.Lerp(previousLook.bottom,target.bottom,t),
                Color.Lerp(previousLook.light,target.light,t),Mathf.Lerp(previousLook.haze,target.haze,t),
                Mathf.Lerp(previousLook.gain,target.gain,t));
        }
        else
        {
            blendTime=0;
            baseLook=target;
            screenTint=nextScreen;
            lampTint=nextLamp;
        }
        look=baseLook;
    }

    float climate,weatherRain=1,weatherWind,flashLife;
    readonly StormClock stormClock=new StormClock();
    readonly Vector3[] strikePoints=new Vector3[21];
    LineRenderer bolt,branch;
    Material boltMat;

    // Elapsed run time survives pause. Preview uses the same cooldown as natural strikes.
    sealed class StormClock
    {
        float elapsed;
        bool first=true,preview;
        public void Reset() { elapsed=0; first=true; preview=false; }
        public void Preview() { preview=true; }
        public float Remaining(float interval)
        {
            float delay=preview?(first?.4f:3f):(first?3f:interval);
            return System.Math.Max(0,delay-elapsed);
        }
        public bool Step(float delta,float interval)
        {
            if(delta<=0) return false;
            elapsed+=delta;
            if(Remaining(interval)>0) return false;
            elapsed=0; first=preview=false;
            return true;
        }
    }

    float RandomRange(float min,float max) { return Mathf.Lerp(min,max,(float)skyRng.NextDouble()); }

    static int VisibleLayer(Camera cam)
    {
        int mask=cam.cullingMask;
        if(mask==0) return 0;
        int layer=0;
        while((mask & (1<<layer))==0) layer++;
        return layer;
    }

    LineRenderer BoltPath(int count)
    {
        var obj=new GameObject("WC / Lightning");
        DontDestroyOnLoad(obj);
        var path=obj.AddComponent<LineRenderer>();
        path.useWorldSpace=true;
        path.positionCount=count;
        path.sharedMaterial=boltMat;
        path.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        path.receiveShadows=false;
        return path;
    }

    void Strike(Camera cam)
    {
        if(!boltMat)
        {
            var shader=Shader.Find("Sprites/Default");
            if(!shader || !shader.isSupported) throw new System.InvalidOperationException("Lightning shader unavailable");
            boltMat=new Material(shader);
        }
        if(!bolt) bolt=BoltPath(14);
        if(!branch) branch=BoltPath(7);
        var tr=cam.transform;
        int side=skyRng.Next(2)==0?1:-1;
        float x=.5f+side*RandomRange(.13f,.23f);
        // Trace the intended path in the camera frustum, then place the whole
        // bolt at a common world depth in front of the nearest obstruction.
        for(int i=0;i<14;i++)
            strikePoints[i]=new Vector3(x+side*(i*.004f+RandomRange(-.025f,.025f)),.96f-i*.055f,1);
        strikePoints[14]=strikePoints[7];
        for(int i=1;i<7;i++)
            strikePoints[14+i]=strikePoints[7]+new Vector3(side*i*.02f,-i*.027f+RandomRange(-.014f,.014f),0);
        float depth=7;
        for(int i=0;i<strikePoints.Length;i++)
        {
            Vector3 delta=cam.ViewportToWorldPoint(strikePoints[i])-tr.position;
            RaycastHit hit;
            if(Physics.Raycast(tr.position,delta.normalized,out hit,depth*delta.magnitude,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                depth=Mathf.Min(depth,.84f*Vector3.Dot(hit.point-tr.position,tr.forward));
        }
        depth=Mathf.Max(depth,cam.nearClipPlane+.06f);
        for(int i=0;i<strikePoints.Length;i++)
        {
            Vector3 v=strikePoints[i]; v.z=depth;
            Vector3 pos=cam.ViewportToWorldPoint(v);
            if(i<14) bolt.SetPosition(i,pos);
            else branch.SetPosition(i-14,pos);
        }
        bolt.gameObject.layer=branch.gameObject.layer=VisibleLayer(cam);
        float width=Vector3.Distance(cam.ViewportToWorldPoint(new Vector3(.5f,.5f,depth)),
            cam.ViewportToWorldPoint(new Vector3(.5f,.506f,depth)));
        bolt.startWidth=width; bolt.endWidth=width*.32f;
        branch.startWidth=width*.5f; branch.endWidth=width*.18f;
        Logger.LogInfo("Lightning strike, depth="+depth.ToString("F2")+" m");
        bolt.enabled=branch.enabled=true;
        flashLife=.72f;
    }

    void EndStrike()
    {
        if(bolt && bolt.enabled) bolt.enabled=false;
        if(branch && branch.enabled) branch.enabled=false;
        flashLife=0;
    }

    void TickSky()
    {
        weatherRain=1; weatherWind=0;
        Camera cam=active.Value && inRun && (weather.Value || shafts.Value)
            ? (actor.cam && actor.cam.isActiveAndEnabled?actor.cam:Camera.main):null;
        if(cam && weather.Value)
        {
            climate=Mathf.Repeat(climate+Time.deltaTime/weatherCycle.Value,1);
            float wave=climate*Mathf.PI*2;
            float storm=.5f-.5f*Mathf.Cos(wave);
            float variation=stormStrength.Value;
            weatherRain=Mathf.Lerp(1,.22f+.78f*storm,variation);
            weatherWind=variation*(Mathf.Sin(wave*2)+.55f*Mathf.Sin(wave*5))*(.5f+storm);
            look.haze*=1+variation*(storm-.45f)*.38f;
            look.gain*=1-.09f*variation*storm;
        }
        if(!active.Value || !weather.Value || !lightning.Value || flashStrength.Value<=0 || !playerReady)
        {
            stormClock.Reset();
            if(flashLife>0) EndStrike();
        }
        else if(!cam || open)
        {
            if(flashLife>0) EndStrike();
        }
        else
        {
            if(stormClock.Step(Time.deltaTime,flashDelay.Value))
            {
                try { Strike(cam); }
                catch(System.Exception ex) { lightning.Value=false; EndStrike(); Logger.LogError(ex); }
            }
            if(flashLife>0)
            {
                flashLife=Mathf.Max(0,flashLife-Time.deltaTime);
                float t=1-flashLife/.72f;
                float energy=flashStrength.Value*Mathf.SmoothStep(0,1,t*8)*(1-Mathf.SmoothStep(0,1,t));
                var c=new Color(.73f,.87f,1,energy);
                bolt.startColor=bolt.endColor=branch.startColor=branch.endColor=c;
                look.top=Color.Lerp(look.top,c,.32f*energy);
                look.bottom=Color.Lerp(look.bottom,c,.08f*energy);
                look.gain*=1+.38f*energy;
                if(flashLife==0) bolt.enabled=branch.enabled=false;
            }
        }
        try { UpdateShafts(shafts.Value?cam:null); }
        catch(System.Exception ex) { shafts.Value=false; ClearShafts(); Logger.LogError(ex); }
    }

    void ClearSky()
    {
        stormClock.Reset();
        EndStrike();
        if(bolt) Destroy(bolt.gameObject);
        if(branch) Destroy(branch.gameObject);
        if(boltMat) Destroy(boltMat);
        ClearShafts();
    }
}
