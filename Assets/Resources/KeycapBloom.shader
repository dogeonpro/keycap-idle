// 빛 번짐(블룸) + 영화 같은 색감(톤매핑).
// 아주 밝은 부분(번개, 후광, 금속 반사)만 골라 흐리게 퍼뜨린 뒤 원래 화면에 더합니다.
Shader "Hidden/KeycapBloom"
{
    Properties { _MainTex ("", 2D) = "black" {} }

    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex, _BloomTex;
    float4 _MainTex_TexelSize;
    half _Threshold, _Knee, _Intensity, _Exposure;

    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
    v2f vert (appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }

    half3 Box4 (float2 uv, float d)
    {
        float4 o = _MainTex_TexelSize.xyxy * float4(-d, -d, d, d);
        return (tex2D(_MainTex, uv + o.xy).rgb + tex2D(_MainTex, uv + o.zy).rgb +
                tex2D(_MainTex, uv + o.xw).rgb + tex2D(_MainTex, uv + o.zw).rgb) * 0.25;
    }

    // 밝은 부분만 남기기 (부드러운 경계)
    half4 fragPrefilter (v2f i) : SV_Target
    {
        half3 c = Box4(i.uv, 1);
        half br = max(c.r, max(c.g, c.b));
        half soft = clamp(br - _Threshold + _Knee, 0, 2 * _Knee);
        soft = soft * soft / (4 * _Knee + 1e-4);
        half contrib = max(soft, br - _Threshold) / max(br, 1e-4);
        return half4(c * contrib, 1);
    }
    half4 fragDown (v2f i) : SV_Target { return half4(Box4(i.uv, 1), 1); }
    half4 fragUp (v2f i) : SV_Target { return half4(Box4(i.uv, 0.5), 1); }

    // ACES 근사 톤매핑: 밝은 곳이 하얗게 날아가지 않고 부드럽게 눌림
    half3 ACES (half3 x)
    {
        const half a = 2.51, b = 0.03, c = 2.43, d = 0.59, e = 0.14;
        return saturate((x * (a * x + b)) / (x * (c * x + d) + e));
    }
    half4 fragCombine (v2f i) : SV_Target
    {
        half4 src = tex2D(_MainTex, i.uv);
        half3 c = src.rgb + tex2D(_BloomTex, i.uv).rgb * _Intensity;
    #ifdef UNITY_COLORSPACE_GAMMA
        c = GammaToLinearSpace(c);
        c = ACES(c * _Exposure);
        c = LinearToGammaSpace(c);
    #else
        c = ACES(c * _Exposure);
    #endif
        return half4(c, 1);
    }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
               #pragma vertex vert
               #pragma fragment fragPrefilter
               ENDCG }
        Pass { CGPROGRAM
               #pragma vertex vert
               #pragma fragment fragDown
               ENDCG }
        Pass { Blend One One
               CGPROGRAM
               #pragma vertex vert
               #pragma fragment fragUp
               ENDCG }
        Pass { CGPROGRAM
               #pragma vertex vert
               #pragma fragment fragCombine
               ENDCG }
    }
}
