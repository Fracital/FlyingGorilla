// RECOVERY NOTE
// This shader is a RECONSTRUCTION, not the recovered v3.10 original.
//
// AssetRipper could not export Shader Graph bytecode, so it emitted a
// //DummyShaderTextExporter stub whose fragment stage was literally
//     return float4(1.0, 1.0, 1.0, 1.0);
// with no RenderPipeline tag and no lighting. "Probuilder.mat" sits in material
// SLOT 0 of 18 renderers (all the StageParts_* level geometry plus the Lottery
// Wheel), so there was no correct pass underneath it: that geometry rendered
// flat unlit white. That is the "level blocks and wheel are white" defect.
//
// The Properties block below is preserved VERBATIM from the stub. Three
// properties were APPENDED (marked inline) because the surviving material sets
// values for them and a cbuffer member with no Properties entry would never be
// populated by Unity, i.e. it would read back as black/zero:
//   _BaseColor  <- m_Colors._BaseColor  = (1,1,1,1)
//   _Metallic   <- m_Floats._Metallic   = 0
//   _Smoothness <- m_Floats._Smoothness = 0.5
// Nothing else was added to Properties.
//
// OPAQUE + LIT was determined from the material, not assumed:
//   _Surface 0, _Blend 0, _SrcBlend 1 (One), _DstBlend 0 (Zero), _ZWrite 1,
//   _AlphaClip 0, m_CustomRenderQueue -1  -> plain opaque, shader-default queue
//   _Cull 2                               -> Cull Back
//   unity_Lightmaps / unity_LightmapsInd / unity_ShadowMasks 2DArray properties
//   and the full Lit float set (_WorkflowMode 1 = Metallic, _Metallic,
//   _Smoothness, _EnvironmentReflections, _SpecularHighlights, _ReceiveShadows,
//   _OcclusionStrength, _EmissionColor) are what Shader Graph's URP *Lit*
//   target emits. An Unlit target emits none of them.  -> lit PBR
//
// The material binds NO textures. m_TexEnvs contains only the three lightmap
// 2DArray entries and all three are {fileID: 0}. There is no _MainTex/_BaseMap
// to honour, so this pass deliberately samples nothing: it is a flat-albedo
// lit PBR surface. Inventing a texture lookup here would be fabrication.
//
// Properties that are now INERT (kept in the material, not consumed by this
// pass, because nothing in the export evidences what they drove in the graph):
//   _Color, _SpecColor, _EmissionColor, _Glossiness, _GlossMapScale,
//   _GlossyReflections, _Mode, _Cutoff, _AlphaClip, _BumpScale, _Parallax,
//   _DetailAlbedoMapScale, _DetailNormalMapScale, _UVSec, _OcclusionStrength,
//   _ClearCoatMask, _ClearCoatSmoothness, _SmoothnessTextureChannel,
//   _WorkflowMode, _QueueOffset, _QueueControl.
//   _Cull (2), _ZWrite (1), _SrcBlend/_DstBlend (One/Zero) and _Surface (0) are
//   honoured as the hardcoded opaque render state rather than as live
//   properties, since the stub never declared them as properties.
//
// Adaptive Probe Volumes are NOT supported (ProbeVolumeVariants.hlsl is
// deliberately not included, so the classic SAMPLE_GI/OUTPUT_SH path is used).
// The original graph's node network - any vertex colour term, detail or
// triplanar mapping, custom lighting ramp, or per-face tint - is NOT recoverable
// from the export. Treat the look as a correct lit white surface, not as a
// pixel match for the original.

Shader "Shader Graphs/Probuilder (AssetRipper Stub)" {
	Properties {
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}

		// --- APPENDED BY RECONSTRUCTION (see RECOVERY NOTE) ---
		_BaseColor ("Base Color", Color) = (1, 1, 1, 1)
		_Metallic ("Metallic", Range(0, 1)) = 0
		_Smoothness ("Smoothness", Range(0, 1)) = 0.5
	}

	SubShader {
		Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" "UniversalMaterialType" = "Lit" }
		LOD 200

		Pass {
			Name "ForwardLit"
			Tags { "LightMode" = "UniversalForward" }

			// Opaque state, from the material: _SrcBlend 1 / _DstBlend 0 /
			// _ZWrite 1 / _Cull 2.
			Blend One Zero
			ZWrite On
			ZTest LEqual
			Cull Back

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 2.0

			// URP lighting keywords (subset of stock URP Lit's ForwardLit pass).
			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
			#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
			#pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
			#pragma multi_compile _ _CLUSTER_LIGHT_LOOP
			#pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
			#pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
			#pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
			#pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
			#pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
			#pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
			#pragma multi_compile_fragment _ _LIGHT_COOKIES

			// Unity-defined GI / shadowmask keywords.
			#pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
			#pragma multi_compile _ SHADOWS_SHADOWMASK
			#pragma multi_compile _ DIRLIGHTMAP_COMBINED
			#pragma multi_compile _ LIGHTMAP_ON
			#pragma multi_compile _ USE_LEGACY_LIGHTMAPS
			#pragma multi_compile_fragment _ LIGHTMAP_BICUBIC_SAMPLING
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

			// Every float/colour this pass consumes must live here for SRP Batcher
			// compatibility. _QueueOffset/_QueueControl are declared because they are
			// in the Properties block, even though the pass never reads them.
			CBUFFER_START(UnityPerMaterial)
				float4 _BaseColor;
				float _Metallic;
				float _Smoothness;
				float _QueueOffset;
				float _QueueControl;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS      : POSITION;
				float3 normalOS        : NORMAL;
				float2 staticLightmapUV : TEXCOORD1;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float3 positionWS : TEXCOORD0;
				float3 normalWS   : TEXCOORD1;
				DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 2);
				half3  vertexLighting : TEXCOORD3;
				half   fogFactor      : TEXCOORD4;
				UNITY_VERTEX_INPUT_INSTANCE_ID
				UNITY_VERTEX_OUTPUT_STEREO
			};

			Varyings vert(Attributes input)
			{
				Varyings output = (Varyings)0;

				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_TRANSFER_INSTANCE_ID(input, output);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

				VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
				VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

				output.positionCS = positionInputs.positionCS;
				output.positionWS = positionInputs.positionWS;
				output.normalWS = normalInputs.normalWS;

				// Baked GI. These macros collapse to the SH path when LIGHTMAP_ON is
				// off, which is why only one of staticLightmapUV / vertexSH exists.
				OUTPUT_LIGHTMAP_UV(input.staticLightmapUV, unity_LightmapST, output.staticLightmapUV);
				OUTPUT_SH(output.normalWS.xyz, output.vertexSH);

				#ifdef _ADDITIONAL_LIGHTS_VERTEX
					output.vertexLighting = VertexLighting(positionInputs.positionWS, normalInputs.normalWS);
				#endif

				output.fogFactor = ComputeFogFactor(positionInputs.positionCS.z);

				return output;
			}

			half4 frag(Varyings input) : SV_TARGET
			{
				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

				float3 normalWS = normalize(input.normalWS);

				// Flat albedo: the material binds no textures at all.
				SurfaceData surfaceData = (SurfaceData)0;
				surfaceData.albedo = _BaseColor.rgb;
				surfaceData.specular = half3(0.0, 0.0, 0.0);
				surfaceData.metallic = saturate(_Metallic);
				surfaceData.smoothness = saturate(_Smoothness);
				surfaceData.normalTS = half3(0.0, 0.0, 1.0);
				surfaceData.emission = half3(0.0, 0.0, 0.0);
				surfaceData.occlusion = 1.0;
				surfaceData.alpha = 1.0;
				surfaceData.clearCoatMask = 0.0;
				surfaceData.clearCoatSmoothness = 0.0;

				InputData inputData = (InputData)0;
				inputData.positionWS = input.positionWS;
				inputData.positionCS = input.positionCS;
				inputData.normalWS = normalWS;
				inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
				inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
				inputData.fogCoord = input.fogFactor;
				inputData.vertexLighting = input.vertexLighting;
				inputData.bakedGI = SAMPLE_GI(input.staticLightmapUV, input.vertexSH, normalWS);
				inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
				inputData.shadowMask = SAMPLE_SHADOWMASK(input.staticLightmapUV);

				half4 color = UniversalFragmentPBR(inputData, surfaceData);
				color.rgb = MixFog(color.rgb, inputData.fogCoord);
				color.a = 1.0;
				return color;
			}

			ENDHLSL
		}

		// Level geometry must cast shadows; without this pass the StageParts_*
		// blocks would float shadowless over the stage.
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

			#pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
			#pragma multi_compile_instancing

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

			CBUFFER_START(UnityPerMaterial)
				float4 _BaseColor;
				float _Metallic;
				float _Smoothness;
				float _QueueOffset;
				float _QueueControl;
			CBUFFER_END

			float3 _LightDirection;
			float3 _LightPosition;

			struct ShadowAttributes
			{
				float4 positionOS : POSITION;
				float3 normalOS   : NORMAL;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct ShadowVaryings
			{
				float4 positionCS : SV_POSITION;
				UNITY_VERTEX_OUTPUT_STEREO
			};

			ShadowVaryings shadowVert(ShadowAttributes input)
			{
				ShadowVaryings output = (ShadowVaryings)0;

				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

				float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
				float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

				#if _CASTING_PUNCTUAL_LIGHT_SHADOW
					float3 lightDirectionWS = normalize(_LightPosition - positionWS);
				#else
					float3 lightDirectionWS = _LightDirection;
				#endif

				float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));

				#if UNITY_REVERSED_Z
					positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
				#else
					positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
				#endif

				output.positionCS = positionCS;
				return output;
			}

			half4 shadowFrag(ShadowVaryings input) : SV_TARGET
			{
				return 0;
			}

			ENDHLSL
		}

		// Feeds the depth prepass / depth texture, which URP needs for SSAO and
		// any depth-sampling effect on this opaque geometry.
		Pass {
			Name "DepthOnly"
			Tags { "LightMode" = "DepthOnly" }

			ZWrite On
			ColorMask R
			Cull Back

			HLSLPROGRAM
			#pragma vertex depthVert
			#pragma fragment depthFrag
			#pragma target 2.0

			#pragma multi_compile_instancing

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				float4 _BaseColor;
				float _Metallic;
				float _Smoothness;
				float _QueueOffset;
				float _QueueControl;
			CBUFFER_END

			struct DepthAttributes
			{
				float4 positionOS : POSITION;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct DepthVaryings
			{
				float4 positionCS : SV_POSITION;
				UNITY_VERTEX_INPUT_INSTANCE_ID
				UNITY_VERTEX_OUTPUT_STEREO
			};

			DepthVaryings depthVert(DepthAttributes input)
			{
				DepthVaryings output = (DepthVaryings)0;

				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_TRANSFER_INSTANCE_ID(input, output);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

				output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
				return output;
			}

			half4 depthFrag(DepthVaryings input) : SV_TARGET
			{
				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
				return 0;
			}

			ENDHLSL
		}
	}

	Fallback "Hidden/Shader Graph/FallbackError"
}
