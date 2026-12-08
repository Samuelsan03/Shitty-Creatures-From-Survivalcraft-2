
using System;

namespace Game
{
	public static class ChaseMusicConfig
	{
		public static bool GhostMusicEnabled { get; set; } = true;
		public static bool TankMusicEnabled { get; set; } = true;

		public static event Action OnStopRequested;

		public static void RequestStop()
		{
			try
			{
				OnStopRequested?.Invoke();
			}
			catch (Exception ex)
			{
				Console.WriteLine("Error al detener música: " + ex.Message);
			}
		}

		public static bool IsChaseMusicEnabled(bool isTank)
		{
			return isTank ? TankMusicEnabled : GhostMusicEnabled;
		}
	}
}
