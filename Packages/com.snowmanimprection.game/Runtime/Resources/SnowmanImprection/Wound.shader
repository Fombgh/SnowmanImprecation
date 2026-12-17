// Snowman Imprection - wound holes on monsters (MonsterHitReaction).
// A lit, see-through decal: the texture's alpha says how much of the hole/blood covers the skin.
// Lit like the monster (flashlight, lamps, fog), so blood isn't glowing in the dark mines.
Shader "SnowmanImprection/Wound"
{
    Properties
    {
        _MainTex ("Wound (RGB colour, A cover)", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _SpecColor ("Wet shine colour", Color) = (0.5,0.5,0.5,1)
        _Shine ("Wet shine tightness", Range(0.03, 1)) = 0.3
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest+10" "RenderType"="Transparent" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" }
        LOD 200
        Cull Off
        Offset -1, -1

        CGPROGRAM
        #pragma surface surf BlinnPhong decal:blend noshadow nolightmap nodynlightmap nodirlightmap nometa exclude_path:deferred exclude_path:prepass
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        half _Shine;

        struct Input { float2 uv_MainTex; };

        void surf (Input IN, inout SurfaceOutput o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            o.Alpha = c.a;
            o.Specular = _Shine;
            o.Gloss = c.a;
        }
        ENDCG
    }
    Fallback "Sprites/Default"
}
