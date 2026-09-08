using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace EasyMobile.Internal.Privacy
{
	public class EditorConsentDialogButtonUI : MonoBehaviour
	{
		[SerializeField]
		private Button button;

		[SerializeField]
		private Text text;

		public Button Button => null;

		public Text Text => null;

		public bool Interactable
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public void AddListener(UnityAction action)
		{
		}

		public void UpdateText(string newText)
		{
		}

		public void UpdateBackgroundColor(Color color)
		{
		}

		public void UpdateTextColor(Color color)
		{
		}
	}
}
