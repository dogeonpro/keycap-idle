// 광고 보고 TP 2배 중일 때 키캡 화면 테두리를 따라 타오르는 불꽃 (UI용).
// 둥근 사각형 테두리에서 바깥으로 불길이 일렁이며 위로 솟아요. 색을 '더해서' 그려요.
Shader "Keycap/UIFire"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Size ("Image size (px)", Vector) = (900, 720, 0, 0)
        _Card ("Card half size (px), radius, y offset", Vector) = (390, 290, 50, 0)
        _Strength ("Strength", Range(0, 1.5)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Blend One One
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Cull Off
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Size, _Card;
            float _Strength;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            float hash (float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise (float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x),
                            lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), u.x), u.y);
            }
            float fbm (float2 p)
            {
                float v = 0, a = 0.5;
                for (int k = 0; k < 4; k++) { v += a * noise(p); p = p * 2.03 + 17.1; a *= 0.5; }
                return v;
            }

            // 둥근 사각형까지 거리 (바깥 +, 안쪽 -)
            float sdRound (float2 p, float2 b, float r)
            {
                float2 q = abs(p) - b + r;
                return length(max(q, 0)) + min(max(q.x, q.y), 0) - r;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 p = (i.uv - 0.5) * _Size.xy + float2(0, _Card.w); // 픽셀 단위, 키캡 화면 가운데가 0
                float d = sdRound(p, _Card.xy, _Card.z);

                // 바깥쪽 방향 (위쪽 테두리일수록 불길이 길게)
                float2 e = 1.5;
                float2 n = normalize(float2(sdRound(p + float2(e.x, 0), _Card.xy, _Card.z) - sdRound(p - float2(e.x, 0), _Card.xy, _Card.z),
                                            sdRound(p + float2(0, e.y), _Card.xy, _Card.z) - sdRound(p - float2(0, e.y), _Card.xy, _Card.z)) + 1e-4);
                float up = saturate(n.y);

                // 위로 흘러가는 일렁이는 무늬
                float2 q = p * 0.011;
                float w = fbm(q * float2(2.4, 0.75) + float2(0, -t * 2.4));
                float w2 = fbm(q * float2(4.5, 2.2) + float2(t * 0.4, -t * 4.0));
                float len = (22 + 75 * up) * (0.15 + 2.4 * w * w) * (0.65 + 0.7 * w2);

                // 테두리에서 바깥으로 갈수록 식는 열기
                float heat = d >= 0 ? saturate(1 - d / len) : saturate(1 + d / 9);
                heat = pow(heat, 1.35);
                heat *= 0.75 + 0.5 * w2;

                // 붉은색 → 주황 → 노랑 → 흰빛
                float3 col = lerp(float3(0.55, 0.05, 0.0), float3(1.0, 0.38, 0.03), saturate(heat * 2));
                col = lerp(col, float3(1.0, 0.82, 0.25), saturate(heat * 2 - 0.8));
                col = lerp(col, float3(1.0, 0.97, 0.8), saturate(heat * 3 - 2.4));

                // 가장자리 부드럽게, 이미지 끝에서는 0
                float2 edge = min(i.uv, 1 - i.uv) * _Size.xy;
                float fadeEdge = saturate(min(edge.x, edge.y) / 24);

                float a = saturate(heat * 1.4) * fadeEdge * _Strength * i.color.a;
                return fixed4(col * a, 0);
            }
            ENDCG
        }
    }
}
