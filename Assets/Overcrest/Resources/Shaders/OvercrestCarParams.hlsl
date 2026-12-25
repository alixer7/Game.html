// Constants of the car's materials, the same in every pass so that the SRP Batcher can keep them on the GPU.
#ifndef OVERCREST_CAR_PARAMS_INCLUDED
#define OVERCREST_CAR_PARAMS_INCLUDED
#include "OvercrestCore.hlsl"
CBUFFER_START(UnityPerMaterial)
    float4 _Paint; float4 _Paint2; float4 _Paint3; float4 _Look; float4 _Lights; float4 _AmbSky; float4 _AmbGround; float4 _Ghost; float4 _MainTex_ST;
CBUFFER_END
#endif
