using System.Collections.Generic;
using System.Runtime.Serialization;
using UnityEngine;

namespace EasyMobile.Internal
{
	public abstract class SerializableDictionaryBase<T, U, V> : Dictionary<T, U>, ISerializationCallbackReceiver
	{
		[SerializeField]
		protected T[] keys;

		[SerializeField]
		protected V[] values;

		public SerializableDictionaryBase(IDictionary<T, U> dict)
		{
		}

		public SerializableDictionaryBase()
		{
		}

		protected SerializableDictionaryBase(SerializationInfo info, StreamingContext context)
		{
		}

		protected abstract void SetValue(V[] storage, int i, U value);

		protected abstract U GetValue(V[] storage, int i);

		public void CopyFrom(IDictionary<T, U> dict)
		{
		}

		public void OnAfterDeserialize()
		{
		}

		public void OnBeforeSerialize()
		{
		}
	}
}
