using BepInEx.Configuration;
using UnityEngine;

public sealed partial class WorldCustomizer
{
    ConfigEntry<int> runeKind;
    ConfigEntry<bool> runeGradient,gripPulse,traces;
    ConfigEntry<Color> runeEnd;
    ConfigEntry<float> runeRate,traceLife,traceWidth,traceAlpha;

    void BindHandStyle()
    {
        const string section="HandStyle";
        runeKind=Config.Bind(section,"Symbol",0,new ConfigDescription("Rho, compass, moon, hexagram",new AcceptableValueRange<int>(0,3)));
        runeGradient=Config.Bind(section,"Gradient",false,"Two-tone sigils");
        runeEnd=Config.Bind(section,"SecondColor",new Color(.92f,.16f,.45f),"Gradient end");
        runeRate=Range(section,"CyclesPerSecond",.18f,0,1);
        gripPulse=Config.Bind(section,"GripPulse",true,"Pulse on a new grip");
        traces=Config.Bind(section,"Trails",false,"Short hand trails");
        traceLife=Range(section,"Lifetime",.14f,.05f,.3f);
        traceWidth=Range(section,"Width",.06f,.01f,.16f);
        traceAlpha=Range(section,"Opacity",.42f,.05f,1);
        ConfigEntryBase[] extra={runeKind,runeGradient,runeEnd,runeRate,gripPulse,traces,traceLife,traceWidth,traceAlpha};
        int start=options.Length;
        System.Array.Resize(ref options,start+extra.Length);
        extra.CopyTo(options,start);
    }

    float RuneDirection()
    {
        return runeGradient.Value && runeRate.Value>0?Mathf.Cos(Time.time*runeRate.Value*2*Mathf.PI):1;
    }

    static void DrawSymbol(Sigil fx,float rotation,int symbol)
    {
        if(symbol==1)
        {
            for(int i=0;i<16;i++)
            {
                float a=rotation+i*22.5f;
                RuneStroke(fx,RunePoint(a,i%2==0?.97f:.4f),RunePoint(a+22.5f,i%2==0?.4f:.97f),.094f);
            }
        }
        else if(symbol==2)
        {
            // Both arcs share their tips. Flatten the inner arc along local X.
            Vector2 x=RunePoint(rotation+90,1);
            for(int i=0;i<16;i++)
            {
                float a=rotation-i*11.25f;
                Vector2 p=RunePoint(a,.92f),q=RunePoint(a-11.25f,.92f);
                RuneStroke(fx,p,q,.09f);
                RuneStroke(fx,p-.78f*x*Vector2.Dot(x,p),q-.78f*x*Vector2.Dot(x,q),.09f);
            }
        }
        else
        {
            for(int i=0;i<6;i++)
            {
                float a=rotation+i*60;
                RuneStroke(fx,RunePoint(a,.97f),RunePoint(a+120,.97f),.11f);
            }
        }
    }

    sealed class HandTrace
    {
        public LineRenderer line;
        public SpriteRenderer source;
        public readonly Vector3[] points=new Vector3[32];
        public readonly float[] times=new float[32];
        public int first,count;
        public void Reset()
        {
            first=count=0;
            if(line && line.enabled) line.enabled=false;
        }
    }
    readonly HandTrace[] handTraces={new HandTrace(),new HandTrace()};
    Material traceMaterial;

    void ClearTraces()
    {
        foreach(var t in handTraces)
        {
            t.Reset();
            if(t.line) Destroy(t.line.gameObject);
            t.line=null; t.source=null;
        }
        if(traceMaterial) Destroy(traceMaterial);
        traceMaterial=null;
    }

    static bool ShowsLayer(Camera cam,int layer)
    {
        return cam && cam.isActiveAndEnabled && (cam.cullingMask & (1<<layer))!=0;
    }

    void UpdateTraces()
    {
        try
        {
            bool show=traces.Value && active.Value && inRun && actor && actor.hands!=null && Time.deltaTime>0;
            for(int i=0;i<2;i++)
            {
                var t=handTraces[i];
                var src=show && i<actor.hands.Length && actor.hands[i]!=null?actor.hands[i].handSprite:null;
                if(!src || !src.sprite || !src.enabled || src.forceRenderingOff || !src.gameObject.activeInHierarchy || src.color.a<.01f)
                { if(t.count!=0) t.Reset(); continue; }
                int layer=src.gameObject.layer;
                var cam=ShowsLayer(actor.inventoryCam,layer)?actor.inventoryCam:
                        ShowsLayer(actor.overlayCam,layer)?actor.overlayCam:actor.cam;
                if(!ShowsLayer(cam,layer)) { t.Reset(); continue; }
                if(!t.line)
                {
                    if(!traceMaterial) traceMaterial=new Material(Shader.Find("Sprites/Default"));
                    t.line=new GameObject("WC / Hand trail").AddComponent<LineRenderer>();
                    t.line.enabled=false;
                    t.line.useWorldSpace=false;
                    t.line.sharedMaterial=traceMaterial;
                    t.line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    t.line.receiveShadows=false;
                    t.line.numCapVertices=2;
                }
                var line=t.line;
                if(t.source!=src || line.transform.parent!=cam.transform)
                {
                    t.Reset();
                    t.source=src;
                    line.transform.SetParent(cam.transform,false);
                }
                line.gameObject.layer=layer;
                line.sortingLayerID=src.sortingLayerID;
                line.sortingOrder=Mathf.Max(-32768,src.sortingOrder-4);
                // Keep history in view space so camera motion alone leaves no streak.
                var bounds=src.sprite.bounds;
                Vector3 p=bounds.center;
                p.y-=bounds.size.y*.23f;
                if(src.flipX) p.x=-p.x;
                if(src.flipY) p.y=-p.y;
                p=cam.transform.InverseTransformPoint(src.transform.TransformPoint(p));
                float size=cam.transform.InverseTransformVector(src.transform.TransformVector(Vector3.right*bounds.size.x)).magnitude;
                if(size<=0 || p.z<=0) { t.Reset(); continue; }
                DrawTrace(t,p,size,src.color.a);
            }
        }
        catch(System.Exception ex) { traces.Value=false; ClearTraces(); Logger.LogError(ex); }
    }

    void DrawTrace(HandTrace t,Vector3 p,float size,float alpha)
    {
        float now=Time.time;
        int n=t.points.Length;
        while(t.count>0 && now-t.times[t.first]>traceLife.Value)
        { t.first=(t.first+1)%n; t.count--; }
        int last=(t.first+t.count+n-1)%n;
        float distance=(p-t.points[last]).magnitude/size;
        if(t.count>0 && distance>1.5f) t.Reset();
        if(t.count<n && (t.count==0 || (now-t.times[last]>=.01f && distance>.015f)))
        {
            int k=(t.first+t.count)%n;
            t.points[k]=p; t.times[k]=now;
            t.count++;
        }
        var line=t.line;
        if(t.count<2) { line.enabled=false; return; }
        line.positionCount=t.count;
        for(int j=0;j<t.count;j++) line.SetPosition(j,t.points[(t.first+j)%n]);
        line.startWidth=0;
        line.endWidth=size*traceWidth.Value;
        Color a=runeGradient.Value?runeEnd.Value:wristTint.Value,b=wristTint.Value;
        a.a=0;
        b.a=alpha*traceAlpha.Value*Mathf.Clamp01(1-(now-t.times[(t.first+t.count-1)%n])/traceLife.Value);
        line.startColor=a; line.endColor=b;
        line.enabled=true;
    }

    int styleTab;
    static readonly string[] symbolNames={"Звезда ρ","Компас","Полумесяц","Гексаграмма"};
    void StylePanel()
    {
        Text(0,0,350,"Косметика рук",ink,18,false,true);
        if(Button(0,40,132,"Знак",styleTab==0)) styleTab=0;
        if(Button(142,40,132,"Градиент",styleTab==1)) styleTab=1;
        if(Button(284,40,132,"Движение",styleTab==2)) styleTab=2;
        GUI.BeginGroup(new Rect(84,84,248,281));
        card=3;
        if(styleTab==0)
        {
            for(int i=0;i<symbolNames.Length;i++)
                if(Button(3+i%2*124,i/2*37,118,symbolNames[i],runeKind.Value==i))
                { runeKind.Value=i; Edited(3); }
            Swatch(78,"Цвет знака",wristTint);
            wristSize.Value=Bar(118,"Радиус",wristSize.Value,.18f,.85f);
            wristOffset.Value=Bar(171,"По запястью",wristOffset.Value,0,.65f);
            wristSpin.Value=Bar(224,"Вращение, °/с",wristSpin.Value,-90,90);
        }
        else if(styleTab==1)
        {
            bool enabled=Switch(3,"Два цвета",runeGradient.Value);
            if(enabled && !runeGradient.Value) Edited(3);
            runeGradient.Value=enabled;
            Swatch(45,"Основной",wristTint);
            Swatch(86,"Второй",runeEnd);
            float speed=Bar(136,"Перелив, Гц",runeRate.Value,0,1);
            if(speed!=runeRate.Value) runeGradient.Value=true;
            runeRate.Value=speed;
            float dir=RuneDirection();
            for(int j=0;j<32;j++)
            {
                Color c=Color.Lerp(wristTint.Value,runeEnd.Value,.5f+dir*(j/31f-.5f));
                Fill(new Rect(16+j*6.75f,197,7,14),enabled?c:wristTint.Value,0);
            }
            Text(0,226,248,"При 0 Гц цвет неподвижен",muted,13,true);
        }
        else
        {
            bool pulse=Switch(3,"Импульс при зацепе",gripPulse.Value);
            if(pulse && !gripPulse.Value) Edited(3);
            gripPulse.Value=pulse;
            card=23;
            traces.Value=Switch(48,"Следы рук",traces.Value);
            traceLife.Value=Bar(96,"Длина следа, с",traceLife.Value,.05f,.3f);
            traceWidth.Value=Bar(154,"Ширина",traceWidth.Value,.01f,.16f);
            traceAlpha.Value=Bar(212,"Непрозрачность",traceAlpha.Value,.05f,1);
        }
        GUI.EndGroup();
        card=22;
    }
}
