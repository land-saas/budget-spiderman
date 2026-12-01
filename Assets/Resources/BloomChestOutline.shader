Shader "Bloom/Chest Outline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _OutlineColor ("Outline", Color) = (0.059, 0.078, 0.133, 1)
        [MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _Flip ("Flip", Vector) = (1, 1, 1, 1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "False"
        }
        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment ChestFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ PIXELSNAP_ON
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"

            float4 _MainTex_TexelSize;
            fixed4 _OutlineColor;

            fixed4 ChestFragment(v2f input) : SV_Target
            {
                float2 center = input.texcoord;
                fixed4 sprite = SampleSpriteTexture(center);
                if (sprite.a < 0.5)
                {
                    float2 across = float2(_MainTex_TexelSize.x, 0);
                    float2 up = float2(0, _MainTex_TexelSize.y);
                    fixed adjacent = max(
                        max(SampleSpriteTexture(center + across).a, SampleSpriteTexture(center - across).a),
                        max(SampleSpriteTexture(center + up).a, SampleSpriteTexture(center - up).a));
                    sprite = lerp(sprite, _OutlineColor, step(0.5, adjacent));
                }

                sprite *= input.color;
                sprite.rgb *= sprite.a;
                return sprite;
            }
            ENDCG
        }
    }
}
