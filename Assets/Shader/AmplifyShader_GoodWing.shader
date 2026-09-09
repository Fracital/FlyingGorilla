Shader "AmplifyShader/GoodWing" {
	Properties {
		_LightIntensity ("Light Intensity", Float) = 1
		_LightExposure ("Light Exposure", Float) = 0
		[HDR] _GlobalOverlayColor ("Global Overlay Color", Vector) = (1,1,1,1)
		[HDR] _TipColor ("Tip Color", Vector) = (1,1,1,1)
		[HDR] _RootColor ("Root Color", Vector) = (1,1,1,1)
		_RootTipColorBlendFalloff ("Root Tip Color Blend Falloff", Float) = 1
		_AlphaIntensity ("Alpha Intensity", Float) = 1
		_AlphaFalloff ("Alpha Falloff", Float) = 1
		_AlphaInwardSharpen ("Alpha Inward Sharpen", Float) = 1
		_AlphaOutwardSharpen ("Alpha Outward Sharpen", Float) = 1
		_WingMainTexture ("Wing Main Texture", 2D) = "white" {}
		_WingSecondTexture ("Wing Second Texture", 2D) = "white" {}
		_TextureXRepeat ("Texture X Repeat", Float) = 1
		_MainTextureSpeed ("Main Texture Speed", Float) = 0.1
		_SecondTextureSpeed ("Second Texture Speed", Float) = 0.2
		_MeshWaveOffsetIntensity ("Mesh Wave Offset Intensity", Float) = 0.1
		_MeshWaveFrequency ("Mesh Wave Frequency", Float) = 1
		_MeshDistortWaveTexture ("Mesh Distort Wave Texture", 2D) = "gray" {}
	}

	SubShader {
		Tags {
			"RenderPipeline" = "UniversalPipeline"
			"RenderType" = "Transparent"
			"Queue" = "Transparent"
		}
		LOD 200

		Pass {
			Name "ForwardUnlit"
			Tags { "LightMode" = "UniversalForward" }

			Blend SrcAlpha OneMinusSrcAlpha
			ZWrite Off
			Cull Off

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0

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
				float2 uv : TEXCOORD0;
			};

			struct Varyings {
				float4 positionCS : SV_POSITION;
				float2 uv : TEXCOORD0;
			};

			Varyings vert(Attributes input) {
				Varyings output;

				// Wave texture must be sampled at an explicit LOD in the vertex stage.
				float2 waveUV = float2(input.uv.x * _MeshWaveFrequency + _Time.y, input.uv.y);
				float wave = SAMPLE_TEXTURE2D_LOD(_MeshDistortWaveTexture, sampler_MeshDistortWaveTexture, waveUV, 0).r * 2.0 - 1.0;
				float3 positionOS = input.positionOS.xyz + normalize(input.normalOS) * wave * _MeshWaveOffsetIntensity * input.uv.y;

				output.positionCS = TransformObjectToHClip(positionOS);
				output.uv = input.uv;
				return output;
			}

			half4 frag(Varyings input) : SV_TARGET {
				float2 mainUV = float2(input.uv.x * _TextureXRepeat + _Time.y * _MainTextureSpeed, input.uv.y);
				float2 secondUV = float2(input.uv.x * _TextureXRepeat + _Time.y * _SecondTextureSpeed, input.uv.y);

				half4 mainTex = SAMPLE_TEXTURE2D(_WingMainTexture, sampler_WingMainTexture, mainUV);
				half4 secondTex = SAMPLE_TEXTURE2D(_WingSecondTexture, sampler_WingSecondTexture, secondUV);

				half3 gradient = lerp(_RootColor.rgb, _TipColor.rgb, pow(saturate(input.uv.y), max(1e-3, _RootTipColorBlendFalloff)));
				half3 rgb = mainTex.rgb * secondTex.rgb * gradient * _GlobalOverlayColor.rgb * _LightIntensity * exp2(_LightExposure);

				float inward = pow(saturate(input.uv.y), max(1e-3, _AlphaInwardSharpen));
				float outward = pow(saturate(1.0 - input.uv.y), max(1e-3, _AlphaOutwardSharpen));
				float shape = pow(saturate(inward * outward), max(1e-3, _AlphaFalloff));
				float alpha = saturate(mainTex.a * secondTex.a * shape * _AlphaIntensity);

				return half4(rgb, alpha);
			}
			ENDHLSL
		}
	}
	Fallback Off
}
