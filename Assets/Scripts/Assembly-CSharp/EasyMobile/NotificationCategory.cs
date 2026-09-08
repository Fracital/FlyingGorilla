using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class NotificationCategory
	{
		public enum Importance
		{
			Default = 0,
			High = 1,
			Low = 2,
			Min = 4,
			None = 5,
			Unspecified = 6
		}

		public enum LightOptions
		{
			Off = 0,
			Default = 1,
			Custom = 2
		}

		public enum SoundOptions
		{
			Off = 0,
			Default = 1,
			Custom = 2
		}

		public enum VibrationOptions
		{
			Off = 0,
			Default = 1,
			Custom = 2
		}

		public enum LockScreenVisibilityOptions
		{
			Secret = 0,
			Private = 1,
			Public = 2
		}

		[Serializable]
		public struct ActionButton
		{
			public string id;

			public string title;
		}

		[Tooltip("The category identifier.")]
		public string id;

		[Tooltip("The identifier of the category group this category belongs to. Only visible on Android devices.")]
		public string groupId;

		[Tooltip("The category name, only visible on Android devices.")]
		public string name;

		[Tooltip("The category description, this is optional and only visible on Android devices.")]
		public string description;

		[Tooltip("[Android only] The importance level of this category, which is the level of interruption of the notifications posted to this category.")]
		public Importance importance;

		[Tooltip("[Android only] Determines whether notifications posted to this category can appear as badges in a Launcher application.")]
		public bool enableBadge;

		[Tooltip("[Android only] Determines how notifications posted to this category should display notification lights, on devices that support that feature.")]
		public LightOptions lights;

		[Tooltip("[Android only] The light color for notifications posted to this category, if Lights was set to Custom.")]
		public Color lightColor;

		[Tooltip("[Android only] Determines how notifications posted to this category should vibrate.")]
		public VibrationOptions vibration;

		[Tooltip("[Android only] The vibration pattern for notifications posted to this category, if Vibration was set to Custom.")]
		public int[] vibrationPattern;

		[Tooltip("[Android only] Determines how notifications posted to this category should be displayed on lockscreen.")]
		public LockScreenVisibilityOptions lockScreenVisibility;

		[Tooltip("Determines how sound should be played when notifications posted to this category are delivered.")]
		public SoundOptions sound;

		[Tooltip("The filename (with extension) of the sound to be played when notifications posted to this category are delivered, if Sound was set to Custom. The sound must reside locally on the device.")]
		public string soundName;

		[Tooltip("The custom action buttons for notifications posted to this category. iOS supports up to 4 buttons. Android supports up to 3 buttons. Excessive buttons will be ignored.")]
		public ActionButton[] actionButtons;
	}
}
