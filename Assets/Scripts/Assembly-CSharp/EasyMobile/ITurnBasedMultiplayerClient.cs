using System;

namespace EasyMobile
{
	public interface ITurnBasedMultiplayerClient
	{
		void CreateQuickMatch(MatchRequest request, Action<bool, TurnBasedMatch> callback);

		void CreateWithMatchmakerUI(MatchRequest request, Action cancelCallback, Action<string> errorCallback);

		void GetAllMatches(Action<TurnBasedMatch[]> callback);

		void ShowMatchesUI();

		void AcceptInvitation(Invitation invitation, Action<bool, TurnBasedMatch> callback);

		void RegisterMatchDelegate(MatchDelegate del);

		void TakeTurn(TurnBasedMatch match, byte[] data, string nextParticipantId, Action<bool> callback);

		void TakeTurn(TurnBasedMatch match, byte[] data, Participant nextParticipant, Action<bool> callback);

		int GetMaxMatchDataSize();

		void Finish(TurnBasedMatch match, byte[] data, MatchOutcome outcome, Action<bool> callback);

		void AcknowledgeFinished(TurnBasedMatch match, Action<bool> callback);

		void LeaveMatch(TurnBasedMatch match, Action<bool> callback);

		void LeaveMatchInTurn(TurnBasedMatch match, string nextParticipantId, Action<bool> callback);

		void LeaveMatchInTurn(TurnBasedMatch match, Participant nextParticipant, Action<bool> callback);

		void Rematch(TurnBasedMatch match, Action<bool, TurnBasedMatch> callback);

		void DeclineInvitation(Invitation invitation);
	}
}
