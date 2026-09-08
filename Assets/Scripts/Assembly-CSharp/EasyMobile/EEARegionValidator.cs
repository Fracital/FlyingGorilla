using System;
using System.Collections.Generic;
using EasyMobile.Internal.Privacy;

namespace EasyMobile
{
	public static class EEARegionValidator
	{
		public static readonly List<EEARegionValidationMethods> DefaultMethods;

		private static IPlatformEEARegionValidator validator;

		static EEARegionValidator()
		{
		}

		public static void ValidateEEARegionStatus(Action<EEARegionStatus> callback, List<EEARegionValidationMethods> methods)
		{
		}

		public static void ValidateEEARegionStatus(Action<EEARegionStatus> callback)
		{
		}
	}
}
