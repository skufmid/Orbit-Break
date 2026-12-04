// Rising light on the central tower, after jsp_cyber_kit's GreebleRects flow layer: on each circuit line (Lines R)
// a thin pulse climbs, pow(frac(v * 1.5 - t + phase), 60), phase per line from Lines G. Drawn additively on a shell
// just outside the tower (World.BuildPlatforms), with the same tiling as the tower's kit texture.
Shader "OrbitBreaker/TowerFlow"
{
    Properties
    {
        _LinesTex ("Lines (R line mask, G phase)", 2D) = "black" {}
        _Color ("Line colour", Color) = (0.19, 0.58, 1, 1)
        _HotColor ("Pulse head colour", Color) = (0.89, 0.98, 1, 1)
        _Speed ("Speed (tiles' worth of phase per second)", Float) = 1
        _Intensity ("Intensity", Float) = 0.06
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_LinesTex); SAMPLER(sampler_LinesTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _LinesTex_ST;
                half4 _Color, _HotColor;
                float _Speed, _Intensity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv * _LinesTex_ST.xy + _LinesTex_ST.zw;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 l = SAMPLE_TEXTURE2D(_LinesTex, sampler_LinesTex, i.uv);
                float pulse = pow(frac(i.uv.y * 1.5 - _Time.y * _Speed + l.g), 60.0); // phase falls with time -> pulse moves up (+v)
                half e = l.r * (pulse * 25.0 + 0.04) * _Intensity;                  // kit: emission strength 25 at the head, 0.04 base
                half3 c = lerp(_Color.rgb, _HotColor.rgb, saturate(pulse * 0.55)) * e;
                return half4(MixFogColor(c, half3(0, 0, 0), i.fog), 1);             // additive: fog fades it to nothing
            }
            ENDHLSL
        }
    }
}
