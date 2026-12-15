// 빛나는 효과용 (후광, 불꽃, 번개, 플라즈마). 색을 '더해서' 그려서 어두운 배경에서 환하게 빛나 보여요.
Shader "Keycap/Additive"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        [HideInInspector] _ZTest ("ZTest", Float) = 4          // 4 = 보통 (가려지면 안 보임)
        [HideInInspector] _StencilComp ("Stencil Comp", Float) = 8 // 8 = 항상
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        ZTest [_ZTest]
        // 후광·바닥 빛은 옆 키캡에 가려지지 않게 그리되, 주인공 키캡(스텐실 1) 위에는 안 그려요
        Stencil { Ref 1 Comp [_StencilComp] }
        Cull Off
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv) * i.color;
                return fixed4(c.rgb * c.a, 0);
            }
            ENDCG
        }
    }
}
