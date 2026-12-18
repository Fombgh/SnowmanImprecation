// Snowman Imprection - the lobby mirror's glass (LobbyMirror.cs).
// Shows the reflection that LobbyMirror's eye cameras rendered: _LeftTex for the left eye, _RightTex for the
// right eye, looked up at this pixel's place on the screen and flipped left-right (the eye cameras see the
// reflection mirrored). When the mirror is idle (_Active 0) it's just dark tinted glass.
// Works in the built-in pipeline and URP, single-pass instanced / multiview / multi-pass VR and desktop.
Shader "SnowmanImprection/Mirror"
{
    Properties
    {
        _LeftTex ("Left Eye Reflection", 2D) = "black" {}
        _RightTex ("Right Eye Reflection", 2D) = "black" {}
        _Tint ("Tint", Color) = (0.92, 0.95, 1, 1)
        _IdleColor ("Idle Color", Color) = (0.05, 0.06, 0.08, 1)
        _Active ("Active", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "IgnoreProjector"="True" }
        Cull Back ZWrite On ZTest LEqual

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 screen : TEXCOORD0;
                float2 uv : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _LeftTex;
            sampler2D _RightTex;
            fixed4 _Tint;
            fixed4 _IdleColor;
            float _Active;

            v2f vert (appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.screen = ComputeNonStereoScreenPos(o.pos); // 0..1 across this eye's own view
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.screen.xy / i.screen.w;
                uv.x = 1.0 - uv.x;
                fixed4 refl = unity_StereoEyeIndex == 0 ? tex2D(_LeftTex, uv) : tex2D(_RightTex, uv);
                // a soft dark rim so the edge of the glass reads as glass
                float2 e = min(i.uv, 1.0 - i.uv);
                float rim = saturate(min(e.x, e.y) * 40.0);
                fixed4 col = lerp(_IdleColor, refl * _Tint, saturate(_Active));
                col.rgb *= lerp(0.55, 1.0, rim);
                col.a = 1;
                return col;
            }
            ENDCG
        }
    }
}
