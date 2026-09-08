using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class ConsentDialogComposerSettings
	{
		[SerializeField]
		private int mToggleSelectedIndex;

		[SerializeField]
		private int mButtonSelectedIndex;

		[SerializeField]
		private bool mEnableCopyPasteMode;
	}
}
