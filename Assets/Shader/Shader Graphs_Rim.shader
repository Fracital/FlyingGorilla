Shader "Shader Graphs/Rim" {
	Properties {
		_Color ("Color", Vector) = (0,0,0,0)
		[HDR] _RimColor ("Rim Color", Vector) = (1.059274,0,0,0)
		_RimPower ("Rim Power", Float) = 1.5
		Vector1_F83C906D ("Alpha", Float) = 0.5
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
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
			Cull Back

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				float4 _Color;
				float4 _RimColor;
				float _RimPower;
				float Vector1_F83C906D;
				float _QueueOffset;
				float _QueueControl;
			CBUFFER_END

			struct Attributes {
				float4 positionOS : POSITION;
				float3 normalOS : NORMAL;
			};

			struct Varyings {
				float4 positionCS : SV_POSITION;
				float3 normalWS : TEXCOORD0;
				float3 viewDirWS : TEXCOORD1;
			};

			Varyings vert(Attributes input) {
				Varyings output;
				VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
				output.positionCS = positions.positionCS;
				output.normalWS = TransformObjectToWorldNormal(input.normalOS);
				output.viewDirWS = GetWorldSpaceViewDir(positions.positionWS);
				return output;
			}

			half4 frag(Varyings input) : SV_TARGET {
				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = normalize(input.viewDirWS);
				float rim = pow(saturate(1.0 - saturate(dot(normalWS, viewDirWS))), max(1e-3, _RimPower));

				float3 rgb = _Color.rgb + _RimColor.rgb * rim;
				float alpha = saturate(_Color.a * Vector1_F83C906D + rim);
				return half4(rgb, alpha);
			}
			ENDHLSL
		}
	}
	Fallback Off
}
