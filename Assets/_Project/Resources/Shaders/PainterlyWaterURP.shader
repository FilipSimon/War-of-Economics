Shader "Custom/PainterlyWaterURP"
{
    Properties
    {
        _WaterDepthMap ("Water Depth & Shore Mask (R=Depth)", 2D) = "white" {}
        _ShallowColor ("Shallow Stream Color", Color) = (0.24, 0.62, 0.64, 0.78)
        _DeepColor ("Deep Stream Color", Color) = (0.11, 0.34, 0.48, 0.92)
        _FoamColor ("Shore & Ripple Foam Color", Color) = (0.94, 0.95, 0.90, 0.85)
        _SkyReflectColor ("Sky Reflection Tint", Color) = (0.76, 0.86, 0.92, 1.0)
        _FlowSpeed ("Flow Speed", Float) = 0.65
        _WaveScale ("Ripple Scale", Float) = 0.75
        _SpecularPower ("Sun Sparkle Sharpness", Float) = 96.0
        _SpecularStrength ("Sun Sparkle Intensity", Float) = 0.95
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
                half4 _FoamColor;
                half4 _SkyReflectColor;
                float _FlowSpeed;
                float _WaveScale;
                float _SpecularPower;
                float _SpecularStrength;
            CBUFFER_END

            float WaveHeight(float2 p, float t)
            {
                float w1 = sin(p.x * 1.4 + p.y * 0.9 + t * 1.7) * 0.50;
                float w2 = cos(p.x * 2.3 - p.y * 1.8 - t * 2.1) * 0.30;
                float w3 = sin(p.x * 4.1 + p.y * 3.7 + t * 3.1) * 0.20;
                return w1 + w2 + w3;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);

                // Subtle organic vertex bobbing on the water surface.
                float t = _Time.y * _FlowSpeed;
                posWS.y += sin(posWS.x * 0.7 + posWS.z * 0.5 + t * 1.5) * 0.02;

                OUT.positionWS = posWS;
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Depth mask R: 0 = dry land/bank edge, 1 = deepest channel center.
                half depthMask = SAMPLE_TEXTURE2D(_WaterDepthMap, sampler_WaterDepthMap, IN.uv).r;
                if (depthMask < 0.02h)
                {
                    discard;
                }

                float t = _Time.y * _FlowSpeed;
                float2 p = IN.positionWS.xz * _WaveScale;
                p.y -= t * 1.15; // Flow gently downstream.

                // Analytic finite-difference wave normal for crisp painterly ripples.
                float eps = 0.08;
                float hC = WaveHeight(p, t);
                float hX = WaveHeight(p + float2(eps, 0.0), t);
                float hZ = WaveHeight(p + float2(0.0, eps), t);
                float3 normalWS = normalize(float3((hC - hX) * 0.65, 1.0, (hC - hZ) * 0.65));

                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                Light mainLight = GetMainLight();

                // Shallow turquoise to deep blue gradient.
                half depthT = smoothstep(0.08h, 0.78h, depthMask);
                half4 waterCol = lerp(_ShallowColor, _DeepColor, depthT);

                // Soft Fresnel sky reflection for realistic sunlit stream luster.
                half fresnel = pow(1.0h - saturate(dot(normalWS, viewDirWS)), 3.0h);
                half3 litWater = lerp(waterCol.rgb, _SkyReflectColor.rgb, fresnel * 0.42h);

                // Subtle diffuse light response.
                half NdotL = saturate(dot(normalWS, mainLight.direction));
                litWater *= lerp(0.78h, 1.12h, NdotL);

                // Golden-hour sun sparkles dancing on wave crests.
                float3 halfVec = normalize(mainLight.direction + viewDirWS);
                half spec = pow(saturate(dot(normalWS, halfVec)), _SpecularPower) * _SpecularStrength;
                litWater += mainLight.color * spec;

                // Animated shoreline foam hugging the creek banks + subtle current streaks.
                float foamWave = sin(IN.positionWS.z * 2.2 - t * 2.4 + hC * 3.0) * 0.5 + 0.5;
                half shoreFoam = (1.0h - smoothstep(0.04h, 0.30h, depthMask)) * (0.45h + 0.55h * (half)foamWave);
                half streakFoam = smoothstep(0.78h, 0.98h, (half)(hC * 0.5 + 0.5)) * 0.18h * depthT;
                half totalFoam = saturate(shoreFoam + streakFoam);

                half3 finalColor = lerp(litWater, _FoamColor.rgb, totalFoam * _FoamColor.a);
                finalColor = MixFog(finalColor, IN.fogFactor);

                half alpha = saturate(waterCol.a * smoothstep(0.02h, 0.18h, depthMask) + shoreFoam * 0.35h);
                return half4(finalColor, alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}
