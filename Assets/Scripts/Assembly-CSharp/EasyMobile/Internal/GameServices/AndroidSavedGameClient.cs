using System;

namespace EasyMobile.Internal.GameServices
{
	internal class AndroidSavedGameClient : ISavedGameClient
	{
		private const string SDK_MISSING_MESSAGE = "SDK missing. Please import Google Play Games plugin for Unity.";

		public void OpenWithAutomaticConflictResolution(string name, Action<SavedGame, string> callback)
		{
		}

		public void OpenWithManualConflictResolution(string name, bool prefetchDataOnConflict, SavedGameConflictResolver resolverFunction, Action<SavedGame, string> completedCallback)
		{
		}

		public void ReadSavedGameData(SavedGame savedGame, Action<SavedGame, byte[], string> callback)
		{
		}

		public void WriteSavedGameData(SavedGame savedGame, byte[] data, Action<SavedGame, string> callback)
		{
		}

		public void WriteSavedGameData(SavedGame savedGame, byte[] data, SavedGameInfoUpdate infoUpdate, Action<SavedGame, string> callback)
		{
		}

		public void FetchAllSavedGames(Action<SavedGame[], string> callback)
		{
		}

		public void DeleteSavedGame(SavedGame savedGame)
		{
		}

		public void ShowSelectSavedGameUI(string uiTitle, uint maxDisplayedSavedGames, bool showCreateSaveUI, bool showDeleteSaveUI, Action<SavedGame, string> callback)
		{
		}
	}
}
