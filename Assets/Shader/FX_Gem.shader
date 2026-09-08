// RECOVERY NOTE
// This shader is a RECONSTRUCTION, not the recovered v3.10 original.
//
// AssetRipper could not export this shader's program, so it emitted a
// //DummyShaderTextExporter stub whose fragment stage was literally:
//     float4 frag(...) : SV_TARGET { return _Color; // RGBA }
// i.e. a flat unlit constant with no lighting, no cubemap, and no shading of
// any kind. Because the four gem materials sit in material SLOT 0 of their
// renderers (single-entry m_Materials lists), there is no correctly shaded
// pass underneath: the affected meshes render as flat untextured colour
// directly. Renderers include Player Gorilla, Ragdoll Player Gorilla,
// TitleGorilla, baseMale / SkinSelectBaseMale and WingParent, 7 of which are
// referenced straight from the Title and GorillaSkinSelect boot scenes.
//
// The Properties block below is preserved VERBATIM from the stub so all four
// materials keep binding their serialized values without modification.
// No properties were appended.
//
// PROPERTIES HONOURED
//   _Color              tint / albedo, and the tint applied to the cubemap.
//                       This is the only thing that differs between the four
//                       materials, so it is the load-bearing colour path.
//   _RefractTex         the bound cubemap (Assets/Cubemap/GemRefractions.png,
//                       textureShape: 2, generateCubemap: 5, linear). Sampled
//                       along the reflection vector to give the gem its
//                       environment highlight.
//   _ReflectionStrength gain on that cubemap highlight (1 / 2 / 1.139 / 1).
//   _EnvironmentLight   gain on ambient / baked GI (2 in all four materials).
//   _Emission           additional gain on the cubemap-driven glow (2 in all
//                       four materials). See the note below on why it is not
//                       a flat albedo add.
//
// PROPERTIES NOW INERT (serialized by the materials, absent from the stub's
// Properties block, therefore not recoverable and not declared here):
//   _IndexOfRefraction  2.14 in all four materials. The stub exposes no IOR
//                       property and exports no refraction pass, so the
//                       original's actual refraction model is unknown. This
//                       reconstruction does a reflection-vector cubemap
//                       lookup, NOT true refraction. Deliberately not faked.
//   _Emissive           0 in all four materials.
//   _MainTex_ST, _ReflectTex_ST, _RefractTex_ST  (WhiteGem.mat only) stale
//                       tiling/offset leftovers from an earlier shader
//                       revision. No _MainTex or _ReflectTex property exists.
//
// RECONSTRUCTION CHOICE, stated plainly: _Emission is applied as a gain on the
// cubemap-modulated glow rather than as a flat add of _Color. All four
// materials serialize _Emission = 2, the top of its Range(0, 2). A flat
// `emission += _Color.rgb * 2` clips every gem to near-white (PurpleGem
// becomes pale pink, WhiteGem becomes pure white) and destroys the per-material
// colour that is the one thing the surviving material data actually proves.
// Reading _Emission and _EnvironmentLight as gain knobs around a neutral of 1
// is consistent with both defaulting to 1 in the Properties block. The exact
// original curve is NOT recoverable.
//
// Determined OPAQUE, not transparent. Evidence: all four materials have
// m_CustomRenderQueue: -1 (inherit the shader's own queue); none serialize
// _Surface, _Blend, _ZWrite, _SrcBlend, _DstBlend or any other blend float;
// every _Color has a = 1; and the stub itself tags RenderType = "Opaque".
// Nothing in the material set or the stub evidences a transparent path.
//
// NOT reconstructed: this shader has a forward lit pass only. The original's
// shadow-caster and depth-only passes (if any) did not survive the export, so
// these gems do not cast shadows and do not write to the URP depth prepass.

Shader "FX/Gem (AssetRipper Stub)" {
	Properties {
		_Color ("Color", Vector) = (1,1,1,1)
		_ReflectionStrength ("Reflection Strength", Range(0, 2)) = 1
		_EnvironmentLight ("Environment Light", Range(0, 2)) = 1
		_Emission ("Emission", Range(0, 2)) = 0
		[NoScaleOffset] _RefractTex ("Refraction Texture", Cube) = "" {}
	}

	SubShader {
		Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
		LOD 200

		Pass {
			Name "ForwardLit"
			Tags { "LightMode" = "UniversalForward" }

			Cull Back
			ZWrite On
			ZTest LEqual

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0

			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS
			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE
			#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
			#pragma multi_compile_fragment _ _SHADOWS_SOFT
			#pragma multi_compile_fog
			#pragma multi_compile_instancing

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

			// Textures and samplers live OUTSIDE UnityPerMaterial by design.
			TEXTURECUBE(_RefractTex);
			SAMPLER(sampler_RefractTex);

			// Every float/colour the four materials set and the stub declares,
			// so the SRP Batcher stays compatible.
			CBUFFER_START(UnityPerMaterial)
				float4 _Color;
				float _ReflectionStrength;
				float _EnvironmentLight;
				float _Emission;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS : POSITION;
				float3 normalOS   : NORMAL;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float3 positionWS : TEXCOORD0;
				float3 normalWS   : TEXCOORD1;
				float  fogCoord   : TEXCOORD2;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			Varyings vert(Attributes input)
			{
				Varyings output = (Varyings)0;

				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_TRANSFER_INSTANCE_ID(input, output);

				VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
				VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

				output.positionCS = positionInputs.positionCS;
				output.positionWS = positionInputs.positionWS;
				output.normalWS = normalInputs.normalWS;
				output.fogCoord = ComputeFogFactor(positionInputs.positionCS.z);

				return output;
			}

			half4 frag(Varyings input) : SV_TARGET
			{
				UNITY_SETUP_INSTANCE_ID(input);

				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = normalize(GetWorldSpaceViewDir(input.positionWS));

				// Environment highlight: the bound cubemap sampled along the
				// reflection vector, tinted by _Color. This is a reflection
				// lookup, NOT true refraction - see the RECOVERY NOTE.
				float3 reflectDirWS = reflect(-viewDirWS, normalWS);
				half3 env = SAMPLE_TEXTURECUBE(_RefractTex, sampler_RefractTex, reflectDirWS).rgb;
				half3 gemGlow = _Color.rgb * env * (_ReflectionStrength + _Emission);

				SurfaceData surfaceData = (SurfaceData)0;
				surfaceData.albedo = _Color.rgb;
				surfaceData.alpha = 1.0h;
				surfaceData.metallic = 0.0h;
				surfaceData.smoothness = 0.9h; // gems read as a hard, glossy surface
				surfaceData.occlusion = 1.0h;
				surfaceData.normalTS = half3(0.0h, 0.0h, 1.0h);
				surfaceData.emission = gemGlow;

				InputData inputData = (InputData)0;
				inputData.positionWS = input.positionWS;
				inputData.normalWS = normalWS;
				inputData.viewDirectionWS = viewDirWS;
				inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
				inputData.fogCoord = input.fogCoord;
				inputData.bakedGI = SampleSH(normalWS) * _EnvironmentLight;
				inputData.vertexLighting = half3(0.0h, 0.0h, 0.0h);
				inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
				inputData.shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);

				half4 color = UniversalFragmentPBR(inputData, surfaceData);
				color.rgb = MixFog(color.rgb, inputData.fogCoord);
				color.a = 1.0h;

				return color;
			}

			ENDHLSL
		}
	}
}
