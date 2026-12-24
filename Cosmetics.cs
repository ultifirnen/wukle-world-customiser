using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using BepInEx.Configuration;
using System.Collections.Generic;

public sealed partial class WorldCustomizer
{
    ConfigEntry<bool> ornament;
    ConfigEntry<int> style;
    ConfigEntry<float> artRadius,artPower,artSpeed;
    ConfigEntry<Color> artColor;

    void BindArt()
    {
        customTitle=Config.Bind("Menu","CustomTitle",true,"Animate the game menu");
        menuTint=Config.Bind("Menu","Accent",mint,"UI accent");
        motion=Range("Menu","Motion",1,0,2);
        ornament=Config.Bind("Glow","Enabled",false,"Hand glow");
        style=Config.Bind("Glow","Style",0,new ConfigDescription("Outline, pulse, RGB",new AcceptableValueRange<int>(0,2)));
        artRadius=Range("Glow","Radius",.73f,.25f,1.7f);
        artPower=Range("Glow","Power",1.3f,.1f,5);
        artSpeed=Range("Glow","Speed",.6f,0,3);
        artColor=Config.Bind("Glow","Tint",new Color(.6f,.37f,1),"Glow tint");
    }

    void TickArt(Camera cam)
    {
        if(cam && ornament.Value)
        {
            try { TickHands(); }
            catch(System.Exception ex) { ornament.Value=false; Logger.LogError(ex); }
        }
        else if(handsFx.Count>0) ClearHands();
    }

    sealed class HandFx
    {
        public SpriteRenderer source,edge;
        public Sprite previous;
        public void DestroyFx()
        {
            if(edge) { edge.enabled=false; Object.Destroy(edge.gameObject); }
        }
    }

    readonly List<HandFx> handsFx=new List<HandFx>();
    readonly HashSet<SpriteRenderer> liveHands=new HashSet<SpriteRenderer>();
    readonly Dictionary<Sprite,Sprite> outlines=new Dictionary<Sprite,Sprite>();
    Material edgeMaterial;
    float nextHandCheck;
    int visibleHands,edgeWidth;

    void ClearOutlines()
    {
        foreach(var sprite in outlines.Values)
            if(sprite) { Destroy(sprite.texture); Destroy(sprite); }
        outlines.Clear();
    }

    void ClearHands()
    {
        foreach(var fx in handsFx) fx.DestroyFx();
        handsFx.Clear(); liveHands.Clear();
        ClearOutlines();
        if(edgeMaterial) Destroy(edgeMaterial);
        visibleHands=0;
        nextHandCheck=0;
    }

    // Sample only the current sprite's triangles, including tightly packed/rotated atlases.
    // The mask contains no artwork or opaque pixels inside the hand.
    Sprite Outline(Sprite sprite)
    {
        Sprite cached;
        if(outlines.TryGetValue(sprite,out cached)) return cached;
        if(outlines.Count>=48) ClearOutlines();
        int pad=edgeWidth+2,w,h;
        float unit;
        int[] dist=HandMask(sprite,pad,out w,out h,out unit);
        if(dist==null) return null;
        for(int pass=0;pass<2;pass++)
        {
            int dir=pass==0?1:-1;
            for(int j=1;j<h-1;j++) for(int k=1;k<w-1;k++)
            {
                int i=pass==0?j*w+k:w*h-1-j*w-k;
                int n=i-dir*w;
                dist[i]=Mathf.Min(dist[i],Mathf.Min(3+Mathf.Min(dist[i-dir],dist[n]),4+Mathf.Min(dist[n-1],dist[n+1])));
            }
        }
        Color32[] mask=new Color32[w*h];
        for(int i=0;i<mask.Length;i++)
        {
            float alpha=dist[i]==0?0:Mathf.Clamp01(1-(dist[i]-3)/(3f*edgeWidth));
            mask[i]=new Color32(255,255,255,(byte)(255*alpha*alpha));
        }
        var texture=new Texture2D(w,h,TextureFormat.RGBA32,false);
        texture.wrapMode=TextureWrapMode.Clamp;
        texture.SetPixels32(mask); texture.Apply(false,true);
        var outline=Sprite.Create(texture,new Rect(0,0,w,h),new Vector2(.5f,.5f),unit,0,SpriteMeshType.FullRect);
        outlines[sprite]=outline;
        return outline;
    }

    const int MaskSize=160;
    const int MaskPixels=MaskSize*MaskSize;
    readonly Dictionary<Sprite,byte[]> alphaCache=new Dictionary<Sprite,byte[]>();
    readonly HashSet<Sprite> reading=new HashSet<Sprite>();
    bool forceSync;
    int maskGeneration;

    void StoreAlpha(Sprite sprite,Color32[] pixels)
    {
        if(alphaCache.Count>=48) alphaCache.Clear();
        var alpha=new byte[MaskPixels];
        for(int i=0;i<alpha.Length;i++) alpha[i]=pixels[i].a;
        alphaCache[sprite]=alpha;
    }

    void UseSyncMasks()
    {
        if(!forceSync) Logger.LogWarning("Async hand readback unavailable, using synchronous cache");
        forceSync=true;
    }

    void RequestAlpha(Sprite sprite,RenderTexture rt)
    {
        int generation=maskGeneration;
        reading.Add(sprite);
        AsyncGPUReadback.Request(rt,0,TextureFormat.RGBA32,request=>
        {
            try
            {
                if(generation!=maskGeneration || !sprite) return;
                if(request.hasError) { UseSyncMasks(); return; }
                var data=request.GetData<Color32>();
                if(data.Length!=MaskPixels) { UseSyncMasks(); return; }
                var alpha=new byte[MaskPixels];
                for(int i=0;i<alpha.Length;i++) alpha[i]=data[i].a;
                if(alphaCache.Count>=48) alphaCache.Clear();
                alphaCache[sprite]=alpha;
            }
            catch(System.Exception) { UseSyncMasks(); }
            finally
            {
                if(generation==maskGeneration) reading.Remove(sprite);
                RenderTexture.ReleaseTemporary(rt);
            }
        });
    }

    byte[] ReadAlpha(Sprite sprite,Vector2 span,Vector2 lo)
    {
        byte[] cached;
        if(alphaCache.TryGetValue(sprite,out cached)) return cached;
        var backup=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(MaskSize,MaskSize,0,RenderTextureFormat.ARGB32);
        bool pending=false;
        Texture2D scratch=null;
        try
        {
            Graphics.Blit(sprite.texture,rt,span,lo);
            if(!forceSync && SystemInfo.supportsAsyncGPUReadback)
            {
                try { RequestAlpha(sprite,rt); pending=true; return null; }
                catch(System.Exception) { reading.Remove(sprite); UseSyncMasks(); }
            }
            RenderTexture.active=rt;
            scratch=new Texture2D(MaskSize,MaskSize,TextureFormat.RGBA32,false);
            scratch.ReadPixels(new Rect(0,0,MaskSize,MaskSize),0,0,false);
            StoreAlpha(sprite,scratch.GetPixels32());
            return alphaCache[sprite];
        }
        finally
        {
            RenderTexture.active=backup;
            if(!pending) RenderTexture.ReleaseTemporary(rt);
            if(scratch) Destroy(scratch);
        }
    }

    int[] HandMask(Sprite sprite,int pad,out int w,out int h,out float unit)
    {
        w=h=0; unit=1;
        if(reading.Contains(sprite)) return null;
        var vertices=sprite.vertices;
        var uv=sprite.uv;
        var triangles=sprite.triangles;
        if(vertices.Length<3 || !sprite.texture) return null;
        Vector2 lo=uv[0],hi=lo;
        for(int i=1;i<uv.Length;i++) { lo=Vector2.Min(lo,uv[i]); hi=Vector2.Max(hi,uv[i]); }
        Vector2 span=hi-lo;
        if(span.x<=0 || span.y<=0) return null;
        const int res=MaskSize;
        byte[] alpha=ReadAlpha(sprite,span,lo);
        if(alpha==null) return null;
        Bounds bounds=sprite.bounds;
        unit=res/Mathf.Max(.001f,bounds.size.x,bounds.size.y);
        w=Mathf.CeilToInt(bounds.size.x*unit)+2*pad; h=Mathf.CeilToInt(bounds.size.y*unit)+2*pad;
        Vector2 origin=(Vector2)bounds.min*unit-Vector2.one*pad;
        for(int i=0;i<vertices.Length;i++)
        {
            vertices[i]=vertices[i]*unit-origin;
            uv[i]=new Vector2((uv[i].x-lo.x)/span.x,(uv[i].y-lo.y)/span.y);
        }
        int[] dist=new int[w*h];
        for(int i=0;i<dist.Length;i++) dist[i]=999;
        for(int i=0;i<triangles.Length;i+=3)
        {
            int ia=triangles[i],ib=triangles[i+1],ic=triangles[i+2];
            Vector2 a=vertices[ia],b=vertices[ib],c=vertices[ic],u=b-a,v=c-a;
            float det=u.x*v.y-u.y*v.x;
            if(Mathf.Abs(det)<.00001f) continue;
            int x0=Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x))),x1=Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x)));
            int y0=Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y))),y1=Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y)));
            for(int y=y0;y<y1;y++) for(int x=x0;x<x1;x++)
            {
                float dx=x+.5f-a.x,dy=y+.5f-a.y;
                float s=(dx*v.y-dy*v.x)/det,t=(dy*u.x-dx*u.y)/det;
                if(s<0 || t<0 || s+t>1) continue;
                Vector2 z=uv[ia]*(1-s-t)+uv[ib]*s+uv[ic]*t;
                int index=Mathf.Clamp((int)(z.y*res),0,res-1)*res+Mathf.Clamp((int)(z.x*res),0,res-1);
                if(alpha[index]>20) dist[y*w+x]=0;
            }
        }
        RememberWrist(sprite,dist,w,h,pad,unit);
        return dist;
    }

    void TickHands()
    {
        int width=Mathf.Clamp(Mathf.RoundToInt(artRadius.Value*5),2,9);
        if(width!=edgeWidth && drag==0) { edgeWidth=width; ClearOutlines(); }
        if(edgeWidth==0) edgeWidth=width;
        if(Time.unscaledTime>=nextHandCheck)
        {
            nextHandCheck=Time.unscaledTime+.25f;
            liveHands.Clear();
            var manager=CL_GameManager.gMan;
            var player=manager?manager.localPlayer:null;
            if(player && player.hands!=null)
                foreach(var hand in player.hands)
                    if(hand!=null && hand.handSprite) liveHands.Add(hand.handSprite);
            for(int j=handsFx.Count-1;j>=0;j--)
                if(!handsFx[j].source || !handsFx[j].edge || !liveHands.Contains(handsFx[j].source))
                { handsFx[j].DestroyFx(); handsFx.RemoveAt(j); }
            foreach(var src in liveHands)
            {
                bool found=false;
                foreach(var item in handsFx) if(item.source==src) { found=true; break; }
                if(found) continue;
                if(!edgeMaterial)
                {
                    var shader=OutlineProgram();
                    if(!shader || !shader.isSupported) throw new System.InvalidOperationException("Sprite shader unavailable");
                    edgeMaterial=new Material(shader);
                }
                var obj=new GameObject("WC / Hand outline");
                obj.transform.SetParent(src.transform,false);
                var edge=obj.AddComponent<SpriteRenderer>();
                edge.sharedMaterial=edgeMaterial;
                handsFx.Add(new HandFx{source=src,edge=edge});
            }
        }
        if(gpuOutline && edgeMaterial && !Mathf.Approximately(edgeMaterial.GetFloat("_Width"),edgeWidth*.5f))
            edgeMaterial.SetFloat("_Width",edgeWidth*.5f);
        visibleHands=0;
        float phase=Time.unscaledTime*artSpeed.Value*3;
        foreach(var fx in handsFx)
        {
            var source=fx.source; var r=fx.edge;
            if(!r) continue;
            if(!source || !source.enabled || source.forceRenderingOff || !source.gameObject.activeInHierarchy ||
                !source.sprite || source.color.a<.01f)
            {
                if(r.enabled) r.enabled=false;
                continue;
            }
            if(fx.previous!=source.sprite || !r.sprite || r.flipX!=source.flipX || r.flipY!=source.flipY)
            {
                fx.previous=source.sprite;
                r.sprite=gpuOutline?fx.previous:Outline(fx.previous);
                if(!r.sprite) { r.enabled=false; continue; }
                r.flipX=source.flipX; r.flipY=source.flipY;
                Vector3 center=source.sprite.bounds.min;
                center.x+=r.sprite.bounds.extents.x-(edgeWidth+2)/r.sprite.pixelsPerUnit;
                center.y+=r.sprite.bounds.extents.y-(edgeWidth+2)/r.sprite.pixelsPerUnit;
                if(r.flipX) center.x=-center.x;
                if(r.flipY) center.y=-center.y;
                center.z=0;
                r.transform.localPosition=gpuOutline?Vector3.zero:center;
            }
            if(r.gameObject.layer!=source.gameObject.layer) r.gameObject.layer=source.gameObject.layer;
            if(r.sortingLayerID!=source.sortingLayerID) r.sortingLayerID=source.sortingLayerID;
            int order=Mathf.Clamp(source.sortingOrder+(gpuOutline?1:-1),-32768,32767);
            if(r.sortingOrder!=order) r.sortingOrder=order;
            if(r.maskInteraction!=source.maskInteraction) r.maskInteraction=source.maskInteraction;
            Color tint=artColor.Value;
            if(style.Value==2)
            {
                float h,s,v;
                Color.RGBToHSV(tint,out h,out s,out v);
                tint=Color.HSVToRGB(Mathf.Repeat(h+phase*.06f,1),Mathf.Max(.72f,s),v);
            }
            float pulse=style.Value==1?.8f+.2f*Mathf.Sin(phase):1;
            tint.a=.72f*(1-Mathf.Exp(-.65f*artPower.Value))*pulse*Mathf.Clamp01(source.color.a);
            if(r.color!=tint) r.color=tint;
            if(!r.enabled) r.enabled=true;
            visibleHands++;
        }
    }

    ConfigEntry<bool> customTitle;
    ConfigEntry<Color> menuTint;
    ConfigEntry<float> motion;
    float nextTitleCheck;
    MenuManager titleRoot;
    readonly List<TitleButton> titleButtons=new List<TitleButton>();

    sealed class TitleButton
    {
        public RectTransform root;
        public Image panel,strip,underline;
        public Vector3 initial;
        public float enter,hover;
        public bool wasVisible;
    }

    static Image Decor(Transform parent,string name)
    {
        var obj=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),typeof(Image),typeof(LayoutElement));
        obj.layer=parent.gameObject.layer;
        obj.transform.SetParent(parent,false);
        obj.GetComponent<LayoutElement>().ignoreLayout=true;
        var image=obj.GetComponent<Image>();
        image.raycastTarget=false;
        var rect=image.rectTransform;
        rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
        rect.offsetMin=rect.offsetMax=Vector2.zero;
        return image;
    }

    void ClearTitle()
    {
        foreach(var b in titleButtons)
        {
            if(b.root) b.root.localScale=b.initial;
            if(b.panel) Destroy(b.panel.gameObject);
        }
        titleButtons.Clear();
        titleRoot=null;
        nextTitleCheck=0;
    }

    void StyleTitle()
    {
        if(!active.Value)
        {
            if(titleButtons.Count!=0 || titleRoot) ClearTitle();
            return;
        }
        if(!customTitle.Value && titleButtons.Count!=0) ClearTitle();
        float now=Time.unscaledTime;
        if(now>=nextTitleCheck)
        {
            if(!titleRoot || !titleRoot.isActiveAndEnabled)
            {
                ClearTitle();
                var manager=CL_GameManager.gMan;
                if(!manager || !manager.localPlayer || !WorldLoader.isLoaded)
                    titleRoot=Object.FindFirstObjectByType<MenuManager>();
            }
            nextTitleCheck=now+1;
            if(customTitle.Value && titleRoot && titleRoot.menu && titleRoot.menu.menuButtons!=null)
            {
                foreach(var button in titleRoot.menu.menuButtons)
                {
                    if(!button) continue;
                    var root=button.transform as RectTransform;
                    if(!root || titleButtons.Exists(item=>item.root==root)) continue;
                    var b=new TitleButton{root=root,initial=root.localScale};
                    titleButtons.Add(b);
                    b.panel=Decor(root,"WC / Button");
                    b.panel.transform.SetAsFirstSibling();
                    b.strip=Decor(b.panel.transform,"Accent");
                    b.underline=Decor(b.panel.transform,"Sweep");
                    b.strip.rectTransform.anchorMax=new Vector2(0,1);
                    b.strip.rectTransform.sizeDelta=new Vector2(4,0);
                    b.strip.rectTransform.anchoredPosition=new Vector2(2,0);
                    b.underline.rectTransform.sizeDelta=new Vector2(0,2);
                    b.underline.rectTransform.anchoredPosition=new Vector2(0,1);
                }
            }
        }
        for(int i=0;i<titleButtons.Count;i++)
        {
            var b=titleButtons[i];
            if(!b.root || !b.panel) continue;
            if(!b.root.gameObject.activeInHierarchy) { b.wasVisible=false; continue; }
            if(!b.wasVisible)
            {
                b.enter=now+Mathf.Min(i,8)*.047f;
                b.wasVisible=true;
            }
            float speed=motion.Value;
            float t=speed==0?1:Mathf.SmoothStep(0,1,(now-b.enter)*3.6f*speed);
            Canvas canvas=b.panel.canvas;
            Camera uiCam=canvas && canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
            bool hover=!open && RectTransformUtility.RectangleContainsScreenPoint(b.root,uiMouse,uiCam);
            b.hover=Mathf.MoveTowards(b.hover,hover?1:0,speed==0?1:Time.unscaledDeltaTime*7*speed);
            float h=Mathf.SmoothStep(0,1,b.hover);
            b.root.localScale=b.initial*(.86f+.14f*t+.035f*h);
            Color c=accent;
            Color bg=Color.Lerp(new Color(.03f,.035f,.09f),c,.12f+.55f*h);
            bg.a=(.47f+.12f*h)*t; b.panel.color=bg;
            c.a=t*(.65f+.35f*h);
            b.strip.color=c; b.underline.color=c;
            b.underline.rectTransform.anchorMax=new Vector2(t*(.14f+.86f*h),0);
        }
    }
}
