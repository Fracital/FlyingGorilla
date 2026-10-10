// URP port of the original two-pass FX/Gem (Assets/Shader/Gem.shader), verified
// against the APK's compiled programs (recovery/shaders/FX_Gem.txt).
Shader "FX/Gem (AssetRipper Stub)" {
	Properties {
		_Color ("Color", Vector) = (1,1,1,1)
		_ReflectionStrength ("Reflection Strength", Range(0, 2)) = 1
		_EnvironmentLight ("Environment Light", Range(0, 2)) = 1
		_Emission ("Emission", Range(0, 2)) = 0
		[NoScaleOffset] _RefractTex ("Refraction Texture", Cube) = "" {}
	}

	SubShader {
		Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
		LOD 200

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

		TEXTURECUBE(_RefractTex);
		SAMPLER(sampler_RefractTex);

		CBUFFER_START(UnityPerMaterial)
			float4 _Color;
			float _ReflectionStrength;
			float _EnvironmentLight;
			float _Emission;
		CBUFFER_END

		struct Attributes {
			float4 positionOS : POSITION;
			float3 normalOS : NORMAL;
		};

		struct Varyings {
			float4 positionCS : SV_POSITION;
			float3 uv : TEXCOORD0;
			float fresnel : TEXCOORD1;
		};

		Varyings GemVert(Attributes input) {
			Varyings o;
			o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
			float3 camOS = TransformWorldToObject(_WorldSpaceCameraPos);
			float3 viewDir = normalize(camOS - input.positionOS.xyz);
			float3 r = -reflect(viewDir, input.normalOS);
			o.uv = mul((float3x3)unity_ObjectToWorld, r);
			o.fresnel = 1.0 - saturate(dot(input.normalOS, viewDir));
			return o;
		}

		half3 ProbeColor(float3 dir) {
			half4 probe = SAMPLE_TEXTURECUBE(unity_SpecCube0, samplerunity_SpecCube0, dir);
			return DecodeHDREnvironment(probe, unity_SpecCube0_HDR);
		}
		ENDHLSL

		Pass {
			Name "GemBack"
			Tags { "LightMode" = "SRPDefaultUnlit" }
			Cull Front
			ZWrite Off

			HLSLPROGRAM
			#pragma vertex GemVert
			#pragma fragment frag
			half4 frag(Varyings i) : SV_Target {
				half3 refraction = SAMPLE_TEXTURECUBE(_RefractTex, sampler_RefractTex, i.uv).rgb * _Color.rgb;
				half3 multiplier = ProbeColor(i.uv) * _EnvironmentLight + _Emission;
				return half4(refraction * multiplier, 1.0);
			}
			ENDHLSL
		}

		Pass {
			Name "GemFront"
			Tags { "LightMode" = "UniversalForward" }
			ZWrite On
			Blend One One

			HLSLPROGRAM
			#pragma vertex GemVert
			#pragma fragment frag
			half4 frag(Varyings i) : SV_Target {
				half3 reflection = ProbeColor(i.uv);
				half3 refraction = SAMPLE_TEXTURECUBE(_RefractTex, sampler_RefractTex, i.uv).rgb * _Color.rgb;
				half3 reflection2 = reflection * _ReflectionStrength * i.fresnel;
				half3 multiplier = reflection * _EnvironmentLight + _Emission;
				return half4(reflection2 + refraction * multiplier, 1.0);
			}
			ENDHLSL
		}

		Pass {
			Name "ShadowCaster"
			Tags { "LightMode" = "ShadowCaster" }
			ZWrite On
			ZTest LEqual
			ColorMask 0
			Cull Back

			HLSLPROGRAM
			#pragma vertex ShadowPassVertex
			#pragma fragment ShadowPassFragment
			#pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
			float3 _LightDirection;
			float3 _LightPosition;
			struct SAttributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
			struct SVaryings { float4 positionCS : SV_POSITION; };
			SVaryings ShadowPassVertex(SAttributes input) {
				SVaryings o;
				float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
				float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
				#if _CASTING_PUNCTUAL_LIGHT_SHADOW
				float3 lightDir = normalize(_LightPosition - positionWS);
				#else
				float3 lightDir = _LightDirection;
				#endif
				float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir));
				#if UNITY_REVERSED_Z
				positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
				#else
				positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
				#endif
				o.positionCS = positionCS;
				return o;
			}
			half4 ShadowPassFragment(SVaryings i) : SV_TARGET { return 0; }
			ENDHLSL
		}
	}
	Fallback Off
}
