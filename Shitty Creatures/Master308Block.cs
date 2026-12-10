using Engine;
using Engine.Graphics;

namespace Game
{
	public class Master308Block : Block
	{
		public const int Index = 575;

		private BlockMesh m_standaloneBlockMesh = new BlockMesh();
		public Texture2D texture = ContentManager.Get<Texture2D>("Textures/Armas De Mierda/GUN");

		public override void Initialize()
		{
			// DAE: 2 meshes, Musket + Hammer. Antes solo agregabas Musket y se perdía el martillo.
			Model model = ContentManager.Get<Model>("Models/Armas De Porqueria/Master 308");
			Matrix musketTransform = BlockMesh.GetBoneAbsoluteTransform(model.FindMesh("Musket", true).ParentBone);
			Matrix hammerTransform = BlockMesh.GetBoneAbsoluteTransform(model.FindMesh("Hammer", true).ParentBone);
			m_standaloneBlockMesh.AppendModelMeshPart(model.FindMesh("Musket", true).MeshParts[0],
				musketTransform * Matrix.CreateTranslation(0f, -0.1f, 0f),
				false, false, true, false, Color.White);
			m_standaloneBlockMesh.AppendModelMeshPart(model.FindMesh("Hammer", true).MeshParts[0],
				hammerTransform * Matrix.CreateTranslation(0f, -0.1f, 0f),
				false, false, true, false, Color.White);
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

		public enum Master308State
		{
			Empty,
			Loaded
		}

		public static Master308State GetMaster308State(int data)
		{
			if (GetBulletNum(data) > 0)
			{
				return Master308State.Loaded;
			}
			return (Master308State)(data & 3);
		}

		public static int SetMaster308State(int data, Master308State state)
		{
			return (data & -4) | ((int)state & 3);
		}

		public static int GetBulletNum(int data)
		{
			return (data >> 4) & 63;
		}

		public static int SetBulletNum(int data, int bulletNum)
		{
			bulletNum = MathUtils.Clamp(bulletNum, 0, 10);
			return (data & ~1008) | ((bulletNum & 63) << 4);
		}
	}
}
