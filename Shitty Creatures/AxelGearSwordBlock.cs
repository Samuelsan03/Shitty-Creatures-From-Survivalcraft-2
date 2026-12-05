using Engine;
using Engine.Graphics;

namespace Game
{
	// Espada de Axel Gear SIN modelo nuevo: mismo MacheteBlock de SC2, mismo Models/Machete.
	// Base(47, 63) = mismos slots que IronMacheteBlock. Solo cambia el tinte a morado claro
	// de filo de fuego para simular su espada. El fuego en si lo hace el behavior
	// con BurnDuration en el diccionario (FireSlash), no el bloque.
	public class AxelGearSwordBlock : MacheteBlock
	{
		public AxelGearSwordBlock() : base(47, 63)
		{
		}

		// Index original. Si en tu mod ya usas 701, cambialo por uno libre.
		public static int Index = 701;

		// Tinte de la espada: morado claro de filo de fuego de Axel Gear.
		public static readonly Color SwordColor = new Color(190, 90, 255, 255);

		public override void DrawBlock(PrimitivesRenderer3D primitivesRenderer, int value, Color color, float size, ref Matrix matrix, DrawBlockEnvironmentData environmentData)
		{
			Texture2D defaultTexture = GetDefaultTexture(value);
			// Mismo truco que Sparkster: el mesh es White, el tinte multiplica la textura y queda morada.
			if (defaultTexture == null)
			{
				BlocksManager.DrawMeshBlock(primitivesRenderer, m_standaloneBlockMesh, SwordColor, 2f * size, ref matrix, environmentData);
				return;
			}
			BlocksManager.DrawMeshBlock(primitivesRenderer, m_standaloneBlockMesh, defaultTexture, SwordColor, 2f * size, ref matrix, environmentData);
		}
	}
}
