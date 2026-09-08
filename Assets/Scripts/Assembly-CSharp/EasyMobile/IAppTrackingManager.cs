using System;

namespace EasyMobile
{
	public interface IAppTrackingManager
	{
		AppTrackingAuthorizationStatus TrackingAuthorizationStatus { get; }

		void RequestTrackingAuthorization(Action<AppTrackingAuthorizationStatus> callback);
	}
}
