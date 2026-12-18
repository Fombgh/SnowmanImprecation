// Snowman Imprection - Be the Monster particles (blood, snow, sparks, dust, mist, frost)
// Soft round particles with no texture needed: the shape is worked out from the particle's UV, so a particle
// is never a square. Alpha-blended, vertex colour (the particle colour), works with single-pass VR.
//   _Hardness  0 = a soft puff (smoke, mist), 1 = a crisp round droplet (blood, sparks)
//   _Strip     1 for trails and strands: soft across the width, solid along the length
//   _Shine     a small highlight near the top-left of droplets so blood looks wet
Shader "SnowmanImprection/BtmParticle"
{
    Properties
    {
        _MainTex ("Texture (optional)", 2D) = "white" {}
        _Hardness ("Edge hardness", Range(0, 1)) = 0.5
        _Shine ("Wet highlight", Range(0, 1)) = 0
        _Strip ("Strip (trails, strands): round across the width only", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half _Hardness, _Shine, _Strip;

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_FOG_COORDS(1)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 d = i.uv * 2 - 1;
                d.x *= 1 - _Strip;
                float r = length(d);
                float edge = lerp(0.95, 0.12, _Hardness);
                float a = 1 - smoothstep(1 - edge, 1, r);
                fixed4 tex = tex2D(_MainTex, TRANSFORM_TEX(i.uv, _MainTex));
                fixed4 c = i.color * tex;
                // wet highlight: a small bright spot up and to the left
                float hl = 1 - smoothstep(0.0, 0.32, length(d - float2(-0.35, 0.35)));
                c.rgb += hl * _Shine * 0.6;
                // darker rim on droplets (reads as a round drop, not a flat dot)
                c.rgb *= lerp(1, 0.55 + 0.45 * (1 - r * r), _Hardness);
                c.a *= a;
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
