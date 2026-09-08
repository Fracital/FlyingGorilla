using UnityEngine;

namespace RavingBots.CartoonExplosion
{
	public abstract class ExplosionAnimator : BaseAnimator
	{
		public float LocalSize;

		[Range(0f, 180f)]
		public float RandomizeRotation;

		public AnimationCurve SizeScale;

		public AnimationCurve ScaleRatio;

		public Sprite[] Variants;

		public bool VariantsRandomOrder;

		public Gradient MainColor;

		private int _currentVariant;

		public override void OnPlay()
		{
		}

		public override void SetProgress(float p)
		{
		}

		protected abstract void SetSize(Vector3 size);

		protected abstract void SetColor(Color color);

		protected abstract void SetRotation(float rotation);

		protected abstract void SetVariant(Sprite variant);

		public override void OnStop()
		{
		}
	}
}
