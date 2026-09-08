using System;
using System.Collections.Generic;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class Contact
	{
		[SerializeField]
		[HideInInspector]
		private string id;

		[SerializeField]
		private string firstName;

		[SerializeField]
		private string middleName;

		[SerializeField]
		private string lastName;

		[SerializeField]
		private string company;

		[SerializeField]
		private DateTime birthday;

		[SerializeField]
		private StringStringKeyValuePair[] phoneNumbers;

		[SerializeField]
		private StringStringKeyValuePair[] emails;

		[SerializeField]
		private Texture2D photo;

		internal Func<Texture2D> loadPhotoFunc;

		public string Id
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string FirstName
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string MiddleName
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string LastName
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string Company
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public DateTime? Birthday
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public KeyValuePair<string, string>[] PhoneNumbers
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public KeyValuePair<string, string>[] Emails
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public Texture2D Photo
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public bool IsPhotoLoaded { get; private set; }

		public bool IsLoadingPhoto { get; private set; }

		public void LoadPhoto()
		{
		}

		public override string ToString()
		{
			return null;
		}

		private string DictionaryToString(KeyValuePair<string, string>[] dict)
		{
			return null;
		}
	}
}
