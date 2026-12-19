Shader "JumpJumpJumpJump/C4 Lava Surge"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            struct VertexToFragment
            {
                float4 position : SV_POSITION;
                fixed4 color : COLOR;
            };

            VertexToFragment Vert(float4 position : POSITION, fixed4 color : COLOR)
            {
                VertexToFragment output;
                output.position = UnityObjectToClipPos(position);
                output.color = color;
                #ifndef UNITY_COLORSPACE_GAMMA
                output.color.rgb = GammaToLinearSpace(output.color.rgb);
                #endif
                return output;
            }

            fixed4 Frag(VertexToFragment input) : SV_Target
            {
                return input.color;
            }
            ENDCG
        }
    }
}
