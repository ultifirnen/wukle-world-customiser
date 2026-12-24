Shader "WorldCustomizer/HandEdge"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Width ("Width", Range(0.5,6)) = 2
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex SpriteVert
            #pragma fragment OutlineFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            float4 _MainTex_TexelSize;
            float _Width;
            // Keep only pixels inside the sprite near an alpha transition.
            float4 OutlineFragment(v2f input) : SV_Target
            {
                float2 uv=input.texcoord;
                float2 dx=float2(_MainTex_TexelSize.x*_Width,0);
                float2 dy=float2(0,_MainTex_TexelSize.y*_Width);
                float a=SampleSpriteTexture(uv).a;
                clip(a-.0039);
                float lo=min(SampleSpriteTexture(uv+dx).a,SampleSpriteTexture(uv-dx).a);
                lo=min(lo,min(SampleSpriteTexture(uv+dy).a,SampleSpriteTexture(uv-dy).a));
                float2 d1=(dx+dy)*.7071, d2=(dx-dy)*.7071;
                lo=min(lo,min(SampleSpriteTexture(uv+d1).a,SampleSpriteTexture(uv-d1).a));
                lo=min(lo,min(SampleSpriteTexture(uv+d2).a,SampleSpriteTexture(uv-d2).a));
                float alpha=smoothstep(.04,.66,a-lo)*a*input.color.a;
                return float4(input.color.rgb*alpha,alpha);
            }
            ENDCG
        }
    }
}
