using System;
using System.Collections.Generic;
using System.Globalization;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class TumbaMoradaBlock : Block
	{
		public override void Initialize()
		{
			Model model = ContentManager.Get<Model>("Models/Graves");
			for (int i = 0; i < 16; i++)
			{
				int variant = GetVariant(i);
				float radians = GetRotation(i) == 0 ? 0f : 1.5707964f;
				string name = "Grave" + (variant % 4 + 1).ToString(CultureInfo.InvariantCulture);
				Matrix boneAbsoluteTransform = BlockMesh.GetBoneAbsoluteTransform(model.FindMesh(name, true).ParentBone);
				m_blockMeshes[i] = new BlockMesh();
				m_blockMeshes[i].AppendModelMeshPart(model.FindMesh(name, true).MeshParts[0], boneAbsoluteTransform * Matrix.CreateRotationY(radians) * Matrix.CreateTranslation(0.5f, 0f, 0.5f), false, false, false, false, Color.White);
				m_standaloneBlockMeshes[i] = new BlockMesh();
				m_standaloneBlockMeshes[i].AppendModelMeshPart(model.FindMesh(name, true).MeshParts[0], boneAbsoluteTransform * Matrix.CreateTranslation(0f, -0.5f, 0f), false, false, false, false, Color.White);
				Matrix plinthTransform = BlockMesh.GetBoneAbsoluteTransform(model.FindMesh("Plinth", true).ParentBone);
				m_blockMeshes[i].AppendModelMeshPart(model.FindMesh("Plinth", true).MeshParts[0], plinthTransform * Matrix.CreateRotationY(radians) * Matrix.CreateTranslation(0.5f, 0f, 0.5f), false, false, false, false, Color.White);
				m_standaloneBlockMeshes[i].AppendModelMeshPart(model.FindMesh("Plinth", true).MeshParts[0], plinthTransform * Matrix.CreateTranslation(0f, -0.5f, 0f), false, false, false, false, Color.White);
				m_collisionBoxes[i] = new BoundingBox[]
				{
					m_blockMeshes[i].CalculateBoundingBox()
				};
			}
			base.Initialize();
		}

		public override void GenerateTerrainVertices(BlockGeometryGenerator generator, TerrainGeometry geometry, int value, int x, int y, int z)
		{
			Texture2D defaultTexture = GetDefaultTexture(value);
			TerrainGeometrySubset subset = defaultTexture == null ? geometry.SubsetOpaque : geometry.GetGeometry(defaultTexture).SubsetOpaque;
			int data = Terrain.ExtractData(value);
			if (data < m_blockMeshes.Length)
			{
				int hash = (int)(MathUtils.Hash((uint)(x + 172 * y + 18271 * z)) & 65535U);
				float radians = 0.35f * ((float)(hash % 16) / 7.5f - 1f);
				float radians2 = 0.18f * ((float)((hash >> 4) % 16) / 7.5f - 1f);
				Matrix matrix = GetRotation(data) != 0
					? Matrix.CreateTranslation(-0.5f, 0f, -0.5f) * Matrix.CreateRotationZ(radians) * Matrix.CreateRotationY(radians2) * Matrix.CreateTranslation(0.5f, 0f, 0.5f)
					: Matrix.CreateTranslation(-0.5f, 0f, -0.5f) * Matrix.CreateRotationX(radians) * Matrix.CreateRotationY(radians2) * Matrix.CreateTranslation(0.5f, 0f, 0.5f);
				float f = MathUtils.Sqr((float)((hash >> 8) % 16) / 15f);
				Color color = Color.Lerp(new Color(120, 70, 200), new Color(195, 125, 255), f);
				generator.GenerateMeshVertices(this, x, y, z, m_blockMeshes[data], color, new Matrix?(matrix), subset);
			}
		}

		public override BlockDrawDemand GetDrawDemand(int value, SubsystemTerrain subsystemTerrain)
		{
			int data = Terrain.ExtractData(value);
			if (data >= m_standaloneBlockMeshes.Length)
			{
				return null;
			}
			return BlockDrawDemand.FromBlockMesh(TexturedBatchKey.MeshAlphaTest, m_standaloneBlockMeshes[data]);
		}

		public override void DrawBlock(PrimitivesRenderer3D primitivesRenderer, int value, Color color, float size, ref Matrix matrix, DrawBlockEnvironmentData environmentData)
		{
			int data = Terrain.ExtractData(value);
			if (data < m_blockMeshes.Length)
			{
				Color tinted = color * new Color(180, 120, 255, 255);
				Texture2D defaultTexture = GetDefaultTexture(value);
				if (defaultTexture == null)
				{
					BlocksManager.DrawMeshBlock(primitivesRenderer, m_standaloneBlockMeshes[data], tinted, size, ref matrix, environmentData);
					return;
				}
				BlocksManager.DrawMeshBlock(primitivesRenderer, m_standaloneBlockMeshes[data], defaultTexture, tinted, size, ref matrix, environmentData);
			}
		}

		public override BoundingBox[] GetCustomCollisionBoxes(SubsystemTerrain terrain, int value)
		{
			int data = Terrain.ExtractData(value);
			if (data < m_collisionBoxes.Length)
			{
				return m_collisionBoxes[data];
			}
			return base.GetCustomCollisionBoxes(terrain, value);
		}

		public override BlockPlacementData GetPlacementValue(SubsystemTerrain subsystemTerrain, ComponentMiner componentMiner, int value, TerrainRaycastResult raycastResult)
		{
			int data = Terrain.ExtractData(value);
			Vector3 forward = Matrix.CreateFromQuaternion(componentMiner.ComponentCreature.ComponentCreatureModel.EyeRotation).Forward;
			float num = MathF.Abs(Vector3.Dot(forward, Vector3.UnitX));
			if (MathF.Abs(Vector3.Dot(forward, Vector3.UnitZ)) > num)
			{
				return new BlockPlacementData
				{
					Value = Terrain.MakeBlockValue(Index, 0, SetRotation(data, 0)),
					CellFace = raycastResult.CellFace
				};
			}
			return new BlockPlacementData
			{
				Value = Terrain.MakeBlockValue(Index, 0, SetRotation(data, 1)),
				CellFace = raycastResult.CellFace
			};
		}

		public override IEnumerable<int> GetCreativeValues()
		{
			for (int variant = 0; variant < 4; variant++)
			{
				yield return Terrain.MakeBlockValue(Index, 0, SetVariant(0, variant));
			}
		}

		public override void GetDropValues(SubsystemTerrain subsystemTerrain, int oldValue, int newValue, int toolLevel, List<BlockDropValue> dropValues, out bool showDebris)
		{
			showDebris = true;
		}

		public static int GetRotation(int data)
		{
			return (data & 8) >> 3;
		}

		public static int SetRotation(int data, int rotation)
		{
			return (data & -9) | (rotation << 3 & 8);
		}

		public static int GetVariant(int data)
		{
			return data & 7;
		}

		public static int SetVariant(int data, int variant)
		{
			return (data & -8) | (variant & 7);
		}

		public static int Index = 703;

		public BlockMesh[] m_standaloneBlockMeshes = new BlockMesh[16];

		public BlockMesh[] m_blockMeshes = new BlockMesh[16];

		public BoundingBox[][] m_collisionBoxes = new BoundingBox[16][];
	}
}
