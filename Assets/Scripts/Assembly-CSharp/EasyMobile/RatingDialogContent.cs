using System;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class RatingDialogContent
	{
		public const string PRODUCT_NAME_PLACEHOLDER = "$PRODUCT_NAME";

		public static readonly RatingDialogContent Default;

		[SerializeField]
		[Rename("Title")]
		private string mTitle;

		[SerializeField]
		[Rename("Message")]
		private string mMessage;

		[SerializeField]
		[Rename("Low Rating Message")]
		private string mLowRatingMessage;

		[SerializeField]
		[Rename("High Rating Message")]
		private string mHighRatingMessage;

		[Rename("Postpone Button Title")]
		[SerializeField]
		private string mPostponeButtonText;

		[SerializeField]
		[Rename("Refuse Button Title")]
		private string mRefuseButtonText;

		[SerializeField]
		[Rename("Rate Button Title")]
		private string mRateButtonText;

		[SerializeField]
		[Rename("Cancel Button Title")]
		private string mCancelButtonText;

		[Rename("Feedback Button Title")]
		[SerializeField]
		private string mFeedbackButtonText;

		public string Title
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string Message
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string LowRatingMessage
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string HighRatingMessage
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string PostponeButtonText
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string RefuseButtonText
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string RateButtonText
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string CancelButtonText
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string FeedbackButtonText
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public RatingDialogContent()
		{
		}

		public RatingDialogContent(string title, string message, string lowRatingMessage, string highRatingMessage, string postponeButtonText, string refuseButtonText, string rateButtonText, string cancelButtonText, string feedbackButtonText)
		{
		}
	}
}
