using System.Collections.Generic;
using System.Runtime.Serialization;

namespace EasyMobile.Internal
{
	public class SerializableDictionary<T, U> : SerializableDictionaryBase<T, U, U>
	{
		public SerializableDictionary()
			: base((IDictionary<T, U>)null)
		{
		}

		public SerializableDictionary(IDictionary<T, U> dict)
			: base((IDictionary<T, U>)null)
		{
		}

		protected SerializableDictionary(SerializationInfo info, StreamingContext context)
			: base((IDictionary<T, U>)null)
		{
		}

		protected override U GetValue(U[] storage, int i)
		{
			return default;
		}

		protected override void SetValue(U[] storage, int i, U value)
		{
		}
	}
	public static class SerializableDictionary
	{
		public class Storage<T>
		{
			public T data;
		}
	}
	public class SerializableDictionary<T, U, V> : SerializableDictionaryBase<T, U, V> where V : SerializableDictionary.Storage<U>, new()
	{
		public SerializableDictionary()
			: base((IDictionary<T, U>)null)
		{
		}

		public SerializableDictionary(IDictionary<T, U> dict)
			: base((IDictionary<T, U>)null)
		{
		}

		protected SerializableDictionary(SerializationInfo info, StreamingContext context)
			: base((IDictionary<T, U>)null)
		{
		}

		protected override U GetValue(V[] storage, int i)
		{
			return default;
		}

		protected override void SetValue(V[] storage, int i, U value)
		{
		}
	}
}
