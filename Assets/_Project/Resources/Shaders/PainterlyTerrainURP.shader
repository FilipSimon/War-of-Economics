Shader "Custom/PainterlyTerrainURP"
{
    Properties
    {
        _SplatMap ("Splat Weight Map (RGBA)", 2D) = "red" {}
        _MeadowTex ("Meadow Grass (R)", 2D) = "white" {}
        _ForestTex ("Forest Floor (G)", 2D) = "white" {}
        _RoadTex ("Dirt Road (B)", 2D) = "white" {}
        _RockTex ("Rocky Ground (A)", 2D) = "white" {}
        _TileScale ("World UV Tile Scale", Float) = 0.16
        _WaterLevel ("Water Surface Y", Float) = 0.58
        _MeadowTint ("Painterly Meadow Tint", Color) = (0.86, 0.92, 0.68, 1)
        _ForestTint ("Deep Mossy Forest Tint", Color) = (0.58, 0.68, 0.44, 1)
        _BankColor ("Warm Gravel Riverbank", Color) = (0.64, 0.56, 0.40, 1)
        _MountainRockTint ("Alpine Mountain Rock Tint", Color) = (0.76, 0.72, 0.64, 1)
        _MacroContrast ("Macro Variation Strength", Range(0, 0.30)) = 0.15
        _ShadowTint ("Ambient Shadow Tint", Color) = (0.34, 0.38, 0.32, 1)
        _UseSynthForest ("Synthesize Forest Floor", Float) = 1.0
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
                half4 _MeadowTint;
                half4 _ForestTint;
                half4 _BankColor;
                half4 _MountainRockTint;
                float _MacroContrast;
                half4 _ShadowTint;
                float _UseSynthForest;
            CBUFFER_END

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

            float Fbm2(float2 p)
            {
                return SmoothNoise(p) * 0.65 + SmoothNoise(p * 2.13 + 17.4) * 0.35;
            }

            half3 SampleAntiTile(TEXTURE2D_PARAM(tex, samp), float2 worldXZ, float scale)
            {
                float2 uv1 = worldXZ * scale;
                float2 uv2 = float2(
                    worldXZ.x * 0.80 - worldXZ.y * 0.60,
                    worldXZ.x * 0.60 + worldXZ.y * 0.80
                ) * (scale * 0.47);
                float2 uv3 = float2(
                    worldXZ.x * 0.35 + worldXZ.y * 0.94,
                    -worldXZ.x * 0.94 + worldXZ.y * 0.35
                ) * (scale * 1.35);

                half3 c1 = SAMPLE_TEXTURE2D(tex, samp, uv1).rgb;
                half3 c2 = SAMPLE_TEXTURE2D(tex, samp, uv2).rgb;
                half3 c3 = SAMPLE_TEXTURE2D(tex, samp, uv3).rgb;
                float blend = SmoothNoise(worldXZ * 0.055);
                half3 baseCol = lerp(c1, c2, blend * 0.48);
                return lerp(baseCol, c3, 0.16h);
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

                half4 splat = SAMPLE_TEXTURE2D(_SplatMap, sampler_SplatMap, IN.uv);
                half weightSum = max(splat.r + splat.g + splat.b + splat.a, 0.0001h);
                splat /= weightSum;

                // Rich painterly European meadow matching the warm earthy bases of our 4 buildings.
                half3 rawMeadow = SampleAntiTile(TEXTURE2D_ARGS(_MeadowTex, sampler_MeadowTex), worldXZ, _TileScale);
                half3 warmDryPatch = half3(0.62h, 0.59h, 0.34h);
                half3 lushGrass = rawMeadow * _MeadowTint.rgb * 1.48h;

                float meadowPatch = Fbm2(worldXZ * 0.045);
                half3 meadowCol = lerp(lushGrass, lushGrass * half3(1.10h, 1.04h, 0.86h), smoothstep(0.50, 0.80, meadowPatch) * 0.48h);
                meadowCol = lerp(meadowCol, warmDryPatch * (rawMeadow * 1.55h), smoothstep(0.66, 0.92, Fbm2(worldXZ * 0.08 + 31.2)) * 0.36h);

                // Slight painterly micro-contrast boost so wildflowers and grass blades pop crisply.
                half meadowLum = dot(meadowCol, half3(0.299h, 0.587h, 0.114h));
                meadowCol = saturate(lerp(half3(meadowLum, meadowLum, meadowLum), meadowCol, 1.08h));

                // Deep mossy forest understory with dappled loam hints beneath oaks and spruces.
                half3 rawRoad = SampleAntiTile(TEXTURE2D_ARGS(_RoadTex, sampler_RoadTex), worldXZ, _TileScale * 1.15);
                half3 forestBase = rawMeadow * _ForestTint.rgb * 1.24h;
                float humusNoise = smoothstep(0.45, 0.78, Fbm2(worldXZ * 0.18 + 9.7));
                half3 forestCol = lerp(forestBase, rawRoad * half3(0.66h, 0.58h, 0.42h), humusNoise * 0.34h);

                half3 roadCol = rawRoad * half3(0.98h, 0.88h, 0.72h);
                half3 rockCol = SampleAntiTile(TEXTURE2D_ARGS(_RockTex, sampler_RockTex), worldXZ, _TileScale * 0.82) * _MountainRockTint.rgb * 1.18h;

                half3 albedo =
                    meadowCol * splat.r +
                    forestCol * splat.g +
                    roadCol   * splat.b +
                    rockCol   * splat.a;

                // Crisp alpine rock on sculpted mountain slopes & high ridges.
                half slopeRock = saturate((0.92h - normalWS.y) * 6.5h);
                half heightRock = saturate((half)((IN.positionWS.y - 2.6) / 2.2));
                half mountainMask = saturate(max(slopeRock, heightRock));
                albedo = lerp(albedo, rockCol, mountainMask * 0.90h);

                // Subtle pale limestone highlight on highest ridges.
                half ridgeHighlight = saturate((half)((IN.positionWS.y - 7.5) / 4.5));
                albedo = lerp(albedo, half3(0.80h, 0.77h, 0.72h), ridgeHighlight * 0.28h);

                // Painterly layered riverbank: gravelly shore + wet dark rim + organic grass feather.
                float distAboveWater = IN.positionWS.y - _WaterLevel;
                float bankBreakup = (Fbm2(worldXZ * 0.75) - 0.5) * 0.14;
                half bankMask = saturate(1.0h - (half)((distAboveWater - 0.03 + bankBreakup) / 0.42));
                half pebbleMask = smoothstep(0.32, 0.72, Fbm2(worldXZ * 1.65 + 4.1));
                half wetEdge = saturate(1.0h - (half)((distAboveWater + bankBreakup * 0.4) / 0.14));

                half3 sandCol = lerp(_BankColor.rgb, rawRoad * 0.96h, 0.55h);
                half3 gravelCol = lerp(sandCol, rockCol * 0.86h, pebbleMask * 0.58h);
                albedo = lerp(albedo, gravelCol, bankMask * 0.90h);
                albedo *= lerp(1.0h, 0.68h, wetEdge);

                // Gentle sunlit painterly cloud/meadow dapple across the valley.
                float macroPatch = Fbm2(worldXZ * 0.032) * 2.0 - 1.0;
                albedo *= (1.0h + (half)(macroPatch * _MacroContrast));

                // Harmonized URP lighting so meadow stays rich & earthy alongside our painted buildings.
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS, false);
                Light mainLight = GetMainLight(shadowCoord, true, false);

                half NdotL = saturate(dot(normalWS, mainLight.direction));
                half shadowAtten = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half3 directLight = mainLight.color * (NdotL * shadowAtten * 0.44h);

                half3 shAmbient = SampleSH(normalWS) * 0.62h;
                half3 ambient = max(shAmbient, _ShadowTint.rgb);

                half3 lightSum = lerp(half3(0.66h, 0.68h, 0.60h), directLight + ambient, 0.82h);
                // Keep soft crisp contact shadows from buildings, trees, rocks, and flags.
                lightSum *= lerp(0.76h, 1.0h, shadowAtten);

                half3 finalColor = albedo * lightSum;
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
