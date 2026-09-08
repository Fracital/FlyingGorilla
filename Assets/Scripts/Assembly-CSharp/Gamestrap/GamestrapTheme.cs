using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gamestrap
{
	[CreateAssetMenu(fileName = "Theme", menuName = "Gamestrap/Theme")]
	public class GamestrapTheme : ScriptableObject
	{
		public List<ColorGroup> colors;

		public string[] GetAllColorNames()
		{
			return null;
		}

		public void AssignColorGroup(ColorGroup cg, GameObject g)
		{
		}

		private ColorGroup GetColorGroup(ColorGroupDescendant cgd)
		{
			return null;
		}

		public ColorGroup GetColorGroup(string colorGroupName)
		{
			return null;
		}

		public void AssignColorGroup(ColorGroup cg, Selectable s)
		{
		}

		public void AssignColorGroup(ColorGroup cg, Graphic g)
		{
		}
	}
}
