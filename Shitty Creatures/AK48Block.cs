using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class AK48Block : Block
	{
		public const int Index = 503; // Elige un índice único, por ejemplo 393. Verifica que no esté en uso.

		private BlockMesh m_standaloneBlockMesh = new BlockMesh();

		// Textura para el modelo 3D del arma
		public Texture2D texture = ContentManager.Get<Texture2D>("Textures/Armas De Mierda/AKMODEL", null);

		public override void Initialize()
		{
			Model model = ContentManager.Get<Model>("Models/Armas De Porqueria/AK48", null);
			// El modelo DAE que enviaste tiene un mesh llamado "Musket". Es importante que el nombre del mesh en tu modelo AK48 sea "Musket" o deberás cambiarlo aquí.
			Matrix boneAbsoluteTransform = BlockMesh.GetBoneAbsoluteTransform(model.FindMesh("Musket", true).ParentBone);
			m_standaloneBlockMesh.AppendModelMeshPart(model.FindMesh("Musket", true).MeshParts[0], boneAbsoluteTransform * Matrix.CreateTranslation(0f, -0.1f, 0f), false, false, true, false, Color.White);
			base.Initialize();
		}

		public override void GenerateTerrainVertices(BlockGeometryGenerator generator, TerrainGeometry geometry, int value, int x, int y, int z)
		{
			generator.GenerateShadedMeshVertices(this, x, y, z, m_standaloneBlockMesh, Color.White, null, null, geometry.SubsetOpaque);
		}

		public override void DrawBlock(PrimitivesRenderer3D primitivesRenderer, int value, Color color, float size, ref Matrix matrix, DrawBlockEnvironmentData environmentData)
		{
			BlocksManager.DrawMeshBlock(primitivesRenderer, m_standaloneBlockMesh, texture, color, 2.4f * size, ref matrix, environmentData);
		}

		public enum AKState
		{
			Empty,
			Loaded
		}

		public static AKState GetAKState(int data)
		{
			// Compatibilidad con guardados viejos: antes solo se guardaba el nº de balas
			// y los bits 0-1 quedaban en 0 (Empty) aunque hubiera balas.
			if (GetBulletNum(data) > 0)
			{
				return AKState.Loaded;
			}
			return (AKState)(data & 3);
		}

		public static int SetAKState(int data, AKState state)
		{
			return (data & -4) | ((int)state & 3);
		}

		public static int GetBulletNum(int data)
		{
			return data >> 4 & 63;
		}

		public static int SetBulletNum(int data, int bulletNum)
		{
			// Antes era SetBulletNum(bulletNum) y borraba el resto de data.
			// Ahora es como el mosquete: SetBulletNum(data, bulletNum)
			return (data & -1009) | ((bulletNum & 63) << 4);
		}
	}
}
