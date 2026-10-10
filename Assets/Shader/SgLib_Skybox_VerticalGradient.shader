// Transcribed from the APK's compiled SgLib/Skybox/VerticalGradient program
// (recovery/shaders/SgLib_Skybox_VerticalGradient.txt).
Shader "SgLib/Skybox/VerticalGradient" {
	Properties {
		_ColorHigh ("Color Top", Vector) = (1,1,1,1)
		_ColorLow ("Color Bottom", Vector) = (1,1,1,1)
		_GradientBias ("Gradient Bias", Range(0, 1)) = 0.5
	}

	SubShader {
		Tags {
			"RenderPipeline" = "UniversalPipeline"
			"RenderType" = "Opaque"
			"Queue" = "Geometry"
		}
		LOD 100

		Pass {
			Name "ForwardUnlit"
			Tags { "LightMode" = "UniversalForward" }

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				float4 _ColorHigh;
				float4 _ColorLow;
				float _GradientBias;
			CBUFFER_END

			float4 vert(float4 positionOS : POSITION) : SV_POSITION {
				return TransformObjectToHClip(positionOS.xyz);
			}

			half4 frag(float4 positionCS : SV_POSITION) : SV_TARGET {
				float half_ = min(1.0 - _GradientBias, _GradientBias);
				float lo = _GradientBias - half_;
				float hi = _GradientBias + half_;
				float y = positionCS.y / _ScreenParams.y;
				#if UNITY_UV_STARTS_AT_TOP
				y = 1.0 - y;
				#endif
				float t = smoothstep(lo, hi, y);
				return lerp(_ColorLow, _ColorHigh, t);
			}
			ENDHLSL
		}
	}
	Fallback Off
}
