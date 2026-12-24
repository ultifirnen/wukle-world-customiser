using UnityEngine;

public sealed partial class WorldCustomizer
{
    // Intersecting feathered slices give the beam depth, with ordinary scene depth testing.
    Mesh shaftMesh,sourceMesh;
    Material sourceMaterial;
    readonly Quaternion[] sourceAngles=new Quaternion[4];
    int shaftCount;
    Material shaftMaterial;
    Texture2D shaftFalloff;
    readonly Vector3[] shaftHeads=new Vector3[4];
    readonly float[] shaftSizes=new float[4];
    readonly MaterialPropertyBlock shaftPaint=new MaterialPropertyBlock();
    Vector3 shaftEye;
    M_Region shaftRegion;
    float shaftAngle,shaftRange,shaftFade;
    bool shaftReady;

    void BuildShafts()
    {
        var shader=Shader.Find("Sprites/Default");
        if(!shader || !shader.isSupported) throw new System.InvalidOperationException("Shaft shader unavailable");
        shaftFalloff=new Texture2D(64,64,TextureFormat.RGBA32,false);
        shaftFalloff.wrapMode=TextureWrapMode.Clamp;
        for(int y=0;y<64;y++) for(int x=0;x<64;x++)
        {
            float u=(x-31.5f)/31.5f,t=y/63f;
            float a=Mathf.Exp(-4*u*u)*Mathf.SmoothStep(0,1,t*9)*(1-Mathf.SmoothStep(0,1,t));
            shaftFalloff.SetPixel(x,y,new Color(1,1,1,a));
        }
        shaftFalloff.Apply(false,true);
        shaftMaterial=new Material(shader){mainTexture=shaftFalloff,renderQueue=2980};
        const int slices=6;
        var vertices=new Vector3[slices*4];
        var uv=new Vector2[vertices.Length];
        var colors=new Color[vertices.Length];
        var triangles=new int[slices*6];
        for(int i=0;i<slices;i++)
        {
            int v=i*4,k=i*6;
            Vector3 side=Quaternion.AngleAxis(i*180f/slices,Vector3.up)*Vector3.right;
            vertices[v]=-side*.32f; vertices[v+1]=side*.32f;
            vertices[v+2]=Vector3.down+side; vertices[v+3]=Vector3.down-side;
            uv[v]=Vector2.zero; uv[v+1]=Vector2.right; uv[v+2]=Vector2.one; uv[v+3]=Vector2.up;
            for(int j=0;j<4;j++) colors[v+j]=Color.white;
            triangles[k]=v; triangles[k+1]=v+1; triangles[k+2]=v+2;
            triangles[k+3]=v; triangles[k+4]=v+2; triangles[k+5]=v+3;
        }
        shaftMesh=new Mesh();
        shaftMesh.vertices=vertices;
        shaftMesh.uv=uv;
        shaftMesh.colors=colors;
        shaftMesh.triangles=triangles;
        shaftMesh.RecalculateBounds();
        sourceMaterial=new Material(shader){mainTexture=SoftSpot(),renderQueue=2981};
        sourceMesh=new Mesh();
        sourceMesh.vertices=new[]{new Vector3(-1,-1,0),new Vector3(1,-1,0),
            new Vector3(1,1,0),new Vector3(-1,1,0)};
        sourceMesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};
        sourceMesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
        sourceMesh.triangles=new[]{0,1,2,0,2,3};
        sourceMesh.RecalculateBounds();
    }

    void UpdateShafts(Camera cam)
    {
        if(!cam || rayPower.Value<=0) { shaftReady=false; return; }
        if(!shaftMesh) BuildShafts();
        Vector3 eye=cam.transform.position;
        Quaternion angle=Quaternion.AngleAxis(raySlant.Value,Vector3.forward);
        Vector3 dir=angle*Vector3.down;
        if(!shaftReady || (shaftEye-eye).sqrMagnitude>36 || shaftRegion!=region ||
            shaftAngle!=raySlant.Value || shaftRange!=rayLength.Value)
        {
            if(!shaftReady || shaftRegion!=region || (shaftEye-eye).sqrMagnitude>36) shaftFade=0;
            shaftReady=true;
            shaftEye=eye; shaftRegion=region;
            shaftAngle=raySlant.Value; shaftRange=rayLength.Value;
            Vector3 forward=Vector3.ProjectOnPlane(cam.transform.forward,Vector3.up);
            if(forward.sqrMagnitude<.001f) forward=Vector3.forward;
            forward.Normalize();
            shaftCount=0;
            for(int i=0;i<4;i++)
            {
                Vector3 radial=Quaternion.AngleAxis(i*90-18,Vector3.up)*forward;
                Vector3 p=eye+radial*(i%2==0?4.6f:3.3f);
                RaycastHit hit;
                if(Physics.Raycast(eye,radial,out hit,5,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    p=eye+radial*Mathf.Clamp(hit.distance-.55f,.5f,4.6f);
                // Anchor the narrow end to overhead geometry, not an arbitrary point in air.
                shaftSizes[i]=0;
                if(!Physics.Raycast(p,-dir,out hit,shaftRange*.9f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    hit.distance<.35f || Vector3.Dot(hit.normal,dir)<.15f) continue;
                shaftHeads[i]=hit.point+hit.normal*.035f;
                sourceAngles[i]=Quaternion.FromToRotation(Vector3.forward,hit.normal);
                float length=shaftRange;
                if(Physics.Raycast(shaftHeads[i],dir,out hit,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    length=hit.distance;
                if(length>=.7f) shaftCount++;
                shaftSizes[i]=length;
            }
        }
        shaftFade=Mathf.Min(1,shaftFade+Time.deltaTime*2.5f);
        int layer=VisibleLayer(cam);
        float envelope=shaftFade*Mathf.SmoothStep(0,1,(6-Vector3.Distance(shaftEye,eye))*.67f);
        for(int i=0;i<4;i++)
        {
            float length=shaftSizes[i];
            if(length<.7f) continue;
            Vector3 middle=shaftHeads[i]+dir*length*.5f;
            if(Vector3.Dot(cam.transform.forward,middle-eye)<-length*.5f-rayWidth.Value) continue;
            float distance=Vector3.Distance(eye,middle);
            Color c=rayTint.Value;
            c.a=.108f*envelope*rayPower.Value*Mathf.SmoothStep(0,1,distance*.5f)*Mathf.Clamp01((11-distance)/4);
            if(c.a<.001f) continue;
            shaftPaint.SetColor("_Color",c);
            float width=rayWidth.Value*(i%2==0?1:.64f);
            var matrix=Matrix4x4.TRS(shaftHeads[i],angle,new Vector3(width,length,width));
            Graphics.DrawMesh(shaftMesh,matrix,shaftMaterial,layer,cam,0,shaftPaint,
                UnityEngine.Rendering.ShadowCastingMode.Off,false,null,UnityEngine.Rendering.LightProbeUsage.Off,null);
            c.a=Mathf.Min(.85f,c.a*8);
            shaftPaint.SetColor("_Color",c);
            var source=Matrix4x4.TRS(shaftHeads[i],sourceAngles[i],Vector3.one*width*.54f);
            Graphics.DrawMesh(sourceMesh,source,sourceMaterial,layer,cam,0,shaftPaint,
                UnityEngine.Rendering.ShadowCastingMode.Off,false,null,UnityEngine.Rendering.LightProbeUsage.Off,null);
        }
    }

    void ClearShafts()
    {
        if(sourceMesh) Destroy(sourceMesh);
        if(sourceMaterial) Destroy(sourceMaterial);
        if(shaftMesh) Destroy(shaftMesh);
        if(shaftMaterial) Destroy(shaftMaterial);
        if(shaftFalloff) Destroy(shaftFalloff);
        shaftReady=false;
    }
}
