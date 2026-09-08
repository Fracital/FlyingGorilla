using System;

namespace EasyMobile.Internal.NativeAPIs.Contacts
{
	internal class UnsupportedContactProvider : INativeContactsProvider
	{
		private const string UnsupportedMessage = "Contacts APIs aren't supported on this platform.";

		public bool IsFetchingContacts => false;

		public void GetContacts(Action<string, Contact[]> callback)
		{
		}

		public string AddContact(Contact contact)
		{
			return null;
		}

		public string DeleteContact(string id)
		{
			return null;
		}

		public void PickContact(Action<string, Contact> callback)
		{
		}
	}
}
