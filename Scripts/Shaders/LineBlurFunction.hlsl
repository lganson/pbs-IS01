#ifndef LINE_BLUR_INCLUDED
#define LINE_BLUR_INCLUDED

// We use TEXTURE2D_PARAM to allow Unity's macro system to accept the texture structure
void LineBlur_float(
    UnityTexture2D MainTex, 
    UnitySamplerState Sampler, 
    float2 UV, 
    float2 TexelSize, 
    float BlurRadius, 
    float Sigma, 
    out float4 OutColor)
{
    // Use SAMPLE_TEXTURE2D instead of raw .Sample()
    float4 centerColor = SAMPLE_TEXTURE2D(MainTex, Sampler, UV);
    float4 colorSum = float4(0.0, 0.0, 0.0, 0.0);
    float weightSum = 0.0;
    int radius = (int)BlurRadius;

    for (int x = -radius; x <= radius; x++)
    {
        for (int y = -radius; y <= radius; y++)
        {
            float2 offset = float2(x, y) * TexelSize;
            // Use the macro here as well for the neighbor samples
            float4 sampleColor = SAMPLE_TEXTURE2D(MainTex, Sampler, UV + offset);
            
            // Gaussian spatial weight
            float spatialDist = dot(float2(x, y), float2(x, y));
            float weight = exp(-spatialDist / (2.0 * Sigma * Sigma));
            
            // Dark edge bleed bias
            float darkness = 1.0 - (sampleColor.r + sampleColor.g + sampleColor.b) / 3.0;
            weight *= (darkness * 2.0 + 0.5);

            colorSum += sampleColor * weight;
            weightSum += weight;
        }
    }

    float3 finalColor = colorSum.rgb / weightSum;
    OutColor = float4(finalColor, centerColor.a);
}

#endif