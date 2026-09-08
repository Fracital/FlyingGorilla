using System;
using System.Collections.Generic;
using UnityEngine;

namespace EasyMobile.Internal
{
	[Serializable]
	public class SerializableKeyValuePair<K, V>
	{
		[SerializeField]
		private K key;

		[SerializeField]
		private V value;

		public K Key
		{
			get
			{
				return default;
			}
			set
			{
			}
		}

		public V Value
		{
			get
			{
				return default;
			}
			set
			{
			}
		}

		public SerializableKeyValuePair(K key, V value)
		{
		}

		public SerializableKeyValuePair(KeyValuePair<K, V> pair)
		{
		}

		public KeyValuePair<K, V> ToKeyValuePair()
		{
			return default;
		}

		public static SerializableKeyValuePair<K, V> FromKeyValuePair(KeyValuePair<K, V> pair)
		{
			return null;
		}
	}
}
