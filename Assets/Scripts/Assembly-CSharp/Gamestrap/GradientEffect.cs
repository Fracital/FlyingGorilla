using System.Collections.Generic;
using UnityEngine;

namespace Gamestrap
{
	[AddComponentMenu("UI/Gamestrap/Effects/Gradient")]
	public class GradientEffect : GamestrapEffect
	{
		public Color top;

		public Color bottom;

		public override void ModifyVerticesWrapper(List<UIVertex> vertexList)
		{
		}
	}
}
