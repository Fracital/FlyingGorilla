using System.Collections.Generic;
using UnityEngine;

namespace Gamestrap
{
	[AddComponentMenu("UI/Gamestrap/Effects/Skew")]
	public class SkewEffect : GamestrapEffect
	{
		public float skew;

		public override void ModifyVerticesWrapper(List<UIVertex> vertexList)
		{
		}

		public void ApplySkew(List<UIVertex> verts, int start, int end)
		{
		}
	}
}
