using System;

namespace Gamestrap
{
	[Serializable]
	public class ColorGroupDescendant
	{
		public SerializableGuid target;

		public ColorGroupDescendant(SerializableGuid target)
		{
		}

		public ColorGroupDescendant(ColorGroupDescendant cgDescendant)
		{
		}
	}
}
