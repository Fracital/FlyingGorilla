using System.Collections.Generic;
using UnityEngine;

namespace Gamestrap
{
	[AddComponentMenu("UI/Gamestrap/Effects/Mirror")]
	public class MirrorEffect : GamestrapEffect
	{
		public float scale;

		public Vector2 offset;

		public float skew;

		public Color top;

		public Color bottom;

		public override void ModifyVerticesWrapper(List<UIVertex> vertexList)
		{
		}

		public void ApplyMirror(List<UIVertex> verts, int start, int end)
		{
		}
	}
}
