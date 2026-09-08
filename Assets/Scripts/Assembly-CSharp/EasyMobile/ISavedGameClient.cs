using System;

namespace EasyMobile
{
	public interface ISavedGameClient
	{
		void OpenWithAutomaticConflictResolution(string name, Action<SavedGame, string> callback);

		void OpenWithManualConflictResolution(string name, bool prefetchDataOnConflict, SavedGameConflictResolver resolverFunction, Action<SavedGame, string> completedCallback);

		void ReadSavedGameData(SavedGame savedGame, Action<SavedGame, byte[], string> callback);

		void WriteSavedGameData(SavedGame savedGame, byte[] data, Action<SavedGame, string> callback);

		void WriteSavedGameData(SavedGame savedGame, byte[] data, SavedGameInfoUpdate infoUpdate, Action<SavedGame, string> callback);

		void FetchAllSavedGames(Action<SavedGame[], string> callback);

		void DeleteSavedGame(SavedGame savedGame);

		void ShowSelectSavedGameUI(string uiTitle, uint maxDisplayedSavedGames, bool showCreateSaveUI, bool showDeleteSaveUI, Action<SavedGame, string> callback);
	}
}
