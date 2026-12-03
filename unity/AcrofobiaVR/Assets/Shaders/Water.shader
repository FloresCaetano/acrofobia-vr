// Water surface for the river and the pond (URP, forward, transparent queue).
// Everything is computed per pixel from the camera depth and opaque textures:
//   - three scrolling normal layers that follow the flow direction,
//   - refraction of the bed, with light absorbed per color channel along the path through the water,
//   - caustics projected on the bed and the shadow of the sun under the surface,
//   - reflections: a short screen-space ray march, falling back to the reflection probes and the sky,
//   - Fresnel, two sun highlight lobes, shoreline and flow foam, and a soft edge where the water meets the ground.
Shader "Acrofobia/Water"
{
    Properties
    {
        [Normal][NoScaleOffset] _NormalMap("Normal map", 2D) = "bump" {}
        _NormalStrength("Normal strength", Range(0, 2)) = 1
        _NormalTiling("Normal tiling (tiles per meter)", Float) = 0.2
        _FlowVelocity("Flow velocity (m/s, along UV)", Vector) = (1, 0, 0, 0)
        _DistanceFlatten("Flatten normals beyond (m)", Float) = 250

        _ScatterColor("Scatter color (water body)", Color) = (0.02, 0.09, 0.08, 1)
        _Absorption("Absorption per meter (RGB)", Vector) = (0.45, 0.09, 0.07, 0)
        _Turbidity("Turbidity (scatter per meter)", Range(0, 3)) = 0.35
        _RefractionStrength("Refraction strength", Range(0, 0.2)) = 0.04

        _Smoothness("Smoothness", Range(0, 1)) = 0.96
        _ReflectionStrength("Reflection strength", Range(0, 1)) = 1
        _SSRMaxDistance("Screen-space reflection distance (m)", Float) = 120
        _SunSpecular("Sun highlight intensity", Float) = 6

        [NoScaleOffset] _FoamMap("Foam (R)", 2D) = "black" {}
        _FoamTiling("Foam tiling (tiles per meter)", Float) = 0.12
        _FoamColor("Foam color", Color) = (0.92, 0.94, 0.92, 1)
        _ShoreFoamDepth("Shore foam depth (m)", Float) = 0.35
        _FlowFoam("Flow foam amount", Range(0, 1)) = 0

        _CausticsStrength("Caustics strength", Range(0, 3)) = 1
        _CausticsScale("Caustics scale (cells per m)", Float) = 0.9
        _EdgeFade("Edge fade depth (m)", Float) = 0.12
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent-50"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "WaterForward"
            Tags { "LightMode" = "UniversalForward" }

            // The shader composites the refracted scene itself, so the result replaces what is behind it.
            Blend One Zero
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex WaterVertex
            #pragma fragment WaterFragment

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            // Transparent surfaces read the cascade shadow maps instead of the screen-space shadow texture.
            #define _SURFACE_TYPE_TRANSPARENT 1
            // Reflections come from this shader's own ray march, not from URP's screen-space reflection texture.
            #define _SCREENSPACEREFLECTIONS_OFF 1

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            TEXTURE2D(_FoamMap);   SAMPLER(sampler_FoamMap);

            CBUFFER_START(UnityPerMaterial)
                float _NormalStrength;
                float _NormalTiling;
                float4 _FlowVelocity;
                float _DistanceFlatten;
                half4 _ScatterColor;
                float4 _Absorption;
                float _Turbidity;
                float _RefractionStrength;
                float _Smoothness;
                float _ReflectionStrength;
                float _SSRMaxDistance;
                float _SunSpecular;
                float _FoamTiling;
                half4 _FoamColor;
                float _ShoreFoamDepth;
                float _FlowFoam;
                float _CausticsStrength;
                float _CausticsScale;
                float _EdgeFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float fogFactor : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings WaterVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = normal.normalWS;
                output.tangentWS = float4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            float2 Hash22(float2 p)
            {
                float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.xx + q.yz) * q.zy);
            }

            // Distance to the nearest of a set of slowly orbiting points: high on the cell borders.
            float Voronoi(float2 p, float time)
            {
                float2 cell = floor(p);
                float2 local = frac(p);
                float nearest = 8.0;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float2 offset = float2(x, y);
                        float2 seed = Hash22(cell + offset);
                        float2 site = 0.5 + 0.45 * sin(time * (0.6 + seed) + 6.2831 * seed);
                        float2 delta = offset + site - local;
                        nearest = min(nearest, dot(delta, delta));
                    }
                }
                return sqrt(nearest);
            }

            // Two interleaved cell layers; their minimum leaves thin bright filaments like real caustics.
            float Caustics(float2 positionXZ, float time)
            {
                float2 p = positionXZ * _CausticsScale;
                float2 drift = _FlowVelocity.xy * _CausticsScale * time * 0.6;
                float a = Voronoi(p + drift, time);
                float b = Voronoi(p * 1.37 + float2(4.1, 1.7) + drift * 0.7, time * 1.3);
                return pow(saturate(min(a, b)), 3.0) * 3.5;
            }

            float3 BlendNormals(float3 a, float3 b)
            {
                return normalize(float3(a.xy + b.xy, a.z * b.z));
            }

            float3 SampleWaterNormalTS(float2 uv, float time, float flatten)
            {
                // Mesh UVs are in meters, so the flow velocity is converted to texture units per second.
                float2 flow = _FlowVelocity.xy * _NormalTiling;
                float2 across = float2(-flow.y, flow.x);
                float2 uvA = uv * _NormalTiling + flow * time;
                float2 uvB = uv * _NormalTiling * 1.83 + float2(0.37, 0.61) + flow * time * 1.35 + across * time * 0.45;
                float2 uvC = uv * _NormalTiling * 0.41 + float2(0.71, 0.13) + flow * time * 0.6 - across * time * 0.25;

                float strength = _NormalStrength * (1.0 - flatten);
                float3 a = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uvA), strength);
                float3 b = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uvB), strength * 0.7);
                float3 c = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uvC), strength * 0.8);
                return BlendNormals(BlendNormals(a, b), c);
            }

            float EyeDepthAt(float2 uv)
            {
                return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
            }

            // Marches the reflected ray in world space against the camera depth buffer.
            // Returns the reflected scene color and a confidence in alpha (0 when nothing was hit).
            half4 ScreenSpaceReflection(float3 positionWS, float3 direction, float surfaceEyeDepth)
            {
                const int steps = 28;
                float stepLength = max(0.25, surfaceEyeDepth * 0.012);
                float travelled = 0.0;
                float3 previous = positionWS;

                [loop] for (int i = 0; i < steps; i++)
                {
                    float3 current = previous + direction * stepLength;
                    travelled += stepLength;
                    if (travelled > _SSRMaxDistance) break;

                    float4 clip = TransformWorldToHClip(current);
                    if (clip.w <= _ProjectionParams.y) break;
                    float2 uv = ComputeNormalizedDeviceCoordinates(current, GetWorldToHClipMatrix());
                    if (any(uv < 0.0) || any(uv > 1.0)) break;

                    float sceneDepth = EyeDepthAt(uv);
                    float rayDepth = clip.w;
                    float thickness = stepLength * 2.0 + 0.5;
                    if (rayDepth > sceneDepth && rayDepth - sceneDepth < thickness)
                    {
                        // Binary refinement between the last point in front and the first point behind.
                        float3 front = previous, back = current;
                        [unroll] for (int r = 0; r < 5; r++)
                        {
                            float3 middle = (front + back) * 0.5;
                            float2 middleUV = ComputeNormalizedDeviceCoordinates(middle, GetWorldToHClipMatrix());
                            if (TransformWorldToHClip(middle).w > EyeDepthAt(middleUV)) back = middle;
                            else front = middle;
                        }
                        float2 hitUV = ComputeNormalizedDeviceCoordinates(back, GetWorldToHClipMatrix());
                        float2 edge = smoothstep(0.0, 0.08, hitUV) * smoothstep(1.0, 0.92, hitUV);
                        float fade = edge.x * edge.y * (1.0 - smoothstep(0.6, 1.0, travelled / _SSRMaxDistance));
                        return half4(SampleSceneColor(hitUV), fade);
                    }

                    previous = current;
                    stepLength *= 1.18;
                }
                return half4(0, 0, 0, 0);
            }

            half4 WaterFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float time = _Time.y;
                float3 positionWS = input.positionWS;
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
                float surfaceEyeDepth = input.positionCS.w;
                float cameraDistance = distance(positionWS, GetCameraPositionWS());

                // Normals: details fade with distance so far water does not shimmer.
                float flatten = saturate(cameraDistance / _DistanceFlatten) * 0.7;
                float3 normalTS = SampleWaterNormalTS(input.uv, time, flatten);
                float3 bitangentWS = input.tangentWS.w * cross(input.normalWS, input.tangentWS.xyz);
                float3 normalWS = normalize(TransformTangentToWorld(normalTS, float3x3(input.tangentWS.xyz, bitangentWS, input.normalWS)));

                // Light.
                Light sun = GetMainLight(TransformWorldToShadowCoord(positionWS));
                float sunShadow = sun.shadowAttenuation;
                half3 ambient = SampleSH(float3(0, 1, 0));
                half3 sunLight = sun.color * saturate(sun.direction.y + 0.1);

                // Scene behind the surface, straight and refracted.
                float sceneEyeDepth = EyeDepthAt(screenUV);
                float straightDepth = max(0.0, sceneEyeDepth - surfaceEyeDepth);
                float2 refractedUV = screenUV + normalWS.xz * _RefractionStrength * saturate(straightDepth * 0.5) / max(1.0, surfaceEyeDepth * 0.05);
                float refractedEyeDepth = EyeDepthAt(refractedUV);
                if (refractedEyeDepth < surfaceEyeDepth)
                {
                    // The offset landed on something in front of the water: keep the straight sample.
                    refractedUV = screenUV;
                    refractedEyeDepth = sceneEyeDepth;
                }

                // World position of the bed seen through the water (same view ray, scaled to the scene depth).
                float3 fromCamera = positionWS - GetCameraPositionWS();
                float3 bedWS = GetCameraPositionWS() + fromCamera * (refractedEyeDepth / surfaceEyeDepth);
                float pathLength = distance(bedWS, positionWS);
                float verticalDepth = max(0.0, positionWS.y - bedWS.y);
                float3 straightBedWS = GetCameraPositionWS() + fromCamera * (sceneEyeDepth / surfaceEyeDepth);
                float edgeDepth = max(0.0, positionWS.y - straightBedWS.y);

                // Caustics and the sun's shadow on the bed, fading out with depth.
                half3 bedColor = SampleSceneColor(refractedUV);
                float bedSun = GetMainLight(TransformWorldToShadowCoord(bedWS)).shadowAttenuation;
                float caustics = Caustics(bedWS.xz, time) * _CausticsStrength * bedSun
                                 * smoothstep(0.0, 0.25, verticalDepth) * exp(-verticalDepth * 0.6);
                bedColor *= 1.0 + caustics * sun.color * saturate(sun.direction.y);

                // Light absorbed per channel along the path, and in-scattered light from the water body.
                float3 transmittance = exp(-_Absorption.rgb * pathLength);
                float scatterAmount = 1.0 - exp(-_Turbidity * pathLength);
                half3 scatter = _ScatterColor.rgb * (ambient + sunLight * lerp(0.35, 1.0, sunShadow));
                half3 refracted = lerp(bedColor * transmittance, scatter, scatterAmount);

                // Reflection: screen-space hit first, then reflection probes and sky.
                float3 reflectDir = reflect(-viewDirWS, normalWS);
                reflectDir.y = abs(reflectDir.y);
                float perceptualRoughness = 1.0 - _Smoothness;
                half3 environment = GlossyEnvironmentReflection(reflectDir, positionWS, perceptualRoughness, 1.0, screenUV);
                half4 ssr = ScreenSpaceReflection(positionWS, reflectDir, surfaceEyeDepth);
                half3 reflection = lerp(environment, ssr.rgb, ssr.a) * _ReflectionStrength;

                // Fresnel with a slightly smoothed normal, so the reflection ratio does not flicker.
                float3 fresnelNormal = normalize(lerp(normalWS, input.normalWS, 0.5));
                float cosTheta = saturate(dot(fresnelNormal, viewDirWS));
                float fresnel = 0.02 + 0.98 * pow(1.0 - cosTheta, 5.0);

                half3 color = lerp(refracted, reflection, fresnel);

                // Sun highlights: a sharp glint and a broad sheen, both hidden in shadow.
                float3 halfDir = normalize(sun.direction + viewDirWS);
                float nh = saturate(dot(normalWS, halfDir));
                float specular = (pow(nh, 900.0) * 1.0 + pow(nh, 90.0) * 0.08) * _SunSpecular;
                color += specular * sun.color * sunShadow * fresnel * 8.0;

                // Foam: along the shore and, for the river, in streaks that follow the current.
                float2 foamUV = input.uv * _FoamTiling;
                float2 foamFlow = _FlowVelocity.xy * _FoamTiling * time;
                float foamA = SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap, foamUV + foamFlow).r;
                float foamB = SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap, foamUV * 0.53 + float2(0.3, 0.7) + foamFlow * 0.8).r;
                float foamNoise = (foamA + foamB) * 0.5;
                float shore = 1.0 - saturate(edgeDepth / max(0.01, _ShoreFoamDepth));
                float shoreFoam = saturate(shore * 1.3 - (1.0 - foamNoise * 1.6));
                // Stretched along the current (UV x), narrow across it.
                float2 streakUV = float2(input.uv.x * 0.08, input.uv.y * 1.2) * _FoamTiling;
                float streak = SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap, streakUV + float2(foamFlow.x * 0.08, 0)).r;
                float flowFoam = saturate((streak * 1.4 + foamA * 0.6 - 0.78) * 2.5) * _FlowFoam;
                float foam = saturate(max(shoreFoam, flowFoam));
                half3 foamLit = _FoamColor.rgb * (ambient + sun.color * saturate(sun.direction.y) * lerp(0.3, 1.0, sunShadow));
                color = lerp(color, foamLit, foam * 0.75);

                color = MixFog(color, input.fogFactor);

                // Soft contact with the shore: very shallow water shows the ground as it is.
                float edge = saturate(edgeDepth / max(0.001, _EdgeFade));
                color = lerp(SampleSceneColor(screenUV), color, edge);
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
