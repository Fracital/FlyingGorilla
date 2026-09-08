using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EasyMobile.Internal.Privacy
{
	[ExecuteInEditMode]
	public class EditorConsentDialogClickableText : Text, IPointerClickHandler, IEventSystemHandler, IPointerExitHandler, IPointerEnterHandler, ISelectHandler
	{
		[Serializable]
		public struct IconName
		{
			public string name;

			public Sprite sprite;
		}

		private class HrefInfo
		{
			public int startIndex;

			public int endIndex;

			public string name;

			public readonly List<Rect> boxes;
		}

		public readonly string HyperlinkColor;

		[CompilerGenerated]
		private Action<string> m_OnHyperlinkClicked;

		private readonly List<Image> imagesPool;

		private readonly List<GameObject> culledImagesPool;

		private readonly List<int> imagesVertexIndex;

		private static readonly StringBuilder textBuilder;

		private static readonly Regex hrefRegex;

		private static readonly Regex regex;

		private readonly List<HrefInfo> hrefInfos;

		private string fixedString;

		private bool clearImages;

		private string outputText;

		private IconName[] inspectorIconList;

		private Dictionary<string, Sprite> iconList;

		private float imageScalingFactor;

		private Vector2 imageOffset;

		private Button button;

		private List<Vector2> positions;

		private string previousText;

		private bool isCreatingHrefInfos;

		public event Action<string> OnHyperlinkClicked
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public override void SetVerticesDirty()
		{
		}

		public void OnPointerClick(PointerEventData eventData)
		{
		}

		public void OnPointerEnter(PointerEventData eventData)
		{
		}

		public void OnPointerExit(PointerEventData eventData)
		{
		}

		public void OnSelect(BaseEventData eventData)
		{
		}

		protected override void Start()
		{
		}

		protected virtual void Update()
		{
		}

		protected void UpdateQuadImage()
		{
		}

		protected override void OnPopulateMesh(VertexHelper toFill)
		{
		}

		protected string GetOutputText()
		{
			return null;
		}

		private void ResetHrefInfos()
		{
		}
	}
}
