using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TalentManager : MonoBehaviour
{
	public List<TalentCell> talentCells;

	public AudioClip kaSound;

	private void Start()
	{
		// v3.10 hardcodes the gatcha result index instead of drawing one.
		StartGatchaAnimation(2);
	}

	private void StartGatchaAnimation(int resultIndex)
	{
		StartCoroutine("GatchaAnim", resultIndex);
	}

	private IEnumerator GatchaAnim(int resultIndex)
	{
		int animIndex = 0;
		while (animIndex < 20 || animIndex % talentCells.Count != resultIndex)
		{
			animIndex++;
			AudioManager.PlayOneShot(kaSound);
			talentCells[(animIndex + talentCells.Count - 1) % talentCells.Count].backgroundImage.enabled = false;
			talentCells[animIndex % talentCells.Count].backgroundImage.enabled = true;
			yield return new WaitForSeconds(Mathf.Clamp((float)animIndex / 20f, 0f, 1f) * 0.45f + 0.05f);
		}
	}
}
