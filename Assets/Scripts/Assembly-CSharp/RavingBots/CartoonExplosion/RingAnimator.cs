using UnityEngine;

namespace RavingBots.CartoonExplosion
{
	public class RingAnimator : RadialAnimator
	{
		[SerializeField]
		private SpriteRenderer SecondRenderer;

		[SerializeField]
		private Transform Wrapper;

		protected override void SetSize(Vector3 size)
		{
		}

		protected override void SetColor(Color color)
		{
		}

		protected override void SetHole(float hole)
		{
		}

		protected override void SetVariant(Sprite variant)
		{
		}

		protected override void SetRotation(float rotation)
		{
		}
	}
}
