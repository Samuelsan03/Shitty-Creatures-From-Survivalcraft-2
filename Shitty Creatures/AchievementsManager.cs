using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public static class AchievementsManager
	{
		private static readonly (string Path, double Duration) s_celebrationMusic = ("MenuMusic/Sparkster (Rocket Knight Adventures 2) Music - Credits", 197.0);
		private static SubsystemAchievements s_subsystemAchievements;
		private static Project s_currentProject;
		private static SubsystemTime s_subsystemTime;
		private static SubsystemGameInfo s_subsystemGameInfo;
		private static SubsystemTimeOfDay s_subsystemTimeOfDay;
		private static double s_lastDayCheckGameTime = -1.0;
		private const double DAY_CHECK_INTERVAL = 5.0;
		private static Dictionary<int, int> s_achievementRewards;
		private static Dictionary<int, int> s_achievementTitleKeys;
		private static bool s_festivalMusicFallback = true;
		private static bool s_festivalFireworksFallback = true;
		private static bool s_festivalDancesFallback = true;
		private static bool s_festivalMusicMutedFallback = false;
		private static bool s_festivalConfigPendingFallback = false;
		private static bool s_festivalCongratsShownFallback = false;
		private static bool s_festivalPlayedFallback = false;

		public static bool FestivalPlayed
		{
			get => s_subsystemAchievements != null ? s_subsystemAchievements.FestivalPlayed : s_festivalPlayedFallback;
			set { if (s_subsystemAchievements != null) s_subsystemAchievements.SetFestivalPlayed(value); s_festivalPlayedFallback = value; }
		}
		public static bool FestivalCongratsShown
		{
			get => s_subsystemAchievements != null ? s_subsystemAchievements.FestivalCongratsShown : s_festivalCongratsShownFallback;
			set { if (s_subsystemAchievements != null) s_subsystemAchievements.SetFestivalCongratsShown(value); s_festivalCongratsShownFallback = value; }
		}
		public static bool FestivalMusicEnabled
		{
			get => s_subsystemAchievements != null ? s_subsystemAchievements.FestivalMusicEnabled : s_festivalMusicFallback;
			set { if (s_subsystemAchievements != null) s_subsystemAchievements.SetFestivalMusicEnabled(value); s_festivalMusicFallback = value; }
		}
		public static bool FestivalFireworksEnabled
		{
			get => s_subsystemAchievements != null ? s_subsystemAchievements.FestivalFireworksEnabled : s_festivalFireworksFallback;
			set { if (s_subsystemAchievements != null) s_subsystemAchievements.SetFestivalFireworksEnabled(value); s_festivalFireworksFallback = value; }
		}
		public static bool FestivalDancesEnabled
		{
			get => s_subsystemAchievements != null ? s_subsystemAchievements.FestivalDancesEnabled : s_festivalDancesFallback;
			set { if (s_subsystemAchievements != null) s_subsystemAchievements.SetFestivalDancesEnabled(value); s_festivalDancesFallback = value; }
		}
		public static bool FestivalMusicMuted
		{
			get => s_subsystemAchievements != null ? s_subsystemAchievements.IsFestivalMusicMuted() : s_festivalMusicMutedFallback;
			set { if (s_subsystemAchievements != null) s_subsystemAchievements.SetFestivalMusicMuted(value); s_festivalMusicMutedFallback = value; }
		}
		public static bool IsFestivalConfigPending
		{
			get => s_subsystemAchievements != null ? s_subsystemAchievements.IsFestivalConfigPending() : s_festivalConfigPendingFallback;
			set { if (s_subsystemAchievements != null) s_subsystemAchievements.SetFestivalConfigPending(value); s_festivalConfigPendingFallback = value; }
		}

		public static void StartFestivalWithConfig(ComponentPlayer player)
		{
			if (player == null || player.Project == null) return;
			if (IsCelebrationActive) return;
			IsFestivalConfigPending = false;
			FestivalMusicMuted = false;
			RestartCelebration(player, s_celebrationMusic.Duration);
		}

		public static void StopFestivalMusic()
		{
			if (!IsCelebrationActive) return;
			FestivalMusicMuted = true;
			try { InGameMusicManager.FadeOutAndStop(); } catch { }
		}

		public static void ResumeFestivalMusic(ComponentPlayer player)
		{
			if (!IsCelebrationActive) return;
			FestivalMusicMuted = false;
			if (player == null || !FestivalMusicEnabled) return;
			try { InGameMusicManager.PlayMusic(s_celebrationMusic.Path, 0f, InGameMusicManager.MusicContext.Achievement); } catch { }
		}

		// Eventos para actualizar UI
		public static event Action<ComponentPlayer, int, int> OnInfectedCounterChanged;
		public static event Action<ComponentPlayer, int, int> OnBossCounterChanged;
		public static event Action<ComponentPlayer, int, int> OnTankCounterChanged;
		public static event Action<ComponentPlayer, int, int> OnGhostCounterChanged;
		public static event Action<ComponentPlayer, int, int> OnGhostTankCounterChanged;
		public static event Action<ComponentPlayer, int, int> OnBanditCounterChanged;
		public static event Action<ComponentPlayer, int, int> OnHealCounterChanged;
		public static event Action<ComponentPlayer, int, int> OnPirateCounterChanged;
		public static event Action<ComponentPlayer, int, int> OnFlyingCounterChanged;
		public static event Action<ComponentPlayer, int, int> OnBoomerCounterChanged;
		public static event Action<ComponentPlayer, int, int> OnNormalTameCounterChanged;   // Domesticaciones normales
		public static event Action<ComponentPlayer, int, int> OnBossTameCounterChanged;     // Domesticaciones jefes
		public static event Action<ComponentPlayer, int, int> OnGhostTameCounterChanged;    // Domesticaciones fantasmas

		// Eventos para celebración de todos los logros
		public static event Action OnCelebrationStarted;
		public static event Action OnCelebrationEnded;

		// Variable para saber si la celebración está activa
		public static bool IsCelebrationActive { get; private set; } = false;

		// Control de generación de fuegos artificiales
		private static Random s_fireworkRandom = new Random();
		private static double s_celebrationEndTime = 0;
		private static bool s_isGeneratingFireworks = false;

		private static void LoadAchievementRewards()
		{
			if (s_achievementRewards != null && s_achievementTitleKeys != null) return;
			s_achievementRewards = new Dictionary<int, int>();
			s_achievementTitleKeys = new Dictionary<int, int>();
			try
			{
				XElement achievementsXml = ContentManager.Get<XElement>("AchievementsData");
				if (achievementsXml == null)
				{
					Log.Warning("[AchievementsManager] No se pudo cargar AchievementsData.xml");
					return;
				}
				foreach (XElement elem in achievementsXml.Elements("Achievement"))
				{
					int number = (int)elem.Attribute("AchievementNumber");
					int reward = (int)elem.Attribute("Reward");
					int titleKey = (int)elem.Attribute("TitleKey");
					s_achievementRewards[number] = reward;
					s_achievementTitleKeys[number] = titleKey;
				}
			}
			catch (Exception ex)
			{
				Log.Error($"[AchievementsManager] Error cargando recompensas: {ex.Message}");
			}
		}

		private static string GetAchievementTitle(int achievementNumber)
		{
			if (s_achievementTitleKeys == null) LoadAchievementRewards();
			if (s_achievementTitleKeys != null && s_achievementTitleKeys.TryGetValue(achievementNumber, out int titleKey))
				return LanguageControl.Get(AchievementsWidget.fName, "Titles", titleKey.ToString());
			return string.Empty;
		}


		private static int GetRewardForAchievement(int achievementNumber)
		{
			if (s_achievementRewards == null) LoadAchievementRewards();
			return s_achievementRewards != null && s_achievementRewards.TryGetValue(achievementNumber, out int reward) ? reward : 0;
		}


		public static void Initialize(Project project)
		{
			// ========== LIMPIEZA DE ESTADO RESIDUAL ==========
			// Al cargar un nuevo proyecto, asegurar que no quede estado de celebración
			// de un mundo anterior (evita que suene música o bailen criaturas en mundo nuevo)
			bool wasCelebrationActive = IsCelebrationActive;
			bool wasGeneratingFireworks = s_isGeneratingFireworks;
			s_isGeneratingFireworks = false;
			IsCelebrationActive = false;

			if (wasCelebrationActive || wasGeneratingFireworks)
			{
				try
				{
					InGameMusicManager.StopMusic();
				}
				catch (Exception ex)
				{
					Log.Warning($"[AchievementsManager] Error stopping residual music: {ex.Message}");
				}

				// Notificar fin de celebración para que cualquier suscriptor limpie su estado
				OnCelebrationEnded?.Invoke();
			}
			s_celebrationEndTime = 0;
			// ========== FIN LIMPIEZA ==========

			s_currentProject = project;
			s_subsystemAchievements = project.FindSubsystem<SubsystemAchievements>(true);
			s_subsystemTime = project.FindSubsystem<SubsystemTime>(true);
			s_subsystemGameInfo = project.FindSubsystem<SubsystemGameInfo>(true);
			s_subsystemTimeOfDay = project.FindSubsystem<SubsystemTimeOfDay>(true);
			LoadAchievementRewards();

			// 🔁 Reiniciar el temporizador de verificación de días
			s_lastDayCheckGameTime = -1.0;

			if (s_subsystemAchievements == null)
				Log.Warning("[AchievementsManager] No se encontró SubsystemAchievements.");

			var banditInvasion = project.FindSubsystem<SubsystemBanditInvasion>(true);
			if (banditInvasion != null)
			{
				banditInvasion.InvasionCompleted -= OnInvasionCompleted;
				banditInvasion.InvasionCompleted += OnInvasionCompleted;
			}

			// --- RESTAURAR CELEBRACIÓN SI ESTABA ACTIVA Y AÚN NO HA TERMINADO ---
			// Solo restaurar si el MUNDO ACTUAL tiene la bandera activa
			// y NO hay una configuración de festival pendiente.
			if (s_subsystemAchievements != null &&
				!s_subsystemAchievements.IsFestivalConfigPending() &&
				s_subsystemAchievements.IsAllAchievementsCelebrationTriggered())
			{
				double endTime = s_subsystemAchievements.GetCelebrationEndTime();
				double now = Time.RealTime;

				if (endTime > now)
				{
					// Aún queda tiempo, reactivar celebración
					double remaining = endTime - now;

					// Retrasar la restauración hasta el próximo frame
					// para asegurar que todos los suscriptores ya estén listos.
					GameManager.SyncDispatcher.Add(() =>
					{
						var playersSubsystem = project.FindSubsystem<SubsystemPlayers>(true);

						if (playersSubsystem != null &&
							playersSubsystem.ComponentPlayers.Count > 0)
						{
							ComponentPlayer anyPlayer = playersSubsystem.ComponentPlayers[0];

							// Igual que en StartCelebrationAfterCongrats: la fiesta restaurada es
							// parte del ciclo "auto-tras-felicitación", donde el usuario nunca
							// configuró nada. Forzar los defaults evita que un False persistido
							// (como el que tienes en el XML ahora mismo) deje la fiesta silenciosa.
							FestivalMusicEnabled = true;
							FestivalFireworksEnabled = true;
							FestivalDancesEnabled = true;

							RestartCelebration(anyPlayer, remaining);
						}

						return true;
					});
				}
				else
				{
					// Ya pasó el tiempo (o el festival nunca llegó a arrancar bien).
					// Si FestivalPlayed == false, el ciclo quedó INCOMPLETO:
					//   - Cerraste el mundo durante los 5s del mensaje, o
					//   - El festival falló por el bug previo (FestivalMusicEnabled=False), o
					//   - Cualquier cierre a medias antes de que el festival completara.
					// En ese caso reseteamos FestivalCongratsShown para que el mensaje de
					// felicitación vuelva a mostrarse en esta carga (y luego arranque la fiesta).
					//
					// Si FestivalPlayed == true (ciclo completo), NO reseteamos: el jugador
					// ya vio el mensaje y no debe repetirse.
					if (!s_subsystemAchievements.FestivalPlayed)
						FestivalCongratsShown = false;

					s_subsystemAchievements.SetAllAchievementsCelebrationTriggered(false);
					s_subsystemAchievements.SetCelebrationEndTime(0);
				}
			}

			// ========== VERIFICAR CONTADORES AL CARGAR EL MUNDO ==========
			// Detecta si el usuario modificó manualmente el XML del mundo inflando los
			// contadores. Al entrar al mundo, si los contadores superan los umbrales de
			// logros, se desbloquean con notificación + sonido (comportamiento normal).
			// También detecta si ya estaban todos los logros desbloqueados y faltaba
			// activar la felicitación final.
			// Usamos SyncDispatcher para evitar el error "Collection was modified".
			if (s_subsystemTime != null)
			{
				double targetGameTime = s_subsystemTime.GameTime + 0.05;
				GameManager.SyncDispatcher.Add(() =>
				{
					if (s_subsystemTime == null || s_subsystemTime.GameTime < targetGameTime)
					{
						return false;
					}

					try
					{
						if (s_subsystemAchievements == null || s_currentProject == null)
							return true;

						var playersSubsystem = s_currentProject.FindSubsystem<SubsystemPlayers>(true);
						if (playersSubsystem == null || playersSubsystem.ComponentPlayers.Count == 0)
							return true;

						CheckLoadedCounters();

						// Cubre el caso en que todos los logros ya estaban desbloqueados.
						// Si falta activar la felicitación, la dispara y deja Pending = true.
						CheckAndTriggerAllAchievements(playersSubsystem.ComponentPlayers[0]);
					}
					catch (Exception ex)
					{
						Log.Warning($"[AchievementsManager] Error verifying loaded counters: {ex.Message}");
					}

					return true;
				});
			}
		}

		public static void Shutdown()
		{
			// Detener generación de fuegos artificiales
			s_isGeneratingFireworks = false;

			// Detener música de celebración
			if (IsCelebrationActive)
			{
				try
				{
					InGameMusicManager.StopMusic();
				}
				catch (Exception ex)
				{
					Log.Warning($"[AchievementsManager] Error stopping music: {ex.Message}");
				}
				IsCelebrationActive = false;
			}

			if (s_currentProject != null)
			{
				var banditInvasion = s_currentProject.FindSubsystem<SubsystemBanditInvasion>(true);
				if (banditInvasion != null)
				{
					try
					{
						banditInvasion.InvasionCompleted -= OnInvasionCompleted;
					}
					catch (Exception ex)
					{
						Log.Warning($"[AchievementsManager] Error removing invasion event: {ex.Message}");
					}
				}
			}
			s_subsystemAchievements = null;
			s_currentProject = null;
			s_subsystemTime = null;
			s_subsystemGameInfo = null;
			s_subsystemTimeOfDay = null;

			s_lastDayCheckGameTime = -1.0;
			s_celebrationEndTime = 0;
		}

		public static void UpdateDayAchievements()
		{
			if (s_subsystemAchievements == null) return;
			if (s_subsystemGameInfo == null || s_subsystemTimeOfDay == null) return;
			if (s_subsystemTime == null) return;

			double currentGameTime = s_subsystemTime.GameTime;
			if (s_lastDayCheckGameTime < 0)
			{
				s_lastDayCheckGameTime = currentGameTime;
				return;
			}
			if (currentGameTime - s_lastDayCheckGameTime < DAY_CHECK_INTERVAL)
				return;
			s_lastDayCheckGameTime = currentGameTime;

			double rawDay = s_subsystemTimeOfDay.Day;
			int currentDay = (int)Math.Floor(rawDay) + 1;

			var dayAchievements = new (int days, int number, string id, int titleKey)[]
			{
				(5,   9, "Survive5Days",   22),
				(10, 10, "Survive10Days",  24),
				(25, 11, "Survive25Days",  26),
				(75, 12, "Survive75Days",  28),
				(100,13, "Survive100Days", 30),
				(300,14, "Survive300Days", 32)
			};

			var players = s_currentProject?.FindSubsystem<SubsystemPlayers>(true);
			if (players == null) return;

			foreach (var da in dayAchievements)
			{
				if (currentDay >= da.days && !s_subsystemAchievements.IsAchievementUnlocked(da.number))
				{
					string title = LanguageControl.Get(AchievementsWidget.fName, da.titleKey);
					foreach (var player in players.ComponentPlayers)
						UnlockAchievement(player, da.number, da.id, title);
				}
			}
		}

		private static void OnNaturalNightEnded()
		{
			if (s_subsystemAchievements == null) return;
			var greenNight = s_currentProject?.FindSubsystem<SubsystemGreenNightSky>(true);
			if (greenNight == null) return;
			if (greenNight.DifficultyMode != DifficultyMode.Extreme) return;
			if (s_subsystemAchievements.IsAchievementUnlocked(52)) return;
			var players = s_currentProject?.FindSubsystem<SubsystemPlayers>(true);
			if (players == null) return;
			string title = LanguageControl.Get(AchievementsWidget.fName, 108);
			foreach (var player in players.ComponentPlayers)
			{
				UnlockAchievement(player, 52, "ExtremeNightSurvived", title);
			}
		}

		public static void OnCreatureDied(ComponentHealth health, Injury injury)
		{
			if (s_subsystemAchievements == null) return;

			Entity deadEntity = health.Entity;
			if (deadEntity == null) return;
			string templateName = deadEntity.ValuesDictionary?.DatabaseObject?.Name;

			ComponentPlayer killer = null;
			if (injury != null && injury.Attacker != null)
				killer = injury.Attacker.Entity.FindComponent<ComponentPlayer>();
			if (killer == null) return;

			int playerIndex = killer.PlayerData.PlayerIndex;

			// ========== JEFA FINAL NARCOTRAFICANTES (La Bandida) ==========
			if (templateName == "LaBandida")
			{
				if (killer != null)
				{
					UnlockAchievement(killer, 74, "KillLaBandida", LanguageControl.Get(AchievementsWidget.fName, 144));
					// No se necesita contador porque es un logro único
				}
			}

			// ========== TANK NORMAL ==========
			bool isTank = (templateName == "Tank1" || templateName == "Tank2" || templateName == "Tank3" || templateName == "FrozenTank");
			if (isTank)
			{
				UnlockAchievement(killer, 1, "KillTank", LanguageControl.Get(AchievementsWidget.fName, 6));
				s_subsystemAchievements.AddTankKill(playerIndex);
				int kills = s_subsystemAchievements.GetTankKills(playerIndex);

				// CORRECCIÓN: Usar 'if' independientes y sin límite <= 100 para que siempre notifique a la UI
				if (!s_subsystemAchievements.IsAchievementUnlocked(22)) OnTankCounterChanged?.Invoke(killer, kills, 10);
				if (!s_subsystemAchievements.IsAchievementUnlocked(23)) OnTankCounterChanged?.Invoke(killer, kills, 50);
				if (!s_subsystemAchievements.IsAchievementUnlocked(24)) OnTankCounterChanged?.Invoke(killer, kills, 100);

				if (kills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(22))
					UnlockAchievement(killer, 22, "Kill10Tanks", LanguageControl.Get(AchievementsWidget.fName, 48));
				if (kills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(23))
					UnlockAchievement(killer, 23, "Kill50Tanks", LanguageControl.Get(AchievementsWidget.fName, 50));
				if (kills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(24))
					UnlockAchievement(killer, 24, "Kill100Tanks", LanguageControl.Get(AchievementsWidget.fName, 52));
			}

			// ========== INFECTADO NORMAL ==========
			bool isNormalInfected = (templateName == "InfectedNormal1" || templateName == "InfectedNormal2" ||
						 templateName == "InfectedFast1" || templateName == "InfectedFast2" ||
						 templateName == "InfectedMuscle1" || templateName == "InfectedMuscle2" ||
						 templateName == "InfectedFreezer" || templateName == "HumanoidSkeleton" ||
						 templateName == "PredatoryChameleon" || templateName == "InfectedFly3" ||
						 templateName == "InfectedBird" || templateName == "InfectedBear" ||
						 templateName == "InfectedFly1" || templateName == "InfectedFly2" || templateName == "Charger1" || templateName == "Charger2" || templateName == "InfectedSpider" || templateName == "PoisonousInfected1" || templateName == "PoisonousInfected2");
			if (isNormalInfected)
			{
				UnlockAchievement(killer, 2, "KillInfected", LanguageControl.Get(AchievementsWidget.fName, 8));
				s_subsystemAchievements.AddInfectedKill(playerIndex);
				int kills = s_subsystemAchievements.GetInfectedKills(playerIndex);

				if (!s_subsystemAchievements.IsAchievementUnlocked(16)) OnInfectedCounterChanged?.Invoke(killer, kills, 10);
				if (!s_subsystemAchievements.IsAchievementUnlocked(17)) OnInfectedCounterChanged?.Invoke(killer, kills, 50);
				if (!s_subsystemAchievements.IsAchievementUnlocked(18)) OnInfectedCounterChanged?.Invoke(killer, kills, 100);

				if (kills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(16))
					UnlockAchievement(killer, 16, "Kill10Infected", LanguageControl.Get(AchievementsWidget.fName, 36));
				if (kills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(17))
					UnlockAchievement(killer, 17, "Kill50Infected", LanguageControl.Get(AchievementsWidget.fName, 38));
				if (kills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(18))
					UnlockAchievement(killer, 18, "Kill100Infected", LanguageControl.Get(AchievementsWidget.fName, 40));
			}

			// ========== BANDIDO/NARCOTRAFICANTE ==========
			if (deadEntity.FindComponent<ComponentBanditHerdBehavior>() != null)
			{
				UnlockAchievement(killer, 3, "KillBandit", LanguageControl.Get(AchievementsWidget.fName, 10));
				s_subsystemAchievements.AddBanditKill(playerIndex);
				int kills = s_subsystemAchievements.GetBanditKills(playerIndex);

				if (!s_subsystemAchievements.IsAchievementUnlocked(31)) OnBanditCounterChanged?.Invoke(killer, kills, 10);
				if (!s_subsystemAchievements.IsAchievementUnlocked(32)) OnBanditCounterChanged?.Invoke(killer, kills, 50);
				if (!s_subsystemAchievements.IsAchievementUnlocked(33)) OnBanditCounterChanged?.Invoke(killer, kills, 100);

				if (kills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(31))
					UnlockAchievement(killer, 31, "Kill10Bandits", LanguageControl.Get(AchievementsWidget.fName, 66));
				if (kills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(32))
					UnlockAchievement(killer, 32, "Kill50Bandits", LanguageControl.Get(AchievementsWidget.fName, 68));
				if (kills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(33))
					UnlockAchievement(killer, 33, "Kill100Bandits", LanguageControl.Get(AchievementsWidget.fName, 70));
			}

			// ========== FANTASMA NORMAL ==========
			bool isGhost = (templateName == "GhostNormal" || templateName == "GhostFast" || templateName == "PoisonousGhost" ||
				templateName == "FrozenGhost" || templateName == "GhostCharger");
			if (isGhost)
			{
				UnlockAchievement(killer, 4, "KillGhost", LanguageControl.Get(AchievementsWidget.fName, 12));
				s_subsystemAchievements.AddGhostKill(playerIndex);
				int kills = s_subsystemAchievements.GetGhostKills(playerIndex);

				if (!s_subsystemAchievements.IsAchievementUnlocked(25)) OnGhostCounterChanged?.Invoke(killer, kills, 10);
				if (!s_subsystemAchievements.IsAchievementUnlocked(26)) OnGhostCounterChanged?.Invoke(killer, kills, 50);
				if (!s_subsystemAchievements.IsAchievementUnlocked(27)) OnGhostCounterChanged?.Invoke(killer, kills, 100);

				if (kills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(25))
					UnlockAchievement(killer, 25, "Kill10Ghosts", LanguageControl.Get(AchievementsWidget.fName, 54));
				if (kills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(26))
					UnlockAchievement(killer, 26, "Kill50Ghosts", LanguageControl.Get(AchievementsWidget.fName, 56));
				if (kills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(27))
					UnlockAchievement(killer, 27, "Kill100Ghosts", LanguageControl.Get(AchievementsWidget.fName, 58));
			}

			// ========== TANK FANTASMA ==========
			bool isGhostTank = (templateName == "TankGhost1" || templateName == "TankGhost2" || templateName == "TankGhost3" ||
								templateName == "FrozenTankGhost");
			if (isGhostTank)
			{
				UnlockAchievement(killer, 5, "KillGhostTank", LanguageControl.Get(AchievementsWidget.fName, 14));
				s_subsystemAchievements.AddGhostTankKill(playerIndex);
				int kills = s_subsystemAchievements.GetGhostTankKills(playerIndex);

				if (!s_subsystemAchievements.IsAchievementUnlocked(28)) OnGhostTankCounterChanged?.Invoke(killer, kills, 10);
				if (!s_subsystemAchievements.IsAchievementUnlocked(29)) OnGhostTankCounterChanged?.Invoke(killer, kills, 50);
				if (!s_subsystemAchievements.IsAchievementUnlocked(30)) OnGhostTankCounterChanged?.Invoke(killer, kills, 100);

				if (kills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(28))
					UnlockAchievement(killer, 28, "Kill10GhostTanks", LanguageControl.Get(AchievementsWidget.fName, 60));
				if (kills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(29))
					UnlockAchievement(killer, 29, "Kill50GhostTanks", LanguageControl.Get(AchievementsWidget.fName, 62));
				if (kills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(30))
					UnlockAchievement(killer, 30, "Kill100GhostTanks", LanguageControl.Get(AchievementsWidget.fName, 64));
			}

			// ========== JEFE (excluye Tanks) ==========
			bool isBoss = (templateName == "MachineGunInfected" || templateName == "FlyingInfectedBoss");
			if (isBoss)
			{
				UnlockAchievement(killer, 15, "KillBoss", LanguageControl.Get(AchievementsWidget.fName, 34));
				s_subsystemAchievements.AddBossKill(playerIndex);
				int kills = s_subsystemAchievements.GetBossKills(playerIndex);

				if (!s_subsystemAchievements.IsAchievementUnlocked(19)) OnBossCounterChanged?.Invoke(killer, kills, 10);
				if (!s_subsystemAchievements.IsAchievementUnlocked(20)) OnBossCounterChanged?.Invoke(killer, kills, 50);
				if (!s_subsystemAchievements.IsAchievementUnlocked(21)) OnBossCounterChanged?.Invoke(killer, kills, 100);

				if (kills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(19))
					UnlockAchievement(killer, 19, "Kill10Bosses", LanguageControl.Get(AchievementsWidget.fName, 42));
				if (kills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(20))
					UnlockAchievement(killer, 20, "Kill50Bosses", LanguageControl.Get(AchievementsWidget.fName, 44));
				if (kills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(21))
					UnlockAchievement(killer, 21, "Kill100Bosses", LanguageControl.Get(AchievementsWidget.fName, 46));
			}

			// ========== VOLADORES ==========
			bool isFlying = IsFlyingCreature(templateName);
			if (isFlying)
			{
				s_subsystemAchievements.AddFlyingKill(playerIndex);
				int kills = s_subsystemAchievements.GetFlyingKills(playerIndex);

				if (!s_subsystemAchievements.IsAchievementUnlocked(44)) OnFlyingCounterChanged?.Invoke(killer, kills, 10);
				if (!s_subsystemAchievements.IsAchievementUnlocked(45)) OnFlyingCounterChanged?.Invoke(killer, kills, 25);
				if (!s_subsystemAchievements.IsAchievementUnlocked(46)) OnFlyingCounterChanged?.Invoke(killer, kills, 50);
				if (!s_subsystemAchievements.IsAchievementUnlocked(47)) OnFlyingCounterChanged?.Invoke(killer, kills, 100);

				if (kills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(44))
					UnlockAchievement(killer, 44, "Kill10Flying", LanguageControl.Get(AchievementsWidget.fName, 92));
				if (kills >= 25 && !s_subsystemAchievements.IsAchievementUnlocked(45))
					UnlockAchievement(killer, 45, "Kill25Flying", LanguageControl.Get(AchievementsWidget.fName, 94));
				if (kills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(46))
					UnlockAchievement(killer, 46, "Kill50Flying", LanguageControl.Get(AchievementsWidget.fName, 96));
				if (kills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(47))
					UnlockAchievement(killer, 47, "Kill100Flying", LanguageControl.Get(AchievementsWidget.fName, 98));
			}

			// ========== BOOMER (normal y fantasma) ==========
			bool isBoomer = (templateName == "Boomer1" || templateName == "Boomer2" || templateName == "Boomer3" || templateName == "BoomerFrozen" ||
							 templateName == "GhostBoomer1" || templateName == "GhostBoomer2" || templateName == "GhostBoomer3");
			if (isBoomer)
			{

				s_subsystemAchievements.AddBoomerKill(playerIndex);
				int kills = s_subsystemAchievements.GetBoomerKills(playerIndex);

				if (!s_subsystemAchievements.IsAchievementUnlocked(48))
					OnBoomerCounterChanged?.Invoke(killer, kills, 10);
				if (!s_subsystemAchievements.IsAchievementUnlocked(49))
					OnBoomerCounterChanged?.Invoke(killer, kills, 25);
				if (!s_subsystemAchievements.IsAchievementUnlocked(50))
					OnBoomerCounterChanged?.Invoke(killer, kills, 55);
				if (!s_subsystemAchievements.IsAchievementUnlocked(51))
					OnBoomerCounterChanged?.Invoke(killer, kills, 100);

				if (kills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(48))
					UnlockAchievement(killer, 48, "Kill10Boomers", LanguageControl.Get(AchievementsWidget.fName, 100));
				if (kills >= 25 && !s_subsystemAchievements.IsAchievementUnlocked(49))
					UnlockAchievement(killer, 49, "Kill25Boomers", LanguageControl.Get(AchievementsWidget.fName, 102));
				if (kills >= 55 && !s_subsystemAchievements.IsAchievementUnlocked(50))
					UnlockAchievement(killer, 50, "Kill55Boomers", LanguageControl.Get(AchievementsWidget.fName, 104));
				if (kills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(51))
					UnlockAchievement(killer, 51, "Kill100Boomers", LanguageControl.Get(AchievementsWidget.fName, 106));
			}
		}

		// Domesticaciones normales (infectados que no son jefe ni fantasma)
		public static void OnNormalTame(ComponentPlayer player)
		{
			if (s_subsystemAchievements == null || player == null) return;
			int idx = player.PlayerData.PlayerIndex;
			s_subsystemAchievements.AddNormalTame(idx);
			int total = s_subsystemAchievements.GetNormalTames(idx);

			// Notificar UI - umbrales 10, 25, 50, 100
			if (!s_subsystemAchievements.IsAchievementUnlocked(57)) OnNormalTameCounterChanged?.Invoke(player, total, 10);
			if (!s_subsystemAchievements.IsAchievementUnlocked(58)) OnNormalTameCounterChanged?.Invoke(player, total, 25);
			if (!s_subsystemAchievements.IsAchievementUnlocked(59)) OnNormalTameCounterChanged?.Invoke(player, total, 50);
			if (!s_subsystemAchievements.IsAchievementUnlocked(60)) OnNormalTameCounterChanged?.Invoke(player, total, 100);

			// Desbloquear logros
			if (total >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(57))
				UnlockAchievement(player, 57, "TameNormal10", LanguageControl.Get(AchievementsWidget.fName, 110));
			if (total >= 25 && !s_subsystemAchievements.IsAchievementUnlocked(58))
				UnlockAchievement(player, 58, "TameNormal25", LanguageControl.Get(AchievementsWidget.fName, 112));
			if (total >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(59))
				UnlockAchievement(player, 59, "TameNormal50", LanguageControl.Get(AchievementsWidget.fName, 114));
			if (total >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(60))
				UnlockAchievement(player, 60, "TameNormal100", LanguageControl.Get(AchievementsWidget.fName, 116));
		}

		// Domesticaciones jefes (Tanks, MachineGun, FlyingInfectedBoss, FrozenTank)
		public static void OnBossTame(ComponentPlayer player)
		{
			if (s_subsystemAchievements == null || player == null) return;
			int idx = player.PlayerData.PlayerIndex;
			s_subsystemAchievements.AddBossTame(idx);
			int total = s_subsystemAchievements.GetBossTames(idx);

			if (!s_subsystemAchievements.IsAchievementUnlocked(61)) OnBossTameCounterChanged?.Invoke(player, total, 10);
			if (!s_subsystemAchievements.IsAchievementUnlocked(62)) OnBossTameCounterChanged?.Invoke(player, total, 25);
			if (!s_subsystemAchievements.IsAchievementUnlocked(63)) OnBossTameCounterChanged?.Invoke(player, total, 50);
			if (!s_subsystemAchievements.IsAchievementUnlocked(64)) OnBossTameCounterChanged?.Invoke(player, total, 100);

			if (total >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(61))
				UnlockAchievement(player, 61, "TameBoss10", LanguageControl.Get(AchievementsWidget.fName, 118));
			if (total >= 25 && !s_subsystemAchievements.IsAchievementUnlocked(62))
				UnlockAchievement(player, 62, "TameBoss25", LanguageControl.Get(AchievementsWidget.fName, 120));
			if (total >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(63))
				UnlockAchievement(player, 63, "TameBoss50", LanguageControl.Get(AchievementsWidget.fName, 122));
			if (total >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(64))
				UnlockAchievement(player, 64, "TameBoss100", LanguageControl.Get(AchievementsWidget.fName, 124));
		}

		// Domesticaciones fantasmas (todos los tipos fantasma)
		public static void OnGhostTame(ComponentPlayer player)
		{
			if (s_subsystemAchievements == null || player == null) return;
			int idx = player.PlayerData.PlayerIndex;
			s_subsystemAchievements.AddGhostTame(idx);
			int total = s_subsystemAchievements.GetGhostTames(idx);

			if (!s_subsystemAchievements.IsAchievementUnlocked(65)) OnGhostTameCounterChanged?.Invoke(player, total, 10);
			if (!s_subsystemAchievements.IsAchievementUnlocked(66)) OnGhostTameCounterChanged?.Invoke(player, total, 25);
			if (!s_subsystemAchievements.IsAchievementUnlocked(67)) OnGhostTameCounterChanged?.Invoke(player, total, 50);
			if (!s_subsystemAchievements.IsAchievementUnlocked(68)) OnGhostTameCounterChanged?.Invoke(player, total, 100);

			if (total >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(65))
				UnlockAchievement(player, 65, "TameGhost10", LanguageControl.Get(AchievementsWidget.fName, 126));
			if (total >= 25 && !s_subsystemAchievements.IsAchievementUnlocked(66))
				UnlockAchievement(player, 66, "TameGhost25", LanguageControl.Get(AchievementsWidget.fName, 128));
			if (total >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(67))
				UnlockAchievement(player, 67, "TameGhost50", LanguageControl.Get(AchievementsWidget.fName, 130));
			if (total >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(68))
				UnlockAchievement(player, 68, "TameGhost100", LanguageControl.Get(AchievementsWidget.fName, 132));
		}

		private static bool IsFlyingCreature(string templateName)
		{
			return templateName == "InfectedFly1" ||
				   templateName == "InfectedFly2" ||
				   templateName == "InfectedFly3" ||
				   templateName == "InfectedBird";
		}

		public static void OnHeal(ComponentPlayer healer)
		{
			if (s_subsystemAchievements == null || healer == null) return;

			int playerIndex = healer.PlayerData.PlayerIndex;
			s_subsystemAchievements.AddHeal(playerIndex);
			int total = s_subsystemAchievements.GetHeals(playerIndex);

			// Logro #34: 10 curaciones
			if (!s_subsystemAchievements.IsAchievementUnlocked(34))
			{
				OnHealCounterChanged?.Invoke(healer, total, 10);
				if (total >= 10)
					UnlockAchievement(healer, 34, "Heal10", LanguageControl.Get(AchievementsWidget.fName, 72));
			}

			// Logro #35: 25 curaciones
			if (!s_subsystemAchievements.IsAchievementUnlocked(35))
			{
				OnHealCounterChanged?.Invoke(healer, total, 25);
				if (total >= 25)
					UnlockAchievement(healer, 35, "Heal25", LanguageControl.Get(AchievementsWidget.fName, 74));
			}

			// Logro #75: 50 curaciones (NUEVO)
			if (!s_subsystemAchievements.IsAchievementUnlocked(75))
			{
				OnHealCounterChanged?.Invoke(healer, total, 50);
				if (total >= 50)
					UnlockAchievement(healer, 75, "Heal50", LanguageControl.Get(AchievementsWidget.fName, 146));
			}

			// Logro #36: 100 curaciones
			if (!s_subsystemAchievements.IsAchievementUnlocked(36))
			{
				OnHealCounterChanged?.Invoke(healer, total, 100);
				if (total >= 100)
					UnlockAchievement(healer, 36, "Heal100", LanguageControl.Get(AchievementsWidget.fName, 76));
			}
		}

		public static void OnPirateKill(ComponentPlayer killer)
		{
			if (s_subsystemAchievements == null || killer == null) return;
			int playerIndex = killer.PlayerData.PlayerIndex;
			s_subsystemAchievements.AddPirateKill(playerIndex);
			int kills = s_subsystemAchievements.GetPirateKills(playerIndex);

			if (!s_subsystemAchievements.IsAchievementUnlocked(38)) OnPirateCounterChanged?.Invoke(killer, kills, 10);
			if (!s_subsystemAchievements.IsAchievementUnlocked(39)) OnPirateCounterChanged?.Invoke(killer, kills, 50);
			if (!s_subsystemAchievements.IsAchievementUnlocked(40)) OnPirateCounterChanged?.Invoke(killer, kills, 100);

			if (kills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(38))
				UnlockAchievement(killer, 38, "Kill10Pirates", LanguageControl.Get(AchievementsWidget.fName, 80));
			if (kills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(39))
				UnlockAchievement(killer, 39, "Kill50Pirates", LanguageControl.Get(AchievementsWidget.fName, 82));
			if (kills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(40))
				UnlockAchievement(killer, 40, "Kill100Pirates", LanguageControl.Get(AchievementsWidget.fName, 84));
		}

		public static void OnBuyFromPirateTrader(ComponentPlayer buyer)
		{
			if (s_subsystemAchievements == null || buyer == null) return;
			if (!s_subsystemAchievements.IsAchievementUnlocked(41))
				UnlockAchievement(buyer, 41, "BuyFromPirateTrader", LanguageControl.Get(AchievementsWidget.fName, 86));
		}

		public static void OnKillPirateTrader(ComponentPlayer killer)
		{
			if (s_subsystemAchievements == null || killer == null) return;
			if (!s_subsystemAchievements.IsAchievementUnlocked(42))
				UnlockAchievement(killer, 42, "KillPirateTrader", LanguageControl.Get(AchievementsWidget.fName, 88));
		}

		public static void OnKillPirateCaptain(ComponentPlayer killer)
		{
			if (s_subsystemAchievements == null || killer == null) return;
			if (!s_subsystemAchievements.IsAchievementUnlocked(43))
				UnlockAchievement(killer, 43, "KillPirateCaptain", LanguageControl.Get(AchievementsWidget.fName, 90));
		}

		public static void OnHireMercenary(ComponentPlayer player)
		{
			if (s_subsystemAchievements == null || player == null) return;
			if (!s_subsystemAchievements.IsAchievementUnlocked(37))
				UnlockAchievement(player, 37, "HireMercenary", LanguageControl.Get(AchievementsWidget.fName, 78));
		}

		private static void OnInvasionCompleted()
		{
			if (s_subsystemAchievements == null) return;
			var players = s_currentProject?.FindSubsystem<SubsystemPlayers>(true);
			if (players == null) return;

			// Logro 8: Sobrevivir a la guerra de narcos
			foreach (var player in players.ComponentPlayers)
				UnlockAchievement(player, 8, "DrugWarSurvived", LanguageControl.Get(AchievementsWidget.fName, 20));

			// 🆕 Logro 70: Sobrevivir a Noche Verde + Narcos al mismo tiempo
			// NOTA: Se usa WasGreenNightActiveDuringInvasion en lugar de IsGreenNightActive
			// porque cuando la invasión finaliza, la Noche Verde ya terminó (IsGreenNightActive = false).
			// WasGreenNightActiveDuringInvasion rastrea si estuvo activa en algún punto durante la invasión.
			var banditInvasion = s_currentProject?.FindSubsystem<SubsystemBanditInvasion>(true);
			if (banditInvasion != null && banditInvasion.WasGreenNightActiveDuringInvasion)
			{
				if (!s_subsystemAchievements.IsAchievementUnlocked(70))
				{
					string title = LanguageControl.Get(AchievementsWidget.fName, 136);
					foreach (var player in players.ComponentPlayers)
						UnlockAchievement(player, 70, "GreenNightWithDrugTraffickers", title);
				}
			}
		}

		public static void OnAimep3Evolution(Project project, int newLevel, int maxLevel)
		{
			if (s_subsystemAchievements == null || project == null) return;

			var players = project.FindSubsystem<SubsystemPlayers>(true);
			if (players == null) return;

			// Primera evolución (nivel 1) - Logro #71
			if (newLevel == 1 && !s_subsystemAchievements.IsAchievementUnlocked(71))
			{
				string title = LanguageControl.Get(AchievementsWidget.fName, 138);
				foreach (var player in players.ComponentPlayers)
					UnlockAchievement(player, 71, "Aimep3FirstEvolution", title);
			}

			// Máxima evolución - Logro #72
			if (newLevel >= maxLevel && !s_subsystemAchievements.IsAchievementUnlocked(72))
			{
				string title = LanguageControl.Get(AchievementsWidget.fName, 140);
				foreach (var player in players.ComponentPlayers)
					UnlockAchievement(player, 72, "Aimep3MaxEvolution", title);
			}
		}

		private static void UnlockAchievement(ComponentPlayer player, int achievementNumber, string achievementId, string displayName)
		{
			if (s_subsystemAchievements == null) return;
			if (s_subsystemAchievements.IsAchievementUnlocked(achievementNumber)) return;

			s_subsystemAchievements.UnlockAchievement(achievementNumber, achievementId);

			int reward = GetRewardForAchievement(achievementNumber);

			string title = GetAchievementTitle(achievementNumber);
			if (string.IsNullOrEmpty(title)) title = displayName;

			// Mostrar mensaje del logro
			player.ComponentGui.DisplayLargeMessage(
				string.Format(LanguageControl.Get("AchievementsMessages", 0), title),
				string.Format(LanguageControl.Get("AchievementsMessages", 1), reward),
				4f, 0f);

			// Sonido del logro
			var audio = player.Project.FindSubsystem<SubsystemAudio>(true);
			if (audio != null)
				audio.PlaySound("Audio/pump it up", 1f, 0f, player.ComponentBody.Position, 10f, false);

			// Programar la verificación del último logro después de 8 segundos
			var time = player.Project.FindSubsystem<SubsystemTime>(true);
			time.QueueGameTimeDelayedExecution(time.GameTime + 8.0, () => CheckAndTriggerAllAchievements(player));
		}

		public static bool IsAchievementUnlocked(ComponentPlayer player, int achievementNumber)
			=> s_subsystemAchievements != null && s_subsystemAchievements.IsAchievementUnlocked(achievementNumber);

		public static bool IsRewardClaimed(ComponentPlayer player, int achievementNumber)
			=> s_subsystemAchievements != null && s_subsystemAchievements.IsRewardClaimed(achievementNumber);

		// Métodos para obtener contadores
		public static int GetInfectedKills(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetInfectedKills(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetBossKills(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetBossKills(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetTankKills(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetTankKills(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetGhostKills(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetGhostKills(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetGhostTankKills(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetGhostTankKills(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetBanditKills(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetBanditKills(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetHeals(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetHeals(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetPirateKills(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetPirateKills(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetFlyingKills(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetFlyingKills(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetBoomerKills(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetBoomerKills(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetNormalTames(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetNormalTames(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetBossTames(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetBossTames(player.PlayerData.PlayerIndex) ?? 0;
		public static int GetGhostTames(ComponentPlayer player) => player == null ? 0 : s_subsystemAchievements?.GetGhostTames(player.PlayerData.PlayerIndex) ?? 0;

		// Agregar estos métodos estáticos:

		// Nuevo flag: bloquea la re-entrada mientras el mensaje de felicitación está visible.
		private static bool s_congratsMessageInProgress = false;

		private static void CheckAndTriggerAllAchievements(ComponentPlayer player)
		{
			if (s_subsystemAchievements == null || player == null) return;
			if (s_achievementRewards == null) LoadAchievementRewards();
			int totalAchievements = s_achievementRewards.Count;
			int unlocked = s_subsystemAchievements.GetUnlockedAchievementCount();
			if (unlocked < totalAchievements) return;

			// Si la fiesta ya se jugó, solo asegurar que el botón de replay quede visible.
			if (FestivalPlayed)
			{
				if (FestivalCongratsShown && !IsFestivalConfigPending)
					IsFestivalConfigPending = true;
				return;
			}

			// GUARD CRÍTICO: si el mensaje de felicitación está en progreso,
			// NO hacer nada. Esto evita que las múltiples verificaciones (una por
			// logro desbloqueado, programadas a +8s) se pisen entre sí y que el
			// botón de fiesta aparezca antes/encima del mensaje.
			if (s_congratsMessageInProgress) return;

			if (!FestivalCongratsShown)
			{
				s_subsystemAchievements.SetAllAchievementsCelebrationTriggered(true);
				FestivalCongratsShown = true;
				ShowAllAchievementsCongrats(player);
				return;
			}

			// Recuperación: felicitación ya mostrada pero la fiesta nunca arrancó
			// (se cerró el mundo durante los 5s del mensaje). Arrancar la fiesta ahora.
			if (!IsCelebrationActive)
			{
				StartCelebrationAfterCongrats(player);
			}
		}

		private static void ShowAllAchievementsCongrats(ComponentPlayer player)
		{
			s_congratsMessageInProgress = true;

			player.ComponentGui.DisplayLargeMessage(
				LanguageControl.Get("AchievementsMessages", 4),
				LanguageControl.Get("AchievementsMessages", 5),
				5f, 0f);
			var audio = player.Project.FindSubsystem<SubsystemAudio>(true);
			if (audio != null)
				audio.PlaySound("Audio/Death of King Gedol", 1f, 0f, player.ComponentBody.Position, 30f, false);

			// El sonido "Death of King Gedol" es una fanfarria larga (~8-10s).
			// Con 5.5s el sonido todavía ocupa el canal de audio y PlayMusic falla
			// silenciosamente (la fiesta arranca sin música). Necesitamos esperar
			// a que termine la fanfarria ANTES de arrancar la fiesta. 9.5s cubre el
			// sonido completo + el mensaje (5s) con margen de sobra, replicando el
			// comportamiento anterior que sí sonaba.
			WaitForCongratsMessageThenStartFestival(player, 9.5f);
		}

		private static void WaitForCongratsMessageThenStartFestival(ComponentPlayer player, float remainingSeconds)
		{
			if (player == null || player.Project == null) { s_congratsMessageInProgress = false; return; }
			if (IsCelebrationActive) { s_congratsMessageInProgress = false; return; }
			if (FestivalPlayed) { s_congratsMessageInProgress = false; return; }

			if (remainingSeconds <= 0f)
			{
				s_congratsMessageInProgress = false;
				StartCelebrationAfterCongrats(player);
				return;
			}

			GameManager.SyncDispatcher.Add(() =>
			{
				WaitForCongratsMessageThenStartFestival(player, remainingSeconds - Time.FrameDuration);
				return true;
			});
		}

		private static void StartCelebrationAfterCongrats(ComponentPlayer player)
		{
			if (player == null || player.Project == null) return;
			if (IsCelebrationActive) return;
			if (FestivalPlayed) return;

			// Forzar configuración por defecto para el AUTO-ARRANQUE tras la felicitación.
			// El usuario nunca pasó por el FestivalConfigDialog en esta ocasión, así que
			// cualquier False persistido en el XML de una sesión anterior (ej. tras un
			// replay con todo apagado) no debe silenciar ESTA fiesta.
			FestivalMusicEnabled = true;
			FestivalFireworksEnabled = true;
			FestivalDancesEnabled = true;

			// El botón de replay NO aparece ahora. Se activará cuando termine la fiesta.
			IsFestivalConfigPending = false;
			FestivalMusicMuted = false;
			RestartCelebration(player, s_celebrationMusic.Duration);
		}

		private static void StartCelebrationAfterDelay(ComponentPlayer player, float remainingSeconds)
		{
			if (player == null || player.Project == null) return;
			if (IsCelebrationActive) return;
			if (!IsFestivalConfigPending) return;
			if (remainingSeconds <= 0f)
			{
				IsFestivalConfigPending = false;
				FestivalMusicMuted = false;
				RestartCelebration(player, s_celebrationMusic.Duration);
				return;
			}
			GameManager.SyncDispatcher.Add(() => {
				StartCelebrationAfterDelay(player, remainingSeconds - Time.FrameDuration);
				return true;
			});
		}


		private static void RestartCelebration(ComponentPlayer player, double remainingSeconds)
		{
			if (player == null || player.Project == null) return;

			// Reiniciar estado para esta nueva continuación de la fiesta
			IsCelebrationActive = true;
			FestivalMusicMuted = false;
			FestivalPlayed = false;

			s_isGeneratingFireworks = FestivalFireworksEnabled;

			OnCelebrationStarted?.Invoke();

			double endTimeReal = Time.RealTime + remainingSeconds;

			if (s_subsystemAchievements != null)
				s_subsystemAchievements.SetCelebrationEndTime(endTimeReal);

			if (FestivalMusicEnabled)
				StartLoopingMusic(player, s_celebrationMusic.Path, (float)remainingSeconds, false);

			if (FestivalFireworksEnabled)
				StartContinuousFireworks(player, remainingSeconds);
			else
				StartCelebrationTimer(remainingSeconds);
		}



		private static void StartCelebrationTimer(double durationSeconds)
		{
			double endTime = Time.RealTime + durationSeconds;
			Action timer = null;
			timer = () =>
			{
				if (!IsCelebrationActive) return;

				if (Time.RealTime < endTime)
				{
					GameManager.SyncDispatcher.Add(() => { timer(); return true; });
					return;
				}

				IsCelebrationActive = false;
				FestivalMusicMuted = false;
				s_isGeneratingFireworks = false;
				FestivalPlayed = true;
				IsFestivalConfigPending = true;

				FestivalMusicEnabled = true;      // ← NUEVO
				FestivalFireworksEnabled = true;  // ← NUEVO
				FestivalDancesEnabled = true;     // ← NUEVO

				try { InGameMusicManager.FadeOutAndStop(); } catch { }

				OnCelebrationEnded?.Invoke();

				if (s_subsystemAchievements != null && s_subsystemAchievements.IsAllAchievementsCelebrationTriggered())
				{
					s_subsystemAchievements.SetAllAchievementsCelebrationTriggered(false);
					s_subsystemAchievements.SetCelebrationEndTime(0);
				}
			};

			GameManager.SyncDispatcher.Add(() => { timer(); return true; });
		}


		private static void StartLoopingMusic(ComponentPlayer player, string musicPath, float totalDurationSeconds, bool loop = true)
		{
			double endTime = Time.RealTime + totalDurationSeconds;
			bool firstPlay = true;
			double firstPlayTime = 0;
			bool musicEverPlaying = false;

			Action loopAction = null;
			loopAction = () => {
				// Si está en fade, REPROGRAMAR, no morir.
				if (InGameMusicManager.IsFadingOut)
				{
					GameManager.SyncDispatcher.Add(() => { loopAction(); return true; });
					return;
				}
				if (!IsCelebrationActive || FestivalMusicMuted || !FestivalMusicEnabled)
				{
					try { InGameMusicManager.StopMusic(); } catch { }
					return;
				}
				if (s_currentProject == null || Time.RealTime >= endTime)
				{
					// Fin por tiempo: cerrar fiesta bien, no dejarla colgada en activa.
					s_isGeneratingFireworks = false;
					IsCelebrationActive = false;
					FestivalPlayed = true;
					IsFestivalConfigPending = true;

					FestivalMusicEnabled = true;      // ← NUEVO
					FestivalFireworksEnabled = true;  // ← NUEVO
					FestivalDancesEnabled = true;     // ← NUEVO
					try { InGameMusicManager.FadeOutAndStop(); } catch { }
					OnCelebrationEnded?.Invoke();
					if (s_subsystemAchievements != null && s_subsystemAchievements.IsAllAchievementsCelebrationTriggered())
					{
						s_subsystemAchievements.SetAllAchievementsCelebrationTriggered(false);
						s_subsystemAchievements.SetCelebrationEndTime(0);
					}
					return;
				}
				if (InGameMusicManager.IsPaused)
				{
					GameManager.SyncDispatcher.Add(() => { loopAction(); return true; });
					return;
				}
				if (firstPlay)
				{
					InGameMusicManager.PlayMusic(musicPath, 0f, InGameMusicManager.MusicContext.Achievement);
					firstPlay = false;
					firstPlayTime = Time.RealTime;
					GameManager.SyncDispatcher.Add(() => { loopAction(); return true; });
					return;
				}

				// DEFENSA: si a los 2s PlayMusic no arrancó (canal ocupado por el sonido de
				// fanfarria, fade residual, etc.), reintentar. Solo actúa si NUNCA sonó todavía,
				// así que no hay riesgo de doble reproducción una vez que arranca.
				if (!musicEverPlaying && (Time.RealTime - firstPlayTime > 2.0))
				{
					InGameMusicManager.PlayMusic(musicPath, 0f, InGameMusicManager.MusicContext.Achievement);
					firstPlayTime = Time.RealTime;
					GameManager.SyncDispatcher.Add(() => { loopAction(); return true; });
					return;
				}

				if (InGameMusicManager.IsPlaying) musicEverPlaying = true;
				if (!loop)
				{
					// Gracia de 2s: justo después de PlayMusic, IsPlaying aún puede ser false mientras carga.
					// Solo declarar "terminó" si ya sonó alguna vez y pasaron 2s.
					bool musicEnded = musicEverPlaying && (Time.RealTime - firstPlayTime > 2.0) && (!InGameMusicManager.IsPlaying || InGameMusicManager.IsPlaybackComplete());
					if (musicEnded)
					{
						if (IsCelebrationActive || s_isGeneratingFireworks)
						{
							s_isGeneratingFireworks = false;
							IsCelebrationActive = false;
							FestivalPlayed = true;
							IsFestivalConfigPending = true;

							FestivalMusicEnabled = true;      // ← NUEVO
							FestivalFireworksEnabled = true;  // ← NUEVO
							FestivalDancesEnabled = true;     // ← NUEVO
							OnCelebrationEnded?.Invoke();
							if (s_subsystemAchievements != null && s_subsystemAchievements.IsAllAchievementsCelebrationTriggered())
							{
								s_subsystemAchievements.SetAllAchievementsCelebrationTriggered(false);
								s_subsystemAchievements.SetCelebrationEndTime(0);
							}
						}
						return;
					}
					GameManager.SyncDispatcher.Add(() => { loopAction(); return true; });
					return;
				}
				bool needsRestart = !InGameMusicManager.IsPlaying || InGameMusicManager.IsPlaybackComplete();
				if (needsRestart)
				{
					InGameMusicManager.PlayMusic(musicPath, 0f, InGameMusicManager.MusicContext.Achievement);
				}
				GameManager.SyncDispatcher.Add(() => { loopAction(); return true; });
			};
			loopAction();
		}

		private static void StartContinuousFireworks(ComponentPlayer player, double durationSeconds)
		{
			if (player == null || s_currentProject == null) return;

			double startTime = Time.RealTime;
			double endTime = startTime + durationSeconds;
			s_celebrationEndTime = endTime;
			double lastTime = Time.RealTime;

			// Cachear subsistemas usando s_currentProject (persiste incluso si el jugador muere)
			var subsystemTerrain = s_currentProject.FindSubsystem<SubsystemTerrain>(true);
			var subsystemProjectiles = s_currentProject.FindSubsystem<SubsystemProjectiles>(true);

			Action generateFireworks = null;
			generateFireworks = () =>
			{
				// ========== VERIFICACIÓN DE SEGURIDAD ==========
				// Si la celebración fue cancelada (ej: al crear un mundo nuevo), detener inmediatamente
				// Esto protege contra acciones ya encoladas en el dispatcher que intentarían continuar
				if (!s_isGeneratingFireworks || !IsCelebrationActive)
				{
					return;
				}
				// ========== FIN VERIFICACIÓN ==========

				if (s_currentProject == null) return;

				double currentTime = Time.RealTime;
				// Calcular dt real (cap a 100ms para evitar spikes)
				float dt = Math.Min((float)(currentTime - lastTime), 0.1f);
				lastTime = currentTime;


				if (currentTime >= endTime)
				{
					// Terminar celebración
					s_isGeneratingFireworks = false;
					InGameMusicManager.FadeOutAndStop();
					IsCelebrationActive = false;

					FestivalMusicMuted = false;
					FestivalPlayed = true;
					IsFestivalConfigPending = true;

					FestivalMusicEnabled = true;      // ← NUEVO
					FestivalFireworksEnabled = true;  // ← NUEVO
					FestivalDancesEnabled = true;     // ← NUEVO
					OnCelebrationEnded?.Invoke();

					if (s_subsystemAchievements != null && s_subsystemAchievements.IsAllAchievementsCelebrationTriggered())
					{
						s_subsystemAchievements.SetAllAchievementsCelebrationTriggered(false);
						s_subsystemAchievements.SetCelebrationEndTime(0);
					}

					Action fadeLoop = null;
					fadeLoop = () => {
						InGameMusicManager.Update();
						if (InGameMusicManager.IsFadingOut)
						{
							GameManager.SyncDispatcher.Add(() => { fadeLoop(); return true; });
						}
					};
					fadeLoop();
					return;
				}

				float timeLeft = (float)(endTime - currentTime);

				// === FÓRMULA DEL ORIGINAL ADAPTADA ===
				float intensity;
				if (timeLeft < 30f)
				{
					// Últimos 30 segundos: máxima intensidad
					intensity = 20f;
				}
				else if (timeLeft > durationSeconds - 30f)
				{
					// Primeros 30 segundos: intensidad alta ascendente
					float progress = (float)(durationSeconds - timeLeft) / 30f;
					intensity = MathUtils.Lerp(3f, 12f, 0.5f * MathF.Sin(progress * MathF.PI) + 0.5f);
				}
				else
				{
					// Durante la celebración: onda senoidal entre 1 y 7 (igual que el original)
					intensity = MathUtils.Lerp(1f, 7f, 0.5f * MathF.Sin(0.25f * timeLeft) + 0.5f);
				}

				if (s_fireworkRandom.Float(0f, 1f) < intensity * dt && IsGameActiveForCelebration())
				{
					SpawnRandomFireworkWithRaycast(subsystemTerrain, subsystemProjectiles);
				}

				GameManager.SyncDispatcher.Add(() => { generateFireworks(); return true; });
			};

			generateFireworks();
		}

		private static void SpawnRandomFireworkWithRaycast(SubsystemTerrain subsystemTerrain, SubsystemProjectiles subsystemProjectiles)
		{
			if (s_currentProject == null) return;
			if (subsystemTerrain == null || subsystemProjectiles == null) return;

			// Obtener posición de cualquier jugador (vivo o muerto, el cuerpo sigue ahí por CorpseDuration)
			Vector3 playerPos = Vector3.Zero;
			var playersSubsystem = s_currentProject.FindSubsystem<SubsystemPlayers>(true);
			if (playersSubsystem != null)
			{
				// Primero intentar con un jugador vivo
				foreach (var p in playersSubsystem.ComponentPlayers)
				{
					if (p != null && p.ComponentBody != null && p.ComponentHealth.Health > 0f)
					{
						playerPos = p.ComponentBody.Position;
						break;
					}
				}
				// Si no hay jugadores vivos, usar el primer jugador (su cuerpo sigue existiendo durante CorpseDuration)
				if (playerPos == Vector3.Zero && playersSubsystem.ComponentPlayers.Count > 0)
				{
					var firstPlayer = playersSubsystem.ComponentPlayers[0];
					if (firstPlayer?.ComponentBody != null)
					{
						playerPos = firstPlayer.ComponentBody.Position;
					}
				}
			}

			if (playerPos == Vector3.Zero) return;

			// === IGUAL QUE EL ORIGINAL: vector2 aleatorio entre 35-50 de distancia ===
			Vector2 offset = s_fireworkRandom.Vector2(35f, 50f);
			Vector3 targetPos = playerPos + new Vector3(offset.X, 0f, offset.Y);

			// === IGUAL QUE EL ORIGINAL: raycast desde arriba para encontrar posición de lanzamiento ===
			TerrainRaycastResult? raycastResult = subsystemTerrain.Raycast(
				new Vector3(targetPos.X, 120f, targetPos.Z),
				new Vector3(targetPos.X, 40f, targetPos.Z),
				false, true, null);

			if (raycastResult == null) return;

			// Preparar datos del bloque de fuegos artificiales
			int data = 0;
			data = FireworksBlock.SetShape(data, (FireworksBlock.Shape)s_fireworkRandom.Int(0, 7));
			data = FireworksBlock.SetColor(data, s_fireworkRandom.Int(0, 7));
			data = FireworksBlock.SetAltitude(data, s_fireworkRandom.Int(0, 1));
			data = FireworksBlock.SetFlickering(data, s_fireworkRandom.Float(0f, 1f) < 0.25f);
			int value = Terrain.MakeBlockValue(215, 0, data);

			// Posición de lanzamiento (un bloque arriba del punto de impacto)
			TerrainRaycastResult result = raycastResult.Value;
			Vector3 launchPos = new Vector3(
				(float)result.CellFace.Point.X,
				(float)result.CellFace.Point.Y + 1,
				(float)result.CellFace.Point.Z);

			// === IGUAL QUE EL ORIGINAL: velocidad aleatoria ===
			Vector3 velocity = new Vector3(
				s_fireworkRandom.Float(-3f, 3f),
				45f,
				s_fireworkRandom.Float(-3f, 3f));

			subsystemProjectiles.FireProjectile(value, launchPos, velocity, Vector3.Zero, null);
		}

		private static void ScheduleFireworksAndStopMusic(ComponentPlayer player, double durationSeconds = 150.0)
		{
			StartContinuousFireworks(player, durationSeconds);
		}

		private static void SpawnRandomFirework(ComponentPlayer player)
		{
			if (player == null || player.Project == null) return;

			var subsystemTerrain = player.Project.FindSubsystem<SubsystemTerrain>(true);
			var subsystemProjectiles = player.Project.FindSubsystem<SubsystemProjectiles>(true);

			if (subsystemProjectiles == null) return;

			Vector3 playerPos = player.ComponentBody.Position;

			// Usar el mismo approach con raycast si hay terreno
			if (subsystemTerrain != null)
			{
				Vector2 offset = s_fireworkRandom.Vector2(15f, 30f);
				Vector3 targetPos = playerPos + new Vector3(offset.X, 0f, offset.Y);

				TerrainRaycastResult? raycastResult = subsystemTerrain.Raycast(
					new Vector3(targetPos.X, 120f, targetPos.Z),
					new Vector3(targetPos.X, 40f, targetPos.Z),
					false, true, null);

				if (raycastResult != null)
				{
					int data = 0;
					data = FireworksBlock.SetShape(data, (FireworksBlock.Shape)s_fireworkRandom.Int(0, 7));
					data = FireworksBlock.SetColor(data, s_fireworkRandom.Int(0, 7));
					data = FireworksBlock.SetAltitude(data, s_fireworkRandom.Int(0, 1));
					data = FireworksBlock.SetFlickering(data, s_fireworkRandom.Float(0f, 1f) < 0.25f);
					int value = Terrain.MakeBlockValue(215, 0, data);

					TerrainRaycastResult result = raycastResult.Value;
					Vector3 raycastLaunchPos = new Vector3(
						(float)result.CellFace.Point.X,
						(float)result.CellFace.Point.Y + 1,
						(float)result.CellFace.Point.Z);

					Vector3 velocity = new Vector3(
						s_fireworkRandom.Float(-3f, 3f),
						45f,
						s_fireworkRandom.Float(-3f, 3f));

					subsystemProjectiles.FireProjectile(value, raycastLaunchPos, velocity, Vector3.Zero, null);
					return;
				}
			}

			// Fallback: método original sin raycast
			float angle = s_fireworkRandom.Float(0f, MathF.PI * 2);
			float radius = s_fireworkRandom.Float(15f, 30f);
			float dx = MathF.Cos(angle) * radius;
			float dz = MathF.Sin(angle) * radius;
			Vector3 fallbackLaunchPos = new Vector3(playerPos.X + dx, playerPos.Y + 0.5f, playerPos.Z + dz);

			int data2 = 0;
			data2 = FireworksBlock.SetShape(data2, (FireworksBlock.Shape)s_fireworkRandom.Int(0, 7));
			data2 = FireworksBlock.SetColor(data2, s_fireworkRandom.Int(0, 7));
			data2 = FireworksBlock.SetAltitude(data2, s_fireworkRandom.Int(0, 1));
			data2 = FireworksBlock.SetFlickering(data2, s_fireworkRandom.Float(0f, 1f) < 0.25f);
			int value2 = Terrain.MakeBlockValue(215, 0, data2);

			Vector3 velocity2 = new Vector3(s_fireworkRandom.Float(-3f, 3f), 45f, s_fireworkRandom.Float(-3f, 3f));
			subsystemProjectiles.FireProjectile(value2, fallbackLaunchPos, velocity2, Vector3.Zero, null);
		}

		public static bool ClaimAchievementReward(ComponentPlayer player, int achievementNumber, int rewardAmount)
		{
			if (s_subsystemAchievements == null) return false;
			if (!s_subsystemAchievements.IsAchievementUnlocked(achievementNumber)) return false;
			if (s_subsystemAchievements.IsRewardClaimed(achievementNumber)) return false;

			IInventory inventory = player.ComponentMiner.Inventory;
			if (inventory == null) return false;

			Block nuclearCoinBlock = BlocksManager.GetBlock<NuclearCoinBlock>(false, false);
			if (nuclearCoinBlock == null) return false;

			int coinValue = nuclearCoinBlock.BlockIndex;
			int remaining = rewardAmount;

			while (remaining > 0)
			{
				int slot = ComponentInventoryBase.FindAcquireSlotForItem(inventory, coinValue);
				if (slot < 0)
				{
					player.ComponentGui.DisplaySmallMessage(LanguageControl.Get("AchievementsMessages", 2), Color.Red, false, true);
					return false;
				}
				int capacity = inventory.GetSlotCapacity(slot, coinValue);
				int existing = inventory.GetSlotCount(slot);
				int canAdd = Math.Min(capacity - existing, remaining);
				if (canAdd <= 0) continue;

				inventory.AddSlotItems(slot, coinValue, canAdd);
				remaining -= canAdd;
			}

			s_subsystemAchievements.ClaimReward(achievementNumber);
			return true;
		}

		public static void UnlockAchievementStatic(ComponentPlayer player, int achievementNumber, string achievementId, string displayName)
		{
			if (s_subsystemAchievements == null) return;
			if (s_subsystemAchievements.IsAchievementUnlocked(achievementNumber)) return;

			s_subsystemAchievements.UnlockAchievement(achievementNumber, achievementId);

			int reward = GetRewardForAchievement(achievementNumber);

			string title = GetAchievementTitle(achievementNumber);
			if (string.IsNullOrEmpty(title)) title = displayName;

			player.ComponentGui.DisplayLargeMessage(
				string.Format(LanguageControl.Get("AchievementsMessages", 0), title),
				string.Format(LanguageControl.Get("AchievementsMessages", 1), reward),
				4f, 0f);

			var audio = player.Project.FindSubsystem<SubsystemAudio>(true);
			if (audio != null)
				audio.PlaySound("Audio/pump it up", 1f, 0f, player.ComponentBody.Position, 10f, false);

			// Programar la verificación después de 8 segundos
			var time = player.Project.FindSubsystem<SubsystemTime>(true);
			time.QueueGameTimeDelayedExecution(time.GameTime + 8.0, () => CheckAndTriggerAllAchievements(player));
		}

		private static bool IsGameActiveForCelebration()
		{
			// InGameMusicManager.Update() maneja la pausa automáticamente
			// Solo verificar que no esté en pausa (lo cual ya implica estar en GameScreen)
			return !InGameMusicManager.IsPaused;
		}

		/// <summary>
		/// Verifica todos los contadores cargados desde el XML del mundo contra los
		/// umbrales de logros. Si un contador supera un umbral pero el logro no está
		/// desbloqueado, lo desbloquea con notificación + sonido.
		/// Esto cubre el caso en que el usuario edita manualmente el XML del mundo.
		/// </summary>
		public static void CheckLoadedCounters()
		{
			if (s_subsystemAchievements == null || s_currentProject == null) return;
			var players = s_currentProject.FindSubsystem<SubsystemPlayers>(true);
			if (players == null) return;

			foreach (var player in players.ComponentPlayers)
			{
				if (player == null) continue;
				CheckLoadedCountersForPlayer(player);
			}
		}

		private static void CheckLoadedCountersForPlayer(ComponentPlayer player)
		{
			if (player == null || s_subsystemAchievements == null) return;
			int idx = player.PlayerData.PlayerIndex;

			// ========== INFECTADOS ==========
			int infectedKills = s_subsystemAchievements.GetInfectedKills(idx);
			if (infectedKills > 0 && !s_subsystemAchievements.IsAchievementUnlocked(2))
				UnlockAchievement(player, 2, "KillInfected", LanguageControl.Get(AchievementsWidget.fName, 8));
			if (infectedKills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(16))
				UnlockAchievement(player, 16, "Kill10Infected", LanguageControl.Get(AchievementsWidget.fName, 36));
			if (infectedKills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(17))
				UnlockAchievement(player, 17, "Kill50Infected", LanguageControl.Get(AchievementsWidget.fName, 38));
			if (infectedKills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(18))
				UnlockAchievement(player, 18, "Kill100Infected", LanguageControl.Get(AchievementsWidget.fName, 40));

			// ========== TANKS ==========
			int tankKills = s_subsystemAchievements.GetTankKills(idx);
			if (tankKills > 0 && !s_subsystemAchievements.IsAchievementUnlocked(1))
				UnlockAchievement(player, 1, "KillTank", LanguageControl.Get(AchievementsWidget.fName, 6));
			if (tankKills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(22))
				UnlockAchievement(player, 22, "Kill10Tanks", LanguageControl.Get(AchievementsWidget.fName, 48));
			if (tankKills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(23))
				UnlockAchievement(player, 23, "Kill50Tanks", LanguageControl.Get(AchievementsWidget.fName, 50));
			if (tankKills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(24))
				UnlockAchievement(player, 24, "Kill100Tanks", LanguageControl.Get(AchievementsWidget.fName, 52));

			// ========== BOSSES ==========
			int bossKills = s_subsystemAchievements.GetBossKills(idx);
			if (bossKills > 0 && !s_subsystemAchievements.IsAchievementUnlocked(15))
				UnlockAchievement(player, 15, "KillBoss", LanguageControl.Get(AchievementsWidget.fName, 34));
			if (bossKills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(19))
				UnlockAchievement(player, 19, "Kill10Bosses", LanguageControl.Get(AchievementsWidget.fName, 42));
			if (bossKills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(20))
				UnlockAchievement(player, 20, "Kill50Bosses", LanguageControl.Get(AchievementsWidget.fName, 44));
			if (bossKills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(21))
				UnlockAchievement(player, 21, "Kill100Bosses", LanguageControl.Get(AchievementsWidget.fName, 46));

			// ========== GHOSTS ==========
			int ghostKills = s_subsystemAchievements.GetGhostKills(idx);
			if (ghostKills > 0 && !s_subsystemAchievements.IsAchievementUnlocked(4))
				UnlockAchievement(player, 4, "KillGhost", LanguageControl.Get(AchievementsWidget.fName, 12));
			if (ghostKills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(25))
				UnlockAchievement(player, 25, "Kill10Ghosts", LanguageControl.Get(AchievementsWidget.fName, 54));
			if (ghostKills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(26))
				UnlockAchievement(player, 26, "Kill50Ghosts", LanguageControl.Get(AchievementsWidget.fName, 56));
			if (ghostKills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(27))
				UnlockAchievement(player, 27, "Kill100Ghosts", LanguageControl.Get(AchievementsWidget.fName, 58));

			// ========== GHOST TANKS ==========
			int ghostTankKills = s_subsystemAchievements.GetGhostTankKills(idx);
			if (ghostTankKills > 0 && !s_subsystemAchievements.IsAchievementUnlocked(5))
				UnlockAchievement(player, 5, "KillGhostTank", LanguageControl.Get(AchievementsWidget.fName, 14));
			if (ghostTankKills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(28))
				UnlockAchievement(player, 28, "Kill10GhostTanks", LanguageControl.Get(AchievementsWidget.fName, 60));
			if (ghostTankKills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(29))
				UnlockAchievement(player, 29, "Kill50GhostTanks", LanguageControl.Get(AchievementsWidget.fName, 62));
			if (ghostTankKills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(30))
				UnlockAchievement(player, 30, "Kill100GhostTanks", LanguageControl.Get(AchievementsWidget.fName, 64));

			// ========== BANDITS ==========
			int banditKills = s_subsystemAchievements.GetBanditKills(idx);
			if (banditKills > 0 && !s_subsystemAchievements.IsAchievementUnlocked(3))
				UnlockAchievement(player, 3, "KillBandit", LanguageControl.Get(AchievementsWidget.fName, 10));
			if (banditKills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(31))
				UnlockAchievement(player, 31, "Kill10Bandits", LanguageControl.Get(AchievementsWidget.fName, 66));
			if (banditKills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(32))
				UnlockAchievement(player, 32, "Kill50Bandits", LanguageControl.Get(AchievementsWidget.fName, 68));
			if (banditKills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(33))
				UnlockAchievement(player, 33, "Kill100Bandits", LanguageControl.Get(AchievementsWidget.fName, 70));

			// ========== HEALS ==========
			int heals = s_subsystemAchievements.GetHeals(idx);
			if (heals >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(34))
				UnlockAchievement(player, 34, "Heal10", LanguageControl.Get(AchievementsWidget.fName, 72));
			if (heals >= 25 && !s_subsystemAchievements.IsAchievementUnlocked(35))
				UnlockAchievement(player, 35, "Heal25", LanguageControl.Get(AchievementsWidget.fName, 74));
			if (heals >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(75))
				UnlockAchievement(player, 75, "Heal50", LanguageControl.Get(AchievementsWidget.fName, 146));
			if (heals >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(36))
				UnlockAchievement(player, 36, "Heal100", LanguageControl.Get(AchievementsWidget.fName, 76));

			// ========== PIRATE KILLS ==========
			int pirateKills = s_subsystemAchievements.GetPirateKills(idx);
			if (pirateKills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(38))
				UnlockAchievement(player, 38, "Kill10Pirates", LanguageControl.Get(AchievementsWidget.fName, 80));
			if (pirateKills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(39))
				UnlockAchievement(player, 39, "Kill50Pirates", LanguageControl.Get(AchievementsWidget.fName, 82));
			if (pirateKills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(40))
				UnlockAchievement(player, 40, "Kill100Pirates", LanguageControl.Get(AchievementsWidget.fName, 84));

			// ========== FLYING ==========
			int flyingKills = s_subsystemAchievements.GetFlyingKills(idx);
			if (flyingKills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(44))
				UnlockAchievement(player, 44, "Kill10Flying", LanguageControl.Get(AchievementsWidget.fName, 92));
			if (flyingKills >= 25 && !s_subsystemAchievements.IsAchievementUnlocked(45))
				UnlockAchievement(player, 45, "Kill25Flying", LanguageControl.Get(AchievementsWidget.fName, 94));
			if (flyingKills >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(46))
				UnlockAchievement(player, 46, "Kill50Flying", LanguageControl.Get(AchievementsWidget.fName, 96));
			if (flyingKills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(47))
				UnlockAchievement(player, 47, "Kill100Flying", LanguageControl.Get(AchievementsWidget.fName, 98));

			// ========== BOOMERS ==========
			int boomerKills = s_subsystemAchievements.GetBoomerKills(idx);
			if (boomerKills >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(48))
				UnlockAchievement(player, 48, "Kill10Boomers", LanguageControl.Get(AchievementsWidget.fName, 100));
			if (boomerKills >= 25 && !s_subsystemAchievements.IsAchievementUnlocked(49))
				UnlockAchievement(player, 49, "Kill25Boomers", LanguageControl.Get(AchievementsWidget.fName, 102));
			if (boomerKills >= 55 && !s_subsystemAchievements.IsAchievementUnlocked(50))
				UnlockAchievement(player, 50, "Kill55Boomers", LanguageControl.Get(AchievementsWidget.fName, 104));
			if (boomerKills >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(51))
				UnlockAchievement(player, 51, "Kill100Boomers", LanguageControl.Get(AchievementsWidget.fName, 106));

			// ========== NORMAL TAMES ==========
			int normalTames = s_subsystemAchievements.GetNormalTames(idx);
			if (normalTames >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(57))
				UnlockAchievement(player, 57, "TameNormal10", LanguageControl.Get(AchievementsWidget.fName, 110));
			if (normalTames >= 25 && !s_subsystemAchievements.IsAchievementUnlocked(58))
				UnlockAchievement(player, 58, "TameNormal25", LanguageControl.Get(AchievementsWidget.fName, 112));
			if (normalTames >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(59))
				UnlockAchievement(player, 59, "TameNormal50", LanguageControl.Get(AchievementsWidget.fName, 114));
			if (normalTames >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(60))
				UnlockAchievement(player, 60, "TameNormal100", LanguageControl.Get(AchievementsWidget.fName, 116));

			// ========== BOSS TAMES ==========
			int bossTames = s_subsystemAchievements.GetBossTames(idx);
			if (bossTames >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(61))
				UnlockAchievement(player, 61, "TameBoss10", LanguageControl.Get(AchievementsWidget.fName, 118));
			if (bossTames >= 25 && !s_subsystemAchievements.IsAchievementUnlocked(62))
				UnlockAchievement(player, 62, "TameBoss25", LanguageControl.Get(AchievementsWidget.fName, 120));
			if (bossTames >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(63))
				UnlockAchievement(player, 63, "TameBoss50", LanguageControl.Get(AchievementsWidget.fName, 122));
			if (bossTames >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(64))
				UnlockAchievement(player, 64, "TameBoss100", LanguageControl.Get(AchievementsWidget.fName, 124));

			// ========== GHOST TAMES ==========
			int ghostTames = s_subsystemAchievements.GetGhostTames(idx);
			if (ghostTames >= 10 && !s_subsystemAchievements.IsAchievementUnlocked(65))
				UnlockAchievement(player, 65, "TameGhost10", LanguageControl.Get(AchievementsWidget.fName, 126));
			if (ghostTames >= 25 && !s_subsystemAchievements.IsAchievementUnlocked(66))
				UnlockAchievement(player, 66, "TameGhost25", LanguageControl.Get(AchievementsWidget.fName, 128));
			if (ghostTames >= 50 && !s_subsystemAchievements.IsAchievementUnlocked(67))
				UnlockAchievement(player, 67, "TameGhost50", LanguageControl.Get(AchievementsWidget.fName, 130));
			if (ghostTames >= 100 && !s_subsystemAchievements.IsAchievementUnlocked(68))
				UnlockAchievement(player, 68, "TameGhost100", LanguageControl.Get(AchievementsWidget.fName, 132));
		}

		public static void CancelFestival()
		{
			if (!IsCelebrationActive) return;
			IsCelebrationActive = false;
			s_isGeneratingFireworks = false;
			FestivalMusicMuted = false;
			FestivalPlayed = true;
			try { InGameMusicManager.FadeOutAndStop(); } catch { }
			OnCelebrationEnded?.Invoke();
			if (s_subsystemAchievements != null)
			{
				s_subsystemAchievements.SetAllAchievementsCelebrationTriggered(false);
				s_subsystemAchievements.SetCelebrationEndTime(0);
			}
		}
	}
}
