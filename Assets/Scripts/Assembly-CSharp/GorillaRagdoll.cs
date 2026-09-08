using UnityEngine;

public class GorillaRagdoll : MonoBehaviour
{
	public Rigidbody[] rbs;

	public Transform pelvis;

	public void SetVelocity(Vector3 vel)
	{
		for (int i = 0; i < rbs.Length; i++)
		{
			rbs[i].linearVelocity = vel;
		}
	}
}
