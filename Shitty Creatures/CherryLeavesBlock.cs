
using Engine;
using Engine.Graphics;

namespace Game
{
	public class CherryLeavesBlock : ShittySeasonalLeavesBlock
	{
		public CherryLeavesBlock() : base(
	summer: new Color(255, 255, 255),  // White = textura tal cual, verde original
	autumn1: new Color(255, 170, 70),  // naranja claro, brillante
	autumn2: new Color(255, 115, 95),  // rojo rosado claro
	spring: new Color(251, 136, 249),  // rosa muy claro, casi blanco
	winter: new Color(205, 212, 228)   // gris azulado claro
)
		{
		}

		public static int Index = 532;

		public override int GetFaceTextureSlot(int face, int value)
		{
			return 11;
		}
	}
}
