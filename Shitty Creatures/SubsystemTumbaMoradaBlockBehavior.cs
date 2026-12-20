using System;
using Engine;

namespace Game
{
	public class SubsystemTumbaMoradaBlockBehavior : SubsystemBlockBehavior
	{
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
