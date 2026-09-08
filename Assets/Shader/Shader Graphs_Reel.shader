// RECOVERY NOTE
// This shader is a RECONSTRUCTION, not the recovered v3.10 original.
//
// AssetRipper could not export Shader Graph bytecode, so it emitted a
// //DummyShaderTextExporter stub whose fragment stage returned a raw _MainTex
// sample with no lighting and no reel motion:
//     return _MainTex.Sample(sampler_MainTex, input.uv.xy);
// "Reel.mat" sits in material slot 0 of 6 SlotMachine / SlotMachine Auto
// renderers, so there is no correct pass underneath it - the reels rendered as
// a static, unlit symbol strip that never span.
//
// The Properties block below is preserved VERBATIM from the stub, including the
// non-underscored Shader Graph property name ReelSpeed and the Shader Graph
// boilerplate (_QueueOffset / _QueueControl / unity_Lightmaps*), so "Reel.mat"
// keeps binding its serialized values without modification. Nothing was
// appended.
//
// Honoured properties:
//   _MainTex  ("SymbolTexture") - Texture2D/1.png, the vertical symbol strip
//   ReelSpeed                   - scroll rate along V, driven by _Time.y
// Inert properties (declared for binding + SRP Batcher layout, not consumed):
//   _QueueOffset, _QueueControl - Shader Graph render-queue boilerplate
//   unity_Lightmaps / unity_LightmapsInd / unity_ShadowMasks - lightmap slots,
//     all bound to null in Reel.mat; baked GI comes from SampleSH instead.
//
// Opaque + lit determination (evidence):
//   - stub SubShader declares Tags { "RenderType"="Opaque" }
//   - Reel.mat m_CustomRenderQueue: -1 (inherit from shader = Geometry/2000)
//   - Reel.mat m_LightmapFlags: 4, and the stub Properties carry the
//     unity_Lightmaps / unity_ShadowMasks trio that Shader Graph only emits for
//     a *Lit* target. Hence a lit UniversalForward pass, not unlit.
//   - no _Surface / _Blend / _SrcBlend / _DstBlend floats are set on Reel.mat,
//     so there is no evidence of any transparent surface mode.
//
// NOT recoverable from the export, treat as approximate: the original graph's
// exact UV mapping, whether the scroll wrapped with frac() or relied on the
// importer's Repeat wrap mode, whether ReelSpeed was animated by script or
// constant, and the exact PBR values. Because the scroll is _Time.y * ReelSpeed
// the reel spins continuously while ReelSpeed is non-zero (20 in Reel.mat);
// if SlotMachine drives ReelSpeed at runtime the phase will jump when the value
// changes. The original may have accumulated phase instead.

Shader "Shader Graphs/Reel (AssetRipper Stub)" {
	Properties {
		[NoScaleOffset] _MainTex ("SymbolTexture", 2D) = "white" {}
		ReelSpeed ("ReelSpeed", Float) = 10
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
	}

	SubShader {
		Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
		LOD 200

		Pass {
			Name "ForwardLit"
			Tags { "LightMode" = "UniversalForward" }

			ZWrite On
			ZTest LEqual
			Cull Back

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 2.0

			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
			#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
			#pragma multi_compile_fragment _ _SHADOWS_SOFT
			#pragma multi_compile_fog

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

			TEXTURE2D(_MainTex);
			SAMPLER(sampler_MainTex);

			// Every float the material sets, so the pass stays SRP Batcher
			// compatible. _MainTex is [NoScaleOffset], so there is deliberately
			// no _MainTex_ST here.
			CBUFFER_START(UnityPerMaterial)
				float ReelSpeed;
				float _QueueOffset;
				float _QueueControl;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS : POSITION;
				float3 normalOS   : NORMAL;
				float2 uv         : TEXCOORD0;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float2 uv         : TEXCOORD0;
				float3 positionWS : TEXCOORD1;
				float3 normalWS   : TEXCOORD2;
				float  fogCoord   : TEXCOORD3;
			};

			Varyings vert(Attributes input)
			{
				Varyings output;

				VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
				VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

				output.positionCS = positionInputs.positionCS;
				output.positionWS = positionInputs.positionWS;
				output.normalWS = normalInputs.normalWS;
				output.uv = input.uv;
				output.fogCoord = ComputeFogFactor(positionInputs.positionCS.z);

				return output;
			}

			half4 frag(Varyings input) : SV_TARGET
			{
				// The reel: scroll the symbol strip along V. This is the whole
				// point of the ReelSpeed property and the only motion the stub
				// was missing.
				float2 uv = float2(input.uv.x, input.uv.y + _Time.y * ReelSpeed);
				half4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);

				SurfaceData surfaceData = (SurfaceData)0;
				surfaceData.albedo = albedo.rgb;
				surfaceData.alpha = 1.0h;
				surfaceData.metallic = 0.0h;
				surfaceData.smoothness = 0.5h;
				surfaceData.occlusion = 1.0h;
				surfaceData.normalTS = half3(0.0h, 0.0h, 1.0h);

				InputData inputData = (InputData)0;
				inputData.positionWS = input.positionWS;
				inputData.normalWS = NormalizeNormalPerPixel(input.normalWS);
				inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
				inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
				inputData.fogCoord = input.fogCoord;
				inputData.bakedGI = SampleSH(inputData.normalWS);
				inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
				inputData.shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);

				half4 color = UniversalFragmentPBR(inputData, surfaceData);
				color.rgb = MixFog(color.rgb, inputData.fogCoord);
				color.a = 1.0h;
				return color;
			}

			ENDHLSL
		}

		// Shadow casting kept so the reels still occlude correctly in the
		// SlotMachine scene, matching an opaque lit Shader Graph target.
		Pass {
			Name "ShadowCaster"
			Tags { "LightMode" = "ShadowCaster" }

			ZWrite On
			ZTest LEqual
			ColorMask 0
			Cull Back

			HLSLPROGRAM
			#pragma vertex shadowVert
			#pragma fragment shadowFrag
			#pragma target 2.0

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

			CBUFFER_START(UnityPerMaterial)
				float ReelSpeed;
				float _QueueOffset;
				float _QueueControl;
			CBUFFER_END

			float3 _LightDirection;

			struct ShadowAttributes
			{
				float4 positionOS : POSITION;
				float3 normalOS   : NORMAL;
			};

			struct ShadowVaryings
			{
				float4 positionCS : SV_POSITION;
			};

			ShadowVaryings shadowVert(ShadowAttributes input)
			{
				ShadowVaryings output;

				float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
				float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

				output.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));

				#if UNITY_REVERSED_Z
					output.positionCS.z = min(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
				#else
					output.positionCS.z = max(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
				#endif

				return output;
			}

			half4 shadowFrag(ShadowVaryings input) : SV_TARGET
			{
				return 0;
			}

			ENDHLSL
		}
	}

	Fallback "Hidden/Shader Graph/FallbackError"
}
