using System;
using UnityEngine;
using UnityEngine.Localization;

[Serializable]
public class CardData
{
	public string cardId;

	public int rank;

	public bool isConsumable;

	public LocalizedString title;

	public LocalizedString description;

	[Header("Card")]
	public LocalizedString typeText;

	public Sprite iconImage;

	public string valueText;
}
