// 카메라 심도(아웃포커스): 가운데 키캡만 또렷하고, 앞뒤·가장자리 키보드는 부드럽게 흐려져요.
Shader "Hidden/KeycapDof"
{
    Properties { _MainTex ("", 2D) = "white" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    sampler2D _BlurTex;
    UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
    float4 _Step;
    float _Focus, _Sharp, _Range, _Radial;

    half4 fragBlur (v2f_img i) : SV_Target
    {
        const float w0 = 0.227027, w1 = 0.1945946, w2 = 0.1216216, w3 = 0.054054, w4 = 0.016216;
        half4 c = tex2D(_MainTex, i.uv) * w0;
        c += (tex2D(_MainTex, i.uv + _Step.xy) + tex2D(_MainTex, i.uv - _Step.xy)) * w1;
        c += (tex2D(_MainTex, i.uv + _Step.xy * 2) + tex2D(_MainTex, i.uv - _Step.xy * 2)) * w2;
        c += (tex2D(_MainTex, i.uv + _Step.xy * 3) + tex2D(_MainTex, i.uv - _Step.xy * 3)) * w3;
        c += (tex2D(_MainTex, i.uv + _Step.xy * 4) + tex2D(_MainTex, i.uv - _Step.xy * 4)) * w4;
        return c;
    }

    half4 fragComp (v2f_img i) : SV_Target
    {
        half4 s = tex2D(_MainTex, i.uv);
        half4 b = tex2D(_BlurTex, i.uv);
        float2 duv = i.uv;
        #if UNITY_UV_STARTS_AT_TOP
        if (_MainTex_TexelSize.y < 0) duv.y = 1 - duv.y;
        #endif
        float d = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, duv));
        float coc = saturate((abs(d - _Focus) - _Sharp) / _Range);   // 초점에서 멀수록 흐림
        float rad = smoothstep(0.24, 0.6, length(i.uv - 0.5));       // 사진 가장자리도 살짝 흐림
        float t = saturate(max(coc, rad * _Radial));
        return lerp(s, b, t);
    }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragBlur
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragComp
            ENDCG
        }
    }
}
