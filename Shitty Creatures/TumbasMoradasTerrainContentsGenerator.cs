using System;
using System.Runtime.CompilerServices;

namespace Game
{
	// Generacion propia version tumbas: sin oceano, sin plantas ni arboles,
	// superficie de marmol y arcilla morados, lapidas y pilares.
	public class TumbasMoradasTerrainContentsGenerator : ShittyTerrainContentsGenerator24
	{
		public TumbasMoradasTerrainContentsGenerator(SubsystemTerrain subsystemTerrain)
			: base(subsystemTerrain)
		{
			// Sin agua ni lava bajo tierra y sin cuevas ni bolsas:
			// eso es del mundo normal, no de las tumbas.
			this.TGWater = false;
			this.TGCavesAndPockets = false;
			this.ChunkGenerationStep4.RemoveAll(step => step.GenerateOrder <= 1000 || step.GenerateOrder == 1300);
			this.ChunkGenerationStep4.Add(new ChunkGenerationStep(1600, new Action<TerrainChunk>(GenerationShittyCreaturesLoader.GenerateTumbasMoradasBiome)));
			this.ChunkGenerationStep4.Sort((ChunkGenerationStep a, ChunkGenerationStep b) => a.GenerateOrder.CompareTo(b.GenerateOrder));
		}

		public override float CalculateHeight(float x, float z)
		{
			return Math.Max(68f, base.CalculateHeight(x, z) + GenerationShittyCreaturesLoader.GetTumbasMoradasHeightOffset(x, z));
		}

		public override int CalculateTemperature(float x, float z)
		{
			return 3;
		}

		public override int CalculateHumidity(float x, float z)
		{
			return 11;
		}
	}
}
