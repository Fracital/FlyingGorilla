using UnityEngine;

namespace VisCircle
{
	public class PowerUpAnimation : MonoBehaviour
	{
		public enum RotationType
		{
			SelfAxis = 0,
			WorldAxis = 1
		}

		[SerializeField]
		private bool _animateRotation = true;

		public Vector3 rotationSpeedsInDegreePerSecond;

		public RotationType rotationType;

		[SerializeField]
		private bool _animateScale = true;

		public float scaleMin = 0.5f;

		public float scaleMax = 1.5f;

		public float scaleCycleDuration = 5f;

		[SerializeField]
		private bool _animateYOffset = true;

		public float yOffsetAmplitude = 1f;

		public float yOffsetCycleDuration = 5f;

		private Vector3 _startLocalPosition;

		private Quaternion _startLocalRotation;

		private Vector3 _startLocalScale;

		private Transform _transform;

		private void Awake()
		{
			_transform = GetComponent<Transform>();
			_startLocalPosition = _transform.localPosition;
			_startLocalRotation = _transform.localRotation;
			_startLocalScale = _transform.localScale;
		}

		private void Update()
		{
			if (_animateYOffset)
			{
				float yOffset = 0f;
				if (yOffsetCycleDuration != 0f)
				{
					yOffset = yOffsetAmplitude * Mathf.Sin(Time.time / yOffsetCycleDuration * Mathf.PI * 2f);
				}
				// Reads base.transform every frame even though Awake cached _transform.
				base.transform.localPosition = _startLocalPosition + new Vector3(0f, yOffset, 0f);
			}
			if (_animateScale)
			{
				float scale;
				if (scaleCycleDuration == 0f)
				{
					scale = 1f;
				}
				else
				{
					float t = (Mathf.Sin(Time.time / scaleCycleDuration * Mathf.PI * 2f) + 1f) * 0.5f;
					scale = Mathf.Lerp(scaleMin, scaleMax, t);
				}
				base.transform.localScale = scale * _startLocalScale;
			}
			if (_animateRotation)
			{
				base.transform.Rotate(rotationSpeedsInDegreePerSecond * Time.deltaTime, (rotationType == RotationType.WorldAxis) ? Space.World : Space.Self);
			}
		}

		public bool GetAnimateScale()
		{
			return _animateScale;
		}

		public void SetAnimateScale(bool newAnimateScale)
		{
			_animateScale = newAnimateScale;
			if (!newAnimateScale && Application.isPlaying)
			{
				base.transform.localScale = _startLocalScale;
			}
		}

		public bool GetAnimateYOffset()
		{
			return _animateYOffset;
		}

		public void SetAnimateYOffset(bool newAnimateYOffset)
		{
			_animateYOffset = newAnimateYOffset;
			if (!newAnimateYOffset && Application.isPlaying)
			{
				base.transform.localPosition = _startLocalPosition;
			}
		}

		public bool GetAnimateRotation()
		{
			return _animateRotation;
		}

		public void SetAnimateRotation(bool newAnimateRotation)
		{
			_animateRotation = newAnimateRotation;
			if (!newAnimateRotation && Application.isPlaying)
			{
				base.transform.localRotation = _startLocalRotation;
			}
		}
	}
}
