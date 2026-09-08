using UnityEngine;

namespace Gamestrap
{
	public abstract class ComponentModifier<T> : Modifier where T : Component
	{
		public T Component { get; set; }

		public override void Apply(GameObject target)
		{
		}

		public abstract void Apply(T component);
	}
}
