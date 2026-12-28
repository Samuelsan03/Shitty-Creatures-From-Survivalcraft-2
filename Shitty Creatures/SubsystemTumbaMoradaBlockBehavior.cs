using System;
using Engine;

namespace Game
{
	public class SubsystemTumbaMoradaBlockBehavior : SubsystemBlockBehavior
	{
		public Random m_random = new Random();

		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					TumbaMoradaBlock.Index
				};
			}
		}

		public override void OnBlockRemoved(int oldValue, int newValue, int x, int y, int z)
		{
			if (Terrain.ExtractContents(oldValue) == TumbaMoradaBlock.Index && Terrain.ExtractContents(newValue) != TumbaMoradaBlock.Index)
			{
				ExplodeTomb(x, y, z);
				// Solo la tumba central de estructura, marcada con el
				// bit 16, y solo dentro del mundo de las tumbas.
				bool guardianTomb = (Terrain.ExtractData(oldValue) & 16) != 0;
				SubsystemGameInfo gameInfo = Project.FindSubsystem<SubsystemGameInfo>(true);
				if (guardianTomb && gameInfo != null && gameInfo.DirectoryName.EndsWith(SubsystemTumbasMoradasPortalBehavior.TumbasMoradasFolderName))
				{
					int zone = GenerationShittyCreaturesLoader.GetTumbasMoradasZone(x, z);
					DropGuardianLoot(zone, x, y, z);
					SpawnGuardian(zone, x, y, z);
				}
			}
		}

		// Loot segun la zona: marmol entrada, arcilla cementerio,
		// basalto zona dura con diamante seguro.
		public void DropGuardianLoot(int zone, int x, int y, int z)
		{
			Vector3 center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
			if (zone == 1)
			{
				DropItem(BlocksManager.GetBlockIndex<MalachiteChunkBlock>(false, false), m_random.Int(2, 4), center);
				DropItem(BlocksManager.GetBlockIndex<IronIngotBlock>(false, false), m_random.Int(1, 3), center);
				if (m_random.Float(0f, 1f) < 0.35f)
				{
					DropItem(BlocksManager.GetBlockIndex<DiamondChunkBlock>(false, false), 1, center);
				}
			}
			else if (zone == 2)
			{
				DropItem(BlocksManager.GetBlockIndex<GermaniumChunkBlock>(false, false), m_random.Int(1, 2), center);
				DropItem(BlocksManager.GetBlockIndex<IronIngotBlock>(false, false), m_random.Int(2, 4), center);
				DropItem(BlocksManager.GetBlockIndex<DiamondChunkBlock>(false, false), 1, center);
				if (m_random.Float(0f, 1f) < 0.3f)
				{
					DropItem(BlocksManager.GetBlockIndex<DiamondChunkBlock>(false, false), 1, center);
				}
			}
			else
			{
				DropItem(BlocksManager.GetBlockIndex<IronIngotBlock>(false, false), m_random.Int(2, 4), center);
				DropItem(BlocksManager.GetBlockIndex<CopperIngotBlock>(false, false), m_random.Int(2, 3), center);
				if (m_random.Float(0f, 1f) < 0.25f)
				{
					DropItem(BlocksManager.GetBlockIndex<DiamondChunkBlock>(false, false), 1, center);
				}
			}
		}

		public void DropItem(int blockIndex, int count, Vector3 center)
		{
			if (blockIndex < 0 || count <= 0)
			{
				return;
			}
			SubsystemPickables subsystemPickables = Project.FindSubsystem<SubsystemPickables>(true);
			if (subsystemPickables == null)
			{
				return;
			}
			Vector3 velocity = new Vector3(m_random.Float(-1f, 1f), 3f, m_random.Float(-1f, 1f));
			subsystemPickables.AddPickable(Terrain.MakeBlockValue(blockIndex), count, center, new Vector3?(velocity), null, null);
		}

		// El guardian de la zona aparece del lado de la entrada.
		public void SpawnGuardian(int zone, int x, int y, int z)
		{
			string templateName = zone == 1 ? "LaMuerteX"
				: zone == 2 ? "ElSenorDeLasTumbasMoradas"
				: "LiderCalavericoSupremo";
			SubsystemShittyCreaturesSpawn subsystemSpawn = Project.FindSubsystem<SubsystemShittyCreaturesSpawn>(true);
			if (subsystemSpawn != null)
			{
				subsystemSpawn.SpawnCreature(templateName, new Vector3(x + 0.5f, y + 0.5f, z + 1.5f), false);
			}
		}

		public void ExplodeTomb(int x, int y, int z)
		{
			Vector3 center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
			SubsystemParticles subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			if (subsystemParticles != null)
			{
				TumbasMoradasParticleSystem system = new TumbasMoradasParticleSystem(TumbasMoradasParticleSystem.Mode.Explosion);
				system.Position = center;
				system.Duration = 0.4f;
				subsystemParticles.AddParticleSystem(system, false);
			}
			SubsystemBodies subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);
			if (subsystemBodies == null)
			{
				return;
			}
			DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
			subsystemBodies.FindBodiesAroundPoint(new Vector2(center.X, center.Z), 3.5f, bodies);
			for (int i = 0; i < bodies.Count; i++)
			{
				ComponentBody body = bodies.Array[i];
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature == null || creature.ComponentHealth.Health <= 0f)
				{
					continue;
				}
				ComponentHerdBehavior herd = creature.Entity.FindComponent<ComponentHerdBehavior>();
				if (herd != null && herd.HerdName == "TumbasMoradas")
				{
					continue;
				}
				float distance = Vector3.Distance(body.Position, center);
				if (distance > 4f)
				{
					continue;
				}
				float factor = MathUtils.Saturate(1f - distance / 4f);
				creature.ComponentHealth.Injure(0.06f * factor, null, false, LanguageControl.Get("TumbasMoradasDeaths", 11));
				Vector3 direction = body.Position - center;
				direction.Y = 0f;
				if (direction.LengthSquared() > 0.01f)
				{
					direction = Vector3.Normalize(direction);
					body.ApplyImpulse(direction * (2f + 5f * factor) + Vector3.UnitY * (1f + 2f * factor));
				}
			}
		}

		public override void OnNeighborBlockChanged(int x, int y, int z, int neighborX, int neighborY, int neighborZ)
		{
			int cellValue = SubsystemTerrain.Terrain.GetCellValue(x, y - 1, z);
			if (BlocksManager.Blocks[Terrain.ExtractContents(cellValue)].IsNonAttachable(cellValue))
			{
				SubsystemTerrain.DestroyCell(0, x, y, z, 0, false, false, null);
			}
		}
	}
}
