// The car: clear coated paint with a livery drawn in object space, trim with per vertex material values, canopy glass, lights.
Shader "Overcrest/Car"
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
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_local _CAR_PAINT _CAR_TRIM _CAR_GLASS _CAR_LIGHT
            #include "OvercrestCar.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex OcShadowVert
            #pragma fragment OcShadowFrag
            #include "OvercrestCarParams.hlsl"
            #include "OvercrestShadow.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex OcDepthVert
            #pragma fragment OcDepthFrag
            #include "OvercrestCarParams.hlsl"
            #include "OvercrestShadow.hlsl"
            ENDHLSL
        }
    }
}
