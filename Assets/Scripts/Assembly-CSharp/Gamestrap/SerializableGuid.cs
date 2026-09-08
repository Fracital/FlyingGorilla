using System;

namespace Gamestrap
{
	[Serializable]
	public struct SerializableGuid : IComparable, IComparable<SerializableGuid>, IEquatable<SerializableGuid>
	{
		public string Value;

		private SerializableGuid(string value)
		{
			Value = null;
		}

		public static implicit operator SerializableGuid(Guid guid)
		{
			return default;
		}

		public static implicit operator Guid(SerializableGuid serializableGuid)
		{
			return default;
		}

		public int CompareTo(object value)
		{
			return 0;
		}

		public int CompareTo(SerializableGuid other)
		{
			return 0;
		}

		public bool Equals(SerializableGuid other)
		{
			return false;
		}

		public override bool Equals(object obj)
		{
			return false;
		}

		public override int GetHashCode()
		{
			return 0;
		}

		public override string ToString()
		{
			return null;
		}
	}
}
