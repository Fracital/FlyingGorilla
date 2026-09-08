// RECOVERY NOTE
// This shader is a PARTIAL RECONSTRUCTION, not the recovered original.
//
// This is third-party Asset Store code (SupGames Planar Reflection URP), not a
// Shader Graph. AssetRipper emitted a //DummyShaderTextExporter stub whose
// fragment stage was:
//     return _MainTex.Sample(sampler_MainTex, input.uv.xy) * _Color;
// with hand-declared unity_ObjectToWorld / unity_MatrixVP / _MainTex_ST, no
// "RenderPipeline"="UniversalPipeline" tag and no URP includes - so it did not
// participate in URP lighting and could not SRP-batch. "New Material.mat" is in
// material slot 0 of 9 renderers across BadBackground, Cave and DesertRoad01, so
// there is no correct pass underneath it.
//
// The Properties block is preserved VERBATIM. Nothing was appended.
//
// ============================================================================
// WHAT IS DELIBERATELY *NOT* RECONSTRUCTED - READ THIS BEFORE "FIXING" IT
// ============================================================================
// The planar reflection itself is GONE and was NOT reinvented.
//
// The original relied on a companion SupGames C# component to render the scene
// into a reflection RenderTexture and bind it to a global/internal sampler. That
// component is absent from the project, and - decisively - the surviving
// Properties block contains NO reflection texture property at all. There is no
// _ReflectionTex, no reflection strength, no reflection plane. Nothing in the
// export specifies the sampler name, the projection maths, or the blend weight.
// Writing a planar reflection here would be fabrication, so it was not written.
//
// Also NOT reconstructed, and now inert (declared only so the material keeps
// binding and the SRP Batcher layout stays valid):
//   _MaskTex     - Texture2D/fill_square.png. In the original this almost
//                  certainly masked *where the reflection appeared*. With no
//                  reflection to mask, applying it would change nothing truthful.
//   _Distort     - 0.01, the reflection distortion amount. Reflection-only.
//   _BlurAmount  - 0, the reflection blur amount. Reflection-only, and the
//                  material sets it to 0 regardless.
//
// Why this is still an honest, useful repair rather than a guess: every
// reflection-adjacent value on New Material.mat is at or near zero or unbound -
// _BumpTex is null, _SpecColor is pure black (0,0,0,1), _BlurAmount is 0, and
// _Distort is at its 0.01 minimum. BLUR and _NORMALMAP appear in the material's
// m_InvalidKeywords, meaning they were enabled on the original shader, but with
// a null normal map and zero blur both were already visually inert. So on THIS
// material the reflection/specular machinery contributed little or nothing, and
// what remains - an opaque, lit, tinted textured surface - is fully specified by
// the surviving values.
//
// Honoured properties:
//   _MainTex     - Texture2D/fill_square.png, tiling (1, 10) via _MainTex_ST
//   _Color       - (0.7946063, 0.4575472, 1, 1), applied as an albedo tint
//   _BumpTex     - sampled under _NORMALMAP; null in the material, so the "bump"
//                  default (a flat normal) is used - correct, not a workaround
//   _SpecColor   - (0,0,0,1); fed to Blinn-Phong, which therefore yields no
//                  specular highlight, exactly as the material specifies
//   _Glossiness  - 4, on a Range(0.01, 100) - i.e. a Blinn-Phong specular
//                  EXPONENT, not a 0..1 smoothness. Mapped to URP smoothness as
//                  _Glossiness/100. Approximate; moot while _SpecColor is black.
//   _ReceiveShadows - 0; the RECEIVE_SHADOWS toggle keyword gates shadow
//                  sampling, so this material takes no shadows, as authored.
//
// _Color ambiguity (INFERRED): the stub labels _Color "Specular Color", the same
// label as _SpecColor - a copy-paste in the original's Properties block. It is
// treated as an ALBEDO TINT here because (a) the stub's own fragment stage
// multiplied _MainTex by it, (b) _SpecColor is separately black, so reading
// _Color as specular would make the material entirely untinted white, and
// (c) fill_square.png is a solid white fill, so _MainTex * _Color produces the
// flat lavender backdrop these scenery meshes need. If the backgrounds come out
// lavender when they should be white, this is the line to revisit.
//
// Opaque + lit determination (evidence):
//   - stub SubShader declares Tags { "RenderType"="Opaque" }
//   - New Material.mat m_CustomRenderQueue: -1 (inherit = Geometry/2000)
//   - m_LightmapFlags: 4; no _Surface/_Blend transparent setup is in effect
//     (_Surface: 0 and _Blend: 0 both mean Opaque anyway)
//   - the shader is named BumpedSpecular and is applied to 3D scenery meshes, so
//     a lit UniversalForward pass using URP's Blinn-Phong path is correct rather
//     than hand-rolled lighting.
//   - the material's _Cull: 2 float is NOT declared in this Properties block and
//     is inert; the pass uses the default Cull Back, which equals 2.

Shader "SupGames/PlanarReflectionURP/BumpedSpecular" {
	Properties {
		_Color ("Specular Color", Vector) = (1,1,1,1)
		_MainTex ("Main Texture", 2D) = "white" {}
		_BumpTex ("Normal Map", 2D) = "bump" {}
		_SpecColor ("Specular Color", Vector) = (1,1,1,1)
		_Glossiness ("Glossiness", Range(0.01, 100)) = 0.03
		_Distort ("Distort Amount", Range(0.01, 50)) = 1
		_MaskTex ("Mask Texture", 2D) = "white" {}
		_BlurAmount ("Blur Amount", Range(0, 10)) = 1
		[Toggle(RECEIVE_SHADOWS)] _ReceiveShadows ("Recieve Shadows", Float) = 0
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

			#pragma shader_feature_local _NORMALMAP
			#pragma shader_feature_local RECEIVE_SHADOWS

			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
			#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
			#pragma multi_compile_fragment _ _SHADOWS_SOFT
			#pragma multi_compile_fog

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

			TEXTURE2D(_MainTex);
			SAMPLER(sampler_MainTex);
			TEXTURE2D(_BumpTex);
			SAMPLER(sampler_BumpTex);
			// Declared so the material's binding stays valid. Intentionally not
			// sampled - see the RECOVERY NOTE above.
			TEXTURE2D(_MaskTex);
			SAMPLER(sampler_MaskTex);

			// Every float/colour the material sets, for SRP Batcher compatibility.
			// _SpecColor is declared here rather than relying on the legacy
			// built-in, so the batcher layout matches the Properties block.
			CBUFFER_START(UnityPerMaterial)
				float4 _MainTex_ST;
				float4 _BumpTex_ST;
				float4 _MaskTex_ST;
				half4  _Color;
				half4  _SpecColor;
				float  _Glossiness;
				float  _Distort;
				float  _BlurAmount;
				float  _ReceiveShadows;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS : POSITION;
				float3 normalOS   : NORMAL;
				float4 tangentOS  : TANGENT;
				float2 uv         : TEXCOORD0;
			};

			struct Varyings
			{
				float4 positionCS  : SV_POSITION;
				float2 uv          : TEXCOORD0;
				float3 positionWS  : TEXCOORD1;
				float3 normalWS    : TEXCOORD2;
				float4 tangentWS   : TEXCOORD3;
				float  fogCoord    : TEXCOORD4;
			};

			Varyings vert(Attributes input)
			{
				Varyings output;

				VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
				VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

				output.positionCS = positionInputs.positionCS;
				output.positionWS = positionInputs.positionWS;
				output.normalWS = normalInputs.normalWS;
				output.tangentWS = float4(normalInputs.tangentWS, input.tangentOS.w * GetOddNegativeScale());
				output.uv = TRANSFORM_TEX(input.uv, _MainTex);
				output.fogCoord = ComputeFogFactor(positionInputs.positionCS.z);

				return output;
			}

			half4 frag(Varyings input) : SV_TARGET
			{
				half4 baseMap = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);

				SurfaceData surfaceData = (SurfaceData)0;
				surfaceData.albedo = baseMap.rgb * _Color.rgb;
				surfaceData.specular = _SpecColor.rgb;
				// _Glossiness is a Blinn-Phong exponent on Range(0.01, 100);
				// approximate it as URP smoothness across that same range.
				surfaceData.smoothness = saturate(_Glossiness / 100.0);
				surfaceData.occlusion = 1.0h;
				surfaceData.alpha = 1.0h;

				half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
				#if defined(_NORMALMAP)
					half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_BumpTex, sampler_BumpTex, input.uv));
					surfaceData.normalTS = normalTS;
					half3 bitangentWS = input.tangentWS.w * cross(normalWS, input.tangentWS.xyz);
					normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(
						normalTS, half3x3(input.tangentWS.xyz, bitangentWS, normalWS)));
				#else
					surfaceData.normalTS = half3(0.0h, 0.0h, 1.0h);
				#endif

				InputData inputData = (InputData)0;
				inputData.positionWS = input.positionWS;
				inputData.normalWS = normalWS;
				inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
				// _ReceiveShadows is 0 on New Material.mat, so RECEIVE_SHADOWS is off
				// and the surface takes no shadow, exactly as authored.
				#if defined(RECEIVE_SHADOWS)
					inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
				#else
					inputData.shadowCoord = float4(0, 0, 0, 0);
				#endif
				inputData.fogCoord = input.fogCoord;
				inputData.bakedGI = SampleSH(inputData.normalWS);
				inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
				inputData.shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);

				half4 color = UniversalFragmentBlinnPhong(inputData, surfaceData);
				color.rgb = MixFog(color.rgb, inputData.fogCoord);
				color.a = 1.0h;
				return color;
			}

			ENDHLSL
		}

		// Scenery meshes should still cast shadows, matching an opaque lit surface.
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
				float4 _MainTex_ST;
				float4 _BumpTex_ST;
				float4 _MaskTex_ST;
				half4  _Color;
				half4  _SpecColor;
				float  _Glossiness;
				float  _Distort;
				float  _BlurAmount;
				float  _ReceiveShadows;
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
