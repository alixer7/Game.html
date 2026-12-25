// Logos, race numbers and panel gaps that lie on the paint.
Shader "Overcrest/CarDecal"
{
    Properties
    {
        _Paint ("Main colour", Vector) = (0.8, 0.8, 0.8, 1)
        _Paint2 ("Second colour", Vector) = (0.03, 0.03, 0.04, 1)
        _Paint3 ("Accent", Vector) = (1, 0.3, 0.05, 1)
        _Look ("Flake, base roughness, livery, brake heat", Vector) = (0.5, 0.45, 0, 0)
        _Lights ("Head, tail, brake, jet", Vector) = (1, 1, 0, 0)
        _AmbSky ("Sky light", Vector) = (0.35, 0.42, 0.62, 1)
        _AmbGround ("Ground light", Vector) = (0.15, 0.15, 0.14, 1)
        _Ghost ("Ghost tint, opacity", Vector) = (0.3, 0.8, 1, 0.5)
        _MainTex ("Decals", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back ZWrite Off Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #define _CAR_DECAL 1
            #include "OvercrestCar.hlsl"
            ENDHLSL
        }
    }
}
