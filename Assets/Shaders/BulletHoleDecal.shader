Shader "Custom/BulletHoleDecal"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 0.95)
        _MainTex ("Albedo (RGBA)", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest+1" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 200
        Offset -2, -2
        ZWrite Off

        CGPROGRAM
        #pragma surface surf Lambert alpha:fade noforwardadd

        sampler2D _MainTex;
        fixed4 _Color;

        struct Input
        {
            float2 uv_MainTex;
        };

        void surf (Input IN, inout SurfaceOutput o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            o.Alpha = c.a;
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Diffuse"
}
