using System;

namespace Gamestrap
{
	[Flags]
	public enum EUIType
	{
		Image = 1,
		RawImage = 2,
		Text = 4,
		Selectable = 8,
		Button = 0x10,
		Toggle = 0x20,
		Slider = 0x40,
		Scrollbar = 0x80,
		Dropdown = 0x100,
		InputField = 0x200,
		ScrollRect = 0x400,
		Custom = 0x800
	}
}
