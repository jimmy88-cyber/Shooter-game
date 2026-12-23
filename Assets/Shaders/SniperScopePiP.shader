Shader "Hidden/SniperScopePiP"
{
    Properties
    {
        _MainTex ("Scope RenderTexture", 2D) = "black" {}
        _OverlayTex ("Bezel & Reticle", 2D) = "clear" {}
        _Alpha ("Opacity", Range(0, 1)) = 1
        _LensRadius ("Lens Radius", Range(0.1, 0.5)) = 0.432
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            sampler2D _OverlayTex;
            float _Alpha;
            float _LensRadius;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 centered = i.uv - float2(0.5, 0.5);
                float dist = length(centered);

                // Overlay texture (reticle inside lens, glossy metallic bezel on rim, clear outside)
                fixed4 ov = tex2D(_OverlayTex, i.uv);

                // Inside circular lens: sample zoomed PiP RenderTexture (with subtle glass barrel magnification feel)
                float lensMask = 1.0 - smoothstep(_LensRadius - 0.004, _LensRadius + 0.002, dist);

                if (lensMask > 0.001)
                {
                    // Flip V if needed by platform? GUI.DrawTexture in Unity already maps UV upright for RenderTexture
                    fixed4 pip = tex2D(_MainTex, i.uv);
                    // Slight cool optical glass tint near center
                    pip.rgb *= fixed3(0.98, 1.0, 0.99);
                    // Composite optical vignette & reticle over PiP lens image
                    fixed3 combined = lerp(pip.rgb, ov.rgb, ov.a);
                    float outAlpha = max(lensMask, ov.a) * _Alpha;
                    return fixed4(combined, outAlpha);
                }

                // Outside lens: draw bezel ring & transparent peripheral exterior
                return fixed4(ov.rgb, ov.a * _Alpha);
            }
            ENDCG
        }
    }
}
