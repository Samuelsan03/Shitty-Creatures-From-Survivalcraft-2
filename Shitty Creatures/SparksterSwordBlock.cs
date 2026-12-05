using Engine;
using Engine.Graphics;

namespace Game
{
	// Espada de Sparkster SIN modelo nuevo: es el mismo MacheteBlock de SC2.
	// MacheteBlock.Initialize() arma el mesh con Models/Machete (Handle + Head) en Color.White,
	// osea que el color final lo decide DrawBlock. Aqui forzamos el tinte azul energia
	// para simular su espada de energia. Base(47, 63) = mismos slots que IronMacheteBlock.
	public class SparksterSwordBlock : MacheteBlock
	{
		public SparksterSwordBlock() : base(47, 63)
		{
		}

		// Index original. Si en tu mod ya usas 700, cambialo por uno libre.
		public static int Index = 700;

		// Tinte de la espada: azul energia de Sparkster. El mismo que usa el diccionario en ComponentRocketKnightBehavior.
		public static readonly Color SwordColor = new Color(120, 200, 255, 255);

		public override void DrawBlock(PrimitivesRenderer3D primitivesRenderer, int value, Color color, float size, ref Matrix matrix, DrawBlockEnvironmentData environmentData)
		{
			Texture2D defaultTexture = GetDefaultTexture(value);
			// Ignoramos el color que viene (normalmente White) y ponemos el de la espada.
			// Como el mesh es White, el tinte multiplica la textura del machete y queda azul.
			if (defaultTexture == null)
			{
				BlocksManager.DrawMeshBlock(primitivesRenderer, m_standaloneBlockMesh, SwordColor, 2f * size, ref matrix, environmentData);
				return;
			}
			BlocksManager.DrawMeshBlock(primitivesRenderer, m_standaloneBlockMesh, defaultTexture, SwordColor, 2f * size, ref matrix, environmentData);
		}
	}
}
