Shader "KingdomOfTheTitans/URP/WeaponBladeAura"
{
    Properties
    {
        _MainTex ("Flow Mask", 2D) = "white" {}
        [HDR] _CoreColor ("Core Color", Color) = (1, 0.7, 0.2, 1)
        [HDR] _EdgeColor ("Edge Color", Color) = (1, 0.4, 0.05, 1)
        _ShellExpand ("Shell Expand", Range(0.0, 0.04)) = 0.009
        _FresnelPower ("Fresnel Power", Range(0.5, 6.0)) = 2.2
        _ScrollSpeed ("Scroll Speed (XY)", Vector) = (0.25, -1.6, 0, 0)
        _NoiseTiling ("Noise Tiling (XY)", Vector) = (2.0, 3.0, 0, 0)
        _Intensity ("Intensity", Range(0.0, 5.0)) = 1.6
        _PulseSpeed ("Pulse Speed", Range(0.0, 8.0)) = 2.6
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+5"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "BladeAuraForward"
            Blend SrcAlpha One
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 viewDirWS  : TEXCOORD1;
                float3 posOS      : TEXCOORD2;
                float2 uv         : TEXCOORD3;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _CoreColor;
                half4 _EdgeColor;
                float _ShellExpand;
                float _FresnelPower;
                float4 _ScrollSpeed;
                float4 _NoiseTiling;
                float _Intensity;
                float _PulseSpeed;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 expandedOS = IN.positionOS.xyz + normalize(IN.normalOS) * _ShellExpand;
                VertexPositionInputs posInputs = GetVertexPositionInputs(expandedOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceViewDir(posInputs.positionWS);
                OUT.posOS = IN.positionOS.xyz;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);
                float ndotv = abs(dot(nWS, vWS));
                float fresnel = pow(saturate(1.0 - ndotv), _FresnelPower);

                // ใช้พิกัด Object-Space คุมการไหลของพลังงานจากโคนดาบ -> ปลายดาบ ทำให้ลายไหลเนียนแม้เมชดาบไม่มี UV ต่อเนื่อง!
                float bladeAlong = IN.posOS.y + IN.posOS.z * 0.35;
                float bladeAcross = IN.posOS.x + IN.posOS.z * 0.5;
                float2 flowUV1 = float2(bladeAcross * _NoiseTiling.x, bladeAlong * _NoiseTiling.y) + _Time.y * _ScrollSpeed.xy;
                float2 flowUV2 = float2(-bladeAcross * _NoiseTiling.x * 1.4, bladeAlong * _NoiseTiling.y * 0.7) + _Time.y * float2(-_ScrollSpeed.x * 0.8, _ScrollSpeed.y * 1.35);

                half n1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, flowUV1).r;
                half n2 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, flowUV2).r;
                half energy = saturate(n1 * 0.65 + n2 * 0.55);

                // ค่อยๆ เร่งความสว่างจากด้ามจับขึ้นสู่ใบดาบ (ด้ามจับไม่สว่างบังมือ)
                float bladeMask = smoothstep(-0.08, 0.22, IN.posOS.y);
                float pulse = 0.86 + 0.14 * sin(_Time.y * _PulseSpeed + bladeAlong * 4.5);

                half3 col = lerp(_EdgeColor.rgb, _CoreColor.rgb, saturate(energy * 0.75 + fresnel * 0.35));
                half alpha = saturate((fresnel * 0.88 + energy * 0.32) * (0.45 + energy * 0.85) * bladeMask * pulse);
                return half4(col * _Intensity * pulse, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
