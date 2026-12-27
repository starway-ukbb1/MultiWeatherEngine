Shader "MWE/DownburstVolume"
{
    Properties
    {
        _QuadX ("Quad Half X", Float) = 3.20
        _QuadYMin ("Quad Y Min", Float) = -0.45
        _QuadYMax ("Quad Y Max", Float) = 1.35
        _ZBox ("Z Half Box", Float) = 2.60
        _Steps ("March Steps", Float) = 56
        _Seed ("Seed", Float) = 0
        _Alpha ("Alpha", Float) = 1
        uH ("Shaft Height (norm)", Float) = 1
        uR ("Shaft Radius (norm)", Float) = 0.34
        uGrow ("Forward Progress (H)", Float) = 1.85
        uSway ("Bottom Bend", Float) = 0.03
        uSpread ("Outflow Density", Float) = 0.85
        uDecay ("Top-Down Decay 0..1", Float) = 0
        uCurve ("Planet Curvature", Float) = 0
        uTime ("Time", Float) = 0
        uShaftCol ("Shaft Color", Vector) = (0.82,0.86,0.93,1)
        uDustCol ("Dust Color", Vector) = (0.74,0.65,0.52,1)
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
            float uH, uR, uGrow, uSway, uSpread, uDecay, uCurve, uTime;
            float4 uShaftCol, uDustCol;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 qxy : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // 局部 y=0 即地面点，GameObject 锚点在地面并绕地面点贴地旋转
                o.qxy = float2((v.uv.x - 0.5) * 2.0 * _QuadX, lerp(_QuadYMin, _QuadYMax, v.uv.y));
                return o;
            }

            float db_hash(float3 p){ p=frac(p*0.3183099+0.1); p*=17.0; return frac(p.x*p.y*p.z*(p.x+p.y+p.z)); }
            float db_gnoise(float3 p){
                float3 i=floor(p), f=frac(p); f=f*f*(3.0-2.0*f);
                return lerp(lerp(lerp(db_hash(i),db_hash(i+float3(1,0,0)),f.x),lerp(db_hash(i+float3(0,1,0)),db_hash(i+float3(1,1,0)),f.x),f.y),
                            lerp(lerp(db_hash(i+float3(0,0,1)),db_hash(i+float3(1,0,1)),f.x),lerp(db_hash(i+float3(0,1,1)),db_hash(i+float3(1,1,1)),f.x),f.y),f.z)*2.0-1.0;
            }
            float db_fbm(float3 p){ return db_gnoise(p)*0.65 + db_gnoise(p*2.0)*0.35 + 0.5; }

            // 粗壮单柱 + 圆钝下冲前锋 + 触地连续楔形冲击出流（Ivan 1986 涡环）
            // 时间契约（C# 接入需对齐）：单一单调前进量 uGrow（单位 H，恒速 0.0045 游戏秒⁻¹，永不倒放）
            // 柱锋 yFront=uH*(1-1.06*uGrow) 在 uGrow≈0.943 触地(t≈1.27s)；出流外缘同速 1.06uH/uGrow 外推
            // 两档尺度只决定 uGrow 终值（出流范围）；柱身 uR 不锁死，由风暴强度映射
            //   H/D 0.75–7.5 → uR ≈ 0.067–0.67（典型 0.20–0.40；预览默认 0.34）
            //   uR 直接决定下冲柱入口直径 D=2*uR*uH，不影响柱锋/出流同速契约
            //   微下击暴流 uGrow 终值 1.45 → outR≈1.00H（≈6 km 直径）
            //   宏下击暴流 uGrow 终值 1.81 → outR≈1.40H（≈8.4 km 直径）
            // 到达终值后微维持 340 游戏秒 / 宏 580 游戏秒，期间 uTime 注入流动继续翻卷
            // uSpread 只控出流浓度/厚度不控速度；uDecay 独立驱动：柱身自上而下退、余尘由内向外扫空
            float db_density(float3 p, out float n, out float dustW){
                n = 0.5; dustW = 0.0;
                if(p.y < -0.03 || p.y > uH*1.16) return 0.0;
                float hN = clamp(p.y/max(uH,0.01), 0.0, 1.16);
                float flow = uTime*0.95;
                float rr = length(p.xz);
                float rN = max(uR,0.05);
                // 完全注入式：几何静态，团块沿柱向下、沿地向外注入流动，外缘湮灭
                // 平流方向：p.y*k + flow*s，等相位点 p.y 随时间递减 → 团块明确向下注入（~0.5H/s）
                n   = db_fbm(float3(p.xz*1.7/rN,         p.y*2.0/max(uH,0.01) + flow*1.10));
                float n2 = db_fbm(float3(p.xz*3.2/rN+3.1, p.y*3.4/max(uH,0.01) + flow*1.75));
                float n3 = db_gnoise(float3(p.xz*0.85/rN+7.3, p.y*1.15/max(uH,0.01) + flow*0.65)); // 低频大团块打破直筒

                float yFront = uH*(1.0 - 1.06*uGrow); // 触地 uGrow≈0.943，之后继续单调前进不倒退
                float touch = 1.0 - smoothstep(0.0,0.14*uH,yFront);

                // 1) 粗壮下冲柱：云底卷入略宽 → 中段略收 → 下段张口 → 触地喇叭
                float hh = hN/0.16;
                float gh = hN/0.24;
                float flare = exp(-gh*gh);
                float rCol = uR*(0.78 + 0.28*pow(1.0-min(hN,1.0),2.2) + 0.24*pow(max(hN,0.0),3.0)
                                 + 0.22*exp(-hh*hh))
                           *(1.0 + 0.70*touch*flare)   // 柱脚随冲击连续鼓胀，消除细腰断层
                           *(0.82 + 0.30*n + 0.18*n3); // 低频团块侵蚀，非等宽矩形
                float sway = uSway*uH*(0.62*sin(hN*4.0 + flow*1.1) + 0.38*sin(hN*7.5 + flow*0.8))
                           * smoothstep(0.0,0.25,hN);
                float dAxis = length(p.xz - float2(sway,0.0));
                float cap = smoothstep(-0.015*uH, 0.11*uH, p.y - yFront);
                float rEff = rCol*lerp(0.52, 1.0, cap);   // 前锋圆钝收口，不是平切
                float colShape = 1.0 - smoothstep(rEff*0.68, rEff*1.20, dAxis + 0.36*rEff*(n2-0.5) + 0.18*rEff*n3);
                float growEnv = smoothstep(yFront-0.035*uH, yFront+0.045*uH, p.y);
                float colTop = 1.0 - smoothstep(0.92,1.12,hN);
                float colBot = smoothstep(-0.02,0.03,p.y);
                // 下冲前锋鼓包（比柱身更浓、更浑，表现向下冲击的动势）
                float ny = (p.y-(yFront+0.07*uH))/max(0.12*uH,0.01);
                float nose = exp(-ny*ny)*(1.0 - smoothstep(rEff*0.58, rEff*1.26, dAxis + 0.36*rEff*(n2-0.5) + 0.18*rEff*n3));
                float shaft = max(colShape*(0.86+0.18*n), nose*0.42)*growEnv*colTop*colBot;
                float pulseDown = 0.78 + 0.22*pow(sin(flow*4.4 + hN*7.0 + n*2.0)*0.5+0.5, 1.5);
                shaft *= pulseDown;
                // 消散自云底供给端断开、自上而下侵蚀：uDecay 0→1 时残留高度从 1 降到 0
                float cutLevel = 1.0 - 1.35*uDecay; // 柱身在 uDecay≈0.74 退净，早于地面余尘环
                float decayEnv = 1.0 - smoothstep(cutLevel-0.07, cutLevel+0.06, hN + 0.035*(n2-0.5));
                shaft *= decayEnv;

                // 2) 触地冲击：连续楔形外流（柱脚→外缘无断层）+ 外缘卷环 + 中心尘冠
                // 外缘与柱锋同速：d(outR)/d(uGrow) = d(yFront)/d(uGrow) = 1.06uH；uSpread 只管浓度/厚度
                float outR = uR*1.40 + 1.06*uH*max(0.0, uGrow-0.943);
                float rn = rr/max(outR,0.01);
                float edge = rr + 0.24*outR*(n2-0.5);
                // 楔形外流：贴地低矮，高度随半径 0.025uH→0.070uH（实测最大风 ~75m AGL）
                float wedgeH = uH*(0.025+0.045*pow(clamp(rn,0.0,1.0),1.35))*(0.85+0.30*n2);
                float wy = p.y/max(wedgeH,0.01);
                float wedge = (1.0 - smoothstep(outR*0.72,outR*1.04,edge))
                            * (1.0 - smoothstep(0.35,1.0,wy))
                            * smoothstep(-0.02,0.02,p.y);
                // 外缘涡环：压扁在楔形外端，沿环向噪声打散成翻卷团块
                float ringR = outR*0.78;
                float tubeR = uH*0.062*(0.65+0.35*uSpread);
                float2 rc = float2(rr-ringR + 0.18*tubeR*(n2-0.5), p.y-tubeR*0.75);
                float torus = 1.0 - smoothstep(tubeR*0.42,tubeR*1.30, length(rc)+0.26*tubeR*(n2-0.5));
                // 中心冲击尘冠：扁椭圆环（横向仍随 uR，竖向压到 ~0.06uH），不再堆成半根柱高
                float2 cc = float2((rr-uR*1.20 + 0.18*uR*(n2-0.5))/max(uR*0.90,0.01),
                                   (p.y-uH*0.048)/max(uH*0.058,0.01));
                float crown = 1.0 - smoothstep(0.35,1.15, length(cc)+0.20*(n2-0.5));
                float fy = (p.y-uH*0.070)/max(uH*0.055,0.01);
                float fountain = exp(-fy*fy)*(1.0 - smoothstep(uR*0.45,uR*1.25, rr + 0.20*uR*(n2-0.5)));
                float impact = max(wedge*0.88, max(torus*1.00, max(crown*1.00, fountain*0.55)))*touch*uSpread
                             * (0.68+0.40*n)*smoothstep(-0.02,0.02,p.y);
                float pulseOut = 0.80 + 0.20*pow(sin(flow*5.0 - rn*8.0 + n*2.0)*0.5+0.5, 1.5);
                impact *= pulseOut;
                // 余尘被外流由内向外扫空：中心先清，最外圈尘环最后散
                float clr = smoothstep(0.30,1.0,uDecay);
                float clearR = lerp(-0.25*outR, 1.35*outR, clr);
                float innerClear = smoothstep(clearR-0.18*outR, clearR+0.12*outR, rr+0.14*outR*(n2-0.5));
                impact *= innerClear;

                dustW = saturate(impact/(max(shaft,impact)+0.001));
                return saturate(max(shaft,impact)+0.14*min(shaft,impact)); // 平滑并集消除接缝
            }

            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.qxy;
                float3 ro = float3(uv.x, uv.y, 3.0);
                float3 rd = float3(0.0, 0.0, -1.0);
                float zB = max(_ZBox, 0.15);
                float t0 = max(0.0, ro.z - zB);
                float t1 = min(6.0, ro.z + zB);
                if(t1 <= t0) return float4(0,0,0,0);
                int steps = (int)clamp(_Steps, 16.0, 64.0);
                float stepLen = (t1 - t0)/(float)steps;
                float dither = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715)) + _Seed*0.017));
                float3 col = float3(0,0,0);
                float alpha = 0.0;
                [loop]
                for(int s = 0; s < steps; s++)
                {
                    if(alpha > 0.97) break;
                    float tt = t0 + stepLen*((float)s + 0.35 + 0.14*dither);
                    float3 p = ro + rd*tt;
                    p.y += 0.5*uCurve*p.x*p.x;   // 自适应贴弧：下击出流沿行星球面弯曲
                    float n, dustW;
                    float d = db_density(p, n, dustW);
                    if(d > 0.01)
                    {
                        float hN = clamp(p.y/max(uH,0.01), 0.0, 1.0);
                        float dustMix = saturate(dustW*0.90 + (1.0-hN)*0.08); // 褐色只留在贴地扬尘层，灰柱不晕染
                        float3 sc = lerp(uShaftCol.rgb, uDustCol.rgb, dustMix)*(0.62+0.38*n);
                        float sa = (1.0 - exp(-d*stepLen*5.0))*(1.0 - alpha);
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
