Shader "Custom/PainterlyWaterURP"
{
    Properties
    {
        _WaterDepthMap ("Water Depth & Shore Mask (R=Depth)", 2D) = "white" {}
        _ShallowColor ("Shallow Olive-Turquoise", Color) = (0.30, 0.50, 0.48, 0.80)
        _DeepColor ("Deep Painterly River Blue", Color) = (0.16, 0.34, 0.45, 0.94)
        _EdgeColor ("Painterly Shore Foam", Color) = (0.86, 0.87, 0.80, 0.65)
        _SkyReflectColor ("Warm Sky Reflection", Color) = (0.76, 0.84, 0.88, 1.0)
        _FlowSpeed ("Flow Speed", Float) = 0.45
        _WaveScale ("Ripple Scale", Float) = 0.58
        _SpecularPower ("Sun Sparkle Sharpness", Float) = 110.0
        _SpecularStrength ("Sun Sparkle Intensity", Float) = 0.72
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "WaterForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            TEXTURE2D(_WaterDepthMap); SAMPLER(sampler_WaterDepthMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _EdgeColor;
                half4 _SkyReflectColor;
                float _FlowSpeed;
                float _WaveScale;
                float _SpecularPower;
                float _SpecularStrength;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.53);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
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

            float FbmRipples(float2 p, float t)
            {
                float2 p1 = float2(p.x * 1.15, p.y * 0.72) + float2(t * 0.45, -t * 0.85);
                float2 p2 = p * 2.3 + float2(-t * 0.35, -t * 1.35);
                float2 p3 = p * 4.7 + float2(t * 0.25, -t * 1.95);
                return ValueNoise(p1) * 0.52 + ValueNoise(p2) * 0.31 + ValueNoise(p3) * 0.17;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionWS = posWS;
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half depthMask = SAMPLE_TEXTURE2D(_WaterDepthMap, sampler_WaterDepthMap, IN.uv).r;
                if (depthMask < 0.03h)
                {
                    discard;
                }

                float t = _Time.y * _FlowSpeed;
                float2 p = IN.positionWS.xz * _WaveScale;

                // Painterly layered ripples and directional current streaks.
                float eps = 0.12;
                float hC = FbmRipples(p, t);
                float hX = FbmRipples(p + float2(eps, 0.0), t);
                float hZ = FbmRipples(p + float2(0.0, eps), t);
                float3 normalWS = normalize(float3((hC - hX) * 2.6, 1.0, (hC - hZ) * 2.6));

                // Long brush-stroke current lines flowing down the channel.
                float streakNoise = ValueNoise(float2(p.x * 0.9 - p.y * 0.55 + t * 0.30, p.x * 2.6 + p.y * 2.8 - t * 0.55));
                float fineStreak = ValueNoise(float2(p.x * 1.6 - p.y * 1.1 + t * 0.45, p.x * 4.5 + p.y * 4.0 - t * 0.85));
                half painterlyStreak = smoothstep(0.58, 0.82, streakNoise * 0.72 + fineStreak * 0.28);

                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                Light mainLight = GetMainLight();

                half depthT = smoothstep(0.05h, 0.58h, depthMask);
                half4 waterCol = lerp(_ShallowColor, _DeepColor, depthT);

                // Subtle shallow-water dappled caustic highlights.
                half shallowBand = (1.0h - smoothstep(0.10h, 0.50h, depthMask)) * smoothstep(0.04h, 0.12h, depthMask);
                half caustic = smoothstep(0.52, 0.78, ValueNoise(p * 2.8 + float2(t * 0.5, -t * 0.4)));
                waterCol.rgb = lerp(waterCol.rgb, waterCol.rgb * 1.30h, caustic * shallowBand * 0.45h);

                // Blend painterly cream-blue flow streaks along mid-stream.
                half3 streakCol = lerp(_SkyReflectColor.rgb, half3(0.84h, 0.90h, 0.90h), 0.45h);
                waterCol.rgb = lerp(waterCol.rgb, streakCol, painterlyStreak * depthT * 0.28h);

                half fresnel = pow(1.0h - saturate(dot(normalWS, viewDirWS)), 2.8h);
                half3 litWater = lerp(waterCol.rgb, _SkyReflectColor.rgb, fresnel * 0.28h);

                half NdotL = saturate(dot(normalWS, mainLight.direction));
                litWater *= lerp(0.86h, 1.16h, NdotL);

                float3 halfVec = normalize(mainLight.direction + viewDirWS);
                half spec = pow(saturate(dot(normalWS, halfVec)), _SpecularPower) * _SpecularStrength;
                litWater += mainLight.color * spec * depthT;

                // Broken organic hand-painted foam ribbon hugging the riverbank.
                float foamNoise = ValueNoise(p * 3.8 + float2(t * 0.22, -t * 0.28));
                float waveEdge = depthMask + (foamNoise - 0.5) * 0.085;
                half shoreFoam = (1.0h - smoothstep(0.03h, 0.135h, waveEdge)) * smoothstep(0.28, 0.68, foamNoise + 0.18);
                half innerRippleFoam = smoothstep(0.16, 0.21, waveEdge) * (1.0h - smoothstep(0.21, 0.26, waveEdge)) * smoothstep(0.52, 0.80, foamNoise);

                half3 finalColor = lerp(litWater, _EdgeColor.rgb, saturate(shoreFoam + innerRippleFoam * 0.55h) * _EdgeColor.a);
                finalColor = MixFog(finalColor, IN.fogFactor);

                half alpha = waterCol.a * smoothstep(0.025h, 0.12h, depthMask);
                return half4(finalColor, alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}
