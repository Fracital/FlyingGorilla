using UnityEngine;

namespace RavingBots.CartoonExplosion
{
	public abstract class RadialAnimator : ExplosionAnimator
	{
		public AnimationCurve HoleScale;

		[SerializeField]
		private SpriteRenderer Renderer;

		public override void SetProgress(float p)
		{
		}

		protected override void SetSize(Vector3 size)
		{
		}

		protected override void SetColor(Color color)
		{
		}

		protected override void SetRotation(float rotation)
		{
		}

		protected override void SetVariant(Sprite variant)
		{
		}

		protected virtual void SetHole(float hole)
		{
		}
	}
}
