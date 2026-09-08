using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class IAPProduct
	{
		[Serializable]
		public class StoreSpecificId
		{
			public IAPStore store;

			public string id;

			internal StoreSpecificId()
			{
			}

			public StoreSpecificId(IAPStore store, string id)
			{
			}
		}

		[SerializeField]
		private string _name;

		[SerializeField]
		private IAPProductType _type;

		[SerializeField]
		private string _id;

		[SerializeField]
		private string _price;

		[SerializeField]
		private string _description;

		[SerializeField]
		private StoreSpecificId[] _storeSpecificIds;

		public string Name => null;

		public string Id => null;

		public IAPProductType Type => IAPProductType.Consumable;

		public string Price
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string Description
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public StoreSpecificId[] StoreSpecificIds => null;

		internal IAPProduct()
		{
		}

		public IAPProduct(string id, string name, IAPProductType type, string price, string description = null)
		{
		}

		public IAPProduct(string id, StoreSpecificId[] storeSpecificIds, string name, IAPProductType type, string price, string description = null)
		{
		}
	}
}
