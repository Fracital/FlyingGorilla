using System.Collections.Generic;

namespace EasyMobile
{
	public class NotificationContent
	{
		public const string DEFAULT_ANDROID_SMALL_ICON = "ic_stat_em_default";

		public const string DEFAULT_ANDROID_LARGE_ICON = "ic_large_em_default";

		public string title;

		public string subtitle;

		public string body;

		public int badge;

		public Dictionary<string, object> userInfo;

		public string categoryId;

		public string smallIcon;

		public string largeIcon;
	}
}
