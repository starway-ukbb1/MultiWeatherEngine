Shader "MWE/Storm15_PolarVortex"
{
    Properties
    {
        _QuadHalfQ ("Quad Half X", Float) = 2.65
        _QuadYMin ("Quad Y Min", Float) = -0.15
        _QuadYMax ("Quad Y Max", Float) = 1.20
        uBaseFade ("Cloud Base Fade (norm)", Float) = 0.06
        uCurve ("Planet Curvature", Float) = 0
        uTopFade ("High Cloud Collapse", Float) = 0
        uAsymFade ("Asymmetric Erosion", Float) = 0
        _Tilt ("View Tilt (deg)", Float) = 0
        _Zoom ("Zoom", Float) = 120
        _Steps ("March Steps", Float) = 36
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
                        #define MWE_SHAPE 15
            #include "MWECore.cginc"
            ENDCG
        }
    }
}
