using System;

namespace EasyMobile
{
	public struct SavedGameInfoUpdate
	{
		public struct Builder
		{
			internal bool _descriptionUpdated;

			internal string _newDescription;

			internal bool _coverImageUpdated;

			internal byte[] _newPngCoverImage;

			internal bool _playedTimeUpdated;

			internal TimeSpan _newPlayedTime;

			public Builder WithUpdatedDescription(string description)
			{
				return default;
			}

			public Builder WithUpdatedPngCoverImage(byte[] newPngCoverImage)
			{
				return default;
			}

			public Builder WithUpdatedPlayedTime(TimeSpan newPlayedTime)
			{
				return default;
			}

			public SavedGameInfoUpdate Build()
			{
				return default;
			}
		}

		private readonly bool _descriptionUpdated;

		private readonly string _newDescription;

		private readonly bool _coverImageUpdated;

		private readonly byte[] _newPngCoverImage;

		private readonly bool _playedTimeUpdated;

		private readonly TimeSpan _newPlayedTime;

		public bool IsDescriptionUpdated => false;

		public string UpdatedDescription => null;

		public bool IsCoverImageUpdated => false;

		public byte[] UpdatedPngCoverImage => null;

		public bool IsPlayedTimeUpdated => false;

		public TimeSpan UpdatedPlayedTime => default;

		private SavedGameInfoUpdate(Builder builder)
		{
			_descriptionUpdated = false;
			_newDescription = null;
			_coverImageUpdated = false;
			_newPngCoverImage = null;
			_playedTimeUpdated = false;
			_newPlayedTime = default;
		}
	}
}
