using System;
using UnityEngine;
using UnityEngine.Serialization;

[Serializable]
public class GorillaSkinAsset
{
	public int id;

	public int rarity;

	public Material skinMaterial;

	public GorillaGetWay getWay;

	[FormerlySerializedAs("getValue")]
	public int requireValue;

	public bool isHuman;

	public GorillaAbility ability = new GorillaAbility();
}
