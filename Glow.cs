using BepInEx.Configuration;
using UnityEngine;

public sealed partial class WorldCustomizer
{
    ConfigEntry<bool> solid;
    ConfigEntry<float> radiance, spread;
    Mesh jewel;
    ParticleSystem halo;
    Material haloMat;
    Texture2D soft;
    readonly ParticleSystem.Particle[] halos=new ParticleSystem.Particle[600];
    bool wasSolid;

    // Two pyramids with a common polygonal waist. Alternating radii give stars and snow their points.
    Mesh Gem(int mode)
    {
        int n=new[]{12,4,10,8}[mode];
        float depth=new[]{.14f,.22f,.24f,.52f}[mode];
        var v=new Vector3[n+2];
        var colors=new Color[n+2];
        var tris=new int[n*6];
        v[n]=Vector3.forward*depth; v[n+1]=-v[n];
        colors[n]=Color.white; colors[n+1]=Color.gray;
        for(int i=0;i<n;i++)
        {
            float a=2*Mathf.PI*i/n;
            float radius=(mode==0 || mode==2) && i%2==1?.2f:.5f;
            v[i]=new Vector3(Mathf.Cos(a)*(mode==1?.48f:1),Mathf.Sin(a),0)*radius;
            colors[i]=Color.Lerp(Color.gray,Color.white,.55f+.4f*Mathf.Sin(a));
            int j=(i+1)%n,k=i*6;
            tris[k]=n; tris[k+1]=i; tris[k+2]=j;
            tris[k+3]=n+1; tris[k+4]=j; tris[k+5]=i;
        }
        Mesh mesh=new Mesh();
        mesh.vertices=v; mesh.colors=colors; mesh.triangles=tris;
        mesh.uv=new Vector2[n+2];
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    void ChangeGeometry(int mode)
    {
        var r=dust.GetComponent<ParticleSystemRenderer>();
        if(jewel) Destroy(jewel);
        if(solid.Value)
        {
            jewel=Gem(mode);
            r.renderMode=ParticleSystemRenderMode.Mesh;
            r.mesh=jewel;
            dustMaterial.mainTexture=Texture2D.whiteTexture;
        }
        else
        {
            r.renderMode=ParticleSystemRenderMode.Billboard;
            MakeSprite(mode);
        }
        previousKind=mode;
        wasSolid=solid.Value;
    }

    Texture2D SoftSpot()
    {
        if(soft) return soft;
        soft=new Texture2D(64,64,TextureFormat.RGBA32,false);
        soft.wrapMode=TextureWrapMode.Clamp;
        for(int y=0;y<64;y++) for(int x=0;x<64;x++)
        {
            float u=(x-31.5f)/32, v=(y-31.5f)/32;
            soft.SetPixel(x,y,new Color(1,1,1,Mathf.Exp(-6*(u*u+v*v))));
        }
        soft.Apply();
        return soft;
    }

    float lastPower=-1;
    bool haloVisible;
    void DrawGlow(int n)
    {
        float power=radiance.Value;
        if(lastPower!=power)
        {
            if(dustMaterial.HasProperty("_Color")) dustMaterial.SetColor("_Color",new Color(1+power,1+power,1+power,1));
            lastPower=power;
        }
        if(power<=0 || n==0)
        {
            if(halo && haloVisible) halo.Clear();
            haloVisible=false;
            return;
        }
        if(!halo)
        {
            var obj=new GameObject("WC / Bloom");
            obj.transform.SetParent(dust.transform,false);
            halo=obj.AddComponent<ParticleSystem>();
            halo.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=halo.main;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=halos.Length;
            var em=halo.emission; em.enabled=false;
            haloMat=new Material(dustMaterial);
            haloMat.mainTexture=SoftSpot();
            haloMat.renderQueue=2999;
            obj.GetComponent<ParticleSystemRenderer>().sharedMaterial=haloMat;
            if(haloMat.HasProperty("_Color")) haloMat.SetColor("_Color",Color.white);
            halo.Play();
        }
        haloVisible=true;
        float alpha=1-Mathf.Exp(-power*.6f), radius=spread.Value;
        for(int i=0;i<n;i++)
        {
            halos[i]=points[i];
            halos[i].rotation3D=Vector3.zero;
            halos[i].startSize*=radius;
            Color c=points[i].startColor;
            c.a*=alpha;
            halos[i].startColor=c;
        }
        halo.SetParticles(halos,n);
    }
}
