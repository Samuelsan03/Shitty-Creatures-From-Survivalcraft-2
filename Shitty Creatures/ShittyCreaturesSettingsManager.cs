using System;
using Game;

namespace Game
{
	// FIX: la fuente de verdad es el sistema nativo (modinfo.json -> Ajustes -> Ajustes de mods).
	// ANTES el manager era un cache que se llenaba UNA sola vez en __ModInitialize,
	// cuando los Settings todavia no son validos (la wiki dice: solo valen despues de
	// inicializar los strings de idioma). Resultado: Reload() fallaba, caia al fallback
	// true, y todo quedaba en true aunque lo tuvieras desactivado. Y nunca se volvia
	// a llamar Reload() al cargar un mundo.
	// AHORA cada get lee en vivo de ModSettingsManager.TryGet. El cache solo es
	// fallback cuando el sistema aun no esta listo. No hay que llamar Load() en __ModInitialize.
	public static class ShittyCreaturesSettingsManager
	{
		public const string PackageName = "shitty.creatures.mod";
		public const string GroupId = "ShittyCreaturesSettings";

		// Se dispara en cada cambio (OnModSettingChanged). El que reproduce musica / HUD
		// se suscribe para PARAR lo que ya esta sonando, no solo evitar que suene la proxima vez.
		public static event Action<string, bool> SettingChanged;

		private static bool _ghostMusicEnabled = true;
		private static bool _tankMusicEnabled = true;
		private static bool _deathSpawnEnabled = true;
		private static bool _thirstEnabled = true;
		private static bool _coordinateDisplayEnabled = true;
		private static bool _punchCommandEnabled = true;
		private static bool _creativeDefenseEnabled = true;
		private static bool _freeCameraEnabled = true;
		private static bool _bleedingEnabled = true;
		private static bool _skeletonSpawnEnabled = true;
		private static bool _spiderSpawnEnabled = true;
		private static bool _deathMusicEnabled = true;
		private static bool _bossHealthBarEnabled = true;

		public static bool GhostMusicEnabled
		{
			get { return GetBool("GhostMusicEnabled", _ghostMusicEnabled); }
			set { _ghostMusicEnabled = value; }
		}
		public static bool TankMusicEnabled
		{
			get { return GetBool("TankMusicEnabled", _tankMusicEnabled); }
			set { _tankMusicEnabled = value; }
		}
		public static bool DeathSpawnEnabled
		{
			get { return GetBool("DeathSpawnEnabled", _deathSpawnEnabled); }
			set { _deathSpawnEnabled = value; }
		}
		public static bool ThirstEnabled
		{
			get { return GetBool("ThirstEnabled", _thirstEnabled); }
			set { _thirstEnabled = value; }
		}
		public static bool CoordinateDisplayEnabled
		{
			get { return GetBool("CoordinateDisplayEnabled", _coordinateDisplayEnabled); }
			set { _coordinateDisplayEnabled = value; }
		}
		public static bool PunchCommandEnabled
		{
			get { return GetBool("PunchCommandEnabled", _punchCommandEnabled); }
			set { _punchCommandEnabled = value; }
		}
		public static bool CreativeDefenseEnabled
		{
			get { return GetBool("CreativeDefenseEnabled", _creativeDefenseEnabled); }
			set { _creativeDefenseEnabled = value; }
		}
		public static bool FreeCameraEnabled
		{
			get { return GetBool("FreeCameraEnabled", _freeCameraEnabled); }
			set { _freeCameraEnabled = value; }
		}
		public static bool BleedingEnabled
		{
			get { return GetBool("BleedingEnabled", _bleedingEnabled); }
			set { _bleedingEnabled = value; }
		}
		public static bool SkeletonSpawnEnabled
		{
			get { return GetBool("SkeletonSpawnEnabled", _skeletonSpawnEnabled); }
			set { _skeletonSpawnEnabled = value; }
		}
		public static bool SpiderSpawnEnabled
		{
			get { return GetBool("SpiderSpawnEnabled", _spiderSpawnEnabled); }
			set { _spiderSpawnEnabled = value; }
		}
		public static bool DeathMusicEnabled
		{
			get { return GetBool("DeathMusicEnabled", _deathMusicEnabled); }
			set { _deathMusicEnabled = value; }
		}
		public static bool BossHealthBarEnabled
		{
			get { return GetBool("BossHealthBarEnabled", _bossHealthBarEnabled); }
			set { _bossHealthBarEnabled = value; }
		}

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

		// Llamar en OnProjectLoaded (ya con idioma + Settings validos), NUNCA en __ModInitialize.
		public static void Reload()
		{
			_ghostMusicEnabled = GetBool("GhostMusicEnabled", _ghostMusicEnabled);
			_tankMusicEnabled = GetBool("TankMusicEnabled", _tankMusicEnabled);
			_deathSpawnEnabled = GetBool("DeathSpawnEnabled", _deathSpawnEnabled);
			_thirstEnabled = GetBool("ThirstEnabled", _thirstEnabled);
			_coordinateDisplayEnabled = GetBool("CoordinateDisplayEnabled", _coordinateDisplayEnabled);
			_punchCommandEnabled = GetBool("PunchCommandEnabled", _punchCommandEnabled);
			_creativeDefenseEnabled = GetBool("CreativeDefenseEnabled", _creativeDefenseEnabled);
			_freeCameraEnabled = GetBool("FreeCameraEnabled", _freeCameraEnabled);
			_bleedingEnabled = GetBool("BleedingEnabled", _bleedingEnabled);
			_skeletonSpawnEnabled = GetBool("SkeletonSpawnEnabled", _skeletonSpawnEnabled);
			_spiderSpawnEnabled = GetBool("SpiderSpawnEnabled", _spiderSpawnEnabled);
			_deathMusicEnabled = GetBool("DeathMusicEnabled", _deathMusicEnabled);
			_bossHealthBarEnabled = GetBool("BossHealthBarEnabled", _bossHealthBarEnabled);
			Apply();
		}

		// Llamado desde ModLoader.OnModSettingChanged.
		// idPath ejemplo: ["ShittyCreaturesSettings", "TankMusicEnabled"] (sin PackageName)
		// Se acepta tambien ["TankMusicEnabled"] por si el juego lo manda corto.
		public static void OnSettingChanged(string[] idPath, object value)
		{
			if (idPath == null || idPath.Length == 0) return;
			string itemId = idPath[idPath.Length - 1];
			if (string.IsNullOrEmpty(itemId)) return;
			if (idPath.Length >= 2 && idPath[0] != GroupId && idPath[idPath.Length - 2] != GroupId) return;
			if (!TryParseBool(value, out bool b)) return;

			switch (itemId)
			{
				case "GhostMusicEnabled": _ghostMusicEnabled = b; break;
				case "TankMusicEnabled": _tankMusicEnabled = b; break;
				case "DeathSpawnEnabled": _deathSpawnEnabled = b; break;
				case "ThirstEnabled": _thirstEnabled = b; break;
				case "CoordinateDisplayEnabled": _coordinateDisplayEnabled = b; break;
				case "PunchCommandEnabled": _punchCommandEnabled = b; break;
				case "CreativeDefenseEnabled": _creativeDefenseEnabled = b; break;
				case "FreeCameraEnabled": _freeCameraEnabled = b; break;
				case "BleedingEnabled": _bleedingEnabled = b; break;
				case "SkeletonSpawnEnabled": _skeletonSpawnEnabled = b; break;
				case "SpiderSpawnEnabled": _spiderSpawnEnabled = b; break;
				case "DeathMusicEnabled": _deathMusicEnabled = b; break;
				case "BossHealthBarEnabled": _bossHealthBarEnabled = b; break;
				default: return;
			}
			Apply();
			try { SettingChanged?.Invoke(itemId, b); } catch { }
		}

		private static bool TryParseBool(object value, out bool result)
		{
			if (value is bool b) { result = b; return true; }
			if (value is string s && bool.TryParse(s, out bool parsed)) { result = parsed; return true; }
			if (value is int i) { result = i != 0; return true; }
			if (value is long l) { result = l != 0; return true; }
			if (value is double d) { result = d != 0; return true; }
			if (value is float f) { result = f != 0; return true; }
			result = false;
			return false;
		}

		// Compat: codigo viejo llamaba Load()/Save(). Ya no leen/escriben JSON propio.
		public static void Load()
		{
			Reload();
		}

		public static void Save()
		{
			Apply();
		}

		private static void Apply()
		{
			// Sincroniza el config que usa el reproductor de musica de persecucion.
			// OJO: esto solo evita que suene LA PROXIMA vez. Si ya esta sonando,
			// el reproductor tiene que parar al recibir SettingChanged (ver ModLoader).
			try { ChaseMusicConfig.GhostMusicEnabled = _ghostMusicEnabled; } catch { }
			try { ChaseMusicConfig.TankMusicEnabled = _tankMusicEnabled; } catch { }
		}
	}
}
