using System;

namespace EasyMobile
{
	[Flags]
	public enum NotificationAuthOptions
	{
		Alert = 1,
		Badge = 2,
		Sound = 4
	}
}
