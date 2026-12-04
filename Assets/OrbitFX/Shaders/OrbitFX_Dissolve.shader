// Portable "data matrix" dissolve (Built-in and URP).
// The surface is cut into small cells (in object space, scaled to world units). _Dissolve 0 = whole, 1 = gone:
// cells vanish by a per-cell / per-column random order, and the band just before a cell vanishes turns dark and shows a
// glowing hex digit (from _DigitTex, a 4x4 atlas of 0-9 A-F) that keeps changing, like falling code.
// _EmissionColor with _FlowStrength > 0 adds matrix rain over the whole surface (digits lit by heads running down columns).
Shader "OrbitFX/Dissolve"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _DigitTex ("Digits (4x4 atlas, alpha)", 2D) = "black" {}
        _CellSize ("Cell Size (world units)", Float) = 0.12
        _DigitSpeed ("Digit Change Speed", Float) = 8
        _Dissolve ("Dissolve", Range(0,1)) = 0
        [HDR] _EdgeColor ("Edge Color", Color) = (0.3,3,1,1)
        _EdgeWidth ("Edge Width", Range(0.01,0.6)) = 0.25
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,1)
        _FlowSpeed ("Rain Speed", Float) = 0
        _FlowStrength ("Rain Strength", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Pass
        {
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex; float4 _MainTex_ST; fixed4 _Color;
            sampler2D _DigitTex;
            float _CellSize, _DigitSpeed, _Dissolve, _EdgeWidth, _FlowSpeed, _FlowStrength;
            half4 _EdgeColor, _EmissionColor;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 op : TEXCOORD1; float3 on : TEXCOORD2; float3 wn : TEXCOORD3; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                float s = length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
                o.op = v.vertex.xyz * s;   // object space in world units: cells stay put on moving/rotating objects
                o.on = v.normal;
                o.wn = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float Hash (float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 an = abs(i.on);
                float2 pl = an.x > an.y && an.x > an.z ? i.op.zy : (an.y > an.z ? i.op.xz : i.op.xy);
                float2 g = pl / max(_CellSize, 0.001);
                float2 id = floor(g);
                float2 f = frac(g);
                float h1 = Hash(id), h2 = Hash(id + 17.31), col = Hash(float2(id.x, 3.7));

                // which cells go first: random per cell, nudged per column so it breaks up in vertical streaks
                float field = saturate(h1 * 0.55 + col * 0.45);
                float d = _Dissolve * (1 + _EdgeWidth);
                clip(field - d);
                float band = _Dissolve > 0.0001 ? 1 - saturate((field - d) / _EdgeWidth) : 0;

                float digit = floor(Hash(id + floor(_Time.y * _DigitSpeed * (0.5 + h2))) * 15.999);
                float2 auv = (float2(fmod(digit, 4), 3 - floor(digit / 4)) + lerp(0.08, 0.92, f)) / 4;
                float glyph = tex2D(_DigitTex, auv).a;

                fixed4 c = tex2D(_MainTex, i.uv) * _Color;
                float lam = saturate(dot(normalize(i.wn), normalize(float3(0.35, 0.85, -0.4)))) * 0.6 + 0.45;
                float3 rgb = c.rgb * lam;

                // matrix rain emission (key): bright heads run down each column, digits light up behind them
                float rain = frac(-_Time.y * _FlowSpeed * (0.6 + col) + col * 7 + id.y * 0.08);
                float head = pow(rain, 5);
                float e = lerp(1, 0.18 + glyph * (0.4 + 2.2 * head), _FlowStrength);
                rgb += _EmissionColor.rgb * e;

                // dissolve band: dark cell with a glowing digit, brightest right before it disappears
                rgb = lerp(rgb, rgb * 0.15, band);
                rgb += _EdgeColor.rgb * band * (glyph * 1.3 + 0.12 + band * band * 0.4);
                return fixed4(rgb, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
