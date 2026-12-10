Shader "Custom/URPDepthMask"
{
    SubShader
    {
        Tags { 
            "RenderPipeline" = "UniversalPipeline" 
            "Queue" = "Geometry-1" 
            "RenderType" = "Opaque"
        }

        // Pase exclusivo para el búfer de profundidad de URP
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask 0
            Cull Off
        }

        // Pase principal que escribe profundidad y bloquea color de forma invisible
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                return 0; // No dibuja ningún color en pantalla
            }
            ENDHLSL
        }
    }
}