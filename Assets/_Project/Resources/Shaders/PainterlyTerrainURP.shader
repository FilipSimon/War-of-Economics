Shader "Custom/PainterlyTerrainURP"
{
    Properties
    {
        _SplatMap ("Splat Weight Map (RGBA)", 2D) = "red" {}
        _MeadowTex ("Meadow Grass (R)", 2D) = "white" {}
        _ForestTex ("Forest Floor (G)", 2D) = "white" {}
        _RoadTex ("Dirt Road (B)", 2D) = "white" {}
        _RockTex ("Rocky Ground (A)", 2D) = "white" {}
        _TileScale ("World UV Tile Scale", Float) = 0.14
        _WaterLevel ("Water Surface Y", Float) = 0.55
        _BankColor ("Riverbank Sand Tint", Color) = (0.76, 0.68, 0.50, 1)
        _MacroContrast ("Macro Variation Strength", Range(0, 0.35)) = 0.12
        _ShadowTint ("Ambient Shadow Tint", Color) = (0.34, 0.36, 0.34, 1)
        _UseSynthForest ("Synthesize Mossy Forest Floor", Float) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            TEXTURE2D(_SplatMap);   SAMPLER(sampler_SplatMap);
            TEXTURE2D(_MeadowTex);  SAMPLER(sampler_MeadowTex);
            TEXTURE2D(_ForestTex);  SAMPLER(sampler_ForestTex);
            TEXTURE2D(_RoadTex);    SAMPLER(sampler_RoadTex);
            TEXTURE2D(_RockTex);    SAMPLER(sampler_RockTex);

            CBUFFER_START(UnityPerMaterial)
                float _TileScale;
                float _WaterLevel;
                half4 _BankColor;
                float _MacroContrast;
                half4 _ShadowTint;
                float _UseSynthForest;
            CBUFFER_END

            // Smooth value noise in world XZ for breaking up texture repetition.
            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float SmoothNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Dual-scale rotated texture sample eliminates visible grid tiling at RTS camera height.
            half3 SampleAntiTile(TEXTURE2D_PARAM(tex, samp), float2 worldXZ, float scale)
            {
                float2 uv1 = worldXZ * scale;
                float2 uv2 = float2(
                    worldXZ.x * 0.80 - worldXZ.y * 0.60,
                    worldXZ.x * 0.60 + worldXZ.y * 0.80
                ) * (scale * 0.43);

                half3 c1 = SAMPLE_TEXTURE2D(tex, samp, uv1).rgb;
                half3 c2 = SAMPLE_TEXTURE2D(tex, samp, uv2).rgb;
                float blend = SmoothNoise(worldXZ * 0.065);
                return lerp(c1, c2, blend * 0.42);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normalize(normInputs.normalWS);
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 worldXZ = IN.positionWS.xz;
                half3 normalWS = normalize(IN.normalWS);

                // Sample splat weights and normalize safely.
                half4 splat = SAMPLE_TEXTURE2D(_SplatMap, sampler_SplatMap, IN.uv);
                half weightSum = max(splat.r + splat.g + splat.b + splat.a, 0.0001h);
                splat /= weightSum;

                half3 meadowCol = SampleAntiTile(TEXTURE2D_ARGS(_MeadowTex, sampler_MeadowTex), worldXZ, _TileScale);
                half3 roadCol   = SampleAntiTile(TEXTURE2D_ARGS(_RoadTex, sampler_RoadTex), worldXZ, _TileScale * 1.15);
                half3 rockCol   = SampleAntiTile(TEXTURE2D_ARGS(_RockTex, sampler_RockTex), worldXZ, _TileScale * 0.85);

                half3 forestCol;
                if (_UseSynthForest > 0.5)
                {
                    half3 mossLayer = SampleAntiTile(TEXTURE2D_ARGS(_MeadowTex, sampler_MeadowTex), worldXZ + float2(17.3, 11.7), _TileScale * 1.10) * half3(0.60h, 0.72h, 0.55h);
                    half3 loamLayer = SampleAntiTile(TEXTURE2D_ARGS(_RoadTex, sampler_RoadTex), worldXZ + float2(9.1, 23.4), _TileScale * 1.25) * half3(0.50h, 0.44h, 0.33h);
                    float mossPatch = SmoothNoise(worldXZ * 0.26 + float2(3.7, 8.2));
                    forestCol = lerp(loamLayer, mossLayer, smoothstep(0.24, 0.74, mossPatch));
                }
                else
                {
                    forestCol = SampleAntiTile(TEXTURE2D_ARGS(_ForestTex, sampler_ForestTex), worldXZ, _TileScale * 1.05);
                }

                half3 albedo =
                    meadowCol * splat.r +
                    forestCol * splat.g +
                    roadCol   * splat.b +
                    rockCol   * splat.a;

                // Expose rocky texture naturally on steeper hillsides.
                half slopeRock = saturate((0.91h - normalWS.y) * 5.0h);
                albedo = lerp(albedo, rockCol, slopeRock * 0.70h);

                // Warm sandy/pebble riverbank transition near water height (except on dirt roads).
                float distAboveWater = IN.positionWS.y - _WaterLevel;
                half bankMask = saturate(1.0h - (half)((distAboveWater - 0.02) / 0.42));
                half wetDarken = saturate(1.0h - (half)(distAboveWater / 0.16));
                half3 sandBlend = lerp(roadCol * _BankColor.rgb * 1.35h, rockCol * 0.85h, 0.35h);
                albedo = lerp(albedo, sandBlend, bankMask * (1.0h - splat.b * 0.7h) * 0.78h);
                albedo *= lerp(1.0h, 0.72h, wetDarken);

                // Subtle macro sunlit color patches across the valley for painterly warmth.
                float macroPatch = SmoothNoise(worldXZ * 0.032) * 2.0 - 1.0;
                albedo *= (1.0h + (half)(macroPatch * _MacroContrast));

                // URP Directional Sun + Real-Time Shadows + Ambient SH.
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS, false);
                Light mainLight = GetMainLight(shadowCoord, true, false);

                half NdotL = saturate(dot(normalWS, mainLight.direction));
                half shadowAtten = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half3 directLight = mainLight.color * (NdotL * shadowAtten);

                half3 shAmbient = SampleSH(normalWS);
                half3 ambient = max(shAmbient, _ShadowTint.rgb * 0.75h);

                half3 finalColor = albedo * (directLight + ambient);
                finalColor = MixFog(finalColor, IN.fogFactor);

                return half4(finalColor, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
