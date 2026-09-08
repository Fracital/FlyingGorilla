namespace EasyMobile
{
	public static class NotificationRepeatExtension
	{
		public static double ToSecondInterval(this NotificationRepeat t)
		{
			return 0.0;
		}

		public static NotificationRepeat FromExactSecondInterval(double interval)
		{
			return NotificationRepeat.None;
		}
	}
}
