// One pass of a 9-tap Gaussian blur along _Dir (in texels; (s,0) horizontal, (0,s) vertical), 5 bilinear fetches.
// Used with Graphics.Blit by GameUI.Settings for the blurred backdrop behind the in-game Options window.
// Loaded from Resources (Shaders/OrbitBlur), so it is always in the build.
Shader "Hidden/OrbitBreaker/Blur"
{
    Properties
    {
        _MainTex ("", 2D) = "white" {}
        _Dir ("Direction (texels)", Vector) = (1, 0, 0, 0)
    }
    SubShader
    {
        ZTest Always Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _Dir;

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 o = _Dir.xy * _MainTex_TexelSize.xy;
                fixed4 c = tex2D(_MainTex, i.uv) * 0.227027;
                c += (tex2D(_MainTex, i.uv + o * 1.3846154) + tex2D(_MainTex, i.uv - o * 1.3846154)) * 0.3162162;
                c += (tex2D(_MainTex, i.uv + o * 3.2307692) + tex2D(_MainTex, i.uv - o * 3.2307692)) * 0.0702703;
                return c;
            }
            ENDCG
        }
    }
}
