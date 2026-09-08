using System;

namespace EasyMobile.Internal.NativeAPIs.Contacts
{
	internal interface INativeContactsProvider
	{
		bool IsFetchingContacts { get; }

		void GetContacts(Action<string, Contact[]> callback);

		string AddContact(Contact contact);

		string DeleteContact(string id);

		void PickContact(Action<string, Contact> callback);
	}
}
