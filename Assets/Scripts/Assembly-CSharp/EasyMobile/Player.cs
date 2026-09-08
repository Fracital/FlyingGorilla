using System;
using UnityEngine;
using UnityEngine.SocialPlatforms;

namespace EasyMobile
{
	public class Player : IUserProfile, IComparable<Player>
	{
		private string mPlayerName;

		private string mPlayerId;

		private bool mIsFriend;

		private UserState mState;

		private string mGameId;

		public string userName => null;

		public string id => null;

		public string gameId => null;

		public bool isFriend => false;

		public UserState state => UserState.Online;

		public Texture2D image => null;

		public int CompareTo(Player other)
		{
			return 0;
		}

		public bool Equals(Player obj)
		{
			return false;
		}

		public override bool Equals(object obj)
		{
			return false;
		}

		public override int GetHashCode()
		{
			return 0;
		}

		public override string ToString()
		{
			return null;
		}

		private bool IsEqual(Player other)
		{
			return false;
		}

		protected Player(string playerName, string playerId, bool isFriend, UserState state)
		{
		}
	}
}
