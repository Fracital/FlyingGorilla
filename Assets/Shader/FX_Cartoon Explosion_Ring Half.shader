// RECOVERY NOTE
// This shader is a RECONSTRUCTION, not the recovered v3.10 original.
//
// AssetRipper emitted a //DummyShaderTextExporter stub whose fragment stage was:
//     return _MainTex.Sample(sampler_MainTex, input.uv.xy) * _Color;
// under Tags { "RenderType"="Opaque" }, with no blending, no ZWrite Off, and
// neither _Mask nor _Divider consumed. "Cartoon Explosion Ring Front.mat" and
// "Cartoon Explosion Ring Back.mat" are each in material slot 0 of a
// CrashParticle SpriteRenderer (verified: CrashParticle.prefab lines 748 and
// 681, each a single-element m_Materials array), so there is no correct pass
// underneath - both halves rendered as opaque quads, and being identical apart
// from _Divider they were visually indistinguishable.
//
// The Properties block is preserved VERBATIM. Nothing was appended.
//
// Honoured properties:
//   _MainTex             - [PerRendererData]. NOTE: both materials serialize
//                          _MainTex as {fileID: 0} (null), so the texture is
//                          supplied at draw time by the SpriteRenderer's sprite.
//                          This is strong evidence the pass is sprite-driven.
//   _Color ("Tint")      - (0.68235296, 0.77254903, 0.8235294, 1) pale blue,
//                          identical on Front and Back
//   _Mask                - 0.8 on both, applied as a soft alpha threshold
//   _Divider             - +1 (Front) / -1 (Back); the ONLY property that
//                          differs between the two materials
//   _RendererColor,_Flip - per-renderer sprite data, as Sprites/Default
//   _AlphaTex / _EnableExternalAlpha - ETC1 split-alpha path;
//                          ETC1_EXTERNAL_ALPHA is in both materials'
//                          m_ValidKeywords, so the branch is implemented.
// Inert property:
//   PixelSnap            - declared and bound but not applied; it is 0 in both
//                          materials, so there is no visual difference.
//
// Transparent + unlit determination (evidence):
//   - both materials m_CustomRenderQueue: 3000 (Transparent). Authoritative.
//   - m_LightmapFlags: 5 and a Sprites/Default-derived property set => unlit.
//   - the _SrcBlend: 1 / _DstBlend: 0 / _ZWrite: 1 floats on both materials are
//     NOT declared in this Properties block. They are stale Standard-shader
//     leftovers, inert here, and were deliberately NOT read as evidence of
//     opaque rendering.
//
// _Divider reconstruction and its limits (INFERRED, not proved):
//   _Divider is Range(-1, 1) and takes exactly +1 and -1 on the two materials.
//   A value used only at its two extremes cannot be a position along the sprite
//   (at +/-1 a positional split would show everything or nothing, and both
//   halves visibly render). The only reading consistent with the data is that
//   its SIGN selects which half survives. It is implemented as a hard split
//   across V at the sprite midpoint, antialiased with fwidth. The split AXIS
//   (V rather than U) and the midpoint are not recoverable from the export; if
//   the halves separate along the wrong axis in game, swap uv.y for uv.x here.
//   No feathering, animation, or radial geometry was invented.

Shader "FX/Cartoon Explosion/Ring Half" {
	Properties {
		[PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
		_Color ("Tint", Vector) = (1,1,1,1)
		_Mask ("Mask", Range(0, 1)) = 0.5
		_Divider ("Divider", Range(-1, 1)) = 1
		[MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
		[HideInInspector] _RendererColor ("RendererColor", Vector) = (1,1,1,1)
		[HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
		[PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
		[PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
	}

	SubShader {
		Tags {
			"RenderPipeline" = "UniversalPipeline"
			"RenderType" = "Transparent"
			"Queue" = "Transparent"
			"IgnoreProjector" = "True"
			"PreviewType" = "Plane"
			"CanUseSpriteAtlas" = "True"
		}
		LOD 100

		Pass {
			Name "Sprite"
			Tags { "LightMode" = "UniversalForward" }

			Cull Off
			ZWrite Off
			ZTest LEqual
			Blend One OneMinusSrcAlpha

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 2.0

			#pragma shader_feature_local ETC1_EXTERNAL_ALPHA

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			TEXTURE2D(_MainTex);
			SAMPLER(sampler_MainTex);
			TEXTURE2D(_AlphaTex);
			SAMPLER(sampler_AlphaTex);

			// Material-scoped values.
			CBUFFER_START(UnityPerMaterial)
				float4 _MainTex_ST;
				half4  _Color;
				float  _Mask;
				float  _Divider;
				float  PixelSnap;
			CBUFFER_END

			// Per-renderer sprite data, kept out of UnityPerMaterial exactly as
			// Unity's Sprites/Default does - SpriteRenderer overrides these per draw.
			CBUFFER_START(UnityPerDrawSprite)
				half4  _RendererColor;
				float4 _Flip;
				float  _EnableExternalAlpha;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS : POSITION;
				float4 color      : COLOR;
				float2 uv         : TEXCOORD0;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float4 color      : COLOR;
				float2 uv         : TEXCOORD0;
			};

			half4 SampleSpriteTexture(float2 uv)
			{
				half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
				#if defined(ETC1_EXTERNAL_ALPHA)
					half4 alpha = SAMPLE_TEXTURE2D(_AlphaTex, sampler_AlphaTex, uv);
					color.a = lerp(color.a, alpha.r, _EnableExternalAlpha);
				#endif
				return color;
			}

			Varyings vert(Attributes input)
			{
				Varyings output;

				float3 positionOS = input.positionOS.xyz;
				positionOS.xy *= _Flip.xy;

				output.positionCS = TransformObjectToHClip(positionOS);
				output.uv = TRANSFORM_TEX(input.uv, _MainTex);
				output.color = input.color * _Color * _RendererColor;

				return output;
			}

			half4 frag(Varyings input) : SV_TARGET
			{
				half4 tex = SampleSpriteTexture(input.uv);

				// _Mask: soft alpha threshold on the texture alpha, applied before
				// tint/vertex alpha so a fading particle does not pop.
				tex.a = saturate((tex.a - _Mask) / max(1e-4, 1.0 - _Mask));

				// _Divider: its sign selects which half of the sprite survives.
				// +1 keeps the upper half (Front), -1 keeps the lower half (Back).
				// fwidth only antialiases the cut; it adds no invented softness.
				float side = (_Divider >= 0.0) ? 1.0 : -1.0;
				float d = (input.uv.y - 0.5) * side;
				float aa = max(fwidth(d), 1e-5);
				tex.a *= saturate(d / aa + 0.5);

				half4 color = tex * input.color;

				// Premultiplied output to match Blend One OneMinusSrcAlpha.
				color.rgb *= color.a;
				return color;
			}

			ENDHLSL
		}
	}

	Fallback "Hidden/Shader Graph/FallbackError"
}
