Shader "TSF/Base1" {
	Properties {
		[MaterialToggle(_TEX_ON)] _DetailTex ("Enable Detail texture", Float) = 0
		_MainTex ("Detail", 2D) = "white" {}
		_ToonShade ("Shade", 2D) = "white" {}
		[MaterialToggle(_COLOR_ON)] _TintColor ("Enable Color Tint", Float) = 0
		_Color ("Base Color", Vector) = (1,1,1,1)
		[MaterialToggle(_VCOLOR_ON)] _VertexColor ("Enable Vertex Color", Float) = 0
		_Brightness ("Brightness 1 = neutral", Float) = 1
	}

	SubShader {
		Tags {
			"RenderPipeline" = "UniversalPipeline"
			"RenderType" = "Opaque"
			"Queue" = "Geometry"
		}
		LOD 200

		Pass {
			Name "ForwardLit"
			Tags { "LightMode" = "UniversalForward" }

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0
			#pragma shader_feature_local _TEX_ON
			#pragma shader_feature_local _COLOR_ON

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "TSF_Base1.hlsl"
			ENDHLSL
		}
	}
	Fallback Off
}
