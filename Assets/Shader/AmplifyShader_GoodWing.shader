// Transcribed from the compiled GLES3 program shipped in the Android APK
// (recovery/shaders/goodwing_gles3.glsl). Constants and operation order are kept.
Shader "AmplifyShader/GoodWing" {
	Properties {
		_LightIntensity ("Light Intensity", Range(0, 20)) = 1
		_LightExposure ("Light Exposure", Range(1, 10)) = 1
		[HDR] _GlobalOverlayColor ("Global Overlay Color", Vector) = (1,1,1,0)
		[HDR] _TipColor ("Tip Color", Vector) = (1,1,1,0)
		[HDR] _RootColor ("Root Color", Vector) = (0,0,0,0)
		_RootTipColorBlendFalloff ("Root / Tip Color Blend Falloff", Range(0, 10)) = 2
		_AlphaIntensity ("Alpha Intensity", Range(0, 10)) = 1.2
		_AlphaFalloff ("Alpha Falloff", Range(1, 10)) = 1
		_AlphaInwardSharpen ("Alpha Inward Sharpen", Range(0, 5)) = 0
		_AlphaOutwardSharpen ("Alpha Outward Sharpen", Range(0, 5)) = 0
		_WingMainTexture ("Wing Main Texture", 2D) = "white" {}
		_WingSecondTexture ("Wing Second Texture", 2D) = "white" {}
		_TextureXRepeat ("Texture X Repeat", Range(0.5, 2)) = 1
		_MainTextureSpeed ("Main Texture Speed", Range(0, 5)) = 1
		_SecondTextureSpeed ("Second Texture Speed", Range(0, 5)) = 1
		_MeshWaveOffsetIntensity ("Mesh Wave Offset Intensity", Range(0, 4)) = 1
		_MeshWaveFrequency ("Mesh Wave Frequency", Range(0.25, 2)) = 1
		[HideInInspector] _MeshDistortWaveTexture ("Mesh Distort Wave Texture", 2D) = "white" {}
	}

	SubShader {
		Tags {
			"RenderPipeline" = "UniversalPipeline"
			"RenderType" = "Transparent"
			"Queue" = "Transparent"
			"IgnoreProjector" = "True"
			"PreviewType" = "Plane"
		}
		LOD 100

		Pass {
			Name "ForwardUnlit"
			Tags { "LightMode" = "UniversalForward" }

			Blend SrcAlpha OneMinusSrcAlpha
			ColorMask RGB
			ZWrite Off
			ZTest LEqual
			Cull Off

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0
			#pragma multi_compile_fog

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			TEXTURE2D(_WingMainTexture);
			SAMPLER(sampler_WingMainTexture);
			TEXTURE2D(_WingSecondTexture);
			SAMPLER(sampler_WingSecondTexture);
			TEXTURE2D(_MeshDistortWaveTexture);
			SAMPLER(sampler_MeshDistortWaveTexture);

			CBUFFER_START(UnityPerMaterial)
				float4 _WingMainTexture_ST;
				float4 _WingSecondTexture_ST;
				float4 _MeshDistortWaveTexture_ST;
				float4 _GlobalOverlayColor;
				float4 _TipColor;
				float4 _RootColor;
				float _LightIntensity;
				float _LightExposure;
				float _RootTipColorBlendFalloff;
				float _AlphaIntensity;
				float _AlphaFalloff;
				float _AlphaInwardSharpen;
				float _AlphaOutwardSharpen;
				float _TextureXRepeat;
				float _MainTextureSpeed;
				float _SecondTextureSpeed;
				float _MeshWaveOffsetIntensity;
				float _MeshWaveFrequency;
			CBUFFER_END

			struct Attributes {
				float4 positionOS : POSITION;
				float3 normalOS : NORMAL;
				half4 color : COLOR;
				float4 uv0 : TEXCOORD0;
				float4 uv1 : TEXCOORD1;
			};

			struct Varyings {
				float4 positionCS : SV_POSITION;
				half4 color : COLOR;
				float4 uv0 : TEXCOORD0;
				float4 uv1 : TEXCOORD3;
				float fogFactor : TEXCOORD1;
			};

			Varyings vert(Attributes input) {
				Varyings output;

				float2 waveUV = input.uv0.xy * float2(0.5, 1.0) + (_Time.y * _MeshWaveFrequency) * float2(-0.5, 0.0);
				float wave = SAMPLE_TEXTURE2D_LOD(_MeshDistortWaveTexture, sampler_MeshDistortWaveTexture, waveUV, 0).r;
				float offset = pow(input.uv1.x, 1.5) * wave * _MeshWaveOffsetIntensity * 0.25;
				float3 positionOS = input.normalOS * offset + input.positionOS.xyz;

				float3 positionWS = TransformObjectToWorld(positionOS);
				output.positionCS = TransformWorldToHClip(positionWS);
				output.color = input.color;
				output.uv0 = input.uv0;
				output.uv1 = float4(input.uv1.xy, 0.0, 0.0);
				output.fogFactor = ComputeFogFactor(output.positionCS.z);
				return output;
			}

			half4 frag(Varyings input) : SV_TARGET {
				float2 baseUV = float2(input.uv0.x * _TextureXRepeat * 0.85, input.uv0.y);
				float2 mainUV = baseUV + (_Time.y * _MainTextureSpeed) * float2(-0.45, 0.0);
				float2 secondUV = baseUV + (_Time.y * _SecondTextureSpeed) * float2(-0.25, 0.0);

				half3 mainTex = SAMPLE_TEXTURE2D(_WingMainTexture, sampler_WingMainTexture, mainUV).rgb;
				half3 secondTex = SAMPLE_TEXTURE2D(_WingSecondTexture, sampler_WingSecondTexture, secondUV).rgb;
				float3 sum = mainTex + secondTex;

				// Alpha comes from the brightest channel, not from texture alpha.
				float peak = max(sum.r, max(sum.g, sum.b));
				float alpha = peak * _AlphaIntensity * pow(input.color.r, _AlphaFalloff * 1.6);
				alpha = saturate(alpha * (1.0 + _AlphaInwardSharpen + _AlphaOutwardSharpen) - _AlphaInwardSharpen);

				float3 col = saturate(sum) * 5.0;
				col *= _LightExposure * _LightExposure * _LightIntensity;
				float3 rootCol = col * _RootColor.rgb;
				float3 tipCol = col * _TipColor.rgb;
				float blend = min(pow(input.uv1.x, _RootTipColorBlendFalloff), 1.0);
				col = lerp(rootCol, tipCol, blend) * _GlobalOverlayColor.rgb;
				col = MixFog(col, input.fogFactor);

				return half4(col, alpha);
			}
			ENDHLSL
		}
	}
	Fallback Off
	CustomEditor "ASEMaterialInspector"
}
