using System;
using System.Text;
using System.Text.Json;
using Engine;
using Game;

namespace Game
{
	public static class ShittyCreaturesSettingsManager
	{
		private static readonly string SettingsPath = ModsManager.ExternalPath + "/ShittyCreaturesSettings.json";

		private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
		{
			WriteIndented = true
		};

		private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(false);

		public static bool GhostMusicEnabled { get; set; } = true;
		public static bool TankMusicEnabled { get; set; } = true;
		public static bool DeathSpawnEnabled { get; set; } = true;
		public static bool ThirstEnabled { get; set; } = true;
		public static bool CoordinateDisplayEnabled { get; set; } = true;
		public static bool PunchCommandEnabled { get; set; } = true;
		public static bool FreeCameraEnabled { get; set; } = true;
		public static bool CreativeDefenseEnabled { get; set; } = true;
		public static bool BleedingEnabled { get; set; } = true;
		public static bool SkeletonSpawnEnabled { get; set; } = true;
		public static bool SpiderSpawnEnabled { get; set; } = true;
		public static bool DeathMusicEnabled { get; set; } = true;

		// Solo para serializar / deserializar el JSON. Mismos nombres que las propiedades de arriba.
		private sealed class SettingsData
		{
			public bool GhostMusicEnabled { get; set; } = true;
			public bool TankMusicEnabled { get; set; } = true;
			public bool DeathSpawnEnabled { get; set; } = true;
			public bool ThirstEnabled { get; set; } = true;
			public bool CoordinateDisplayEnabled { get; set; } = true;
			public bool PunchCommandEnabled { get; set; } = true;
			public bool FreeCameraEnabled { get; set; } = true;
			public bool CreativeDefenseEnabled { get; set; } = true;
			public bool BleedingEnabled { get; set; } = true;
			public bool SkeletonSpawnEnabled { get; set; } = true;
			public bool SpiderSpawnEnabled { get; set; } = true;
			public bool DeathMusicEnabled { get; set; } = true;
		}

		public static void Load()
		{
			try
			{
				if (!Storage.FileExists(SettingsPath))
				{
					Save();
					return;
				}

				string json = Storage.ReadAllText(SettingsPath, Encoding.UTF8);
				SettingsData data = JsonSerializer.Deserialize<SettingsData>(json, JsonOptions);
				if (data == null)
				{
					Save();
					return;
				}

				GhostMusicEnabled = data.GhostMusicEnabled;
				TankMusicEnabled = data.TankMusicEnabled;
				DeathSpawnEnabled = data.DeathSpawnEnabled;
				ThirstEnabled = data.ThirstEnabled;
				CoordinateDisplayEnabled = data.CoordinateDisplayEnabled;
				PunchCommandEnabled = data.PunchCommandEnabled;
				FreeCameraEnabled = data.FreeCameraEnabled;
				CreativeDefenseEnabled = data.CreativeDefenseEnabled;
				BleedingEnabled = data.BleedingEnabled;
				SkeletonSpawnEnabled = data.SkeletonSpawnEnabled;
				SpiderSpawnEnabled = data.SpiderSpawnEnabled;
				DeathMusicEnabled = data.DeathMusicEnabled;
			}
			catch (Exception ex)
			{
				Log.Error($"[ShittyCreatures] Error al cargar configuración: {ex.Message}");
			}

			Apply();
		}

		public static void Save()
		{
			try
			{
				SettingsData data = new SettingsData
				{
					GhostMusicEnabled = GhostMusicEnabled,
					TankMusicEnabled = TankMusicEnabled,
					DeathSpawnEnabled = DeathSpawnEnabled,
					ThirstEnabled = ThirstEnabled,
					CoordinateDisplayEnabled = CoordinateDisplayEnabled,
					PunchCommandEnabled = PunchCommandEnabled,
					FreeCameraEnabled = FreeCameraEnabled,
					CreativeDefenseEnabled = CreativeDefenseEnabled,
					BleedingEnabled = BleedingEnabled,
					SkeletonSpawnEnabled = SkeletonSpawnEnabled,
					SpiderSpawnEnabled = SpiderSpawnEnabled,
					DeathMusicEnabled = DeathMusicEnabled
				};

				string json = JsonSerializer.Serialize(data, JsonOptions);

				// Escritura segura como hace JsonFileStore: temp + mover, para no dejar el json corrupto si se cierra a la mitad.
				string tempPath = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
				Storage.WriteAllText(tempPath, json, Utf8WithoutBom);
				Storage.MoveFileSafely(tempPath, SettingsPath);
				try
				{
					if (Storage.FileExists(tempPath))
					{
						Storage.DeleteFile(tempPath);
					}
				}
				catch
				{
				}
			}
			catch (Exception ex)
			{
				Log.Error($"[ShittyCreatures] Error al guardar configuración: {ex.Message}");
			}

			Apply();
		}

		private static void Apply()
		{
			ChaseMusicConfig.GhostMusicEnabled = GhostMusicEnabled;
			ChaseMusicConfig.TankMusicEnabled = TankMusicEnabled;
		}
	}
}
