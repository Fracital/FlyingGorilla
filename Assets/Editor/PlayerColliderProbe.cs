using System.Text;
using UnityEngine;
using UnityEditor;

// Ground-truth probe for the player collision hull: instantiate the shipped
// player prefab at gameplay height and dump every enabled collider's exact
// world-space primitive (box size, sphere radius, capsule radius/height/axis).
// Static prefab analysis double-counts the root's +1 Y; runtime bounds do not.
public static class PlayerColliderProbe
{
	[MenuItem("Tools/Flying Gorilla/Probe Player Collider Bounds")]
	public static void Run()
	{
		var sb = new StringBuilder();
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameObject/Player Gorilla.prefab");
		if (prefab == null) { Debug.LogError("FGPROBE: prefab not found"); EditorApplication.Exit(1); return; }
		GameObject go = Object.Instantiate(prefab);
		go.transform.position = new Vector3(0f, 1f, 0f); // gameplay run height (root local y=1)
		go.transform.rotation = Quaternion.identity;
		Physics.SyncTransforms();
		foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
		{
			if (!c.enabled) continue;
			Bounds b = c.bounds;
			sb.AppendLine(string.Format(
				"FGPROBE {0} on {1}: bounds x[{2:0.#####},{3:0.#####}] y[{4:0.#####},{5:0.#####}] z[{6:0.#####},{7:0.#####}]",
				c.GetType().Name, c.gameObject.name,
				b.min.x, b.max.x, b.min.y, b.max.y, b.min.z, b.max.z));
			if (c is BoxCollider box)
			{
				Vector3 center = box.transform.TransformPoint(box.center);
				Vector3 size = Vector3.Scale(box.transform.lossyScale, box.size);
				sb.AppendLine(string.Format("FGSHAPE box {0}: centre[{1:0.#####},{2:0.#####},{3:0.#####}] size[{4:0.#####},{5:0.#####},{6:0.#####}]",
					box.gameObject.name, center.x, center.y, center.z, size.x, size.y, size.z));
			}
			else if (c is SphereCollider sphere)
			{
				Vector3 center = sphere.transform.TransformPoint(sphere.center);
				Vector3 lossy = sphere.transform.lossyScale;
				float radius = sphere.radius * Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z));
				sb.AppendLine(string.Format("FGSHAPE sphere {0}: centre[{1:0.#####},{2:0.#####},{3:0.#####}] radius {4:0.#####}",
					sphere.gameObject.name, center.x, center.y, center.z, radius));
			}
			else if (c is CapsuleCollider capsule)
			{
				Vector3 center = capsule.transform.TransformPoint(capsule.center);
				Vector3 lossy = capsule.transform.lossyScale;
				int direction = capsule.direction; // 0=x 1=y 2=z
				float axisScale = Mathf.Abs(direction == 0 ? lossy.x : direction == 1 ? lossy.y : lossy.z);
				float radialScale = direction == 0
					? Mathf.Max(Mathf.Abs(lossy.y), Mathf.Abs(lossy.z))
					: direction == 1
						? Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.z))
						: Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y));
				float radius = capsule.radius * radialScale;
				float halfLength = Mathf.Max(capsule.height * 0.5f * axisScale - radius, 0f);
				string axis = direction == 0 ? "x" : direction == 1 ? "y" : "z";
				sb.AppendLine(string.Format("FGSHAPE capsule {0}: centre[{1:0.#####},{2:0.#####},{3:0.#####}] radius {4:0.#####} halfLength {5:0.#####} axis {6}",
					capsule.gameObject.name, center.x, center.y, center.z, radius, halfLength, axis));
			}
		}
		Object.DestroyImmediate(go);
		Debug.Log(sb.ToString());
		EditorApplication.Exit(0);
	}
}
