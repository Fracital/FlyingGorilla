using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Pinbit.SlotMachine
{
	public class ResultPanel : MonoBehaviour
	{
		public RawImage resultSymbol;

		public TextMeshProUGUI resultText;

		private void Start()
		{
			ClearResult();
		}

		public void ShowResult(Texture symbol, string text)
		{
			// v3.10: only resultText is guarded; resultSymbol is dereferenced unguarded.
			if (resultText != null)
			{
				resultSymbol.enabled = symbol != null;
				resultSymbol.texture = symbol;
				resultText.text = text;
			}
		}

		public void ClearResult()
		{
			ShowResult(null, string.Empty);
		}
	}
}
