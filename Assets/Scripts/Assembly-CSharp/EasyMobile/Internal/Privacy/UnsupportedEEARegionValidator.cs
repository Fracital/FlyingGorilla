using System;
using System.Collections.Generic;

namespace EasyMobile.Internal.Privacy
{
	internal class UnsupportedEEARegionValidator : IPlatformEEARegionValidator
	{
		private const string UNSUPPORTED_MSG = "EEA region validation is not supported on this platform.";

		public void ValidateEEARegionStatus(List<EEARegionValidationMethods> methods, Action<EEARegionStatus> callback)
		{
		}
	}
}
