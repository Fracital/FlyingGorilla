using System;
using System.Collections;

namespace EasyMobile
{
	[Obsolete("This class was deprecated. Please use EasyMobile.AdPlacement instead.")]
	public class AdLocation
	{
		private readonly string name;

		private static Hashtable map;

		public static readonly AdLocation Default;

		public static readonly AdLocation Startup;

		public static readonly AdLocation HomeScreen;

		public static readonly AdLocation MainMenu;

		public static readonly AdLocation GameScreen;

		public static readonly AdLocation Achievements;

		public static readonly AdLocation Quests;

		public static readonly AdLocation Pause;

		public static readonly AdLocation LevelStart;

		public static readonly AdLocation LevelComplete;

		public static readonly AdLocation TurnComplete;

		public static readonly AdLocation IAPStore;

		public static readonly AdLocation ItemStore;

		public static readonly AdLocation GameOver;

		public static readonly AdLocation LeaderBoard;

		public static readonly AdLocation Settings;

		public static readonly AdLocation Quit;

		protected AdLocation()
		{
		}

		protected AdLocation(string name, bool addToMap = true)
		{
		}

		public override string ToString()
		{
			return null;
		}

		public static AdLocation LocationFromName(string name)
		{
			return null;
		}
	}
}
