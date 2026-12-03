// Triplanar forward fragment for the canyon terrain. Included after URP's TerrainLitInput.hlsl and
// TerrainLitPasses.hlsl, so it reuses their vertex shader, inputs and lighting setup and only replaces
// how the layers are sampled: each layer is projected along X, Y and Z in world space and blended by the
// surface normal. Vertical cliffs then keep the rock texture at its real scale instead of stretching it.
#ifndef ACROFOBIA_TERRAIN_TRIPLANAR_INCLUDED
#define ACROFOBIA_TERRAIN_TRIPLANAR_INCLUDED

float _TriplanarTerrainSize;
float _TriplanarSharpness;
float _MacroVariation;

struct TriplanarFrame
{
    float2 uvX;
    float2 uvY;
    float2 uvZ;
    half3 weights;
};

TriplanarFrame MakeFrame(float3 positionWS, half3 weights, float tilesPerMeter)
{
    TriplanarFrame frame;
    frame.uvX = positionWS.zy * tilesPerMeter;
    frame.uvY = positionWS.xz * tilesPerMeter;
    frame.uvZ = positionWS.xy * tilesPerMeter;
    frame.weights = weights;
    return frame;
}

#define TRIPLANAR_ALBEDO(tex, frame) \
    (SAMPLE_TEXTURE2D(tex, sampler_Splat0, frame.uvX) * frame.weights.x + \
     SAMPLE_TEXTURE2D(tex, sampler_Splat0, frame.uvY) * frame.weights.y + \
     SAMPLE_TEXTURE2D(tex, sampler_Splat0, frame.uvZ) * frame.weights.z)

// Tangent-space samples of one layer for the three projections, scaled by that layer's splat weight.
#define TRIPLANAR_NORMALS(tex, scale, frame, weight, nX, nY, nZ) \
    nX += UnpackNormalScale(SAMPLE_TEXTURE2D(tex, sampler_Normal0, frame.uvX), scale) * weight; \
    nY += UnpackNormalScale(SAMPLE_TEXTURE2D(tex, sampler_Normal0, frame.uvY), scale) * weight; \
    nZ += UnpackNormalScale(SAMPLE_TEXTURE2D(tex, sampler_Normal0, frame.uvZ), scale) * weight;

half3 TerrainGeometricNormal(Varyings IN)
{
#if defined(ENABLE_TERRAIN_PERPIXEL_NORMAL)
    float2 sampleCoords = (IN.uvMainAndLM.xy / _TerrainHeightmapRecipSize.zw + 0.5f) * _TerrainHeightmapRecipSize.xy;
    return normalize(TransformObjectToWorldNormal(normalize(
        SAMPLE_TEXTURE2D(_TerrainNormalmapTexture, sampler_TerrainNormalmapTexture, sampleCoords).rgb * 2 - 1)));
#else
    return normalize(IN.normal.xyz);
#endif
}

void TriplanarFragment(
    Varyings IN
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
    )
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
#ifdef _ALPHATEST_ON
    ClipHoles(IN.uvMainAndLM.xy);
#endif

    half3 geometricNormal = TerrainGeometricNormal(IN);
    half3 blend = pow(abs(geometricNormal), _TriplanarSharpness);
    blend /= dot(blend, 1.0h);

    float2 splatUV = (IN.uvMainAndLM.xy * (_Control_TexelSize.zw - 1.0f) + 0.5f) * _Control_TexelSize.xy;
    half4 splatControl = SAMPLE_TEXTURE2D(_Control, sampler_Control, splatUV);
    half weight = dot(splatControl, 1.0h);
    splatControl /= (weight + HALF_MIN);

    // Terrain layer tiling is stored as repetitions over the whole terrain; convert it to tiles per meter.
    float invSize = 1.0 / max(1.0, _TriplanarTerrainSize);
    float3 p = IN.positionWS;
    TriplanarFrame f0 = MakeFrame(p, blend, _Splat0_ST.x * invSize);
    TriplanarFrame f1 = MakeFrame(p, blend, _Splat1_ST.x * invSize);
    TriplanarFrame f2 = MakeFrame(p, blend, _Splat2_ST.x * invSize);
    TriplanarFrame f3 = MakeFrame(p, blend, _Splat3_ST.x * invSize);

    half4 albedo0 = TRIPLANAR_ALBEDO(_Splat0, f0);
    half4 albedo1 = TRIPLANAR_ALBEDO(_Splat1, f1);
    half4 albedo2 = TRIPLANAR_ALBEDO(_Splat2, f2);
    half4 albedo3 = TRIPLANAR_ALBEDO(_Splat3, f3);

    half3 albedo = albedo0.rgb * _DiffuseRemapScale0.rgb * splatControl.r
                 + albedo1.rgb * _DiffuseRemapScale1.rgb * splatControl.g
                 + albedo2.rgb * _DiffuseRemapScale2.rgb * splatControl.b
                 + albedo3.rgb * _DiffuseRemapScale3.rgb * splatControl.a;

    // Large, slow brightness changes break up the repetition of the tiles over hundreds of meters.
    half macro = SAMPLE_TEXTURE2D(_Splat1, sampler_Splat0, p.xz * 0.0031).g * 0.6h
               + SAMPLE_TEXTURE2D(_Splat1, sampler_Splat0, p.zy * 0.0047 + 0.37).g * 0.4h;
    albedo *= lerp(1.0h, 0.7h + macro * 0.8h, _MacroVariation);

    half3 nX = 0, nY = 0, nZ = 0;
#if defined(_NORMALMAP)
    TRIPLANAR_NORMALS(_Normal0, _NormalScale0, f0, splatControl.r, nX, nY, nZ)
    TRIPLANAR_NORMALS(_Normal1, _NormalScale1, f1, splatControl.g, nX, nY, nZ)
    TRIPLANAR_NORMALS(_Normal2, _NormalScale2, f2, splatControl.b, nX, nY, nZ)
    TRIPLANAR_NORMALS(_Normal3, _NormalScale3, f3, splatControl.a, nX, nY, nZ)
#else
    nX = nY = nZ = half3(0, 0, 1);
#endif

    // Whiteout blend of each projection with the surface normal, swizzled back to world space.
    half3 n = geometricNormal;
    nX = half3(nX.xy + n.zy, abs(nX.z) * n.x);
    nY = half3(nY.xy + n.xz, abs(nY.z) * n.y);
    nZ = half3(nZ.xy + n.xy, abs(nZ.z) * n.z);
    half3 normalWS = normalize(nX.zyx * blend.x + nY.xzy * blend.y + nZ.xyz * blend.z);

    half smoothness = dot(splatControl, half4(_Smoothness0, _Smoothness1, _Smoothness2, _Smoothness3));
    half metallic = dot(splatControl, half4(_Metallic0, _Metallic1, _Metallic2, _Metallic3));
    half occlusion = 1.0h;

    InputData inputData;
    InitializeInputData(IN, half3(0.0h, 0.0h, 1.0h), inputData);
    inputData.normalWS = normalWS;
    SetupTerrainDebugTextureData(inputData, IN.uvMainAndLM.xy);

#if defined(_DBUFFER)
    half3 specular = half3(0.0h, 0.0h, 0.0h);
    ApplyDecal(IN.clipPos, albedo, specular, inputData.normalWS, metallic, occlusion, smoothness);
#endif

    InitializeBakedGIData(IN, inputData);

    half4 color = UniversalFragmentPBR(inputData, albedo, metallic, half3(0.0h, 0.0h, 0.0h), smoothness, occlusion, half3(0, 0, 0), weight);
    SplatmapFinalColor(color, inputData.fogCoord);
    outColor = half4(color.rgb, 1.0h);

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
