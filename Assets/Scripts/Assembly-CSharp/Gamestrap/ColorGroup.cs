using System;
using System.Collections;
using System.Collections.Generic;

namespace Gamestrap
{
	[Serializable]
	public class ColorGroup
	{
		public SerializableGuid instanceId;

		public string name;

		public string tag;

		public string regex;

		public EUIType uiMask;

		public List<ColorGroupDescendant> descendants;

		public List<NamedColor> colorList;

		public List<Modifier> effectors;

		private Dictionary<string, NamedColor> colors;

		public int Count => 0;

		public bool IsReadOnly => false;

		public IList List => null;

		public List<string> Names => null;

		public NamedColor this[int i]
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public ColorGroup(string name)
		{
		}

		public ColorGroup(ColorGroup colorGroup)
		{
		}

		public void Add(NamedColor nc)
		{
		}

		public void Remove(NamedColor nc)
		{
		}

		public bool Contains(NamedColor nc)
		{
			return false;
		}

		public bool TryGetColor(string name, out NamedColor nc)
		{
			nc = null;
			return false;
		}

		private void ReloadColorList()
		{
		}

		public List<Type> GetTypes()
		{
			return null;
		}

		public int IndexOf(NamedColor item)
		{
			return 0;
		}

		public int IndexOf(string name)
		{
			return 0;
		}

		public void Insert(int index, NamedColor item)
		{
		}

		public void RemoveAt(int index)
		{
		}

		public void Clear()
		{
		}

		public void CopyTo(NamedColor[] array, int arrayIndex)
		{
		}
	}
}
