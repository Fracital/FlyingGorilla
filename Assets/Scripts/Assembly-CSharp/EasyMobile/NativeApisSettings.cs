using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class NativeApisSettings
	{
		[SerializeField]
		private bool mIsMediaEnabled;

		[SerializeField]
		private MediaApiSettings mMediaSettings;

		[SerializeField]
		private bool mIsContactsEnabled;

		[SerializeField]
		private ContactsApiSettings mContactsSettings;

		public bool IsMediaEnabled => false;

		public MediaApiSettings Media => null;

		public bool IsContactsEnabled => false;

		public ContactsApiSettings Contacts => null;
	}
}
