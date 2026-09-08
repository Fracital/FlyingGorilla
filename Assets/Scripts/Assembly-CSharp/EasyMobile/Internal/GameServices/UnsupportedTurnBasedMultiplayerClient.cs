using System;

namespace EasyMobile.Internal.GameServices
{
	internal class UnsupportedTurnBasedMultiplayerClient : ITurnBasedMultiplayerClient
	{
		protected virtual string mUnavailableMessage => null;

		public void AcceptInvitation(Invitation invitation, Action<bool, TurnBasedMatch> callback)
		{
		}

		public void CreateQuickMatch(MatchRequest request, Action<bool, TurnBasedMatch> callback)
		{
		}

		public void CreateWithMatchmakerUI(MatchRequest request, Action cancelCallback, Action<string> errorCallback)
		{
		}

		public void DeclineInvitation(Invitation invitation)
		{
		}

		public void GetAllMatches(Action<TurnBasedMatch[]> callback)
		{
		}

		public void ShowMatchesUI()
		{
		}

		public void RegisterMatchDelegate(MatchDelegate del)
		{
		}

		public void TakeTurn(TurnBasedMatch match, byte[] data, string nextParticipantId, Action<bool> callback)
		{
		}

		public void TakeTurn(TurnBasedMatch match, byte[] data, Participant nextParticipant, Action<bool> callback)
		{
		}

		public int GetMaxMatchDataSize()
		{
			return 0;
		}

		public void Finish(TurnBasedMatch match, byte[] data, MatchOutcome outcome, Action<bool> callback)
		{
		}

		public void AcknowledgeFinished(TurnBasedMatch match, Action<bool> callback)
		{
		}

		public void LeaveMatch(TurnBasedMatch match, Action<bool> callback)
		{
		}

		public void LeaveMatchInTurn(TurnBasedMatch match, string pendingParticipantId, Action<bool> callback)
		{
		}

		public void LeaveMatchInTurn(TurnBasedMatch match, Participant pendingParticipant, Action<bool> callback)
		{
		}

		public void Rematch(TurnBasedMatch match, Action<bool, TurnBasedMatch> callback)
		{
		}
	}
}
