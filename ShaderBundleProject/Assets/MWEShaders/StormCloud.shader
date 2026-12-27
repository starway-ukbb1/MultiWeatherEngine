Shader "MWE/StormVolume3D"
{
    Properties
    {
        _QuadHalfQ ("Quad Half Extent (q)", Float) = 1.55
        _Tilt ("View Tilt (deg)", Float) = 0
        _Zoom ("Zoom", Float) = 120
        _Steps ("March Steps", Float) = 28
        _Seed ("Seed", Float) = 0
        uEye ("Eye", Float) = 1
        uSpiral ("Spiral", Float) = 1
        uLine ("Line", Float) = 0
        uAnvil ("Anvil", Float) = 0
        uWall ("Wall", Float) = 0
        uDust ("Dust", Float) = 0
        uFog ("Fog", Float) = 0
        uDens ("Density", Float) = 0.9
        uR ("Radius", Float) = 1
        uH ("Height", Float) = 0.55
        uMulti ("Multi", Float) = 0
        uCone ("Cone", Float) = 0
        uDiffK ("DiffK", Float) = 0.55
        uFlowSpeed ("FlowSpeed", Float) = 1.15
        uStrength ("Strength", Float) = 0.75
        uHyper ("Hypercane", Float) = 0
        uEyeBlend ("EyeBlend", Float) = 0
        uEyeIntact ("EyeIntact", Float) = 0.85
        uArms ("Arms", Float) = 2
        uShape ("Shape", Int) = 0
        uCut ("Cut", Float) = 0
        uEyeMode ("EyeMode", Int) = 2
        uTime ("Time", Float) = 0
        uTint ("Tint", Vector) = (1,1,1,1)
        _Alpha ("Alpha", Float) = 1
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

            float _QuadHalfQ;
            float _Tilt;
            float _Zoom;
            float _Steps;
            float _Seed;
            float _Alpha;
            float uEye, uSpiral, uLine, uAnvil, uWall, uDust, uFog, uDens;
            float uR, uH, uMulti, uCone;
            float uDiffK, uFlowSpeed, uStrength, uHyper, uEyeBlend, uEyeIntact, uArms;
            float uTime;
            int uShape, uEyeMode;
            float uCut;
            float4 uTint;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 qxy : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.qxy = (v.uv - 0.5) * 2.0 * _QuadHalfQ;
                return o;
            }





// 气旋动态参数
      // 差动扭曲强度（静态，边缘锁定 r=1 归零）
  // 团块沿臂流动速度（分级转速）
   // 强度 I 0..1
      // 台风最顶级：超级飓风 Hypercane（0/1，仅 uShape==0 生效）
  // 眼完整性 E 0..1（手动滑块）
       // 臂数量

          // 0=完整 far 1=在 far 里沿中轴切两刀（z=±w 平行双刀，挖中间槽露垂直剖面）
   // 造眼机制连续混合：0=云卷(Banding) 1=塌陷(Subsidence)，消除整数跳变
      // 手动覆写：0=自动(用 uEyeBlend) 1=纯云卷 2=纯塌陷


float mwe_hash(float3 p){ p=frac(p*0.3183099+0.1); p*=17.0; return frac(p.x*p.y*p.z*(p.x+p.y+p.z)); }
float mwe_gnoise(float3 p){
  float3 i=floor(p),f=frac(p); f=f*f*(3.0-2.0*f);
  return lerp(lerp(lerp(mwe_hash(i),mwe_hash(i+float3(1,0,0)),f.x),lerp(mwe_hash(i+float3(0,1,0)),mwe_hash(i+float3(1,1,0)),f.x),f.y),
             lerp(lerp(mwe_hash(i+float3(0,0,1)),mwe_hash(i+float3(1,0,1)),f.x),lerp(mwe_hash(i+float3(0,1,1)),mwe_hash(i+float3(1,1,1)),f.x),f.y),f.z)*2.0-1.0;
}
// 性能版 FBM：纯 gnoise 线性叠加，去掉原先每 octave 的 worley(27 次哈希)
// 视觉上用 domain warp 补偿 cellular 感，哈希开销降到约 1/4
float mwe_fbm(float3 p,int oct){
  float v=0.0,a=0.5,f=1.0,mx=0.0;
  for(int i=0;i<6;i++){ if(i>=oct)break;
    v+=mwe_gnoise(p*f)*0.5*a; mx+=a; f*=2.0; a*=0.5;
  }
  return v/max(mx,0.0001)+0.5;
}

// 每类风暴的专用 2D 形态场（俯视 xz 平面），返回 0..1 云盖强度
float mwe_shapeField(float2 q){   // q = 归一化平面坐标（除以 uR 前），单位 approx [-1,1]
  float rr=length(q); float an=atan2(q.y,q.x);
  float f=0.0;
  if(uShape==0){          // 台风：边缘锁定 + 沿臂注入 + 两种造眼 + Dvorak 强度云型演进
    float t=uTime;
    float armN = uArms;                        // 臂数（分级：台风2）
    // ===== 强度 I → Dvorak 云型演进（GB/T 19201-2006 六级）=====
    // TD/TS: 弯曲云带型(中心偏离对流、无CDO无眼) → STS: CDO形成、云卷眼 → TY/STY/SuperTY: 闭合眼、对称紧实
    float I = uStrength;
    float H = clamp(uHyper,0.0,1.0);                // 超级飓风（台风最顶级）：超临界失控态
    I = lerp(I, 1.0, H);                             // C7 锁定最顶级强度
    float cdoAmt  = max(smoothstep(0.12,0.55,I), H); // 中心密蔽云区 CDO：无 → 完整 → 超 CDG
    float wrap    = lerp(0.35,1.0,smoothstep(0.0,0.52,I)); // 云带环绕度：半环 → 整圈
    float shear   = (1.0-smoothstep(0.05,0.48,I))*(1.0-H); // 超飓风无剪切，严格轴对称
    float eyeGate = smoothstep(0.30,0.56,I);        // 成眼门控：TS 及以前无眼，STS 起出眼
    float tight   = lerp(3.6,5.8,I);                 // 螺旋紧密度：松 → 紧
    // 臂数随强度退化：TD/TS 弯曲云带型只有 1 条主云带，STS 起渐生双臂 → TY+ 完整双臂
    float armN_eff= lerp(1.0, armN, cdoAmt);
    // 低强度主体对流偏离环流中心（Dvorak 切变型/嵌入中心型的偏心特征）
    float2 qc = q - float2(0.20*shear, -0.14*shear);
    // 域扭曲：不要把大尺度静态笛卡尔噪声钉死在某一方位（会在固定一侧挖出密度坑，
    // 经 smoothstep + alpha 两级非线性放大成"吸干"）。仅保留小幅高频扰动，不规则性主要来自沿臂流动团块。
    float rrW = rr + 0.025*mwe_gnoise(float3(q*3.2,0.0)) + 0.020*mwe_gnoise(float3(q*6.0,1.7));
    float anW = an + 0.14*mwe_gnoise(float3(q*3.0,4.1)) + 0.08*mwe_gnoise(float3(q*6.0,5.0));
    // 线性弧长 sArc=(1-rr)*k：不用 -log(rr)，后者在中心梯度发散 → 密集同心圈水印。
    float sArc = (1.0 - rrW) * tight;              // 臂相位也用线性弧长，缠绕总量有限
    float armPhase = anW*armN_eff + sArc;          // 静态螺旋带通道（不含 t）
    float armWarp = mwe_gnoise(float3(q*2.2,0.0))*0.8 + mwe_gnoise(float3(q*4.5,0.0))*0.3;
    // 臂是叠加在连续云盖上的亮云带（只加亮、不挖掉臂间）；旧式 -0.5 零和调制会把宽臂间压成"吸干"的稀薄区
    float spiral = pow(sin(armPhase+armWarp)*0.5+0.5, 2.0);    // [0,1]，均值 0.375
    // 团块沿臂流动：沿臂守恒通道 lane=armPhase（云团贴着这条臂走），第三维沿弧长随时间推进
    float along = sArc - t*uFlowSpeed;             // 团块相位随时间推进 → 特征向内卷
    // 低强度无螺旋：云盖流动纹理按纯角向 anW 采样；STS 起 CDO 形成才接入沿臂螺旋通道 lane
    float lane = lerp(anW, armPhase, cdoAmt);
    // (cos,sin) 周期嵌入避免 atan 在 ±π 跳变撕裂 fbm 成直线切痕
    float3 flowCoord = float3(cos(lane)*1.3, sin(lane)*1.3, along*0.85);
    // 极点根治：q→0 时 atan 无定义，角向通道会在中心绕圈抖出小暗斑。
    // 无眼档中心改采连续笛卡尔坐标（与半径无关，不引入差动相位），成眼档中心是眼不受影响。
    float poleMix = (1.0-smoothstep(0.06,0.30,rr)) * (1.0-eyeGate);
    flowCoord = lerp(flowCoord, float3(q*3.2, along*0.85), poleMix);
    float clump = mwe_fbm(flowCoord + float3(0.0,0.0,t*0.06), 3);
    // 外围生成 + 眼壁湮灭：外缘团块新生(亮)，抵达眼墙处淡出消失（完全注入式）
    float gen = smoothstep(0.50,0.92,rrW);        // 外围生成区权重
    // 眼墙湮灭：仅当成眼档(eyeGate>0)启用；TD/TS 无眼时云团可卷到中心，不造出"假眼"黑洞
    float dieR = lerp(0.0, 0.07, eyeGate);
    float die = smoothstep(dieR, dieR+0.05, rrW);
    float clumpMask = (0.45 + 0.85*clump) * (0.65 + 0.35*gen) * die;
    // 不规则外缘轮廓：角向周期嵌入 (cos,sin) 生成多尺度叶瓣，统计各向同性 → 不钉死单侧；
    // 进动 edgeA=an+t*ω*0.15 是纯角向平移（∂/∂r=0，无差动剪切 → 永不缠圆），时间另走噪声 z 轴演化。
    float edgeA = an + t*uFlowSpeed*0.15;
    // 多尺度非谐波(2/3/6/11 互质)角向噪声：打破对称花瓣感，形成大伸展+中叶瓣+碎撕边
    float e1 = mwe_gnoise(float3(cos(edgeA*2.0)*1.3, sin(edgeA*2.0)*1.3, t*uFlowSpeed*0.16));
    float e2 = mwe_gnoise(float3(cos(edgeA*3.0)*1.2, sin(edgeA*3.0)*1.2, t*uFlowSpeed*0.20+2.7));
    float e3 = mwe_gnoise(float3(cos(edgeA*6.0)*1.1, sin(edgeA*6.0)*1.1, t*uFlowSpeed*0.26+5.3));
    float e4 = mwe_gnoise(float3(cos(edgeA*11.0)*1.0, sin(edgeA*11.0)*1.0, t*uFlowSpeed*0.32+9.1));
    float capEdge = 0.80 + 0.13*e1 + 0.10*e2 + 0.06*e3 + 0.035*e4;  // 不规则轮廓，幅度随尺度递减
    // 水汽主入口：西南侧(左下)低纬方向，与低纬云系相接 → 西南缘定向拉长
    float south = clamp(q.y/max(rr,0.001), 0.0, 1.0);                // 屏幕下=+z=南
    float inflowDir = clamp((0.75*q.y - 0.45*q.x)/max(rr,0.001), 0.0, 1.0); // 偏西南
    capEdge += 0.20*pow(inflowDir,1.5) + 0.06*pow(south,1.6);
    // 超级飓风：核心近轴对称，外缘保留 20~30% 西南入流拉长与叶瓣（非纯正圆）
    capEdge = lerp(capEdge, 1.02 + 0.045*e1 + 0.030*e2 + 0.14*pow(inflowDir,1.5) + 0.05*pow(south,1.6), H);
    float cap = 1.0 - smoothstep(capEdge-0.20, capEdge+0.18, rr);
    float flowClump = mwe_fbm(flowCoord*float3(1.0,1.0,0.82) + float3(0.0,0.0,t*0.05), 3);
    float flowZone = smoothstep(dieR, dieR+0.06,rrW);   // 仅无眼抑制，成眼档眼墙外全开
    // CDO 完整度：TD/TS 无中心密蔽云区，主体是弯曲云带；STS 起 CDO 逐渐覆盖中心
    float cdo = 1.0 - smoothstep(0.34+0.40*cdoAmt, 0.62+0.40*cdoAmt, length(qc));
    // 偏心对流核（Dvorak 弯曲云带型：深对流偏离环流中心，不是空心黑涡）
    float offCore = (1.0-smoothstep(0.16,0.46,length(qc)))*(1.0-0.55*cdoAmt);
    float body = cap * (0.42 + 0.24*offCore + 0.24*cdoAmt*cdo + 0.12*mwe_gnoise(float3(qc*2.6,0.0)) + 0.30*flowClump*flowZone);
    // 超 CDG：极度均匀对称的密实云盖填满臂间，外螺旋带被吸取减弱；边缘加柔和穹顶衰减
    body += H * 0.34 * (1.0-smoothstep(0.72,1.10,rr));
    body *= lerp(1.0, 1.0-0.55*smoothstep(0.62,1.12,rr), H);
    // 云带环绕度：低强度弯曲云带只绕部分方位（Dvorak Curved Band），高强度绕满闭合
    float arcWin = smoothstep(1.0-wrap*2.0, 1.0-wrap*2.0+0.55, 0.5+0.5*cos(anW-0.6));
    // 云带内边界随强度：TD/TS 弯曲云带只在外围不进中心（否则在中心交汇围出假眼）；TY+ 延伸到眼墙
    float armInner = lerp(0.42, 0.08, cdoAmt);
    float armZone = smoothstep(armInner,armInner+0.08,rrW) * (1.0-smoothstep(capEdge-0.15,capEdge+0.05,rr));
    body += cap * spiral * clumpMask * 0.26 * armZone * lerp(arcWin,1.0,cdoAmt) * (1.0-0.78*H);
    // 自西向东水汽输送带：从西侧(-x)低纬方向伸入、向东(+x)卷入环流，到眼墙附近湮灭。
    // 相位沿 +x 平移（q.x - t*speed，与半径无关，非 t·ω(r) 差动旋转 → 不缠圆）。
    float wFlow = q.x - t*uFlowSpeed*0.90;
    float yCenter = 0.30 + 0.14*sin(q.x*1.2);                       // 带中心线偏西南、缓弯，与西南拉长衔接
    float wBand = exp(-pow((q.y-yCenter)/0.19,2.0))
                * smoothstep(-2.40,-1.90,q.x)*(1.0-smoothstep(-0.15,0.25,q.x)); // 西侧长伸入、入眼墙淡出
    float wTex = 0.45+0.55*mwe_fbm(float3(q.x*1.6,(q.y-yCenter)*4.0,wFlow*0.55),3);   // 沿 +x 推进的丝缕
    body += wBand*wTex*lerp(0.30,0.60,I)*(1.0-0.70*H); // 水汽输入随强度增强；超飓风几乎无外带
    // 南侧螺旋汇入带：沿臂从南缘卷入，与西侧输送带在环流内衔接
    float feeder = pow(sin(armPhase+armWarp+0.4)*0.5+0.5, 2.0)
                 * smoothstep(0.20,0.70,south)*smoothstep(0.25,0.50,rr)
                 * (1.0-smoothstep(capEdge-0.05,capEdge+0.22,rr));
    body += feeder*(0.30+0.22*flowClump)*0.45*(1.0-0.65*H);
    // ===== 造眼：两种路径（由 uEyeMode 决定，E=uEyeIntact 手动控制）=====
    // 眼壁角向滚动：er（半径）不变 → 圆环几何不畸变、绝不缠圆；只把花椰菜噪声的采样角
    //   按 eyeSpin 推进，纹理沿环滚动。旋转矩阵与 density 一致，旋向与整体同步。
    float2 eOff=float2(0.035,-0.025);
    float2 eq=q-eOff;
    float er=length(eq);
    float eyeSpin=t*uFlowSpeed*0.55;
    float ec=cos(eyeSpin), es=sin(eyeSpin);
    float2 eqRot=mul(float2x2(ec,-es,es,ec), eq);                     // 眼壁纹理旋转坐标
    float ear=atan2(eqRot.y,eqRot.x);
    // 眼半径随强度：TY 小圆眼 → SuperTY 大而清晰圆眼（Dvorak）
    // 锯齿按眼半径相对缩放：旧式固定 +0.010*sin(ear*7.0) 对 C4 小眼(0.08)占比过大 → 七角星黑眼
    float eyeBase=lerp(lerp(0.090,0.130,smoothstep(0.45,1.0,I)), 0.055, H); // 超飓风：眼墙顶0.3025/眼半径0.055≈5.5:1 ✓
    float eyeR=eyeBase*(1.0+(0.09*mwe_gnoise(float3(eqRot*9.0,5.0))+0.025*sin(ear*5.0))*(1.0-0.70*H)); // 轻微毛糙，保持圆眼
    float E = uEyeIntact*eyeGate;                 // 成眼门控：TS 及以前无眼，STS 起渐进出眼
    // 云卷眼(Banding) → 塌陷眼(Subsidence) 连续混合（uEyeBlend 0..1），
    // 消除旧 uEyeMode 整数切换在 I=0.58 处的眼型突变；强度演进与 Hypercane 切换全程连续。
    float eb=clamp(uEyeBlend,0.0,1.0);
    float bandMul=1.0, bandAdd=0.0, subMul=1.0, subAdd=0.0;
    if(eb<0.999){
      // 云卷成眼（Banding Eye）：一条螺旋带卷到中心围出开口眼，外围眼壁不闭合
      bandMul = lerp(1.0, smoothstep(eyeR*0.5,eyeR*1.15,er), 0.55*E);
      float curlBand = pow(max(0.0,sin(armPhase+armWarp))*0.5+0.5, 3.0);
      float inner = smoothstep(0.05,0.12,er)*(1.0-smoothstep(0.18,0.30,er));
      bandAdd = cap*curlBand*inner*0.55*E;       // 后叠卷入的亮带
    }
    if(eb>0.001){
      // 塌陷成眼（Subsidence）：先挖空眼内，再叠最亮的闭合眼壁环（顺序不可颠倒）
      // 挖空只作用于眼内 er<eyeR，绝不波及眼壁；眼墙是全场最厚的对流云顶，应最亮
      float hole=smoothstep(eyeR*lerp(0.68,0.82,H),eyeR*1.02,er);
      subMul = lerp(1.0, lerp(0.20,0.06,H), E*(1.0-hole)); // E 越高眼内清空越彻底；超飓风深暖洞
      float wallW=lerp(0.075,0.045,H);            // 超飓风眼壁近乎垂直、窄而不生硬
      float wall=exp(-pow((er-eyeR)/wallW,2.0))*(0.85+0.55*mwe_fbm(float3(eqRot*15.0,3.0),3));
      subAdd = cap*wall*lerp(0.60,0.72,H)*uEye*eyeGate; // 眼墙亮环，随成眼门控出现
      // 内雨带：宽而柔和的密度抬升，与眼墙/云盖连续过渡，不做细窄亮环断崖
      if(H>0.01){
        float innerRB=exp(-pow((rr-0.24)/0.11,2.0))*(0.75+0.35*mwe_fbm(float3(eqRot*11.0,8.0),3));
        subAdd += cap*innerRB*H*0.18*uEye*eyeGate;
      }
    }
    body = body*lerp(bandMul, subMul, eb) + lerp(bandAdd, subAdd, eb);
    // 眼内薄云：用与眼壁同一套恒角速度 eqRot 采样（无半径权重 → 刚体滚动，绝不缠）
    float innerVeil = mwe_fbm(float3(eqRot*11.0, 7.0), 3);
    body += (1.0-smoothstep(eyeR*0.45,eyeR*0.95,er)) * E * 0.09 * innerVeil;
    // 无眼档(TD/TS)：中心补连片对流，防止侵蚀噪声压出局部低值被看成"小暗点/假眼"
    body += (1.0-smoothstep(0.04,0.34,rr)) * (1.0-eyeGate) * 0.32;
    // 外围碎云：位置锁定在外缘环带（不旋转不漂移），但斑块随时间不断新生-长大-消散
    // 时间做噪声 z 轴推进 → 固定位置的碎云值随时间演化；再叠加生灭脉冲强化"冒出又消失"的观感
    float debT = t*uFlowSpeed*0.45;
    float debN = mwe_fbm(float3(q*9.0, debT), 3);
    float debBirth = smoothstep(0.52,0.80,debN);           // 新生斑块（噪声越过阈值即冒出）
    float debPulse = 0.65 + 0.35*sin(debT*2.0 + debN*6.28);// 生灭脉动：明暗起伏
    float ringMask = smoothstep(capEdge-0.18,capEdge+0.05,rr)*(1.0-smoothstep(capEdge+0.18,capEdge+0.42,rr)); // 贴合不规则外缘
    float debris = debBirth*debPulse*ringMask*0.34*(1.0-0.65*H);
    f = body + debris;
  } else if(uShape==1){   // 单体：偏心花椰菜对流核 + 下风拉长砧云（NASA 积雨云俯视校准，非正圆白球）
    float t=uTime;
    float n1=mwe_fbm(float3(q*3.6,t*0.22),4), n2=mwe_fbm(float3(q*8.0,2.3+t*0.36),3);
    float2 qc=q-float2(-0.10,0.06);
    float rrW=length(float2(qc.x/0.95,qc.y/0.72))+0.26*(n1-0.5)+0.14*(n2-0.5);
    float core=1.0-smoothstep(0.28,0.68,rrW);
    float anvil=exp(-pow((q.y-0.10-0.20*q.x)/0.30,2.0))
               *smoothstep(-0.75,-0.30,q.x)*(1.0-smoothstep(0.55,0.95,q.x))*0.55;
    float cauli=0.55+0.45*mwe_fbm(float3(q*11.0,3.0+t*0.55),3);  // 花椰菜湍流内翻滚
    float pulse=0.92+0.12*sin(t*1.2+n1*6.28);              // 对流塔生灭脉动
    f=clamp((core*(0.62+0.38*cauli)+anvil*(0.55+0.45*n2))*pulse,0.0,1.0);
  } else if(uShape==2){   // 多单体 MCC：大片连片高亮云罩 + 内部融合强对流核 + 锯齿边（GOES-8 红外图校准）
    float t=uTime;
    float n=mwe_fbm(float3(q*2.8,1.0+t*0.18),4), n2=mwe_fbm(float3(q*7.0,3.0+t*0.34),3);
    float2 qc=float2(q.x*0.92-q.y*0.38, q.x*0.38+q.y*0.92);   // 东北-西南倾斜椭圆
    float rrW=length(float2(qc.x/1.15,qc.y/0.85))+0.28*(n-0.5)+0.14*(n2-0.5);
    float cap=1.0-smoothstep(0.62,1.02,rrW);
    // 内部融合的 2~3 个大对流核（真实 MCC 是连片强核区，不是 5 个分离小圆点）
    float c=0.0;
    c=max(c,exp(-pow(length(q-float2(0.10,0.08))/0.36,2.0))*(0.85+0.18*sin(t*0.9)));
    c=max(c,exp(-pow(length(q-float2(-0.22,-0.16))/0.30,2.0))*(0.70+0.18*sin(t*1.1+2.0)));
    c=max(c,exp(-pow(length(q-float2(0.34,-0.24))/0.26,2.0))*(0.60+0.16*sin(t*0.8+4.0)));
    f=clamp(cap*(0.46+0.18*n)+c*0.62,0.0,1.0);
  } else if(uShape==3){   // 超级单体：双圆叶花生形砧云 + 交界处过冲顶暗穴 + 细密辐射沟槽（Hutchinson 卫星图校准）
    float t=uTime;
    float n=mwe_fbm(float3(q*2.4,t*0.14),4), n2=mwe_fbm(float3(q*7.0,2.3+t*0.30),3);
    // 左小右大两个圆润亮团，窄桥接留出明显收腰（真实图花生形）；边界只小幅扰动
    float l=1.0-smoothstep(0.52,0.78,length(q-float2(-0.42,-0.02))+0.05*(n-0.5));
    float r=1.0-smoothstep(0.76,1.04,length(q-float2(0.32,0.06))+0.05*(n-0.5));
    float bridge=exp(-pow((q.y-0.03)/0.26,2.0))*smoothstep(-0.45,-0.18,q.x)*(1.0-smoothstep(0.15,0.40,q.x))*0.45;
    float anvil=max(max(l,r),bridge);
    // 表面细密花椰菜纹理（笛卡尔高频，不用极坐标辐射项避免伞骨感）
    float groove=0.84+0.16*mwe_fbm(float3(q*15.0,1.0+t*0.45),3);
    // 过冲顶暗影：真实图里是很小的灰暗不规则阴影，非纯黑正圆眼、无亮环
    float2 ot=float2(-0.06,0.12);
    float od=length(q-ot)+0.020*mwe_gnoise(float3(q*20.0,1.0+t*0.3));
    float pit=exp(-pow(od/0.038,2.0));
    f=clamp(anvil*(0.85+0.15*n2)*groove*(1.0-0.22*pit),0.0,1.0);
  } else if(uShape==4 || uShape==14){ // 飑线(4) / 德雷科(14)：珠链状对流泡前缘 + 后部层状云盾，德雷科强弓形
    bool isDerecho=(uShape==14);
    float bowAmp = isDerecho?0.36:0.12;                          // 德雷科弓凸强烈
    float halfW  = isDerecho?1.50:1.10;
    float bow=bowAmp*exp(-pow(q.x/(isDerecho?0.85:0.55),2.0));
    float t=uTime;
    float wob=(isDerecho?0.04:0.06)*mwe_gnoise(float3(q.x*4.0,0.0,t*0.25))+0.03*sin(q.x*7.0);
    float coreY=q.y-bow-wob;
    // 离散对流泡（珠链状）：相位沿前缘推进 -t*2.0，对流泡沿带传播
    float cells=0.45+0.70*pow(sin(q.x*(isDerecho?8.5:7.5)-t*2.0+mwe_gnoise(float3(q.x*3.0,1.0,t*0.30))*2.5)*0.5+0.5,1.8);
    float band=exp(-pow(coreY/(isDerecho?0.13:0.15),2.0))*cells;
    float tail=exp(-pow((coreY+(isDerecho?0.28:0.24))/(isDerecho?0.28:0.20),2.0))
              *(0.50+0.30*mwe_fbm(float3(q*4.0,2.0+t*0.30),3))*(isDerecho?1.15:0.85); // 后部层状云盾
    float span=smoothstep(-halfW-0.2,-halfW+0.05,q.x)*(1.0-smoothstep(halfW-0.05,halfW+0.2,q.x));
    f=(band+tail)*span;
  } else if(uShape==5){   // MCS：连片冷云盾 + 前缘活跃对流线 + 内部层次（红外图校准，非均匀白饼）
    float t=uTime;
    float n=mwe_fbm(float3(q*2.8,t*0.16),4), n2=mwe_fbm(float3(q*6.0,2.0+t*0.30),3);
    float av=length(float2(q.x/1.15,q.y/0.92))+0.24*(n-0.5)+0.12*(n2-0.5);
    float shield=1.0-smoothstep(0.60,1.02,av);
    float front=exp(-pow((q.y+0.30-0.10*sin(q.x*3.0-t*1.2))/0.15,2.0))
                *smoothstep(-1.0,-0.7,q.x)*(1.0-smoothstep(0.7,1.0,q.x));
    float cells=0.40+0.60*mwe_fbm(float3(q*8.0,4.0+t*0.45),3);
    f=clamp(shield*(0.52+0.28*n)+front*cells*0.85,0.0,1.0);
  } else if(uShape==6){   // 沙尘暴 haboob：弧形陡立沙墙前缘 + 前方干净裸地 + 墙顶翻卷云（NASA 图校准）
    float t=uTime;
    float n=mwe_fbm(float3(q*3.0,4.0+t*0.30),3);
    float edgeY=-0.18+0.34*exp(-pow((q.x-0.05)/0.90,2.0))+0.08*mwe_gnoise(float3(q.x*3.5,2.0,t*0.35))+0.03*sin(t*1.1+q.x*2.0);
    float front=smoothstep(edgeY-0.06,edgeY+0.10,q.y);          // 前方干净裸地
    float wall=exp(-pow((q.y-edgeY-0.06)/0.14,2.0))*smoothstep(-1.35,-0.60,q.x)*(1.0-smoothstep(0.60,1.35,q.x));
    float curls=exp(-pow((q.y-edgeY-0.14)/0.10,2.0))*smoothstep(0.55,0.85,mwe_fbm(float3(q*6.0,2.0+t*0.40),3))*0.45; // 沙墙顶白卷云
    float rrD=length(float2(q.x/1.40,q.y/0.90))+0.20*(n-0.5);
    float plume=front*(1.0-smoothstep(0.55,1.08,rrD))*(0.52+0.28*n);
    float rolls=0.75+0.45*pow(sin(q.x*9.0-t*2.2+n*3.0)*0.5+0.5,2.0);
    f=clamp(max(wall*1.15*rolls,plume)+curls,0.0,1.0);
  } else if(uShape==7){   // 温带气旋：清晰单臂逗号云系（严格单臂 + 绕行<2π + 西南长尾 + 干舌 + 蜂窝细胞云）
    float t=uTime;
    float n=mwe_fbm(float3(q*2.4,t*0.14),4), n2=mwe_fbm(float3(q*6.0,3.0+t*0.28),3);
    float2 c=float2(0.10,0.06);
    float2 dd=q-c;
    float r=length(dd), a=atan2(dd.y,dd.x);
    float rrW=length(float2(dd.x/1.08,dd.y/0.90))+0.22*(n-0.5)+0.10*(n2-0.5);
    float cap=1.0-smoothstep(0.70,1.12,rrW);
    // 严格单臂：atan2(sin,cos) 折返只保留相位 0 附近一条峰（sin 会有正负双峰）；
    // 系数 1.7 → 绕行 log(1/0.14)*1.7≈3.3 rad（约 190°），明显开口逗号而非 C 环
    float warp=0.45*mwe_gnoise(float3(q*2.5,t*0.25))+0.20*mwe_gnoise(float3(q*5.0,1.7+t*0.35));
    float sPhase=a-log(max(r,0.14))*1.7+warp;
    float dAng=atan2(sin(sPhase),cos(sPhase));
    float arm=exp(-pow(dAng/1.05,2.0));
    float armEnv=smoothstep(0.10,0.22,r)*(1.0-smoothstep(0.88,1.20,r));
    // 逗号长尾：自西南侧拖出的冷锋云带，与主臂尾端衔接
    float tail=exp(-pow((q.y+0.34+0.22*q.x)/0.16,2.0))
              *smoothstep(-1.35,-0.95,q.x)*(1.0-smoothstep(0.15,0.55,q.x))*0.95;
    // 致密涡核（逗号头部，真实图里是清晰亮白小涡）
    float core=exp(-pow(r/0.24,2.0))*(0.90+0.30*n);
    // 干舌已移除（用户"不加干舌呢？"）：实测楔形干舌把 cap 切成空心 C 弧，反而毁掉单臂逗号；
    // 逗号形改由「严格单臂 + 亮涡核 + 西南长尾 + 云罩偏心」自然形成。
    float cells=smoothstep(0.52,0.76,mwe_fbm(float3(q*6.5,4.0+t*0.40),3))*(1.0-smoothstep(0.86,1.28,rrW))*0.35;
    float body=cap*(0.42+0.10*n2)+arm*armEnv*(0.95+0.15*n)+tail;
    body+=cells;
    body=max(body,core*1.70);
    f=clamp(body,0.0,1.0);
  } else if(uShape==8){   // 冬季风暴：大范围弧形锋面雪带 + 拉长层状纹理（NASA 冬季风暴图校准，非圆饼）
    float t=uTime;
    float n1=mwe_fbm(float3(q*2.2,t*0.14),4), n2=mwe_fbm(float3(q*6.0,3.0+t*0.28),3);
    float2 qc=float2(q.x+0.10,q.y-0.06);
    float rrW=length(float2(qc.x/1.25,qc.y/0.78))+0.20*(n1-0.5)+0.10*(n2-0.5);
    float sheet=1.0-smoothstep(0.62,1.06,rrW);
    float bands=0.40+0.60*mwe_fbm(float3(q*float2(2.2,9.0),4.0+t*0.35),3);
    float arc=exp(-pow((length(qc)-0.55)/0.22,2.0))*0.35;    // 弧形锋面雪带
    f=clamp(sheet*bands+arc*bands,0.0,1.0);
  } else if(uShape==9){   // 冰暴：薄而均匀的冻雨层状云带，沿暖湿气流弯曲拉长、边缘柔和
    float t=uTime;
    float n=mwe_fbm(float3(q*2.4,1.0+t*0.16),4);
    float bend=0.12*sin(q.x*1.4);
    float band=length(float2(q.x/1.38,(q.y-bend)/0.62))+0.16*(n-0.5);
    float fil=0.55+0.40*mwe_fbm(float3(q.x*2.5-t*0.5,(q.y-bend)*7.0,2.0),3);
    f=(1.0-smoothstep(0.58,1.04,band))*(0.78+0.20*n)*fil;
  } else if(uShape==10){  // 浓雾：连续柔和乳白薄纱，低对比浓淡起伏（去豹纹暗斑）
    float t=uTime;
    float n1=mwe_fbm(float3(q*1.8,t*0.12),4), n2=mwe_fbm(float3(q*4.5,2.0+t*0.20),3);
    float rrW=rr+0.16*(n1-0.5);
    float veil=1.0-smoothstep(0.52,1.12,rrW);
    f=veil*(0.88+0.06*(n1-0.5)+0.03*(n2-0.5));   // 低对比柔和乳白薄纱，去豹纹暗斑
  } else if(uShape==11){  // 大气河：强弯曲、宽窄起伏的水汽输送带 + 纤维丝缕 + 头部气旋云系（卫星图校准）
    float t=uTime;
    float bend=0.35*sin(q.x*1.35+0.4)+0.12*mwe_gnoise(float3(q.x*2.0,0.0,t*0.15));
    float w=0.24+0.14*mwe_gnoise(float3(q.x*1.8,3.0,t*0.15));
    float band=(1.0-smoothstep(0.68,1.08,abs(q.y-bend)/max(w,0.05)))
              *smoothstep(-1.45,-1.05,q.x)*(1.0-smoothstep(1.05,1.45,q.x));
    float fil=0.52+0.52*mwe_fbm(float3(q.x*2.8-t*1.4,(q.y-bend)*12.0,1.0),3); // 纤维丝缕自西向东推进
    float head=exp(-pow(length(q-float2(-0.95,bend+0.05))/0.46,2.0))*0.75;
    float cells=smoothstep(0.58,0.78,mwe_fbm(float3(q*6.0-t*0.4,4.0),3))*0.25;
    f=clamp(band*fil+head*(0.5+0.5*fil)+cells*band,0.0,1.0);
  } else if(uShape==12){  // 尘卷风：细长弯曲旋转尘柱截面（真实尘卷风/龙卷风照片校准，配合默认 72° 侧视）
    float t=uTime;
    float n=mwe_fbm(float3(q*4.5,2.0+t*0.35),3), n2=mwe_fbm(float3(q*9.0,5.0+t*0.55),3);
    // 柱身螺旋肋纹：沿柱缠绕 + t*1.6 向上卷升，噪声打散避免规则花纹
    float sPhase=an*2.0-rr*8.0+t*1.6+2.0*mwe_gnoise(float3(q*3.0,2.0+t*0.30));
    float rib=0.55+0.45*pow(sin(sPhase)*0.5+0.5,1.6);
    float rrW=rr+0.18*(n-0.5)+0.08*(n2-0.5);
    float core=1.0-smoothstep(0.30,0.88,rrW);
    float dustRing=exp(-pow((rr-0.55)/0.26,2.0))*(0.35+0.40*n2);
    f=clamp(core*(0.55+0.45*rib)+dustRing*0.45,0.0,1.0);
  } else if(uShape==13){  // 火焰风暴：破碎火积雨云烟团 + 向下风扇面迅速铺开的浓烟羽（去细柄烧瓶）
    float t=uTime;
    float n=mwe_fbm(float3(q*3.0,6.0+t*0.30),4), n2=mwe_fbm(float3(q*6.5,2.0+t*0.45),3);
    float2 fc=q-float2(0.0,0.26);
    float rrW=length(float2(fc.x/0.72,fc.y/0.52))+0.26*(n-0.5)+0.12*(n2-0.5);
    float body=(1.0-smoothstep(0.45,0.95,rrW))*(0.62+0.38*n2);
    float d=max(-q.y,0.0);
    float px=q.x+0.18*sin(q.y*1.8+t*0.9)+0.22*(n-0.5);
    float fan=0.75+0.70*d;                                      // 起点即宽、连片扇形，无细柄
    float plume=exp(-pow(px/max(fan,0.05),2.0))
                *smoothstep(0.0,0.18,d+0.18)*(1.0-smoothstep(0.65,1.05,d))*(0.55+0.45*n)*0.90;
    f=clamp(max(body,plume),0.0,1.0);
  } else if(uShape==15){  // 极地涡旋：边缘锁定差动扭曲 + 团块沿臂向心流动（转速最慢）
    float t=uTime;
    float armN=uArms;
    float warp=mwe_gnoise(float3(q*1.8,0.0))*1.4+0.45*mwe_gnoise(float3(q*4.0,1.3));
    float sArc=(1.0-rr)*3.4;                       // 线性弧长，梯度放缓，避免同心细环
    float armPhase=an*armN+sArc+warp;
    float along=sArc-t*uFlowSpeed;
    float lane=armPhase;                           // 沿臂守恒通道，云团贴臂走
    float clump=mwe_fbm(float3(cos(lane)*1.3,sin(lane)*1.3,along*0.8+t*0.18),3);
    float band=pow(sin(armPhase)*0.5+0.5,2.0)*(0.5+0.9*clump)*smoothstep(0.14,0.28,rr);
    // 极地涡旋：松散连续云盖填臂间 + 弱内雨带 + 拉长破碎不规则外缘（冷涡云带特征）
    float innerRB=exp(-pow((rr-0.27)/0.12,2.0))*(0.55+0.45*clump);
    float veil=0.62+0.10*mwe_gnoise(float3(q*2.6,0.0));
    float edgeA=an+t*uFlowSpeed*0.12;                 // 纯角向进动(∂/∂r=0，不缠圆)
    float e1=mwe_gnoise(float3(cos(edgeA*2.0)*1.3,sin(edgeA*2.0)*1.3,t*uFlowSpeed*0.14));
    float e2=mwe_gnoise(float3(cos(edgeA*3.0)*1.2,sin(edgeA*3.0)*1.2,t*uFlowSpeed*0.18+2.7));
    float e3=mwe_gnoise(float3(cos(edgeA*7.0)*1.1,sin(edgeA*7.0)*1.1,t*uFlowSpeed*0.24+5.3));
    float e4=mwe_gnoise(float3(cos(edgeA*11.0)*1.0,sin(edgeA*11.0)*1.0,t*uFlowSpeed*0.30+9.1));
    float stretch=0.11*cos(2.0*(edgeA-0.6));          // 大尺度椭圆拉伸
    float capEdge=0.86+stretch+0.17*e1+0.12*e2+0.065*e3+0.035*e4;
    float core=clamp(veil+0.32*band*(1.0-smoothstep(0.6,1.0,rr))+0.18*innerRB,0.0,1.0)
               *(1.0-smoothstep(capEdge-0.22,capEdge+0.20,rr));
    float debT=t*uFlowSpeed*0.45;
    float debN=mwe_fbm(float3(q*8.0,debT),3);
    float debris=smoothstep(0.55,0.82,debN)*(0.65+0.35*sin(debT*2.0+debN*6.28))
                 *smoothstep(capEdge-0.18,capEdge+0.08,rr)*(1.0-smoothstep(capEdge+0.18,capEdge+0.42,rr))*0.30;
    f=core+debris;
  } else if(uShape==16){  // 超级风暴：边缘锁定差动扭曲 + 巨型多臂团块向心流动
    float t=uTime;
    float armN=uArms;
    float warp=mwe_gnoise(float3(q*2.0,0.0))*1.5+0.50*mwe_gnoise(float3(q*4.5,1.3));
    float sArc=(1.0-rr)*4.5;                       // 线性弧长，梯度放缓，避免同心细环
    float armPhase=an*armN+sArc+warp;
    float along=sArc-t*uFlowSpeed;
    float lane=armPhase;                           // 沿臂守恒通道，云团贴臂走
    float clump=mwe_fbm(float3(cos(lane)*1.3,sin(lane)*1.3,along*0.8+t*0.20),3);
    float band=pow(sin(armPhase)*0.5+0.5,2.0)*(0.5+0.9*clump)*smoothstep(0.14,0.28,rr);
    // 超级风暴：致密中心云盖(CDO)填满臂间 + 内雨带（眼墙外一圈，同样沿臂流动）
    // 内雨带参与 along 流动，不含 t·ω(r) 差动相位 → 不缠圆
    float innerRB=exp(-pow((rr-0.27)/0.17,2.0))*(0.60+0.40*clump);
    float veil=0.66+0.10*mwe_gnoise(float3(q*2.8,0.0));
    // 超级风暴：巨型多臂羽状外缘，臂向长雨带外伸（纯角向，非 t·ω(r) → 不缠圆）
    float edgeA=an+t*uFlowSpeed*0.12;
    float e1=mwe_gnoise(float3(cos(edgeA*2.0)*1.3,sin(edgeA*2.0)*1.3,t*uFlowSpeed*0.14+1.3));
    float e2=mwe_gnoise(float3(cos(edgeA*3.0)*1.2,sin(edgeA*3.0)*1.2,t*uFlowSpeed*0.18+4.1));
    float e3=mwe_gnoise(float3(cos(edgeA*5.0)*1.1,sin(edgeA*5.0)*1.1,t*uFlowSpeed*0.24+7.3));
    float e4=mwe_gnoise(float3(cos(edgeA*9.0)*1.0,sin(edgeA*9.0)*1.0,t*uFlowSpeed*0.30+11.0));
    float armReach=0.08*pow(sin(edgeA*armN)*0.5+0.5,2.0);   // 4 条臂方向外伸成羽状雨带
    float capEdge=0.84+0.15*e1+0.11*e2+0.07*e3+0.04*e4+armReach;
    float core=clamp(veil+0.30*band*(1.0-smoothstep(0.6,1.0,rr))+0.16*innerRB,0.0,1.0)
               *(1.0-smoothstep(capEdge-0.22,capEdge+0.20,rr));
    float debT=t*uFlowSpeed*0.45;
    float debN=mwe_fbm(float3(q*8.0,debT),3);
    float debris=smoothstep(0.55,0.82,debN)*(0.65+0.35*sin(debT*2.0+debN*6.28))
                 *smoothstep(capEdge-0.18,capEdge+0.08,rr)*(1.0-smoothstep(capEdge+0.18,capEdge+0.42,rr))*0.30;
    f=core+debris;
  }
  return clamp(f,0.0,1.0);
}

float mwe_density(float3 p, float preShape){
  // ===== 气旋动态：完全注入式（边缘锁定 + 云团沿臂卷至眼墙消失）=====
  // 全场静态坐标层：臂通道、外缘生成点、眼壁位置、碎云环带全部不转，绝不缠圆。
  // 全部动感由 shapeField 内"云团沿臂向内流动"承载：外缘新生 → 沿螺旋臂卷入 → 眼壁处湮灭消失。
  // 中心区域同样由内流驱动（不再加刚体旋转核），直到抵达眼墙才淡出。
  if(p.y < -0.01 || p.y > uH + 0.01 || length(p.xz) > uR*2.65) return 0.0;
  float sliceZ = lerp(uR*2.65, 0.035*max(uR,0.01), clamp(uCut,0.0,1.0));
  if(abs(p.z) > sliceZ) return 0.0;
  bool spinStorm = (uShape==0 || uShape==15 || uShape==16);
  float3 pr = p;
  float rRaw = length(p.xz);
  if(spinStorm){
    float rrRaw = clamp(rRaw/max(uR,0.01), 0.08, 1.0);
    float diff = 1.0/rrRaw - 1.0;                         // 静态差动畸变：边缘 0，中心大
    float twist = uDiffK * diff * 0.35 * smoothstep(0.10,0.55,uStrength); // 低强度不弯臂，CDO 形成后才弯
    float cs=cos(twist), sn=sin(twist);
    pr.xz = mul(float2x2(cs,-sn,sn,cs), pr.xz);                     // q 平面顺时针 → 屏幕逆时针（北半球）
  }
  float r=length(pr.xz);
  float yn=clamp(pr.y/max(uH,0.01),0.0,1.0);
  if(uShape==12){
    // 尘柱随高度略弯曲倾斜（真实尘卷风常不是笔直垂线）
    pr.xz -= float2(0.28*sin(yn*2.8+0.3+uTime*0.35), 0.12*cos(yn*2.4+uTime*0.28))*uR;
    r=length(pr.xz);
  }
  float rr=r/max(uR,0.01);

  // 锥柱（尘卷）：底部宽、向上收窄成细长柱，地面扬沙裙外扩
  float coneR = lerp(1.0, lerp(1.0,0.22,yn), uCone);
  if(uShape==12) coneR *= 1.0 + 1.60*exp(-pow(yn/0.14,2.0));  // 底部连续外扩成扬沙裙，与柱身一体无接缝
  rr /= coneR;

  float H = (uShape==0) ? clamp(uHyper,0.0,1.0) : 0.0;
  float2 q = pr.xz/max(uR,0.01);
  // 连续云顶高度场 hyTop(rr)：眼墙最高(≈0.95)，经内雨带平滑降到 CDO 顶(≈0.54)，
  // 消除原先 max() 窄环叠加造成的「断崖式」高度跳变；塔顶仅作小幅角向起伏
  float hyTop=0.54;
  if(H>0.01){
    float anQ=atan2(q.y,q.x);
    float dome=exp(-pow((rr-0.095)/0.12,2.0));
    float towerMod=0.07*pow(0.5+0.5*sin(anQ*22.0+mwe_gnoise(float3(q*9.0,1.0))*4.0),2.0)
                 *exp(-pow((rr-0.105)/0.11,2.0));
    hyTop=0.54+0.40*dome+towerMod;
  }
  float hEnv = (uShape==12)
    ? smoothstep(0.0,0.22,yn)*(1.0-smoothstep(0.72,1.0,yn))   // 底部渐隐接入地面，消除硬底边
    : lerp(smoothstep(0.0,0.22,yn)*(1.0-smoothstep(0.55,1.0,yn)),
          smoothstep(0.0,0.20,yn)*(1.0-smoothstep(hyTop-0.16,hyTop+0.06,yn)), H);
  float base = (preShape >= 0.0 ? preShape : mwe_shapeField(q))*hEnv;   // 团块沿臂流动由 shapeField 内的 along 驱动（叠加在旋转之上）
  if(H>0.01){
    // 贯穿全高的垂直眼井（体育场效应）：侧视时能看到中心暗井 + 两侧近垂直眼墙
    float erQ=length(q-float2(0.035,-0.025));
    base *= smoothstep(0.040,0.095,erQ);
    // 双层流出卷云：贴云顶渐散的柔雾薄纱（不再是悬空的两条规整虚线）
    // 低层接 CDO 顶向外渐隐；高层只覆眼墙上方核心区，径向自然淡出
    float anQ=atan2(q.y,q.x);
    float cirrus1=exp(-pow((yn-0.56)/0.085,2.0))*smoothstep(0.18,0.55,rr)*(1.0-smoothstep(0.85,1.35,rr));
    float cirrus2=exp(-pow((yn-0.86)/0.075,2.0))*smoothstep(0.04,0.18,rr)*(1.0-smoothstep(0.32,0.68,rr));
    // 1~2 股宽柔的高空流出羽（低频角向、贴 CDO 顶外伸，非规则虚线）
    float plume1=exp(-pow(sin((anQ-0.6)*0.5)/0.30,2.0))*smoothstep(0.45,0.85,rr)*(1.0-smoothstep(1.05,1.65,rr))
                *exp(-pow((yn-0.52)/0.13,2.0));
    float plume2=exp(-pow(sin((anQ-3.2)*0.5)/0.34,2.0))*smoothstep(0.40,0.80,rr)*(1.0-smoothstep(0.95,1.50,rr))
                *exp(-pow((yn-0.50)/0.12,2.0));
    float wisp=0.45+0.55*mwe_fbm(float3(q*4.5,yn*2.0),3);
    base += H*(cirrus1*0.26+cirrus2*0.10+(plume1*0.34+plume2*0.22)*wisp);
  }

  // 眼：台风(uShape==0)的造眼已完全在 shapeField 里按 uEyeMode 处理，这里不重复挖空。
  // 另两个气旋不共用规则圆环眼模板（旧式 eyeR=0.11+亮环 会抠出纯黑正圆+白环）：
  if(uShape==15 && uEye>0.01){
    // 极地涡旋：大尺度冷性低压，中心是宽而模糊的下沉干冷稀疏区，无闭合眼壁。
    // 边界由噪声撕碎、只压低部分密度，保留薄云与旋纹（真实北极涡旋卫星图无台风式眼）。
    float coreN=mwe_fbm(float3(pr.xz/max(uR,0.01)*2.8,2.3),3);
    float coreR=0.20+0.09*(coreN-0.5);
    float hollow=1.0-smoothstep(coreR*0.25,coreR*1.45,rr);
    base*=1.0-hollow*uEye*uEyeIntact*0.30;
  } else if(uShape==16 && uEye>0.01){
    // 超级风暴：小而不规则的毛糙眼 + 适度亮眼墙，杜绝纯黑正圆与过曝白环。
    float en=mwe_fbm(float3(pr.xz/max(uR,0.01)*7.0,2.0),3);
    float eyeR=0.070*(1.0+0.30*(en-0.5));
    float hole=smoothstep(eyeR*0.55,eyeR*1.25,rr);
    base*=1.0-uEye*uEyeIntact*(1.0-hole)*0.55;
    float wall=exp(-pow((rr-eyeR)/0.055,2.0))*(0.65+0.45*mwe_fbm(float3(pr.xz/max(uR,0.01)*12.0,1.0),3));
    base*=1.0+uEye*uEyeIntact*wall*0.55;
  }
  // 云砧：上部横向铺开
  if(uAnvil>0.01){ base*=1.0+uAnvil*0.8*smoothstep(0.55,0.95,yn); }
  // 墙云：眼壁高耸
  if(uWall>0.01){ float ring=exp(-pow((rr-0.28)/0.12,2.0)); base*=1.0+uWall*ring*1.5*smoothstep(0.3,0.9,yn); }
  // 雾：极扁贴地
  if(uFog>0.01){ base*=lerp(1.0,(0.55+0.45*(1.0-smoothstep(0.0,0.8,yn))),uFog); }

  if(base<0.01) return 0.0;
  // 噪声侵蚀（domain warp + 多频 FBM）—— 高频细节打破几何色块
  // 全场静态采样：绝不出现 φ(r,t)=t·ω(r) 这类随半径差动的累积相位（那是缠绕的唯一根源）。
  // 眼内薄云的滚动改由 shapeField 造眼分支里与眼壁同速的 eqRot 驱动（恒角速度，不缠）。
  float3 sp = pr/max(uR,0.01)*5.6;                            // 提高频率：低频噪声谷不占整象限，避免单侧被"吸干"
  // 全场噪声域不再随时间摆动：14 类动态统一由 shapeField 内部噪声演化/相位推进承载，外缘严格锁定
  sp += 0.36*float3(mwe_gnoise(sp),mwe_gnoise(sp+7.1),mwe_gnoise(sp+19.3));
  float n = mwe_fbm(sp,2);
  // 台风(uShape==0)：连续云盖只做中度侵蚀保住主体；极地涡旋/超级风暴：更强镂空
  bool isTy = (uShape==0);
  bool isCyclone = (uShape==15 || uShape==16);
  float ero = mwe_fbm(sp*(isTy?3.0:(isCyclone?3.6:2.7)), 1);
  float nFine = isTy ? mwe_fbm(sp*6.0,1) : 0.0;
  // 极地涡旋/超级风暴原共用 0.50 强侵蚀，会把静态噪声谷放大成中心黑洞；拆开适度化
  float eroAmt = isTy ? lerp(0.06,0.30,smoothstep(0.0,0.45,uStrength))
               : (uShape==15 ? 0.24 : (uShape==16 ? 0.30 : (uShape==7 ? 0.18 : (uShape==10 ? 0.04 : 0.28))));
  eroAmt *= (1.0-0.55*H);                  // 超飓风超 CDG：均匀致密，弱化静态噪声谷镂空
  // 气旋涡心密度基底抬升：只作用于中心区，避免 n 低谷被硬截断成纯黑圆洞，同时保留外围明暗对比
  float floorBoost = (uShape==10) ? 0.28 : ((isCyclone && !isTy) ? (1.0-smoothstep(0.08,0.42,rr))*(uShape==15?0.18:0.06) : 0.0);
  float nW = (uShape==10) ? 0.32 : 0.80;   // 浓雾低对比：压低噪声起伏，不留豹纹暗斑
  nW = lerp(nW, 0.55, H);                   // 超飓风云顶更平整
  float d = base*(0.40 + floorBoost + n*nW - ero*eroAmt + nFine*(isTy?0.10:0.0));
  // 无眼档(TD/TS)中心保底：乘性增益抬亮噪声谷，保留云纹（不能用 max 压平，否则成白圆盘）
  if(isTy){
    float eyeGateD = smoothstep(0.30,0.56,uStrength);
    float cProt = (1.0-smoothstep(0.03,0.20,rr))*(1.0-eyeGateD);
    d *= 1.0 + cProt*0.38;
  }
  // 非气旋 14 类原上限 0.68 + 吸收 8 会整片饱和成白饼，抬高上限并保留内部云纹
  d = smoothstep(0.14, isCyclone?0.68:0.73, d)*uDens;
  if(uDust>0.01) d*=lerp(1.0,0.8,uDust);
  return clamp(d,0.0,1.0);
}

// 解析光照：不再采样密度场，用云体高度+密度直接估算散射
// 每步省掉 3 次 shapeField 重算（这是上一版之后最大的剩余瓶颈）
float mwe_light(float3 p, float d){
  float yn=clamp(p.y/max(uH,0.01),0.0,1.0);
  float sky=smoothstep(0.02,0.72,yn);              // 越高受光越强
  float base=0.42 + 0.58*sky*(1.0-0.30*d);         // 厚云内部略暗
  // 超飓风：深暗眼墙内壁 + 极亮冰晶过冲塔顶，强化垂直井筒对比
  return lerp(base, 0.30 + 0.70*sky*(1.0-0.42*d), clamp(uHyper,0.0,1.0));
}
float mwe_hg(float c,float g){ float g2=g*g; return (1.0-g2)/(12.566*pow(abs(1.0+g2-2.0*g*c),1.5)); }


            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.qxy;
                float t = radians(_Tilt);
                float3 dir = normalize(float3(0.0, -cos(t), -sin(t)));
                float3 right = float3(1.0, 0.0, 0.0);
                float3 up = normalize(cross(right, dir));
                bool isDustDevil = (uShape == 12);
                float3 ro = right*uv.x + up*uv.y - dir*(isDustDevil ? 4.2 : 3.0);
                float3 rd = dir;

                // Tight marching interval = ray vs bounding box |x|,|z| <= B, y in [0,uH]
                // 仅台风西侧水汽带需要 2.65，其余 16 类在 z 向收紧到 1.85（步进区间 -30%）
                float B = uR * ((uShape == 0) ? 2.65 : 1.85);
                // uCut 0..1 连续：0=完整云体，1=0.035*uR 薄剖面；中间值连续收窄，无整数跳变
                float cutK = clamp(uCut, 0.0, 1.0);
                float sliceZ = lerp(B, 0.035*max(uR, 0.01), cutK);
                float t0 = 0.0, t1 = 8.6;
                if(abs(ro.x) > B) return float4(0.0, 0.0, 0.0, 0.0);
                if(abs(rd.y) > 0.0001)
                {
                    float ya = (0.0 - ro.y) / rd.y, yb = (uH - ro.y) / rd.y;
                    t0 = max(t0, min(ya, yb) - 0.02);
                    t1 = min(t1, max(ya, yb) + 0.02);
                }
                else if(ro.y < 0.0 || ro.y > uH) return float4(0.0, 0.0, 0.0, 0.0);
                if(abs(rd.z) > 0.0001)
                {
                    float za = (-B - ro.z) / rd.z, zb = (B - ro.z) / rd.z;
                    t0 = max(t0, min(za, zb));
                    t1 = min(t1, max(za, zb));
                }
                else if(abs(ro.z) > B) return float4(0.0, 0.0, 0.0, 0.0);
                t0 = clamp(t0, 0.0, 8.6);
                t1 = clamp(t1, 0.0, 8.6);
                if(t1 <= t0 + 0.001) return float4(0.0, 0.0, 0.0, 0.0);
                // 解析收窄步进区间到 |p.z|<=sliceZ：全部步数都打在当前切片内
                if(cutK > 0.001 && !isDustDevil)
                {
                    if(abs(rd.z) > 0.0001)
                    {
                        float tCross = -ro.z/rd.z, span = sliceZ/abs(rd.z);
                        t0 = max(t0, tCross - span); t1 = min(t1, tCross + span);
                    }
                    else if(abs(ro.z) > sliceZ) { t0 = 1.0; t1 = 0.0; }
                }
                // 自适应步数：区间越窄步数越少，薄剖面 28→10 步（stepLen 仍 0.007uR，足够细）
                int steps = (int)clamp(_Steps * clamp((t1 - t0) / (5.30 * max(uR, 0.01)), 0.32, 1.0), 10.0, 48.0);
                float stepLen = (t1 - t0) / (float)steps;
                float ct = max(cos(t), 0.02);

                // 统一 hoist：俯视(ct≈1) 与 全剖面薄切片(uCut≈1 侧视) 两种情况下
                // shapeField 沿射线近似不变，合并为单一调用点（避免 17 类形态场被 SPIR-V 重复内联
                // 导致 Vulkan 编译时间暴涨），循环外只算 1 次。
                float shape0 = -1.0;
                bool topDown = (ct > 0.9999 && cutK < 0.001);
                bool thinSide = (cutK > 0.90 && abs(rd.z) > 0.90 && uShape != 12);
                if(topDown || thinSide)
                {
                    float2 pr0 = topDown ? float2(ro.x, ro.z) : float2(ro.x, 0.0);
                    if(uShape == 0 || uShape == 15 || uShape == 16)
                    {
                        float rrRaw0 = clamp(length(pr0)/max(uR,0.01), 0.08, 1.0);
                        float twist0 = uDiffK * (1.0/rrRaw0 - 1.0) * 0.35 * smoothstep(0.10,0.55,uStrength);
                        float cs0 = cos(twist0), sn0 = sin(twist0);
                        pr0 = mul(float2x2(cs0,-sn0,sn0,cs0), pr0);
                    }
                    shape0 = mwe_shapeField(pr0 / max(uR,0.01));
                }

                float3 col = float3(0.0, 0.0, 0.0);
                float alpha = 0.0;
                bool isCyclone = (uShape == 0 || uShape == 15 || uShape == 16);
                float3 L = normalize(float3(0.6, 0.7, 0.3));
                float cosT = dot(rd, L);
                float phase = lerp(mwe_hg(cosT,0.6), mwe_hg(cosT,-0.3), 0.25)*2.0 + 0.5;
                // chevron dither breaks banding at low step counts
                float dither = frac(sin(dot(i.pos.xy, float2(12.9898,78.233)) + _Seed)*43758.5453);
                // Dynamic loop bound (from _Steps uniform) prevents HLSL/SPIR-V unrolling:
                // unrolling 48x of the 17-shape density field caused a 600s Vulkan compiler timeout.
                [loop]
                for(int s = 0; s < steps; s++)
                {
                    if(alpha > 0.97) break;
                    float tt = t0 + stepLen*((float)s + 0.35 + 0.30*dither);
                    float3 p = ro + rd*tt;
                    if(cutK > 0.001 && abs(p.z) > sliceZ) continue;
                    float d = mwe_density(p, shape0);
                    // 切片边缘羽化：避免连续收窄过程中露出硬刀口
                    if(cutK > 0.001) d *= 1.0 - smoothstep(sliceZ*0.82, sliceZ, abs(p.z));
                    if(d > 0.01)
                    {
                        float lt = mwe_light(p, d);
                        float yn = clamp(p.y/max(uH,0.01), 0.0, 1.0);
                        float3 sun = lerp(float3(0.6,0.63,0.7), uTint.rgb, 0.55)*(0.45 + lt*phase);
                        float3 amb = lerp(float3(0.30,0.34,0.42), float3(0.62,0.68,0.78), yn)*0.55;
                        float3 sc = sun + amb;
                        sc *= 0.55 + 0.45*smoothstep(0.12,0.55,d);
                        // 云层变薄时按厚度反比补偿吸收系数，保持柱光学厚度守恒（常规 uH=0.55 时系数=1）
                        float absorb = (isCyclone ? 6.0 : 6.8)
                            * (0.55/max(uH,0.05))
                            * (1.0 + 1.5*clamp(uHyper,0.0,1.0))
                            * lerp(1.0, 0.70, cutK);
                        float sa = (1.0 - exp(-d*stepLen*absorb))*(1.0 - alpha);
                        col += sc*sa;
                        alpha += sa;
                    }
                }
                return float4(col * _Alpha, alpha * _Alpha);
            }
            ENDCG
        }
    }
}
