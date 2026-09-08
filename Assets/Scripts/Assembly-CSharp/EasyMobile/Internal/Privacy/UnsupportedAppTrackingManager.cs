using System;

namespace EasyMobile.Internal.Privacy
{
	internal class UnsupportedAppTrackingManager : IAppTrackingManager
	{
		protected const string UnsupportedMessage = "App Tracking Transparency is only supported on iOS 14 or newer.";

		public AppTrackingAuthorizationStatus TrackingAuthorizationStatus => AppTrackingAuthorizationStatus.ATTrackingManagerAuthorizationStatusAuthorized;

		public void RequestTrackingAuthorization(Action<AppTrackingAuthorizationStatus> callback)
		{
		}
	}
}
