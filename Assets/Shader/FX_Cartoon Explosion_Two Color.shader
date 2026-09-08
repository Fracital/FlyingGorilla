// RECOVERY NOTE
// This shader is a RECONSTRUCTION, not the recovered v3.10 original.
//
// AssetRipper emitted a //DummyShaderTextExporter stub whose fragment stage was:
//     return _MainTex.Sample(sampler_MainTex, input.uv.xy) * _Color;
// under Tags { "RenderType"="Opaque" }, with no blending, no ZWrite Off, and
// _SecondColor never consumed - so the shader's entire reason for existing (two
// colours) was absent. "Cartoon Explosion Bubble.mat" is in material slot 0 of a
// CrashParticle ParticleSystemRenderer (verified: CrashParticle.prefab line
// 5359, single-element m_Materials, m_RenderMode: 0 = Billboard), so there is no
// correct pass underneath - the bubbles drew as opaque single-tone quads.
//
// The Properties block is preserved VERBATIM. Nothing was appended.
//
// Honoured properties:
//   _MainTex             - Texture2D/bubble.png
//   _Color ("Tint")      - (0.85294116, 0.85294116, 0.85294116, 1) light grey
//   _SecondColor         - (0.4852941, 0.4852941, 0.4852941, 1) mid grey
//   _RendererColor,_Flip - per-renderer data, consumed as Sprites/Default does
//   _AlphaTex / _EnableExternalAlpha - ETC1 split-alpha path, implemented via
//                          shader_feature_local
//   vertex COLOR         - the ParticleSystem's start/over-lifetime colour
// Inert property:
//   PixelSnap            - declared and bound but not applied; it is 0 in the
//                          bound material, so there is no visual difference.
//
// Material values that are NOT properties of this shader, and are therefore
// inert - flagged as real lost fidelity:
//   _Mask: 0.11          - not declared in this Properties block; no masking.
//   _Outline: (1, 0.1355969, 0.1355969, 0.691) - a red outline colour with no
//       matching property here. The original may have had an outline pass that
//       the export lost, but nothing in the surviving Properties block evidences
//       outline width, softness, or method, so NO outline was invented.
//
// Transparent + unlit determination (evidence):
//   - Bubble.mat m_CustomRenderQueue: 3000 (Transparent). Authoritative.
//   - m_LightmapFlags: 5 and a Sprites/Default-derived property set => unlit.
//   - alpha blending rather than additive: unlike "Ring Particle", this shader
//     declares _Color/_SecondColor and has NO _TintColor and NO _InvFade, so it
//     is not a legacy Particles/Additive derivative. A bubble is a darkening,
//     occluding shape, so premultiplied alpha (Blend One OneMinusSrcAlpha,
//     matching Sprites/Default) is the correct reading.
//   - the material's _SrcBlend: 1 / _DstBlend: 0 / _ZWrite: 1 floats are NOT
//     declared in this Properties block. They are stale Standard-shader
//     leftovers, inert here, and were deliberately NOT read as evidence of
//     opaque rendering.
//
// Two-colour mapping (INFERRED, not proved): the export preserves the two colour
// values but not how they were combined. Texture luminance is used to ramp from
// _SecondColor (dark areas) to _Color (bright areas), which is the standard
// two-tone treatment and the only one the two properties alone can justify. The
// original's exact ramp - which channel drove it, whether it was a hard cut at a
// threshold rather than a smooth lerp - is not recoverable.

Shader "FX/Cartoon Explosion/Two Color" {
	Properties {
		[PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
		_Color ("Tint", Vector) = (1,1,1,1)
		_SecondColor ("SecondColor", Vector) = (0,0,0,1)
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
				half4  _SecondColor;
				float  PixelSnap;
			CBUFFER_END

			// Per-renderer data, kept out of UnityPerMaterial exactly as Unity's
			// Sprites/Default does.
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
				output.color = input.color * _RendererColor;

				return output;
			}

			half4 frag(Varyings input) : SV_TARGET
			{
				half4 tex = SampleSpriteTexture(input.uv);

				// Two-tone ramp: texture luminance selects between the two colours.
				half lum = dot(tex.rgb, half3(0.299h, 0.587h, 0.114h));
				half3 tinted = lerp(_SecondColor.rgb, _Color.rgb, lum);
				half tintA = lerp(_SecondColor.a, _Color.a, lum);

				half4 color = half4(tinted, tex.a * tintA) * input.color;

				// Premultiplied output to match Blend One OneMinusSrcAlpha.
				color.rgb *= color.a;
				return color;
			}

			ENDHLSL
		}
	}

	Fallback "Hidden/Shader Graph/FallbackError"
}
