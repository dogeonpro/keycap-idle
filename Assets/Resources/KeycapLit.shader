// 불투명 키캡 재질 (플라스틱, 우드, 금속 등)
// - 윗면 인쇄 글자(_LegendTex)
// - 실제 재질 사진(_Detail*): 나무결, 금속 헤어라인, 플라스틱 표면을 '삼면 투영'으로 입힘
//   (키캡 모양에 UV를 따로 만들 필요 없이 위·옆·앞 세 방향에서 사진을 비춰 붙이는 방식)
// - 표면 미세 질감(_Grain): 사진이 없을 때 쓰는 간단한 대체 질감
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

        _DetailAlbedo ("Detail Color", 2D) = "gray" {}
        _DetailNormal ("Detail Normal", 2D) = "bump" {}
        _DetailRough ("Detail Roughness", 2D) = "gray" {}
        _DetailScale ("Detail Scale", Float) = 2
        _AlbedoAmount ("Detail Color Amount", Range(0,1)) = 0
        _NormalStrength ("Detail Normal Strength", Range(0,2)) = 0
        _RoughAmount ("Detail Roughness Amount", Range(0,2)) = 0
        [HideInInspector] _StencilRef ("Stencil Ref", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        // 주인공 키캡은 1, 나머지는 0을 적어 둬요 (오라 빛이 주인공만 피해서 그려지게)
        Stencil { Ref [_StencilRef] Comp Always Pass Replace }

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.0

        fixed4 _Color;
        half _Metallic;
        half _Glossiness;
        fixed4 _EmissionColor;
        sampler2D _LegendTex;
        fixed4 _LegendColor;
        half _Grain;

        sampler2D _DetailAlbedo, _DetailNormal, _DetailRough;
        float _DetailScale;
        half _AlbedoAmount, _NormalStrength, _RoughAmount;

        struct Input
        {
            float2 uv_LegendTex;
            float3 worldPos;
            float3 objPos;
            float3 objNormal;
            float3 worldNormal;
            INTERNAL_DATA
        };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.objPos = v.vertex.xyz;
            o.objNormal = v.normal;
        }

        float hash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            // 세 방향 투영 가중치 (면이 향한 방향일수록 그 방향 사진을 많이 씀)
            float3 n = normalize(IN.objNormal);
            float3 bw = pow(abs(n), 4.0);
            bw /= (bw.x + bw.y + bw.z);
            float3 p = IN.objPos * _DetailScale;
            float2 uvX = p.zy, uvY = p.xz, uvZ = p.xy;

            // 색: 사진의 밝고 어두운 무늬만 가져와 키캡 색에 곱함
            half3 dc = tex2D(_DetailAlbedo, uvX).rgb * bw.x + tex2D(_DetailAlbedo, uvY).rgb * bw.y + tex2D(_DetailAlbedo, uvZ).rgb * bw.z;
            half3 dcMean = tex2Dlod(_DetailAlbedo, float4(0.5, 0.5, 0, 12)).rgb;
            half3 ratio = dc / max(dcMean, 0.02);

            // 거칠기: 사진에서 반짝이는 곳/덜 반짝이는 곳 차이
            half r = tex2D(_DetailRough, uvX).r * bw.x + tex2D(_DetailRough, uvY).r * bw.y + tex2D(_DetailRough, uvZ).r * bw.z;
            half rMean = tex2Dlod(_DetailRough, float4(0.5, 0.5, 0, 12)).r;

            // 표면 요철 (노멀맵 삼면 투영, whiteout 방식)
            half3 tX = UnpackNormal(tex2D(_DetailNormal, uvX));
            half3 tY = UnpackNormal(tex2D(_DetailNormal, uvY));
            half3 tZ = UnpackNormal(tex2D(_DetailNormal, uvZ));
            float3 nX = float3(tX.xy + n.zy, abs(tX.z) * n.x);
            float3 nY = float3(tY.xy + n.xz, abs(tY.z) * n.y);
            float3 nZ = float3(tZ.xy + n.xy, abs(tZ.z) * n.z);
            float3 nObj = normalize(nX.zyx * bw.x + nY.xzy * bw.y + nZ.xyz * bw.z);
            nObj = normalize(lerp(n, nObj, _NormalStrength));
            float3 nW = normalize(mul((float3x3)unity_ObjectToWorld, nObj));

            // 월드 노멀 → 표면 셰이더가 쓰는 탄젠트 공간
            float3 Tw = WorldNormalVector(IN, float3(1, 0, 0));
            float3 Bw = WorldNormalVector(IN, float3(0, 1, 0));
            float3 Nw = WorldNormalVector(IN, float3(0, 0, 1));
            o.Normal = normalize(float3(dot(Tw, nW), dot(Bw, nW), dot(Nw, nW)));

            float g = hash(floor(IN.worldPos * 220.0));
            half legend = tex2D(_LegendTex, IN.uv_LegendTex).a;
            fixed3 albedo = _Color.rgb * lerp(half3(1, 1, 1), ratio, _AlbedoAmount) * (1.0 - _Grain * 0.04 * g);
            o.Albedo = lerp(albedo, _LegendColor.rgb, legend);
            o.Metallic = _Metallic * (1.0 - legend);
            half smooth = _Glossiness - (r - rMean) * _RoughAmount - _Grain * 0.08 * g;
            o.Smoothness = saturate(smooth) * (1.0 - legend * 0.4);
            o.Emission = _EmissionColor.rgb * (1.0 - legend);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
