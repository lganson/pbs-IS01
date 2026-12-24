Shader "Custom/LineBlur"
{
    Properties
    {
        _MainTex ("Base (RGB)", 2D) = "white" {}
        _BlurRadius ("Blur Radius", Float) = 5.0
        _Sigma ("Sigma (Spread)", Float) = 3.0
    }

    SubShader
    {
        // Tags tell Unity how and when to render this shader
        Tags 
        { 
            "RenderType"="Transparent" 
            "Queue"="Transparent" 
            "RenderPipeline"="UniversalPipeline"
        }
        
        LOD 100
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "LineBlurPass"

            HLSLPROGRAM
            // Define the vertex and fragment functions
            #pragma vertex vert
            #pragma fragment frag
            
            // Include core URP library for math and transforms
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float2 uv           : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float2 uv           : TEXCOORD0;
            };

            // Texture declarations using URP macros
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            // Variables matching the Properties block (grouped for CBUFFER optimization)
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_TexelSize; // Automatically filled by Unity (x: 1/w, y: 1/h, z: w, w: h)
                float _BlurRadius;
                float _Sigma;
            CBUFFER_END

            // Vertex Shader
            Varyings vert(Attributes input)
            {
                Varyings output;
                // Transform object space position to clip space
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            // Fragment (Pixel) Shader
            float4 frag(Varyings input) : SV_Target
            {
                float2 texelSize = _MainTex_TexelSize.xy;
                float4 centerColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                
                float4 colorSum = float4(0.0, 0.0, 0.0, 0.0);
                float weightSum = 0.0;

                // Round the radius loop constraint
                int radius = (int)_BlurRadius;

                for (int x = -radius; x <= radius; x++)
                {
                    for (int y = -radius; y <= radius; y++)
                    {
                        float2 offset = float2(x, y) * texelSize;
                        float4 sampleColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + offset);
                        
                        // Gaussian weight calculation
                        float spatialDist = dot(float2(x, y), float2(x, y));
                        float weight = exp(-spatialDist / (2.0 * _Sigma * _Sigma));
                        
                        // Dark edge bleed bias
                        float darkness = 1.0 - (sampleColor.r + sampleColor.g + sampleColor.b) / 3.0;
                        weight *= (darkness * 2.0 + 0.5);

                        colorSum += sampleColor * weight;
                        weightSum += weight;
                    }
                }

                float3 finalColor = colorSum.rgb / weightSum;
                return float4(finalColor, centerColor.a);
            }
            ENDHLSL
        }
    }
}