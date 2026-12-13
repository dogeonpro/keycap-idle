// 바닥에 닿는 부분의 부드러운 그림자 (곱하기 블렌드)
Shader "Keycap/Blob"
{
    Properties
    {
        _MainTex ("Blob", 2D) = "white" {}
        _Strength ("Strength", Range(0,1)) = 0.5
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend DstColor Zero
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; half _Strength;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                half a = tex2D(_MainTex, i.uv).a * _Strength;
                return fixed4(1 - a, 1 - a, 1 - a, 1);
            }
            ENDCG
        }
    }
}
