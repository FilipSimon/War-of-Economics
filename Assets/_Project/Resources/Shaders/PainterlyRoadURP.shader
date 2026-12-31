Shader "Custom/PainterlyRoadURP"
{
    Properties
    {
        _MainTex ("Road Dirt Texture", 2D) = "white" {}
        _Color ("Road Tint", Color) = (1.06, 0.97, 0.80, 1)
        _EdgeSoftness ("Edge Feather Width", Range(0.05, 0.45)) = 0.28
        _RutStrength ("Wagon Rut Shading", Range(0, 0.40)) = 0.17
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
                // World-space tiling prevents stretching along sweeping curves.
                half3 texCol = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.positionWS.xz * 0.24).rgb;
                half3 albedo = texCol * _Color.rgb;

                float distFromCenter = abs(IN.uv.x - 0.5) * 2.0; // 0 = center, 1 = edge

                // Warm sunlit packed center ridge + dual trodden wagon-wheel tracks.
                float centerRidge = exp(-pow(distFromCenter * 4.2, 2.0));
                float rut = exp(-pow((distFromCenter - 0.36) * 5.2, 2.0));
                albedo *= (1.0h + (half)(centerRidge * 0.08) - (half)(rut * _RutStrength));

                // Subtle pebble/soil mottling matching the courtyards of headquarters & woodcutter.
                float mottle = Noise2D(IN.positionWS.xz * 2.6) * 0.6 + Noise2D(IN.positionWS.xz * 5.4) * 0.4;
                albedo *= lerp(0.88h, 1.08h, (half)mottle);

                // Subtle darkened worn shoulder where dirt path meets meadow grass.
                float shoulder = smoothstep(0.55, 0.88, distFromCenter);
                albedo *= lerp(1.0h, 0.78h, (half)shoulder);

                // Organic noisy feathered edge blending seamlessly into grass.
                float edgeNoise = (Noise2D(IN.positionWS.xz * 2.1) - 0.5) * 0.24;
                float distFromEdge = min(IN.uv.x, 1.0 - IN.uv.x) + edgeNoise;
                half alpha = smoothstep(0.02, _EdgeSoftness, distFromEdge);

                Light mainLight = GetMainLight();
                half NdotL = saturate(dot(normalize(IN.normalWS), mainLight.direction));
                half3 lit = albedo * lerp(half3(0.54h, 0.56h, 0.50h), mainLight.color * (NdotL * 0.46h) + half3(0.42h, 0.44h, 0.38h), 0.78h);

                return half4(lit, alpha * 0.96h);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
