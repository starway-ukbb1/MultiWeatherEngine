Shader "MWE/VortexColumn"
{
    Properties
    {
        _QuadX ("Quad Half X", Float) = 0.50
        _QuadYMin ("Quad Y Min", Float) = -0.10
        _QuadYMax ("Quad Y Max", Float) = 1.50
        _ZBox ("Z Half Box", Float) = 0.65
        _Steps ("March Steps", Float) = 48
        _Seed ("Seed", Float) = 0
        _Alpha ("Alpha", Float) = 1
        uH ("Column Height (norm)", Float) = 1
        uRTop ("Top Radius", Float) = 0.08
        uRBot ("Bottom Radius", Float) = 0.018
        uRib ("Rib Strength", Float) = 0.62
        uSpin ("Spin Speed", Float) = 1.0
        uDust ("Dust Ring", Float) = 0.65
        uSway ("Sway Amplitude", Float) = 0
        uGround ("Ground Contact", Float) = 1
        uAbsorb ("Absorption", Float) = 4.2
        uCurve ("Planet Curvature", Float) = 0
        uRope ("RopeOut", Float) = 0
        uWall ("WallCloud", Float) = 0
        uTopFade ("Top Fade Start", Float) = 1.05
        uWallSpan ("Wall Cloud Span", Float) = 0.20
        uSubN ("Sub Vortex N", Float) = 0
        uSubR ("Sub Orbit R", Float) = 0
        uSubW ("Sub Scale", Float) = 0.3
        uSubSpin ("Sub Spin", Float) = 0
        uTime ("Time", Float) = 0
        uWallCol ("Wall Color", Vector) = (0.86,0.89,0.97,1)
        uCoreCol ("Core Color", Vector) = (0.96,0.98,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 100
        Cull Off
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "UnityCG.cginc"

            float _QuadX, _QuadYMin, _QuadYMax, _ZBox, _Steps, _Seed, _Alpha;
            float uH, uRTop, uRBot, uRib, uSpin, uDust, uSway, uGround, uAbsorb, uCurve, uRope, uWall, uTopFade, uWallSpan;
            float uSubN, uSubR, uSubW, uSubSpin, uTime;
            float4 uWallCol, uCoreCol;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 qxy : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // 矩形 quad，局部 y=0 即地面点（GameObject 锚点在地面，贴地旋转绕地面点）
                o.qxy = float2((v.uv.x - 0.5) * 2.0 * _QuadX, lerp(_QuadYMin, _QuadYMax, v.uv.y));
                return o;
            }

            float vc_hash(float3 p){ p=frac(p*0.3183099+0.1); p*=17.0; return frac(p.x*p.y*p.z*(p.x+p.y+p.z)); }
            float vc_gnoise(float3 p){
                float3 i=floor(p), f=frac(p); f=f*f*(3.0-2.0*f);
                return lerp(lerp(lerp(vc_hash(i),vc_hash(i+float3(1,0,0)),f.x),lerp(vc_hash(i+float3(0,1,0)),vc_hash(i+float3(1,1,0)),f.x),f.y),
                            lerp(lerp(vc_hash(i+float3(0,0,1)),vc_hash(i+float3(1,0,1)),f.x),lerp(vc_hash(i+float3(0,1,1)),vc_hash(i+float3(1,1,1)),f.x),f.y),f.z)*2.0-1.0;
            }
            float vc_fbm(float3 p){
                return vc_gnoise(p)*0.65 + vc_gnoise(p*2.0)*0.35 + 0.5;
            }

            // 单调缓增涡柱 + 螺旋肋纹 + 底部卷尘环 + rope-out 蛇形摆
            float vc_funnel(float3 p, float rTop, float rBot, float swayAmp, float subScale, float offX, float offZ){
                if(p.y < -0.02 || p.y > uH*1.34) return 0.0;
                float hN = clamp(p.y/max(uH,0.01), 0.0, 1.34);
                float t = uTime*uSpin;
                // uSway：尘卷风专属 S 形扭动（底部 hN=0 严格锚地，向上渐大，双频反相避免机械正弦）
                float sway = uSway*(0.65*sin(hN*6.0 - t*1.8) + 0.35*sin(hN*11.0 + t*2.5))
                           * smoothstep(0.0, 0.12, hN)*(0.35 + 0.65*min(hN,1.0))
                           + swayAmp*sin(hN*9.0 + t*2.0)*(1.0-min(hN,1.0));
                float cx = 0.018*sin(hN*4.5 + t*0.6) + sway + offX;
                float cz = 0.012*cos(hN*3.8 - t*0.5) + offZ;
                float2 d = p.xz - float2(cx, cz);
                float rr = length(d), an = atan2(d.y, d.x);
                float rF = max(lerp(rBot, rTop, clamp(hN,0.0,1.0)), 0.018)*subScale;
                rF *= 1.0 + 0.20*smoothstep(0.85,1.25,hN);
                // 底部尘裙仅在漏斗接地后出现（uGround 0→1）
                rF *= 1.0 + uDust*uGround*0.65*exp(-pow(hN/0.10,2.0));
                float n = vc_fbm(float3(d*7.0, p.y*4.0 - t*0.8));
                float rW = rr + 0.12*rF*(n-0.5);
                float core = 1.0 - smoothstep(rF*0.45, rF*1.25, rW);
                float sPhase = an*2.0 - hN*10.0 + t*2.2 + 1.4*vc_gnoise(float3(d*4.0, p.y*3.0 - t*0.5));
                float rib = 0.55 + 0.45*pow(sin(sPhase)*0.5+0.5, 1.6);
                float body = core*lerp(1.0, 0.42 + 0.78*rib, uRib);
                float botFade = (1.0-uRope) + uRope*(0.4+0.6*min(hN,1.0));
                float topFade = 1.0 - smoothstep(uTopFade, uTopFade+0.29, hN);
                float bot0 = smoothstep(-0.02, 0.04, p.y);
                float dust = uDust*uGround*exp(-pow((p.y-0.025)/0.05,2.0))
                           * exp(-pow((rr-rF*1.35)/max(rF*0.7,0.01),2.0))*(0.5+0.5*n);
                return clamp((body*botFade*topFade + dust)*bot0, 0.0, 1.0);
            }

            // 墙云（仅龙卷）：云底局部下垂的旋转低云盘，顶部接超级单体
            float vc_wallCloud(float3 p){
                if(uWall < 0.01) return 0.0;
                float y0 = uH + 0.02*uH;
                float rad = length(p.xz);
                float droop = 0.045*uH*exp(-pow(rad/max(uWallSpan*0.45,0.05),2.0));
                float yRel = (p.y - (y0-droop))/max(0.085*uH,0.04);
                float disk = exp(-pow(yRel,2.0))*(1.0-smoothstep(uWallSpan*0.55, uWallSpan, rad));
                float t = uTime*uSpin;
                float an = atan2(p.z,p.x);
                float rib = 0.62 + 0.38*pow(sin(an*2.0 - rad*8.0 + t*1.6)*0.5+0.5, 1.5);
                float n = vc_fbm(float3(p.x*5.0, p.y*6.0 - t*0.5, p.z*5.0));
                float merge = smoothstep(y0-0.14*uH, y0+0.04*uH, p.y);
                return clamp(disk*rib*(0.65+0.45*n)*merge*uWall, 0.0, 1.0);
            }

            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.qxy;
                // 地面 p.y=0 与 quad 原点重合，不再有 +0.36 中心偏移
                float3 ro = float3(uv.x, uv.y, 3.0);
                float3 rd = float3(0.0, 0.0, -1.0);
                // 细柱（尘卷风/绳状/水龙卷）收紧 z 包围并提高步数，避免步长 > 柱半径导致漏采
                float zB = max(_ZBox, 0.08);
                float t0 = max(0.0, (ro.z - zB));
                float t1 = min(6.0, (ro.z + zB));
                if(t1 <= t0) return float4(0,0,0,0);
                int steps = (int)clamp(_Steps, 16.0, 64.0);
                float stepLen = (t1 - t0)/(float)steps;
                float dither = frac(sin(dot(i.pos.xy, float2(12.9898,78.233)) + _Seed)*43758.5453);
                float3 col = float3(0,0,0);
                float alpha = 0.0;
                [loop]
                for(int s = 0; s < steps; s++)
                {
                    if(alpha > 0.97) break;
                    float tt = t0 + stepLen*((float)s + 0.35 + 0.30*dither);
                    float3 p = ro + rd*tt;
                    p.y += 0.5*uCurve*p.x*p.x;   // 自适应贴弧：龙卷/尘卷风同样沿行星球面弯曲
                    float d = vc_funnel(p, uRTop, uRBot, 0.045*uRope, 1.0, 0.0, 0.0);
                    if(uSubN > 0.5)
                    {
                        float a = uTime*uSubSpin;
                        float2 o0 = float2(cos(a), sin(a))*uSubR;
                        d = max(d, vc_funnel(p, uRTop, uRBot, 0.0, uSubW, o0.x, o0.y)*0.85*uGround);
                        if(uSubN > 1.5)
                        {
                            float2 o1 = float2(cos(a+3.14159265), sin(a+3.14159265))*uSubR;
                            d = max(d, vc_funnel(p, uRTop, uRBot, 0.0, uSubW, o1.x, o1.y)*0.85*uGround);
                        }
                    }
                    d = max(d, vc_wallCloud(p));
                    if(d > 0.01)
                    {
                        float yn = clamp(p.y/max(uH,0.01),0.0,1.0);
                        float3 sc = lerp(uWallCol.rgb, uCoreCol.rgb, 0.35+0.35*yn)*(0.55+0.65*yn);
                        // uAbsorb 按柱宽反比补偿：尘卷风半径仅龙卷 1/4，用 4.2 会淡 3 倍
                        float sa = (1.0 - exp(-d*stepLen*uAbsorb))*(1.0 - alpha);
                        col += sc*sa;
                        alpha += sa;
                    }
                }
                return float4(col*_Alpha, alpha*_Alpha);
            }
            ENDCG
        }
    }
}
