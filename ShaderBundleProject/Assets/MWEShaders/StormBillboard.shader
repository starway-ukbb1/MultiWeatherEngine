Shader "MWE/StormBillboard"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _QuadX ("Quad Half X", Float) = 2.65
        _Curve ("Planet Curvature", Float) = 0
        _ArcScale ("Arc Scale (m)", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 100
        Cull Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Color;
            float _QuadX, _Curve, _ArcScale;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata v)
            {
                v2f o;
                // 自适应贴弧：云带沿行星球面下弯 x²/(2R)，UV 不变 → 贴图随弧面贴合
                float xq = (v.uv.x - 0.5) * 2.0 * _QuadX;
                float3 vp = v.vertex;
                vp.y -= 0.5 * _Curve * xq * xq * _ArcScale;
                o.pos = UnityObjectToClipPos(vp);
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                return tex2D(_MainTex, i.uv) * _Color;
            }
            ENDCG
        }
    }
}
