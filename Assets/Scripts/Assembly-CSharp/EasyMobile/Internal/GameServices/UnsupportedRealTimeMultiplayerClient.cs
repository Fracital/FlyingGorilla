using System.Collections.Generic;

namespace EasyMobile.Internal.GameServices
{
	internal class UnsupportedRealTimeMultiplayerClient : IRealTimeMultiplayerClient
	{
		protected virtual string mUnavailableMessage => null;

		public void AcceptInvitation(Invitation invitation, bool showWaitingRoomUI, IRealTimeMultiplayerListener listener)
		{
		}

		public void CreateQuickMatch(MatchRequest request, IRealTimeMultiplayerListener listener)
		{
		}

		public void CreateWithMatchmakerUI(MatchRequest request, IRealTimeMultiplayerListener listener)
		{
		}

		public List<Participant> GetConnectedParticipants()
		{
			return null;
		}

		public void DeclineInvitation(Invitation invitation)
		{
		}

		public Participant GetParticipant(string participantId)
		{
			return null;
		}

		public Participant GetSelf()
		{
			return null;
		}

		public bool IsRoomConnected()
		{
			return false;
		}

		public void LeaveRoom()
		{
		}

		public void SendMessage(bool reliable, string participantId, byte[] data)
		{
		}

		public void SendMessage(bool reliable, string participantId, byte[] data, int offset, int length)
		{
		}

		public void SendMessageToAll(bool reliable, byte[] data)
		{
		}

		public void SendMessageToAll(bool reliable, byte[] data, int offset, int length)
		{
		}

		public void ShowInvitationsUI(IRealTimeMultiplayerListener listener)
		{
		}
	}
}
