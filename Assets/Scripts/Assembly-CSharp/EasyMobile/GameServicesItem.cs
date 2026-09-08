using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class GameServicesItem
	{
		[SerializeField]
		private string _name;

		[SerializeField]
		private string _iosId;

		[SerializeField]
		private string _androidId;

		public string Name => null;

		public string IOSId => null;

		public string AndroidId => null;

		public string Id => null;

		public GameServicesItem(string name, string iosId, string androidId)
		{
		}
	}
}
