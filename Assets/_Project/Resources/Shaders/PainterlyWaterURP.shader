Shader "Custom/PainterlyWaterURP"
{
    Properties
    {
        _WaterDepthMap ("Water Depth & Shore Mask (R=Depth)", 2D) = "white" {}
        _ShallowColor ("Shallow Turquoise Color", Color) = (0.44, 0.72, 0.76, 0.72)
        _DeepColor ("Clear River Blue Color", Color) = (0.27, 0.56, 0.70, 0.90)
        _EdgeColor ("Subtle Shore Shimmer", Color) = (0.86, 0.92, 0.90, 0.25)
        _SkyReflectColor ("Bright Sky Reflection", Color) = (0.82, 0.91, 0.96, 1.0)
        _FlowSpeed ("Flow Speed", Float) = 0.50
        _WaveScale ("Ripple Scale", Float) = 0.42
        _SpecularPower ("Sun Sparkle Sharpness", Float) = 150.0
        _SpecularStrength ("Sun Sparkle Intensity", Float) = 0.80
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
                float2 p1 = p * 1.0 + float2(0.0, -t * 1.0);
                float2 p2 = p * 2.2 + float2(t * 0.3, -t * 1.6);
                float2 p3 = p * 4.5 + float2(-t * 0.2, -t * 2.3);
                return ValueNoise(p1) * 0.55 + ValueNoise(p2) * 0.30 + ValueNoise(p3) * 0.15;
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

                float eps = 0.14;
                float hC = FbmRipples(p, t);
                float hX = FbmRipples(p + float2(eps, 0.0), t);
                float hZ = FbmRipples(p + float2(0.0, eps), t);
                float3 normalWS = normalize(float3((hC - hX) * 1.4, 1.0, (hC - hZ) * 1.4));

                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                Light mainLight = GetMainLight();

                half depthT = smoothstep(0.06h, 0.68h, depthMask);
                half4 waterCol = lerp(_ShallowColor, _DeepColor, depthT);

                half fresnel = pow(1.0h - saturate(dot(normalWS, viewDirWS)), 3.2h);
                half3 litWater = lerp(waterCol.rgb, _SkyReflectColor.rgb, fresnel * 0.32h);

                half NdotL = saturate(dot(normalWS, mainLight.direction));
                litWater *= lerp(0.90h, 1.10h, NdotL);

                float3 halfVec = normalize(mainLight.direction + viewDirWS);
                half spec = pow(saturate(dot(normalWS, halfVec)), _SpecularPower) * _SpecularStrength;
                litWater += mainLight.color * spec * depthT;

                half thinShore = 1.0h - smoothstep(0.03h, 0.11h, depthMask);
                half3 finalColor = lerp(litWater, _EdgeColor.rgb, thinShore * _EdgeColor.a);
                finalColor = MixFog(finalColor, IN.fogFactor);

                half alpha = waterCol.a * smoothstep(0.03h, 0.16h, depthMask);
                return half4(finalColor, alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}
