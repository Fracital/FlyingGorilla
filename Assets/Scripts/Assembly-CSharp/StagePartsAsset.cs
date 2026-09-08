using UnityEngine;

[CreateAssetMenu(fileName = "StageObjects", menuName = "pinbit/StageObjects", order = 1)]
public class StagePartsAsset : ScriptableObject
{
	public GameObject nullChunk;

	public GameObject goalChunk;

	public GameObject[] seedStageRandomPartPrefabs;

	public GameObject[] endlessStagePartPrefabs;

	public GameObject[] stageBackgrounds;

	public GameObject badBackground;
}
