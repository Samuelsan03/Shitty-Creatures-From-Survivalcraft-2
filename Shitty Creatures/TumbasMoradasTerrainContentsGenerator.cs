using System;

namespace Game
{
	// Generacion propia version tumbas: sin oceano, sin rios, sin
	// plantas ni arboles, superficie de marmol y arcilla morados,
	// lapidas y pilares.
	public class TumbasMoradasTerrainContentsGenerator : TerrainContentsGenerator24
	{
		public TumbasMoradasTerrainContentsGenerator(SubsystemTerrain subsystemTerrain)
			: base(subsystemTerrain)
		{
			// Sin agua ni lava bajo tierra y sin cuevas ni bolsas:
			// eso es del mundo normal, no de las tumbas.
			this.TGWater = false;
			this.TGExtras = false;
			this.TGCavesAndPockets = false;
			this.TGRiversStrength = 0f;
			// Sin propagacion de fluidos y de los pasos de superficie
			// solo quedan bedrock/aire y el bioma de tumbas. Fuera
			// plantas, arboles, cactus, tumbas y cairns normales.
			this.ChunkGenerationStep3.RemoveAll(step => step.GenerateOrder == 500);
			this.ChunkGenerationStep4.RemoveAll(step => step.GenerateOrder != 1400 && step.GenerateOrder != 1500);
			this.ChunkGenerationStep4.Add(new ChunkGenerationStep(1600, new Action<TerrainChunk>(GenerationShittyCreaturesLoader.GenerateTumbasMoradasBiome)));
			this.ChunkGenerationStep4.Sort((ChunkGenerationStep a, ChunkGenerationStep b) => a.GenerateOrder.CompareTo(b.GenerateOrder));
		}

		// GenerateTerrain rellena con agua todo hueco bajo OceanLevel
		// y TGWater no se lee en ese generador. Nivel 0: sin agua.
		public override int OceanLevel
		{
			get
			{
				return 0;
			}
		}

		public override float CalculateHeight(float x, float z)
		{
			return Math.Max(68f, base.CalculateHeight(x, z) + GenerationShittyCreaturesLoader.GetTumbasMoradasHeightOffset(x, z));
		}

		public override int CalculateTemperature(float x, float z)
		{
			return 10;
		}

		public override int CalculateHumidity(float x, float z)
		{
			return 6;
		}
	}
}
