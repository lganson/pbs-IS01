void GaussianBlur_float(UnityTexture2D Texture, float2 UV, float Blur, float4 TexelSize, UnitySamplerState Sampler, out float3 Out_RGB, out float Out_Alpha) 
{ 
    float3 colorSum = float3(0.0, 0.0, 0.0);
    float alphaSum = 0.0; 
    float colorWeightSum = 0.0;
    float kernelSum = 0.0; 
    
    int radius = max(0, (int)Blur);
    float sigma = max(Blur * 0.5, 0.5);
    float twoSigmaSq = 2.0 * sigma * sigma;

    float4 originalCol = Texture.Sample(Sampler, UV);

    // Forces the GPU to compile this as a dynamic loop
    [loop]
    for (int x = -2; x <= 2; ++x) 
    { 
        [loop]
        for (int y = -2; y <= 2; ++y) 
        { 
            float weight = exp(-(float(x * x + y * y)) / twoSigmaSq);
            kernelSum += weight; 
            
            float2 offset = float2(TexelSize.z * x, TexelSize.w * y); 
            float4 sampleCol = Texture.Sample(Sampler, UV + offset);
            
            alphaSum += sampleCol.a * weight;
            colorSum += sampleCol.rgb * sampleCol.a * weight;
            colorWeightSum += sampleCol.a * weight;
        } 
    } 

    float blurredAlpha = alphaSum / kernelSum;
    float3 blurredColor = (colorWeightSum > 0.0) ? (colorSum / colorWeightSum) : originalCol.rgb;

    Out_Alpha = max(originalCol.a, blurredAlpha);
    Out_RGB = lerp(blurredColor, originalCol.rgb, originalCol.a);
}