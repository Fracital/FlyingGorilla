using System;

namespace EasyMobile
{
	public class SavedGame
	{
		public bool IsOpen => false;

		public string Name => null;

		public DateTime ModificationDate => default;

		public string DeviceName => null;

		public string Description => null;

		public string CoverImageURL => null;

		public TimeSpan TotalTimePlayed => default;
	}
}
