using System;

namespace EasyMobile.Internal.GameServices
{
	internal class UnsupportedSavedGameClient : ISavedGameClient
	{
		private const string DEFAULT_UNAVAILABLE_MESSAGE = "Saved Game feature is not available on this platform.";

		private string mMessage;

		internal UnsupportedSavedGameClient()
		{
		}

		internal UnsupportedSavedGameClient(string msg)
		{
		}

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
