using System;
using System.Collections.Generic;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class AdPlacement : AdLocation
	{
		private static Dictionary<string, AdPlacement> sCustomPlacements;

		[SerializeField]
		protected string mName;

		public new static readonly AdPlacement Default;

		public new static readonly AdPlacement Startup;

		public new static readonly AdPlacement HomeScreen;

		public new static readonly AdPlacement MainMenu;

		public new static readonly AdPlacement GameScreen;

		public new static readonly AdPlacement Achievements;

		public new static readonly AdPlacement LevelStart;

		public new static readonly AdPlacement LevelComplete;

		public new static readonly AdPlacement TurnComplete;

		public new static readonly AdPlacement Quests;

		public new static readonly AdPlacement Pause;

		public new static readonly AdPlacement IAPStore;

		public new static readonly AdPlacement ItemStore;

		public new static readonly AdPlacement GameOver;

		public static readonly AdPlacement Leaderboard;

		public new static readonly AdPlacement Settings;

		public new static readonly AdPlacement Quit;

		public string Name => null;

		protected AdPlacement()
		{
		}

		private AdPlacement(string name, bool isDefault = false)
		{
		}

		public static AdPlacement[] GetAllPlacements()
		{
			return null;
		}

		public static AdPlacement[] GetCustomPlacements()
		{
			return null;
		}

		public static AdPlacement PlacementWithName(string name)
		{
			return null;
		}

		public static string GetPrintableName(AdPlacement placement)
		{
			return null;
		}

		public override string ToString()
		{
			return null;
		}

		public override bool Equals(object obj)
		{
			return false;
		}

		public override int GetHashCode()
		{
			return 0;
		}

		public static bool operator ==(AdPlacement placementA, AdPlacement placementB)
		{
			return false;
		}

		public static bool operator !=(AdPlacement placementA, AdPlacement placementB)
		{
			return false;
		}
	}
}
