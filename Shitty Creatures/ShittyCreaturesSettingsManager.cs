using System;
using Game;

namespace Game
{
	// NUEVO: ya no guarda su propio ShittyCreaturesSettings.json.
	// La fuente de verdad es el sistema nativo: Settings de modinfo.json
	// Ajustes -> Ajustes de mods -> Shitty Creatures.
	// Este manager solo es un cache para que el resto del codigo siga usando
	// ShittyCreaturesSettingsManager.GhostMusicEnabled, etc. sin cambios.
	public static class ShittyCreaturesSettingsManager
	{
		public const string PackageName = "shitty.creatures.mod";
		public const string GroupId = "ShittyCreaturesSettings";

		public static bool GhostMusicEnabled { get; set; } = true;
		public static bool TankMusicEnabled { get; set; } = true;
		public static bool DeathSpawnEnabled { get; set; } = true;
		public static bool ThirstEnabled { get; set; } = true;
		public static bool CoordinateDisplayEnabled { get; set; } = true;
		public static bool PunchCommandEnabled { get; set; } = true;
		public static bool CreativeDefenseEnabled { get; set; } = true;
		public static bool FreeCameraEnabled { get; set; } = true;
		public static bool BleedingEnabled { get; set; } = true;
		public static bool SkeletonSpawnEnabled { get; set; } = true;
		public static bool SpiderSpawnEnabled { get; set; } = true;
		public static bool DeathMusicEnabled { get; set; } = true;
		public static bool BossHealthBarEnabled { get; set; } = true;

		private static bool GetBool(string itemId, bool fallback)
		{
			try
			{
				if (ModSettingsManager.TryGet<bool>(out bool value, PackageName, GroupId, itemId))
				{
					return value;
				}
			}
			catch
			{
			}
			return fallback;
		}

		// Llamar una vez al iniciar el mod (en __ModInitialize de ShittyCreaturesModLoader)
		// y cada vez que quieras re-sincronizar. Settings solo es valido despues
		// de que se inicializan los strings de idioma.
		public static void Reload()
		{
			GhostMusicEnabled = GetBool("GhostMusicEnabled", true);
			TankMusicEnabled = GetBool("TankMusicEnabled", true);
			DeathSpawnEnabled = GetBool("DeathSpawnEnabled", true);
			ThirstEnabled = GetBool("ThirstEnabled", true);
			CoordinateDisplayEnabled = GetBool("CoordinateDisplayEnabled", true);
			PunchCommandEnabled = GetBool("PunchCommandEnabled", true);
			CreativeDefenseEnabled = GetBool("CreativeDefenseEnabled", true);
			FreeCameraEnabled = GetBool("FreeCameraEnabled", true);
			BleedingEnabled = GetBool("BleedingEnabled", true);
			SkeletonSpawnEnabled = GetBool("SkeletonSpawnEnabled", true);
			SpiderSpawnEnabled = GetBool("SpiderSpawnEnabled", true);
			DeathMusicEnabled = GetBool("DeathMusicEnabled", true);
			BossHealthBarEnabled = GetBool("BossHealthBarEnabled", true);
			Apply();
		}

		// Llamado desde ModLoader.OnModSettingChanged.
		// idPath ejemplo: ["ShittyCreaturesSettings", "GhostMusicEnabled"] (sin PackageName)
		public static void OnSettingChanged(string[] idPath, object value)
		{
			if (idPath == null || idPath.Length != 2) return;
			if (idPath[0] != GroupId) return;
			if (!(value is bool b)) return;

			switch (idPath[1])
			{
				case "GhostMusicEnabled": GhostMusicEnabled = b; break;
				case "TankMusicEnabled": TankMusicEnabled = b; break;
				case "DeathSpawnEnabled": DeathSpawnEnabled = b; break;
				case "ThirstEnabled": ThirstEnabled = b; break;
				case "CoordinateDisplayEnabled": CoordinateDisplayEnabled = b; break;
				case "PunchCommandEnabled": PunchCommandEnabled = b; break;
				case "CreativeDefenseEnabled": CreativeDefenseEnabled = b; break;
				case "FreeCameraEnabled": FreeCameraEnabled = b; break;
				case "BleedingEnabled": BleedingEnabled = b; break;
				case "SkeletonSpawnEnabled": SkeletonSpawnEnabled = b; break;
				case "SpiderSpawnEnabled": SpiderSpawnEnabled = b; break;
				case "DeathMusicEnabled": DeathMusicEnabled = b; break;
				case "BossHealthBarEnabled": BossHealthBarEnabled = b; break;
				default: return;
			}
			Apply();
		}

		// Compat: codigo viejo llamaba Load()/Save(). Ya no leen/escriben JSON propio.
		public static void Load()
		{
			Reload();
		}

		public static void Save()
		{
			// El juego guarda solo el valor de ModSettings. No hay archivo propio que guardar.
			Apply();
		}

		private static void Apply()
		{
			ChaseMusicConfig.GhostMusicEnabled = GhostMusicEnabled;
			ChaseMusicConfig.TankMusicEnabled = TankMusicEnabled;
		}
	}
}
