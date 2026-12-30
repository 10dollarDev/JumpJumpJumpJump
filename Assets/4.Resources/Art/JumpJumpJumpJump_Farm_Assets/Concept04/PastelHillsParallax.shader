Shader "JumpX4/Chapter01/Pastel Hills Parallax"
{
    Properties
    {
        [PerRendererData] _MainTex ("Pastel Hills", 2D) = "white" {}
        _CloudSpeed ("Clouds", Range(0, 1)) = 0.05
        _FarSpeed ("Distant Hills", Range(0, 1)) = 0.10
        _NearSpeed ("Near Hills", Range(0, 1)) = 0.25
        _NearStart ("Near Hills Start (row from top)", Range(0, 1080)) = 600
        _LeftEdge ("Map Left Edge (world X)", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "CanUseSpriteAtlas"="False" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex HillsVertex
            #pragma fragment HillsFragment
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
                float3 scroll : TEXCOORD1;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _CloudSpeed;
                float _FarSpeed;
                float _NearSpeed;
                float _NearStart;
                float _LeftEdge;
            CBUFFER_END

            Varyings HillsVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * unity_SpriteColor;

                // Match Stage01FarmPresentation's cover scale and start at
                // the left bound of the stage, including on narrow screens.
                float width = max(unity_OrthoParams.x, unity_OrthoParams.y * (16.0 / 9.0));
                float left = GetCameraPositionWS().x - unity_OrthoParams.x * 0.5 - _LeftEdge;
                float travel = unity_OrthoParams.w * left / max(width, 0.001);
                o.scroll = travel * float3(_CloudSpeed, _FarSpeed, _NearSpeed);
                return o;
            }

            float HillUV(float x)
            {
                // The opposite ends of each ridge have different heights.
                // Mirror the panorama and round the turn at each join.
                float u = 1.0 - abs(2.0 * frac(x * 0.5) - 1.0);
                float edge = min(u, 1.0 - u);
                float weight = saturate(1.0 - edge / 0.035);
                return u + sign(u - 0.5) * edge * weight * weight;
            }

            half4 HillsFragment(Varyings input) : SV_Target
            {
                // Both skies have uniform rows between clouds and distant scenery.
                // The lower split must stay below the orchard's tree trunks.
                float row = (1.0 - input.uv.y) * 1080.0;
                if (row > 60.0 && row < 250.0)
                    input.uv.x = frac(input.uv.x + input.scroll.x);
                else if (row > 420.0)
                    input.uv.x = HillUV(input.uv.x + (row < _NearStart ? input.scroll.y : input.scroll.z));
                return CommonUnlitFragment(input, input.color);
            }
            ENDHLSL
        }
    }
}
