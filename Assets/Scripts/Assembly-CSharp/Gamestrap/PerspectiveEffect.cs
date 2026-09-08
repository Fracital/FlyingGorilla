using System.Collections.Generic;
using UnityEngine;

namespace Gamestrap
{
	[AddComponentMenu("UI/Gamestrap/Effects/Perspective")]
	public class PerspectiveEffect : GamestrapEffect
	{
		public float perspective;

		public override void ModifyVerticesWrapper(List<UIVertex> vertexList)
		{
		}

		public void ApplyPerspective(List<UIVertex> verts, int start, int end)
		{
		}
	}
}
