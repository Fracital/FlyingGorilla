namespace EasyMobile
{
	public interface IRealTimeMultiplayerListener
	{
		void OnRoomSetupProgress(float percent);

		void OnRoomConnected(bool success);

		void OnLeftRoom();

		void OnParticipantLeft(Participant participant);

		void OnPeersConnected(string[] participantIds);

		void OnPeersDisconnected(string[] participantIds);

		void OnRealTimeMessageReceived(string senderId, byte[] data);

		bool ShouldReinviteDisconnectedPlayer(Participant participant);
	}
}
