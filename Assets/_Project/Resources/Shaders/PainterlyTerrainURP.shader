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
        _WaterLevel ("Water Surface Y", Float) = 0.58
        _MeadowTint ("Vibrant Meadow Tint", Color) = (0.92, 1.12, 0.72, 1)
        _ForestTint ("Fresh Forest Understory Tint", Color) = (0.72, 0.96, 0.60, 1)
        _BankColor ("Golden Sand Riverbank", Color) = (0.86, 0.78, 0.56, 1)
        _MountainRockTint ("Alpine Mountain Rock Tint", Color) = (0.74, 0.68, 0.60, 1)
        _MacroContrast ("Macro Variation Strength", Range(0, 0.25)) = 0.09
        _ShadowTint ("Ambient Shadow Tint", Color) = (0.42, 0.48, 0.44, 1)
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
                return lerp(c1, c2, blend * 0.40);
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

                // Crisp sunlit European emerald meadow (lifting dull muddy browns into fresh sunlit grass!).
                half3 rawMeadow = SampleAntiTile(TEXTURE2D_ARGS(_MeadowTex, sampler_MeadowTex), worldXZ, _TileScale);
                half3 meadowCol = saturate(lerp(half3(0.46h, 0.64h, 0.21h), rawMeadow * _MeadowTint.rgb, 0.68h));

                // Clean lush mossy forest floor (never muddy brown!).
                half3 forestCol = saturate(lerp(half3(0.32h, 0.50h, 0.17h), rawMeadow * _ForestTint.rgb, 0.62h));

                half3 roadCol = SampleAntiTile(TEXTURE2D_ARGS(_RoadTex, sampler_RoadTex), worldXZ, _TileScale * 1.15);
                half3 rockCol = SampleAntiTile(TEXTURE2D_ARGS(_RockTex, sampler_RockTex), worldXZ, _TileScale * 0.75) * _MountainRockTint.rgb * 1.28h;

                half3 albedo =
                    meadowCol * splat.r +
                    forestCol * splat.g +
                    roadCol   * splat.b +
                    rockCol   * splat.a;

                // Dramatic alpine rock texture on sculpted mountain slopes & high ridges.
                half slopeRock = saturate((0.92h - normalWS.y) * 6.5h);
                half heightRock = saturate((half)((IN.positionWS.y - 2.6) / 2.2));
                half mountainMask = saturate(max(slopeRock, heightRock));
                albedo = lerp(albedo, rockCol, mountainMask * 0.90h);

                // Subtle snow/pale limestone highlight on very highest alpine ridges.
                half ridgeHighlight = saturate((half)((IN.positionWS.y - 7.5) / 4.5));
                albedo = lerp(albedo, half3(0.84h, 0.82h, 0.78h), ridgeHighlight * 0.32h);

                // Clean golden-sand riverbank framing the river edge.
                float distAboveWater = IN.positionWS.y - _WaterLevel;
                half bankMask = saturate(1.0h - (half)((distAboveWater - 0.04) / 0.36));
                half wetEdge = saturate(1.0h - (half)(distAboveWater / 0.12));
                half3 sandCol = lerp(_BankColor.rgb, roadCol * 1.18h, 0.38h);
                albedo = lerp(albedo, sandCol, bankMask * 0.88h);
                albedo *= lerp(1.0h, 0.82h, wetEdge);

                // Gentle sunlit meadow patch variation.
                float macroPatch = SmoothNoise(worldXZ * 0.038) * 2.0 - 1.0;
                albedo *= (1.0h + (half)(macroPatch * _MacroContrast));

                // URP Directional Sun + Real-Time Shadows + Fresh Daylight Ambient.
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS, false);
                Light mainLight = GetMainLight(shadowCoord, true, false);

                half NdotL = saturate(dot(normalWS, mainLight.direction));
                half shadowAtten = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half3 directLight = mainLight.color * (NdotL * shadowAtten * 0.92h);

                half3 shAmbient = SampleSH(normalWS);
                half3 ambient = max(shAmbient, _ShadowTint.rgb);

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
