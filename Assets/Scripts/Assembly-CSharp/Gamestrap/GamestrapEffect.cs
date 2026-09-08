using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gamestrap
{
	public abstract class GamestrapEffect : BaseMeshEffect, IModifier
	{
		public override void ModifyMesh(VertexHelper vh)
		{
		}

		public abstract void ModifyVerticesWrapper(List<UIVertex> vertexList);

		public void SetVertexColor(List<UIVertex> vertexList, int index, Color color)
		{
		}
	}
}
