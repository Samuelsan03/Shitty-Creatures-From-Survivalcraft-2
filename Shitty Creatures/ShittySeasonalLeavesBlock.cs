using System;
using System.Collections.Generic;
using Engine;
using Engine.Graphics;

namespace Game
{
	/// <summary>
	/// Base propia para hojas frutales con estaciones.
	/// NO hereda de DeciduousLeavesBlock. Hereda de ShittyLeavesBlock
	/// (que ya maneja tu textura custom) y guarda su propia estacion
	/// en el data del bloque.
	///
	/// IMPORTANTE: los colores de aqui son MULTIPLICADORES de la textura,
	/// no el color final. Final = textura * color / 255.
	/// White (255,255,255) = textura tal cual.
	///
	/// Layout del data:
	/// bits 0-2 = progreso dentro de la estacion (0-7)
	/// bits 3-4 = estacion (0=Summer, 1=Autumn, 2=Winter, 3=Spring)
	/// bit 5 (32) = IsShaken, sacudida en otono, como la original
	/// </summary>
	public abstract class ShittySeasonalLeavesBlock : ShittyLeavesBlock
	{
		public static readonly float SummerStart = 0f;
		public static readonly float AutumnStart = 0.25f;
		public static readonly float WinterStart = 0.5f;
		public static readonly float SpringStart = 0.75f;

		public readonly Color SummerColor;
		public readonly Color AutumnColor1;
		public readonly Color AutumnColor2;
		public readonly Color SpringColor;
		public readonly Color WinterColor;
		public readonly float AutumnTransitionLightening;

		public virtual bool IsEvergreen => false;
		public virtual bool DropsFallenLeavesInWinter => true;

		protected ShittySeasonalLeavesBlock(Color summer, Color autumn1, Color autumn2, Color spring, Color winter, float autumnTransitionLightening = 1.25f)
		{
			SummerColor = summer;
			AutumnColor1 = autumn1;
			AutumnColor2 = autumn2;
			SpringColor = spring;
			WinterColor = winter;
			AutumnTransitionLightening = autumnTransitionLightening;
		}

		// ---------- Color en el mundo ----------

		public override Color GetLeavesBlockColor(int value, Terrain terrain, int x, int y, int z)
		{
			int data = Terrain.ExtractData(value);
			Season season = GetSeason(data);
			float timeOfSeason = GetTimeOfSeason(data);
			float hash = MathUtils.Hash((uint)(x + 59 * y + 2497 * z)) / 4.2949673E+09f;
			return GetSeasonColor(season, timeOfSeason, hash);
		}

		// ---------- Color en inventario / mano ----------

		public override Color GetLeavesItemColor(int value, DrawBlockEnvironmentData environmentData)
		{
			int data = Terrain.ExtractData(value);
			return GetSeasonColor(GetSeason(data), GetTimeOfSeason(data), 0.5f);
		}

		private Color GetSeasonColor(Season season, float timeOfSeason, float hash01)
		{
			switch (season)
			{
				case Season.Autumn:
					{
						Color autumnMix = Color.LerpNotSaturated(AutumnColor1, AutumnColor2, hash01);
						float f = MathUtils.Min(timeOfSeason * 1.33f, 1f);
						float light = MathUtils.Lerp(1f, AutumnTransitionLightening, Hat(f));
						return Color.MultiplyColorOnly(Color.LerpNotSaturated(SummerColor, autumnMix, f), light);
					}
				case Season.Winter:
					return WinterColor;
				case Season.Spring:
					return Color.LerpNotSaturated(SpringColor, SummerColor, timeOfSeason);
				default:
					return SummerColor;
			}
		}

		// ---------- Caras / sombra / nombre ----------

		public override bool ShouldGenerateFace(SubsystemTerrain subsystemTerrain, int face, int value, int neighborValue, int x, int y, int z)
		{
			if (!base.ShouldGenerateFace(subsystemTerrain, face, value, neighborValue, x, y, z))
			{
				return false;
			}
			if (Terrain.ExtractContents(value) != Terrain.ExtractContents(neighborValue))
			{
				return true;
			}
			bool isWinter = GetSeason(Terrain.ExtractData(value)) == Season.Winter && !IsEvergreen;
			bool neighborIsWinter = GetSeason(Terrain.ExtractData(neighborValue)) == Season.Winter && !IsEvergreen;
			return isWinter != neighborIsWinter;
		}

		public override string GetDisplayName(SubsystemTerrain subsystemTerrain, int value)
		{
			return string.Format(LanguageControl.Get("ShittySeasonalLeavesBlock", (int)GetSeason(Terrain.ExtractData(value))), base.GetDisplayName(subsystemTerrain, value));
		}

		public override int GetShadowStrength(int value)
		{
			if (IsEvergreen)
			{
				return base.GetShadowStrength(value);
			}
			Season season = GetSeason(Terrain.ExtractData(value));
			if (season == Season.Winter)
			{
				return base.GetShadowStrength(value) / 3;
			}
			if (season == Season.Spring)
			{
				return base.GetShadowStrength(value) / 2;
			}
			return base.GetShadowStrength(value);
		}

		public virtual float GetLeafDropProbability(int value)
		{
			if (IsEvergreen)
			{
				return 0.015f;
			}
			int data = Terrain.ExtractData(value);
			Season season = GetSeason(data);
			if (season == Season.Autumn)
			{
				return MathUtils.Lerp(0.04f, 0.16f, GetTimeOfSeason(data));
			}
			if (season == Season.Summer)
			{
				return 0.015f;
			}
			return 0f;
		}

		// ---------- LO QUE FALTABA: 4 bloques en creativo, drops y sacudida ----------

		// Esto es lo que hace que en creativo aparezcan 4 bloques por fruta,
		// como Oak: Summer / Autumn / Winter / Spring.
		// Sin esto, Block.GetCreativeValues solo devuelve 1 (DefaultCreativeData = 0 = Summer).
		public override IEnumerable<int> GetCreativeValues()
		{
			yield return Terrain.MakeBlockValue(this.BlockIndex, 0, SetSeason(SetTimeOfSeason(0, 0f), Season.Summer));
			yield return Terrain.MakeBlockValue(this.BlockIndex, 0, SetSeason(SetTimeOfSeason(0, 0.999f), Season.Autumn));
			yield return Terrain.MakeBlockValue(this.BlockIndex, 0, SetSeason(SetTimeOfSeason(0, 0f), Season.Winter));
			yield return Terrain.MakeBlockValue(this.BlockIndex, 0, SetSeason(SetTimeOfSeason(0, 0f), Season.Spring));
		}

		// Al romper, el drop conserva la estacion, como la original.
		// Autumn se guarda en 0.999 para que al colocarlo se vea otono completo.
		// Sin esto, Block.GetDropValues tira siempre data 0 = Summer.
		public override void GetDropValues(SubsystemTerrain subsystemTerrain, int oldValue, int newValue, int toolLevel, List<BlockDropValue> dropValues, out bool showDebris)
		{
			if (Terrain.ExtractContents(newValue) == Terrain.ExtractContents(oldValue))
			{
				showDebris = false;
				return;
			}
			int data = Terrain.ExtractData(oldValue);
			int data2 = SetTimeOfSeason(data, (GetSeason(data) == Season.Autumn) ? 0.999f : 0f);
			data2 = SetIsShaken(data2, false);
			int dropContent = (this.DefaultDropContent != 0) ? this.DefaultDropContent : this.BlockIndex;
			int value = Terrain.MakeBlockValue(dropContent, 0, data2);
			dropValues.Add(new BlockDropValue { Value = value, Count = 1 });
			showDebris = true;
		}

		// Sacudir en otono tardio: click con herramienta, tira 8 particulas
		// y la hoja pasa a Winter sacudida, igual que Oak/Birch.
		// Banana no se sacude, es evergreen.
		public override BlockPlacementData GetDigValue(SubsystemTerrain subsystemTerrain, ComponentMiner componentMiner, int value, int toolValue, TerrainRaycastResult raycastResult)
		{
			int data = Terrain.ExtractData(value);
			if (!IsEvergreen && GetSeason(data) == Season.Autumn && GetTimeOfSeason(data) > 0.5f && !GetIsShaken(data))
			{
				subsystemTerrain.Project.FindSubsystem<SubsystemParticles>(true).AddParticleSystem(new LeavesParticleSystem(subsystemTerrain, raycastResult.CellFace.Point, 8, false, true, value), false);
				return new BlockPlacementData
				{
					Value = Terrain.ReplaceData(value, SetSeason(SetIsShaken(data, true), Season.Winter)),
					CellFace = raycastResult.CellFace
				};
			}
			return base.GetDigValue(subsystemTerrain, componentMiner, value, toolValue, raycastResult);
		}

		// ---------- Helpers de data ----------

		public static Season GetSeason(int data)
		{
			return (Season)(data >> 3 & 3);
		}

		public static int SetSeason(int data, Season season)
		{
			return (data & -25) | ((int)season << 3);
		}

		public static float GetTimeOfSeason(int data)
		{
			return (float)(data & 7) / 7f;
		}

		public static int SetTimeOfSeason(int data, float timeOfSeason)
		{
			int num = (int)(Math.Clamp(timeOfSeason, 0f, 0.999f) * 8f);
			return (data & -8) | (num & 7);
		}

		public static bool GetIsShaken(int data)
		{
			return (data & 32) != 0;
		}

		public static int SetIsShaken(int data, bool shaken)
		{
			return (data & -33) | (shaken ? 32 : 0);
		}

		public static int SetTimeOfYear(int data, float timeOfYear)
		{
			float summerInterval = IntervalUtils.Interval(SummerStart, AutumnStart);
			float toSummer = IntervalUtils.Interval(SummerStart, timeOfYear);
			int newData;
			if (toSummer < summerInterval)
			{
				newData = SetSeason(SetTimeOfSeason(data, toSummer / summerInterval), Season.Summer);
			}
			else
			{
				float autumnInterval = IntervalUtils.Interval(AutumnStart, WinterStart);
				float toAutumn = IntervalUtils.Interval(AutumnStart, timeOfYear);
				if (toAutumn < autumnInterval)
				{
					newData = SetSeason(SetTimeOfSeason(data, toAutumn / autumnInterval), Season.Autumn);
				}
				else
				{
					float winterInterval = IntervalUtils.Interval(WinterStart, SpringStart);
					float toWinter = IntervalUtils.Interval(WinterStart, timeOfYear);
					if (toWinter < winterInterval)
					{
						newData = SetSeason(SetTimeOfSeason(data, toWinter / winterInterval), Season.Winter);
					}
					else
					{
						float springInterval = IntervalUtils.Interval(SpringStart, SummerStart);
						float toSpring = IntervalUtils.Interval(SpringStart, timeOfYear);
						newData = SetSeason(SetTimeOfSeason(data, toSpring / springInterval), Season.Spring);
					}
				}
			}
			// Misma regla que la original: sacudida se queda en otono,
			// se limpia cuando sale de invierno.
			if (GetIsShaken(data))
			{
				if (GetSeason(newData) == Season.Autumn)
				{
					return data;
				}
				if (GetSeason(newData) != Season.Winter)
				{
					newData = SetIsShaken(newData, false);
				}
			}
			return newData;
		}

		public static float Hat(float f)
		{
			return 1f - 2f * MathF.Abs(f - 0.5f);
		}
	}
}
