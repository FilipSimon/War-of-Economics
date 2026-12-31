Shader "Custom/PainterlyRoadURP"
{
    Properties
    {
        _MainTex ("Road Dirt Texture", 2D) = "white" {}
        _Color ("Road Tint", Color) = (0.98, 0.90, 0.72, 1)
        _EdgeSoftness ("Edge Feather Width", Range(0.05, 0.45)) = 0.28
        _RutStrength ("Wagon Rut Shading", Range(0, 0.35)) = 0.14
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-10"
        }

        Pass
        {
            Name "RoadForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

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
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _EdgeSoftness;
                float _RutStrength;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(Hash21(i), Hash21(i + float2(1, 0)), f.x),
                    lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), f.x),
                    f.y
                );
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
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // World-space tiling prevents stretching along curves.
                half3 texCol = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.positionWS.xz * 0.22).rgb;
                half3 albedo = texCol * _Color.rgb;

                // Subtle dual wagon-wheel tracks down the center of the path.
                float distFromCenter = abs(IN.uv.x - 0.5) * 2.0; // 0 = center, 1 = edge
                float rut = exp(-pow((distFromCenter - 0.36) * 5.0, 2.0));
                albedo *= (1.0h - (half)(rut * _RutStrength));

                // Organic noisy feathered edge blending seamlessly into meadow grass.
                float edgeNoise = (Noise2D(IN.positionWS.xz * 1.85) - 0.5) * 0.22;
                float distFromEdge = min(IN.uv.x, 1.0 - IN.uv.x) + edgeNoise;
                half alpha = smoothstep(0.02, _EdgeSoftness, distFromEdge);

                Light mainLight = GetMainLight();
                half NdotL = saturate(dot(normalize(IN.normalWS), mainLight.direction));
                half3 lit = albedo * (mainLight.color * (NdotL * 0.68h) + half3(0.46h, 0.48h, 0.44h));

                return half4(lit, alpha * 0.94h);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
