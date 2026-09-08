using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Events;

namespace Gamestrap
{
	[Serializable]
	public class NamedColor
	{
		[SerializeField]
		private string name;

		public Color color;

		[CompilerGenerated]
		private UnityAction m_OnNameChange;

		public string Name
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public event UnityAction OnNameChange
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public NamedColor(string name, Color color)
		{
		}

		public NamedColor(NamedColor namedColor)
		{
		}
	}
}
