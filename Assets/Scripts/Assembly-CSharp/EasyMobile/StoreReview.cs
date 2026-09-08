using System;
using UnityEngine;

namespace EasyMobile
{
	[AddComponentMenu(null)]
	public class StoreReview : MonoBehaviour
	{
		public enum UserAction
		{
			Refuse = 0,
			Postpone = 1,
			Feedback = 2,
			Rate = 3
		}

		private static readonly string RATING_DIALOG_GAMEOBJECT;

		private const int IOS_SYSTEM_DEFAULT_ANNUAL_CAP = 3;

		private const int RATING_REQUEST_ENABLED = 1;

		private const int RATING_REQUEST_DISABLED = -1;

		private const string RATING_REQUEST_DISABLE_PPKEY = "EM_RATING_REQUEST_DISABLE";

		private const string ANNUAL_REQUESTS_MADE_PPKEY_PREFIX = "EM_RATING_REQUESTS_MADE_YEAR_";

		private const string LAST_REQUEST_TIMESTAMP_PPKEY = "EM_RATING_REQUEST_LAST_REQUEST_TIMESTAMP";

		private static Action<UserAction> customBehaviour;

		public static StoreReview Instance { get; private set; }

		public static void RequestRating()
		{
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static void RequestRating(RatingDialogContent dialogContent)
		{
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static void RequestRating(RatingDialogContent dialogContent, Action<UserAction> callback)
		{
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static RatingDialogContent GetDefaultDialogContent()
		{
			return null;
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static bool CanRequestRating()
		{
			return false;
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static bool IsDisplayConstraintIgnored()
		{
			return false;
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static bool IsRatingRequestDisabled()
		{
			return false;
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static int GetRemainingDelayAfterInstallation()
		{
			return 0;
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static int GetRemainingCoolingOffDays()
		{
			return 0;
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static DateTime GetLastRequestTimestamp()
		{
			return default;
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static int GetThisYearUsedRequests()
		{
			return 0;
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static int GetThisYearRemainingRequests()
		{
			return 0;
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static int GetAnnualRequestsLimit()
		{
			return 0;
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		public static void DisableRatingRequest()
		{
		}

		private static int GetAnnualUsedRequests(int year)
		{
			return 0;
		}

		private static void SetAnnualUsedRequests(int year, int requestNumber)
		{
		}

		private static void DoRequestRating(RatingDialogContent content, Action<UserAction> callback)
		{
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		private static void DefaultCallback(UserAction action)
		{
		}

		[Obsolete("This method has been deprecated since Easy Mobile Pro version 2.8.0")]
		private static void PerformDefaultBehaviour(UserAction action)
		{
		}

		private static UserAction ConvertToUserAction(int index)
		{
			return UserAction.Refuse;
		}

		private void OnAndroidRatingDialogCallback(string userAction)
		{
		}
	}
}
