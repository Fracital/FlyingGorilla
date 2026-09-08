using System;
using EasyMobile.Internal.NativeAPIs.Contacts;

namespace EasyMobile
{
	public static class DeviceContacts
	{
		internal static INativeContactsProvider sNativeProvider;

		private const string InvalidNameMessage = "Name can't be null or empty.";

		private const string InvalidPhonenumber = "Phone number can't be null or empty.";

		private const string InvalidContactMessage = "Contact can't be null.";

		private const string InvalidContactIdMessage = "Can't delete a contact with null id.";

		private const string NullContactsProviderMessage = "The contacts provider hasn't been initialized.";

		private static INativeContactsProvider NativeProvider => null;

		public static bool IsFetchingContacts => false;

		public static void GetContacts(Action<string, Contact[]> callback)
		{
		}

		public static string AddContact(Contact contact)
		{
			return null;
		}

		public static string DeleteContact(string id)
		{
			return null;
		}

		public static string DeleteContact(Contact contact)
		{
			return null;
		}

		public static void PickContact(Action<string, Contact> callback)
		{
		}

		private static INativeContactsProvider GetNativeContactsProvider()
		{
			return null;
		}
	}
}
