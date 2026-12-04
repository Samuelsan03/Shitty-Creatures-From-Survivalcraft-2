using Engine;
using Engine.Graphics;

namespace Game
{
	public class BananaLeavesBlock : ShittySeasonalLeavesBlock
	{
		public BananaLeavesBlock() : base(
			summer: new Color(110, 180, 50),
			autumn1: new Color(240, 220, 60),
			autumn2: new Color(185, 160, 35),
			spring: new Color(180, 255, 110),
			winter: new Color(150, 175, 85)
		)
		{
		}

		public static int Index = 515;

		// Banana es tropical: no se pela en invierno y no tira hojas caidas.
		public override bool IsEvergreen => true;
		public override bool DropsFallenLeavesInWinter => false;

		public override int GetFaceTextureSlot(int face, int value)
		{
			return 12;
		}
	}
}
