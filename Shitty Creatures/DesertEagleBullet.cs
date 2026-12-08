using Engine;
using Engine.Graphics;

namespace Game
{
	public class DesertEagleBullet : ShittyTexturesFlat
	{
		public const int Index = 642; // Índice único para la bala. Debe coincidir con el CSV.

		public DesertEagleBullet() : base("Textures/Armas De Mierda/desertt")
		{
			this.BlockIndex = Index;
		}
	}
}
