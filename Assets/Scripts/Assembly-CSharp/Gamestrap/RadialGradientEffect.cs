using System.Collections.Generic;
using UnityEngine;

namespace Gamestrap
{
	[AddComponentMenu("UI/Gamestrap/Effects/Radial Gradient Effect")]
	public class RadialGradientEffect : GamestrapEffect
	{
		public Vector2 centerPosition;

		public float radius;

		public Color innerColor;

		public Color outterColor;

		private void OnDrawGizmosSelected()
		{
		}

		public override void ModifyVerticesWrapper(List<UIVertex> vertexList)
		{
		}
	}
}
