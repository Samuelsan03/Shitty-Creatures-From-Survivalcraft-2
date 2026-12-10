using Engine;
using Engine.Graphics;

namespace Game
{
	public class AUGBullet : ShittyTexturesFlat
	{
		public const int Index = 634; // Índice único para la bala. Debe coincidir con el CSV.

		public AUGBullet() : base("Textures/Armas De Mierda/AUG amunition")
		{
			this.BlockIndex = Index;
		}
	}
}
