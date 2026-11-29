Shader "JumpX4/ChapterB/Chick Outline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _OutlineColor ("Outline Color", Color) = (0.125, 0.169, 0.259, 1)
        _OutlineWidth ("Outline Width (Texture Pixels)", Range(0, 48)) = 32
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "CanUseSpriteAtlas" = "False"
        }

        Blend One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex OutlineVertex
            #pragma fragment OutlineFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                half4 color : COLOR;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            Varyings OutlineVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                SetUpSpriteInstanceProperties();

                Varyings output = (Varyings)0;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(UnityFlipSprite(input.positionOS, unity_SpriteProps.xy));
                output.uv = input.uv;
                output.color = input.color * unity_SpriteColor;
                return output;
            }

            half SampleAlpha(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).a;
            }

            half4 OutlineFragment(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                half4 sprite = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                float2 radius = _MainTex_TexelSize.xy * _OutlineWidth;
                float2 horizontal = float2(radius.x, 0);
                float2 vertical = float2(0, radius.y);
                float2 diagonal = radius * 0.70710678;
                float2 otherDiagonal = float2(diagonal.x, -diagonal.y);

                // 주변의 불투명 영역을 찾아 스프라이트 바깥에 윤곽선을 만듭니다.
                half expanded = sprite.a;
                expanded = max(expanded, max(SampleAlpha(uv + horizontal), SampleAlpha(uv - horizontal)));
                expanded = max(expanded, max(SampleAlpha(uv + vertical), SampleAlpha(uv - vertical)));
                expanded = max(expanded, max(SampleAlpha(uv + diagonal), SampleAlpha(uv - diagonal)));
                expanded = max(expanded, max(SampleAlpha(uv + otherDiagonal), SampleAlpha(uv - otherDiagonal)));

                // 불투명에 가까운 픽셀은 원본의 색과 배경 합성을 유지합니다.
                half outside = 1.0h - smoothstep(0.5h, 0.95h, sprite.a);
                half edge = (_OutlineWidth > 0.0)
                    ? smoothstep(0.3h, 0.75h, expanded) * _OutlineColor.a * outside * (1.0h - sprite.a)
                    : 0.0h;
                half3 color = sprite.rgb * input.color.rgb * sprite.a + _OutlineColor.rgb * edge;
                return half4(color, sprite.a + edge) * input.color.a;
            }
            ENDHLSL
        }
    }
}
