// 불투명 키캡 재질 (플라스틱, 우드, 금속 등)
// - 윗면 인쇄 글자(_LegendTex)
// - 표면 미세 질감(_Grain): PBT 같은 보송한 느낌
Shader "Keycap/Lit"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Metallic ("Metallic", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = 0.4
        _EmissionColor ("Emission", Color) = (0,0,0,0)
        _LegendTex ("Legend", 2D) = "black" {}
        _LegendColor ("Legend Color", Color) = (0,0,0,1)
        _Grain ("Grain", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        fixed4 _Color;
        half _Metallic;
        half _Glossiness;
        fixed4 _EmissionColor;
        sampler2D _LegendTex;
        fixed4 _LegendColor;
        half _Grain;

        struct Input { float2 uv_LegendTex; float3 worldPos; };

        float hash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float n = hash(floor(IN.worldPos * 220.0));
            half legend = tex2D(_LegendTex, IN.uv_LegendTex).a;
            fixed3 albedo = _Color.rgb * (1.0 - _Grain * 0.04 * n);
            o.Albedo = lerp(albedo, _LegendColor.rgb, legend);
            o.Metallic = _Metallic * (1.0 - legend);
            o.Smoothness = saturate(_Glossiness - _Grain * 0.08 * n) * (1.0 - legend * 0.4);
            o.Emission = _EmissionColor.rgb * (1.0 - legend);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
