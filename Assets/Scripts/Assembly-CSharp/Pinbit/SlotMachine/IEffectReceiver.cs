namespace Pinbit.SlotMachine
{
	public interface IEffectReceiver
	{
		void SpinStart();

		void WinNotice();

		void Reach();

		void SpinEnd();

		void Win();

		void BigWin();

		void Lose();
	}
}
