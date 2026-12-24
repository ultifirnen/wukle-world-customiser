using BepInEx.Configuration;
using UnityEngine;
using System.Collections.Generic;

public sealed partial class WorldCustomizer
{
    ConfigEntry<bool> wrist,wristGlow;
    ConfigEntry<Color> wristTint;
    ConfigEntry<float> wristSize,wristOffset,wristSpin,wristPower,wristPulse,wristHalo;
    // Row zero is symmetric, rows one and two are per-hand corrections.
    readonly ConfigEntry<float>[,] placement=new ConfigEntry<float>[3,6];
    void BindBracelets()
    {
        string[] targets={"Pair","Left","Right"};
        string[] axes={"X","Y","Z","Diagonal","Pitch","Yaw"};
        for(int i=0;i<3;i++) for(int j=0;j<axes.Length;j++)
        {
            float limit=j==5?180:j==4?60:1;
            placement[i,j]=Range("SigilPosition",targets[i]+axes[j],0,-limit,limit);
        }
        wrist=Config.Bind("Bracelets","Enabled",true,"Floating wrist pentagrams");
        wristTint=Config.Bind("Bracelets","Tint",new Color(1,.52f,.18f),"Sigil color");
        wristSize=Range("Bracelets","Scale",.49f,.18f,.85f);
        wristOffset=Range("Bracelets","Offset",.16f,0,.65f);
        wristSpin=Range("Bracelets","Rotation",12,-90,90);
        wristGlow=Config.Bind("Bracelets","Glow",true,"Local bloom");
        wristPower=Range("Bracelets","Power",.56f,0,1);
        wristHalo=Range("Bracelets","Halo",.62f,0,1);
        wristPulse=Range("Bracelets","Pulse",.55f,0,3);
    }

    // Each row stores the midpoint and width of its longest run (bridging the dithered wrist fade), in sprite units.
    readonly Dictionary<Sprite,Vector2[]> wristRows=new Dictionary<Sprite,Vector2[]>();

    void RememberWrist(Sprite sprite,int[] mask,int w,int h,int pad,float unit)
    {
        if(wristRows.ContainsKey(sprite)) return;
        if(wristRows.Count>=64) wristRows.Clear();
        var rows=new Vector2[h-2*pad];
        for(int row=0;row<rows.Length;row++)
        {
            int best=0,start=0,first=pad,last=pad-1;
            for(int x=pad;x<w-pad;x++)
            {
                if(mask[(row+pad)*w+x]!=0) continue;
                if(x-last>4 || last<pad) first=x;
                last=x;
                if(x-first+1>best) { best=x-first+1; start=first-pad; }
            }
            rows[row]=new Vector2(sprite.bounds.min.x+(start+best*.5f)/unit,best/unit);
        }
        wristRows.Add(sprite,rows);
    }

    bool FitWrist(SpriteRenderer hand,Transform mount,Camera cam,int index)
    {
        var sprite=hand.sprite;
        Vector2[] rows;
        if(!wristRows.TryGetValue(sprite,out rows)) return false;
        if(rows.Length<4) return false;
        int lo=0,hi=rows.Length-1;
        float cutoff=sprite.bounds.size.x*.065f;
        while(lo<hi && rows[lo].y<cutoff) lo++;
        while(hi>lo && rows[hi].y<cutoff) hi--;
        if(hi-lo<3) return false;
        int row=lo+Mathf.RoundToInt((hi-lo)*wristOffset.Value);
        int delta=Mathf.Max(1,(hi-lo)/18);
        int a=Mathf.Max(lo,row-delta),b=Mathf.Min(hi,row+delta);
        Vector2 fit=(rows[a]+2*rows[row]+rows[b])*.25f;
        if(fit.y<cutoff) return false;
        float step=sprite.bounds.size.y/rows.Length;
        float xSign=hand.flipX?-1:1,ySign=hand.flipY?-1:1;
        // A sprite can have an arbitrary Z scale. Use only its visible XY plane.
        var tr=hand.transform;
        var center=tr.TransformPoint(new Vector3(xSign*fit.x,ySign*(sprite.bounds.min.y+(row+.5f)*step),0));
        Vector3 screen=cam.WorldToScreenPoint(center);
        if(screen.z<=cam.nearClipPlane) return false;
        Vector3 dx=tr.TransformVector(Vector3.right*xSign);
        Vector3 dy=tr.TransformVector(Vector3.up*ySign);
        float slope=Mathf.Clamp((rows[b].x-rows[a].x)/((b-a)*step),-.8f,.8f);
        Vector2 axis=cam.WorldToScreenPoint(center+(dy+dx*slope)*step*delta)-screen;
        if(axis.sqrMagnitude<.00001f) return false;
        axis.Normalize();
        Vector2 across=new Vector2(axis.y,-axis.x);
        Vector2 span=cam.WorldToScreenPoint(center+dx*(fit.y*.5f))-cam.WorldToScreenPoint(center-dx*(fit.y*.5f));
        float length=Vector2.Distance(cam.WorldToScreenPoint(center+dy*((hi-row)*step)),
                                      cam.WorldToScreenPoint(center-dy*((row-lo)*step)));
        float width=Mathf.Min(Mathf.Abs(Vector2.Dot(span,across)),length*.46f);
        if(width<1) return false;
        float pixels=width*.82f*(1+.72f*(wristSize.Value-.49f));

        // X and Y use projected wrist widths. The global X control moves the
        // signs apart symmetrically; individual X always increases to the right.
        float offsetX=placement[index+1,0].Value+(index==0?-1:1)*placement[0,0].Value;
        float offsetY=placement[index+1,1].Value+placement[0,1].Value;
        float offsetZ=placement[index+1,2].Value+placement[0,2].Value;
        screen.x+=width*offsetX;
        screen.y+=width*offsetY;
        center=cam.ScreenToWorldPoint(screen);

        // Aim the sigil along the view ray so depth cannot move it toward a screen corner.
        Vector3 normal=cam.orthographic?cam.transform.forward:(center-cam.transform.position).normalized;
        Vector3 right=cam.ScreenToWorldPoint(screen+new Vector3(across.x,across.y,0)*pixels)-center;
        right-=normal*Vector3.Dot(right,normal);
        float radius=right.magnitude;
        if(radius<.000001f) return false;
        Vector3 up=Vector3.Cross(normal,right).normalized;
        // Shift along the view ray without moving the projected centre.
        float distance=screen.z-cam.nearClipPlane;
        float shift=Mathf.Clamp(offsetZ*radius,-distance*.7f,distance*.7f);
        center-=normal*shift;
        float clearance=distance-shift*Vector3.Dot(normal,cam.transform.forward);
        // Camera-local 45 degree movement is independent of the wrist pose and the view ray.
        float diagonal=placement[0,3].Value+placement[index+1,3].Value;
        float travel=Mathf.Max(-clearance*.7f,diagonal*radius*.70710678f);
        center+=(cam.transform.forward-cam.transform.up)*travel;
        clearance+=travel;
        float pitch=Mathf.Clamp(placement[0,4].Value+placement[index+1,4].Value,-60,60);
        float depth=Mathf.Min(radius,clearance*.36f);
        mount.position=center;
        mount.rotation=Quaternion.AngleAxis(pitch,cam.transform.right)*Quaternion.LookRotation(normal,up)
            *Quaternion.AngleAxis(sigils[index].yaw,Vector3.up);
        mount.localScale=new Vector3(radius,radius,depth)*(1+.10f*sigils[index].impulse);
        return true;
    }

    void PlaceSigils(Camera cam)
    {
        if(!active.Value || !wrist.Value || !inRun || !actor || cam.cameraType!=CameraType.Game) return;
        if(cam!=actor.inventoryCam && cam!=actor.overlayCam && cam!=actor.cam && cam!=Camera.main) return;
        for(int i=0;i<sigils.Length;i++)
        {
            var sigil=sigils[i];
            if(sigil==null || !sigil.mount || !sigil.ready) continue;
            var src=sigil.source;
            if(!src || (cam.cullingMask & (1<<src.gameObject.layer))==0) continue;
            bool fit=src.enabled && src.sprite && !src.forceRenderingOff && src.gameObject.activeInHierarchy && FitWrist(src,sigil.mount,cam,i);
            if(sigil.mount.gameObject.activeSelf!=fit) sigil.mount.gameObject.SetActive(fit);
        }
    }

    // Each stroke is a ribbon on a tilted plane through the wrist. The two
    // halves have separate sorting orders because the hand writes no depth.
    const float RuneDepth=.85f*.62f;
    sealed class RuneLines
    {
        const int Capacity=72;
        readonly Vector3[] vertices=new Vector3[Capacity*4];
        public readonly Mesh mesh=new Mesh();
        int used,previous,fixedCount;
        readonly Color[] colors=new Color[Capacity*4];
        bool colored,dirty;
        Color left,right;
        float phase;

        public void Shade(bool enabled,Color a,Color b,float direction)
        {
            if(!enabled && !colored) return;
            if(enabled && colored && !dirty && left==a && right==b && phase==direction) return;
            if(enabled)
            {
                for(int k=0;k<previous;k++)
                    colors[k]=Color.Lerp(a,b,.5f+direction*vertices[k].x*.46f);
            }
            else for(int k=0;k<colors.Length;k++) colors[k]=Color.white;
            mesh.colors=colors;
            colored=enabled; dirty=false;
            left=a; right=b; phase=direction;
        }

        public void Rebuild() { used=fixedCount=0; }
        public void FreezePrefix() { fixedCount=used; }

        public RuneLines()
        {
            var uv=new Vector2[vertices.Length];

            var tri=new int[Capacity*6];
            for(int i=0;i<Capacity;i++)
            {
                int k=i*4,t=i*6;
                uv[k]=uv[k+1]=Vector2.zero;
                uv[k+2]=uv[k+3]=Vector2.up;
                for(int j=0;j<4;j++) colors[k+j]=Color.white;
                tri[t]=k; tri[t+1]=k+1; tri[t+2]=k+2;
                tri[t+3]=k; tri[t+4]=k+2; tri[t+5]=k+3;
            }
            mesh.MarkDynamic();
            mesh.vertices=vertices;
            mesh.colors=colors;
            mesh.uv=uv;
            mesh.triangles=tri;
            mesh.bounds=new Bounds(Vector3.zero,new Vector3(3,3,3));
        }

        static Vector3 OnPlane(Vector2 p)
        {
            return new Vector3(p.x,p.y*.53f,p.y*RuneDepth);
        }

        public void Line(Vector2 a,Vector2 b,float width,bool upright=false)
        {
            var v=(b-a).normalized;
            var n=new Vector2(-v.y,v.x)*width;
            a-=v*.009f; b+=v*.009f;
            vertices[used++]=upright?(Vector3)(a-n):OnPlane(a-n);
            vertices[used++]=upright?(Vector3)(b-n):OnPlane(b-n);
            vertices[used++]=upright?(Vector3)(b+n):OnPlane(b+n);
            vertices[used++]=upright?(Vector3)(a+n):OnPlane(a+n);
        }

        public void Upload()
        {
            if(used<previous) System.Array.Clear(vertices,used,previous-used);
            mesh.vertices=vertices;
            dirty=true; previous=used;
            used=fixedCount;
        }
    }

    static Vector2 RunePoint(float degrees,float radius)
    {
        float a=degrees*Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(a)*radius,Mathf.Cos(a)*radius);
    }

    static void RuneStroke(Sigil fx,Vector2 a,Vector2 b,float width)
    {
        // A rotating stroke can cross the wrist plane. Split it at its current depth.
        float za=Vector2.Dot(fx.depthAxis,a),zb=Vector2.Dot(fx.depthAxis,b);
        if((za<0)!=(zb<0))
        {
            Vector2 cut=Vector2.Lerp(a,b,za/(za-zb));
            if((a-cut).sqrMagnitude>.000001f) fx.lines[za<0?1:0].Line(a,cut,width);
            if((b-cut).sqrMagnitude>.000001f) fx.lines[zb<0?1:0].Line(cut,b,width);
        }
        else fx.lines[za<0?1:0].Line(a,b,width);
    }

    static void DrawPentagram(Sigil fx,float rotation,float yaw,int symbol)
    {
        if(fx.symbol!=symbol) { fx.angle=float.NaN; fx.symbol=symbol; }
        if(fx.angle==rotation && fx.yaw==yaw) return;
        // Reuse the ring and rho vertices until the wrist yaw changes.
        if(float.IsNaN(fx.angle) || fx.yaw!=yaw)
        {
            fx.lines[0].Rebuild();
            fx.lines[1].Rebuild();
            fx.yaw=yaw;
            float radians=yaw*Mathf.Deg2Rad;
            fx.depthAxis=new Vector2(-Mathf.Sin(radians),RuneDepth*Mathf.Cos(radians));
            for(int i=0;i<64;i++)
                RuneStroke(fx,RunePoint(i*5.625f,1.04f),RunePoint((i+1)*5.625f,1.04f),.084f);
            // The rho turns with the mount, independently of the inner star.
            if(symbol==0)
            {
                var front=fx.lines[1];
                var offset=new Vector2(.01f,.026f);
                for(int i=0;i<18;i++)
                    front.Line(offset+RunePoint(i*20,.065f),offset+RunePoint((i+1)*20,.065f),.075f,true);
                front.Line(new Vector2(-.055f,.026f),new Vector2(-.055f,-.11f),.085f,true);
            }
            fx.lines[0].FreezePrefix();
            fx.lines[1].FreezePrefix();
        }
        fx.angle=rotation;
        if(symbol!=0) DrawSymbol(fx,rotation,symbol);
        else
        for(int i=0;i<5;i++)
        {
            float a=rotation+i*72;
            RuneStroke(fx,RunePoint(a,.97f),RunePoint(a+144,.97f),.115f);
            RuneStroke(fx,RunePoint(a,1.02f),RunePoint(a,1.13f),.095f);
        }
        fx.lines[0].Upload();
        fx.lines[1].Upload();
    }

    static Texture2D StrokeTexture(bool glow)
    {
        var tex=new Texture2D(1,64,TextureFormat.RGBA32,false);
        tex.wrapMode=TextureWrapMode.Clamp;
        for(int i=0;i<64;i++)
        {
            float d=Mathf.Abs((i-31.5f)/31.5f);
            float alpha=glow?Mathf.Exp(-5*d*d):Mathf.Clamp01((.21f-d)*10);
            tex.SetPixel(0,i,new Color(1,1,1,alpha));
        }
        tex.Apply(false,true);
        return tex;
    }

    sealed class Sigil
    {
        public SpriteRenderer source;
        public Transform mount;
        public bool ready;
        public readonly MeshRenderer[] parts=new MeshRenderer[4];
        public readonly RuneLines[] lines={new RuneLines(),new RuneLines()};
        public float angle=float.NaN,yaw,impulse;
        public int symbol=-1,grip;
        public bool tracking;
        public float grabbedAt=float.NegativeInfinity;
        public Color lastTint;
        public float lastAlpha=-1,lastPower=-1,lastHalo=-1;
        public Vector2 depthAxis;
        public int layer=-1,sorting,order;
        public readonly MaterialPropertyBlock paint=new MaterialPropertyBlock();
    }
    readonly Sigil[] sigils=new Sigil[2];
    Texture2D lineTexture,haloTexture;
    Material sigilMaterial,sigilBloom;
    float wristAngle;

    void BuildSigils()
    {
        var shader=Shader.Find("Sprites/Default");
        if(!shader || !shader.isSupported) throw new System.InvalidOperationException("Missing pentagram shader");
        lineTexture=StrokeTexture(false);
        haloTexture=StrokeTexture(true);
        sigilMaterial=new Material(shader){mainTexture=lineTexture};
        sigilBloom=new Material(shader){mainTexture=haloTexture};
        Logger.LogInfo("Wrist pentagrams ready");
    }

    Sigil AttachSigil(SpriteRenderer source)
    {
        if(!sigilMaterial) BuildSigils();
        var sigil=new Sigil{source=source,mount=new GameObject("WC / Pentagram").transform};
        sigil.mount.gameObject.SetActive(false);
        DontDestroyOnLoad(sigil.mount.gameObject);
        for(int j=0;j<sigil.parts.Length;j++)
        {
            var obj=new GameObject("WC / Pentagram "+j);
            obj.transform.SetParent(sigil.mount,false);
            obj.AddComponent<MeshFilter>().sharedMesh=sigil.lines[j%2].mesh;
            var r=obj.AddComponent<MeshRenderer>();
            r.sharedMaterial=j<2?sigilBloom:sigilMaterial;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows=false;
            sigil.parts[j]=r;
        }
        return sigil;
    }

    void RemoveSigil(int i)
    {
        var old=sigils[i];
        if(old==null) return;
        if(old.mount) Destroy(old.mount.gameObject);
        foreach(var line in old.lines) Destroy(line.mesh);
        sigils[i]=null;
    }

    void UpdateBracelets()
    {
        try
        {
            bool show=active.Value && wrist.Value && inRun && actor && actor.hands!=null;
            if(show)
            {
                wristAngle=Mathf.Repeat(wristAngle+Time.deltaTime*wristSpin.Value,360);
            }
            for(int i=0;i<2;i++)
            {
                var src=show && i<actor.hands.Length && actor.hands[i]!=null?actor.hands[i].handSprite:null;
                if(sigils[i]!=null && (!sigils[i].mount || (src && sigils[i].source!=src))) RemoveSigil(i);
                if(sigils[i]!=null) sigils[i].ready=false;
                if(!src || !src.enabled || src.forceRenderingOff || !src.sprite || src.color.a<.01f ||
                    !src.gameObject.activeInHierarchy)
                {
                    if(sigils[i]!=null) sigils[i].tracking=false;
                    if(sigils[i]!=null && sigils[i].mount.gameObject.activeSelf) sigils[i].mount.gameObject.SetActive(false);
                    continue;
                }
                if(sigils[i]==null) sigils[i]=AttachSigil(src);
                var sigil=sigils[i];
                var held=actor.hands[i].handhold;
                int grip=held?held.GetInstanceID():0;
                if(!sigil.tracking || !gripPulse.Value) sigil.grabbedAt=float.NegativeInfinity;
                else if(grip!=0 && grip!=sigil.grip) sigil.grabbedAt=Time.time;
                sigil.tracking=true;
                sigil.grip=grip;
                float age=(Time.time-sigil.grabbedAt)/.36f;
                sigil.impulse=age<1?Mathf.Sin(Mathf.PI*age)*(1-age)*1.7f:0;
                if(!wristRows.ContainsKey(src.sprite))
                {
                    int w,h; float unit;
                    if(HandMask(src.sprite,2,out w,out h,out unit)==null)
                    { sigil.mount.gameObject.SetActive(false); continue; }
                }
                sigil.ready=true;
                // The hand is a transparent sprite. Split the ring so its rear arc is occluded.
                if(sigil.layer!=src.gameObject.layer || sigil.sorting!=src.sortingLayerID || sigil.order!=src.sortingOrder)
                {
                    sigil.layer=src.gameObject.layer;
                    sigil.sorting=src.sortingLayerID;
                    sigil.order=src.sortingOrder;
                    for(int j=0;j<sigil.parts.Length;j++)
                    {
                        var r=sigil.parts[j];
                        r.gameObject.layer=sigil.layer;
                        r.sortingLayerID=sigil.sorting;
                        r.sortingOrder=Mathf.Clamp(sigil.order+(j%2==0?-3:2)+j/2,-32768,32767);
                    }
                }
                float yaw=placement[0,5].Value+placement[i+1,5].Value;
                DrawPentagram(sigil,(i==0?1:-1)*wristAngle,yaw,runeKind.Value);
                float pulse=wristPulse.Value>0?.87f+.13f*Mathf.Cos(Time.time*wristPulse.Value*2*Mathf.PI):1;
                float power=wristGlow.Value?wristPower.Value*pulse:0;
                Color tint=Color.Lerp(wristTint.Value,Color.white,.38f*sigil.impulse);
                Color end=Color.Lerp(runeEnd.Value,Color.white,.38f*sigil.impulse);
                float direction=RuneDirection();
                for(int j=0;j<2;j++) sigil.lines[j].Shade(runeGradient.Value,tint,end,direction);
                if(runeGradient.Value) tint=Color.white;
                float alpha=src.color.a,halo=wristHalo.Value;
                if(sigil.lastTint==tint && sigil.lastAlpha==alpha && sigil.lastPower==power && sigil.lastHalo==halo) continue;
                sigil.lastTint=tint;
                sigil.lastAlpha=alpha;
                sigil.lastPower=power;
                sigil.lastHalo=halo;
                for(int j=0;j<sigil.parts.Length;j++)
                {
                    var r=sigil.parts[j];
                    Color color=tint;
                    if(j>=2) color=Color.Lerp(color,Color.white,.12f+.48f*power);
                    color.a=alpha*(j<2?halo*power*.48f:.94f);
                    if(r.enabled!=(color.a>.001f)) r.enabled=color.a>.001f;
                    if(!r.enabled) continue;
                    sigil.paint.SetColor("_Color",color);
                    r.SetPropertyBlock(sigil.paint);
                }
            }
        }
        catch(System.Exception ex) { wrist.Value=false; ClearBracelets(); Logger.LogError(ex); }
    }

    void ClearBracelets()
    {
        RemoveSigil(0); RemoveSigil(1);
        if(lineTexture) Destroy(lineTexture);
        if(haloTexture) Destroy(haloTexture);
        if(sigilMaterial) Destroy(sigilMaterial);
        if(sigilBloom) Destroy(sigilBloom);
        wristRows.Clear();
    }
}
