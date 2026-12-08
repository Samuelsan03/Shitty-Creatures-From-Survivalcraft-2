using Engine;
using Engine.Graphics;

namespace Game
{
	public class G3Bullet : ShittyTexturesFlat
	{
		public const int Index = 640; // Índice único para la bala. Debe coincidir con el CSV.

		public G3Bullet() : base("Textures/Armas De Mierda/G3Bullet")
		{
			this.BlockIndex = Index;
		}
	}
}
