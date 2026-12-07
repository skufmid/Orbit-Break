// Depth/stencil-only passes that let the player be seen through the king stage's slanted ceiling slab
// (StageController.BuildKingSlantCeiling). Draws no colour. Three materials from Resources/OrbitMaterials/SlabMask, in order:
// mark (stencil 1 where the slab is the visible surface), clear (depth back to the far plane on those pixels, stencil 0),
// then the player, then restore (the slab's depth again, so later transparents stay behind it).
Shader "OrbitBreaker/SlabMask"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil compare", Float) = 8
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilOp ("Stencil pass op", Float) = 0
        _Far ("Push to the far plane (0/1)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            ColorMask 0
            ZWrite On
            ZTest [_ZTest]
            Cull Back
            Stencil { Ref 1 Comp [_StencilComp] Pass [_StencilOp] }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _ZTest, _StencilComp, _StencilOp, _Far;
            CBUFFER_END

            float4 vert(float4 positionOS : POSITION) : SV_POSITION
            {
                float4 p = TransformObjectToHClip(positionOS.xyz);
                if (_Far > 0.5)
                {
                #if UNITY_REVERSED_Z
                    p.z = 1e-6 * p.w;
                #else
                    p.z = p.w * (1 - 1e-6);
                #endif
                }
                return p;
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
