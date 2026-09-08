using System;

namespace EasyMobile.Internal
{
	internal static class Util
	{
		public static readonly DateTime UnixEpoch;

		public static bool IsUnityDevelopmentBuild()
		{
			return false;
		}

		public static T NullArgumentTest<T>(T value)
		{
			return default;
		}

		public static T NullArgumentTest<T>(T value, string paramName)
		{
			return default;
		}

		public static DateTime FromMillisSinceUnixEpoch(long millisSinceEpoch)
		{
			return default;
		}

		public static long ToMilliseconds(TimeSpan span)
		{
			return 0L;
		}

		public static string AutoTrimId(string id)
		{
			return null;
		}
	}
}
