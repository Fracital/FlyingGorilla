// RECOVERY NOTE
// This shader is a RECONSTRUCTION, not the recovered v3.10 original.
//
// AssetRipper could not export Shader Graph bytecode, so it emitted a
// //DummyShaderTextExporter stub whose fragment stage returned opaque white
// for the whole mesh. Because "Rainbow Outline.mat" sits in material slot 1 of
// single-submesh renderers (Banana, 4 Banana, Diamond, Gorilla Exp), Unity drew
// each mesh a SECOND time in flat opaque white directly over the correctly
// textured slot-0 pass. That is the "bananas and collectables are white" defect.
//
// The Properties block below is preserved VERBATIM from the stub, including the
// non-underscored Shader Graph property names, so "Rainbow Outline.mat" keeps
// binding its serialized values without modification.
//
// Reimplemented here as the standard inverted-hull outline that the asset name,
// the slot-1 placement, and the two surviving properties all imply:
//   Vector1_DD17674 ("Scale Factor") - outline thickness, object-space normal push
//   Vector1_26FBCDD1 ("Speed")       - hue cycling rate, driven by _Time.y
// Cull Front + normal inflation means only the back faces of the enlarged hull
// survive, so this pass can no longer paint over the base pass.
//
// The original's exact hue ramp, thickness curve, and whether it also wrote
// depth are NOT recoverable from the export. Treat the look as approximate.

Shader "Rainbow Outline Shader graph" {
	Properties {
		Vector1_DD17674 ("Scale Factor", Range(0.001, 1)) = 0.1
		Vector1_26FBCDD1 ("Speed", Float) = 2
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
	}

	SubShader {
		Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
		LOD 200

		Pass {
			Name "Outline"
			Tags { "LightMode" = "UniversalForward" }

			// Inverted hull: keep only the back faces of the inflated shell.
			Cull Front
			ZWrite On
			ZTest LEqual

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 2.0

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				float Vector1_DD17674;
				float Vector1_26FBCDD1;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS : POSITION;
				float3 normalOS   : NORMAL;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
			};

			Varyings vert(Attributes input)
			{
				Varyings output;

				// Push the shell outward along the object-space normal. Without this
				// inflation an inverted-hull pass is invisible, which is the whole
				// reason the stub was destructive.
				float3 normalOS = normalize(input.normalOS);
				float3 positionOS = input.positionOS.xyz + normalOS * Vector1_DD17674;

				output.positionCS = TransformObjectToHClip(positionOS);
				return output;
			}

			// hue in [0,1) -> fully saturated RGB
			float3 HueToRGB(float hue)
			{
				float3 t = frac(hue + float3(1.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0;
				return saturate(abs(t) - 1.0);
			}

			half4 frag(Varyings input) : SV_TARGET
			{
				float hue = frac(_Time.y * Vector1_26FBCDD1);
				return half4(HueToRGB(hue), 1.0);
			}

			ENDHLSL
		}
	}

	Fallback "Hidden/Shader Graph/FallbackError"
}
