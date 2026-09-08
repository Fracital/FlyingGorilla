using UnityEngine;
using UnityEngine.UI;

public class UVScroll : MonoBehaviour
{
	private RawImage _rawImage;

	private Vector2 _scrollVelocity;

	private void OnEnable()
	{
		_rawImage = GetComponent<RawImage>();
		float angle = Random.Range(0f, 6.2832f);
		_scrollVelocity = new Vector2(Mathf.Cos(angle) * 0.3f, Mathf.Sin(angle) * 0.3f);
	}

	private void Update()
	{
		_rawImage.uvRect = new Rect(_scrollVelocity.x * Time.time, _scrollVelocity.y * Time.time, 8f, 10f);
	}
}
