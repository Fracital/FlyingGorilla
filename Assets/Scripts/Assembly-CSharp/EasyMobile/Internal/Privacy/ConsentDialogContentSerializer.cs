using System;

namespace EasyMobile.Internal.Privacy
{
	[Serializable]
	internal class ConsentDialogContentSerializer
	{
		[Serializable]
		internal class SplitContent
		{
			public const string PlainTextType = "plain_text";

			public const string ToggleType = "toggle";

			public const string ButtonType = "button";

			public string type;

			public string content;

			public SplitContent(string type = "", string content = "")
			{
			}

			public override string ToString()
			{
				return null;
			}

			public bool IsPlainText()
			{
				return false;
			}

			public bool IsToggle()
			{
				return false;
			}

			public bool IsButton()
			{
				return false;
			}
		}

		internal string SerializedContent { get; private set; }

		internal ConsentDialogContentSerializer(ConsentDialog consentDialog)
		{
		}

		private string GenerateSplitedContents(ConsentDialog consentDialog)
		{
			return null;
		}

		public override string ToString()
		{
			return null;
		}
	}
}
