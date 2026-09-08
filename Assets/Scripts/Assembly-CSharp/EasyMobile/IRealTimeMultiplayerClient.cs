using System.Collections.Generic;

namespace EasyMobile
{
	public interface IRealTimeMultiplayerClient
	{
		void CreateQuickMatch(MatchRequest request, IRealTimeMultiplayerListener listener);

		void CreateWithMatchmakerUI(MatchRequest request, IRealTimeMultiplayerListener listener);

		void ShowInvitationsUI(IRealTimeMultiplayerListener listener);

		void AcceptInvitation(Invitation invitation, bool showWaitingRoomUI, IRealTimeMultiplayerListener listener);

		void SendMessageToAll(bool reliable, byte[] data);

		void SendMessageToAll(bool reliable, byte[] data, int offset, int length);

		void SendMessage(bool reliable, string participantId, byte[] data);

		void SendMessage(bool reliable, string participantId, byte[] data, int offset, int length);

		List<Participant> GetConnectedParticipants();

		Participant GetSelf();

		Participant GetParticipant(string participantId);

		void LeaveRoom();

		bool IsRoomConnected();

		void DeclineInvitation(Invitation invitation);
	}
}
