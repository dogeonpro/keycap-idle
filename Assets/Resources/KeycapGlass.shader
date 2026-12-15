// 반투명 키캡 재질 (젤리, 레진, 크리스탈, 스위치 투명 하우징)
// 가장자리로 갈수록 진하고 밝게(프레넬) 보여서 유리/젤리 느낌이 납니다.
Shader "Keycap/Glass"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,0.6)
        _Metallic ("Metallic", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = 0.9
        _EmissionColor ("Emission", Color) = (0,0,0,0)
        _LegendTex ("Legend", 2D) = "black" {}
        _LegendColor ("Legend Color", Color) = (0,0,0,1)
        [HideInInspector] _StencilRef ("Stencil Ref", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 200
        Cull Back
        Stencil { Ref [_StencilRef] Comp Always Pass Replace }

        CGPROGRAM
        #pragma surface surf Standard alpha:fade
        #pragma target 3.0
        fixed4 _Color; half _Metallic; half _Glossiness; fixed4 _EmissionColor;
        sampler2D _LegendTex; fixed4 _LegendColor;
        struct Input { float3 viewDir; float2 uv_LegendTex; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            half rim = 1.0 - saturate(dot(normalize(IN.viewDir), o.Normal));
            half edge = rim * rim;
            half legend = tex2D(_LegendTex, IN.uv_LegendTex).a;
            o.Albedo = lerp(_Color.rgb, _LegendColor.rgb, legend);
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Emission = (_EmissionColor.rgb + _Color.rgb * (0.15 + edge * 0.5)) * (1.0 - legend);
            o.Alpha = saturate(max(lerp(_Color.a, 1.0, edge * 0.85), legend));
        }
        ENDCG
    }
    FallBack "Transparent/Diffuse"
}
