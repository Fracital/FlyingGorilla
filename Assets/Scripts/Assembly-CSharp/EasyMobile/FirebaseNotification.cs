using System.Collections.Generic;
using Firebase.Messaging;

namespace EasyMobile
{
	public class FirebaseNotification
	{
		public string Title { get; private set; }

		public string Body { get; private set; }

		public string Icon { get; private set; }

		public string Sound { get; private set; }

		public string Badge { get; private set; }

		public string Tag { get; private set; }

		public string Color { get; private set; }

		public string ClickAction { get; private set; }

		public string BodyLocalizationKey { get; private set; }

		public IEnumerable<string> BodyLocalizationArgs { get; private set; }

		public string TitleLocalizationKey { get; private set; }

		public IEnumerable<string> TitleLocalizationArgs { get; private set; }

		internal FirebaseNotification(Firebase.Messaging.FirebaseNotification firebaseNotification)
		{
		}
	}
}
