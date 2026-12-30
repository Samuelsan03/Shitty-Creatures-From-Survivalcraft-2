using System;
using System.Collections.Generic;
using System.Linq;
using System.Timers;
using Engine;
using Engine.Graphics;
using GameEntitySystem;
using TemplatesDatabase;
using static Game.SubsystemGreenNightSky;

namespace Game
{
	public class SubsystemZombiesSpawn : Subsystem, IUpdateable
	{
		// Dependencias
		private SubsystemBanditInvasion m_subsystemBanditInvasion;
		private SubsystemBlockEntities m_subsystemBlockEntities;
		private SubsystemGreenNightSky m_subsystemGreenNightSky;
		private SubsystemCreatureSpawn m_subsystemCreatureSpawn;
		private SubsystemSpawn m_subsystemSpawn;
		private SubsystemTimeOfDay m_subsystemTimeOfDay;
		private SubsystemGameInfo m_subsystemGameInfo;
		private SubsystemPlayers m_subsystemPlayers;
		private SubsystemGameWidgets m_subsystemGameWidgets;
		private SubsystemBodies m_subsystemBodies;
		private SubsystemTerrain m_subsystemTerrain;
		private SubsystemTime m_subsystemTime;
		private SubsystemSeasons m_subsystemSeasons;
		private SubsystemSky m_subsystemSky;
		private SubsystemAudio m_subsystemAudio;
		private Random m_random = new Random();

		public bool IsSpecialWaveActive => m_specialWaveActive;

		public bool IsFinalWave => m_currentWave == MaxWave;

		private List<WavesData.WaveEntry> m_specialWaveEntries;
		private bool m_specialWaveActive = false;

		// ===== PROPIEDADES PÚBLICAS PARA DIÁLOGOS Y COMPONENTES =====
		public bool HasExtremeCompleted => m_extremeCompletionDialogShown;
		public bool HasAcceptedImpossibleChallenge => m_hasAcceptedImpossibleChallenge;
		public bool ImpossibleBlockDisabledForAllies { get; set; } = false;

		private bool m_extremeCompletionDialogShown = false;
		private bool m_hasAcceptedImpossibleChallenge = false;

		public void ForceUpdateDifficultyLabel()
		{
			if (m_difficultyLabel == null) return;
			string difficultyText = GetDifficultyLocalizedName();
			string format = LanguageControl.Get("ZombiesSpawn", "CurrentDifficulty");
			m_difficultyLabel.Text = string.Format(format, difficultyText);
		}

		public void ResetWaves()
		{
			m_currentWave = 1;
			SetCurrentWave(1);
			m_hasSpawnedBossThisNight = false;
			m_bossBattleActive = false;
			m_bossSpawnDelayed = false;
			m_bossQueue.Clear();
			m_currentBossEntity = null;
			ImpossibleBlockDisabledForAllies = false;
		}

		public void SetAcceptedImpossibleChallenge(bool accepted)
		{
			m_hasAcceptedImpossibleChallenge = accepted;
		}

		// Flag para indicar que el bloqueo de Impossible está desactivado para aliados
		private bool m_hasShownUnlockMessage = false;

		// ===== RETRASO DE SPAWN AL INICIO DE NOCHE VERDE =====
		private float m_greenNightSpawnDelayTimer = 0f;
		private bool m_greenNightSpawnDelayActive = false;
		private const float GreenNightSpawnDelaySeconds = 5f;
		// ===== FIN RETRASO DE SPAWN =====

		// ===== SPAWN DE JEFES A MEDIANOCHE (OLEADAS NORMALES) =====
		private bool m_midnightBossesSpawnedThisNight = false;
		private float m_lastTimeOfDay = 0f;
		private const float MidnightDetectionTolerance = 0.005f;
		// ===== FIN SPAWN DE JEFES A MEDIANOCHE =====

		private bool m_nightEndProcessed;

		// ===== SPAWN DE ZOMBIS MONTADOS =====
		private const bool MountedZombiesEnabled = false;
		private float m_horseMountProbability = 0.1f;
		private float m_bearMountProbability = 0.3f;
		private float m_flyMountProbability = 0.3f;
		private const float MountedSpawnProbability = 0.2f;

		private static readonly HashSet<string> MountableHorseTemplates = new HashSet<string>
		{
			"Horse_Black_Saddled",
			"Horse_Palomino_Saddled",
			"Camel_Saddled",
			"Horse_Chestnut_Saddled",
			"Horse_White_Saddled",
			"Donkey_Saddled",
			"Horse_Bay_Saddled"
		};

		// ===== LÍMITES DE SPAWN (valores fijos, como SubsystemCreatureSpawn) =====
		private const int MaxCreaturesPerArea = 60;
		private const int MaxGlobalCreatures = 80;
		private const int MaxSpawnsPerFrame = 3;
		private const int GroupSpawnCount = 2;
		private const float BaseSpawnInterval = 2.5f;

		// Datos de oleadas
		private Dictionary<int, List<WavesData.WaveEntry>> m_waves = new Dictionary<int, List<WavesData.WaveEntry>>();
		private int m_currentWave = 1;
		private List<WavesData.WaveEntry> m_currentWaveEntries;

		// Control de spawn (noche verde)
		private float m_spawnTimer;
		private float m_spawnInterval = BaseSpawnInterval;

		public event Action<int, int> WaveAdvanced;

		// ===== SISTEMA DE SPAWN DE ESQUELETOS =====
		private List<SpawnChunk> m_skeletonNewSpawnChunks = new List<SpawnChunk>();
		private List<SpawnChunk> m_skeletonSpawnChunks = new List<SpawnChunk>();

		// Spawn NORMAL - 100% de noche
		private const int SkeletonNormalTotalLimit = 8;
		private const int SkeletonNormalAreaLimit = 1;
		private const int SkeletonNormalNewChunkAttempts = 3;
		private const float SkeletonNormalSuitability = 1.0f;

		// Spawn CONSTANTE - 50% de noche
		private const int SkeletonConstantTotalLimitNormal = 3;
		private const int SkeletonConstantTotalLimitChallenging = 5;
		private const int SkeletonConstantAreaLimit = 1;
		private const float SkeletonConstantAreaRadius = 32f;
		private const int SkeletonConstantChunkAttempts = 1;
		private const float SkeletonConstantSuitability = 0.5f;

		private const float NightLightThreshold = 0.1f;
		private const string SkeletonTemplateName = "HumanoidSkeleton";

		private float m_constantSpawnCooldown;
		private const float ConstantSpawnCooldownTime = 15f;

		private bool m_letterWarSpawned;
		private const string LetterWarBlockName = "LetterWarBlock";

		private DynamicArray<ComponentBody> m_tempBodiesArray = new DynamicArray<ComponentBody>();
		// ===== FIN SISTEMA DE SPAWN DE ESQUELETOS =====

		// ===== SISTEMA DE SPAWN DE INFECTED SPIDER (SOLO SUPERFICIE) =====
		private const string InfectedSpiderTemplateName = "InfectedSpider";

		// Spawn NORMAL SUPERFICIE - noche (independiente de SkeletonSpawnEnabled)
		private const int SpiderNormalTotalLimit = 5;
		private const int SpiderNormalAreaLimit = 1;
		private const int SpiderNormalNewChunkAttempts = 2;
		private const float SpiderNormalSuitability = 0.8f;

		// Spawn CONSTANTE SUPERFICIE - noche
		private const int SpiderConstantTotalLimitNormal = 2;
		private const int SpiderConstantTotalLimitChallenging = 3;
		private const int SpiderConstantAreaLimit = 1;
		private const float SpiderConstantAreaRadius = 32f;
		private const int SpiderConstantChunkAttempts = 1;
		private const float SpiderConstantSuitability = 0.4f;

		private float m_spiderConstantSpawnCooldown;
		private const float SpiderConstantSpawnCooldownTime = 18f;
		// ===== FIN SISTEMA DE SPAWN DE INFECTED SPIDER =====

		// Estado de jefes
		private bool m_bossBattleActive;
		private Queue<string> m_bossQueue = new Queue<string>();
		private Entity m_currentBossEntity;
		private bool m_hasSpawnedBossThisNight;
		private bool m_bossSpawnDelayed = false;
		private float m_bossSpawnDelayTimer = 0f;
		private const float BossSpawnDelay = 0.5f;

		// Control de avance de oleada
		private bool m_wasGreenNightActive;
		private bool m_isAdvancingWave = false;

		// Control de mensaje de desbloqueo
		private bool m_hasShownUnlockMessageLocal = false;

		// Label estático para la cuenta regresiva
		private LabelWidget m_countdownLabel;
		private LabelWidget m_difficultyLabel;
		private bool m_labelInitialized = false;

		// Flag para indicar que necesitamos verificar el estado del jefe al cargar
		private bool m_needsBossStateVerification = false;

		// Listas estáticas de templates
		private static readonly HashSet<string> BossTemplates = new HashSet<string>
		{
			"Tank1", "Tank2", "Tank3",
			"TankGhost1", "TankGhost2", "TankGhost3",
			"MachineGunInfected", "FlyingInfectedBoss", "FrozenTank", "FrozenTankGhost"
		};

		private static readonly HashSet<string> MiniBossTemplates = new HashSet<string>
		{
			"InfectedBear", "InfectedWildboar"
		};

		private static readonly HashSet<string> FlyingTemplates = new HashSet<string>
		{
			"InfectedFly1", "InfectedFly2", "InfectedFly3",
			"FlyingInfectedBoss", "InfectedBird"
		};

		private static readonly HashSet<string> ColdOnlyTemplates = new HashSet<string>
		{
			"InfectedFreezer",
			"BoomerFrozen",
			"FrozenGhost",
			"FrozenGhostBoomer",
			"FrozenTankGhost",
			"FrozenTank"
		};

		// Lista de bloques PERMITIDOS para spawnear
		private HashSet<int> m_allowedBlockIndices = new HashSet<int>();

		// ===== OPTIMIZACIÓN: CACHÉ DE CONTADORES =====
		private int m_cachedSkeletonCount = 0;
		private int m_cachedSpiderCount = 0;
		private float m_cacheUpdateTimer = 0f;
		private const float CacheUpdateInterval = 2f;

		// ===== OPTIMIZACIÓN: PESOS ACUMULADOS =====
		private Dictionary<int, int[]> m_waveCumulativeWeights = new Dictionary<int, int[]>();

		// ===== OPTIMIZACIÓN: ÍNDICE DE CHUNKS =====
		private int m_skeletonNewChunkIndex = 0;

		public UpdateOrder UpdateOrder => UpdateOrder.Default;
		public static SubsystemZombiesSpawn Instance { get; private set; }
		public int MaxWave => m_waves.Keys.Max();
		public bool IsAllWavesCompleted => m_currentWave >= MaxWave && !m_bossBattleActive;

		// ==========================================
		// LOAD
		// ==========================================
		public override void Load(ValuesDictionary valuesDictionary)
		{
			m_nightEndProcessed = false;

			m_subsystemGreenNightSky = Project.FindSubsystem<SubsystemGreenNightSky>(true);
			if (m_subsystemGreenNightSky != null)
			{
				m_subsystemGreenNightSky.NaturalNightEnded += OnNaturalNightEnded;
			}

			m_subsystemCreatureSpawn = Project.FindSubsystem<SubsystemCreatureSpawn>(true);
			m_subsystemSpawn = Project.FindSubsystem<SubsystemSpawn>(true);
			m_subsystemTimeOfDay = Project.FindSubsystem<SubsystemTimeOfDay>(true);
			m_subsystemGameInfo = Project.FindSubsystem<SubsystemGameInfo>(true);
			m_subsystemPlayers = Project.FindSubsystem<SubsystemPlayers>(true);
			m_subsystemGameWidgets = Project.FindSubsystem<SubsystemGameWidgets>(true);
			m_subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);
			m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemSeasons = Project.FindSubsystem<SubsystemSeasons>(true);
			m_subsystemBlockEntities = Project.FindSubsystem<SubsystemBlockEntities>(true);
			m_subsystemSky = Project.FindSubsystem<SubsystemSky>(true);
			m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
			m_subsystemBanditInvasion = Project.FindSubsystem<SubsystemBanditInvasion>(false);

			m_letterWarSpawned = valuesDictionary.GetValue<bool>("LetterWarSpawned", false);
			m_hasShownUnlockMessageLocal = valuesDictionary.GetValue<bool>("HasShownUnlockMessage", false);
			m_midnightBossesSpawnedThisNight = valuesDictionary.GetValue<bool>("MidnightBossesSpawnedThisNight", false);
			ImpossibleBlockDisabledForAllies = valuesDictionary.GetValue<bool>("ImpossibleBlockDisabledForAllies", false);
			m_specialWaveActive = valuesDictionary.GetValue<bool>("SpecialWaveActive", false);
			m_lastTimeOfDay = m_subsystemTimeOfDay.TimeOfDay;

			if (m_subsystemSpawn != null)
			{
				m_subsystemSpawn.SpawningChunk += OnSpawningChunk;
			}

			InitializeAllowedBlockIndices();
			LoadWavesFromResources();
			m_currentWave = valuesDictionary.GetValue<int>("CurrentWave", 1);
			SetCurrentWave(m_currentWave);

			// Si la ola especial estaba activa al guardar, restaurar sus entradas
			if (m_specialWaveActive && m_specialWaveEntries != null)
			{
				m_currentWaveEntries = m_specialWaveEntries;
				m_spawnInterval = Math.Max(1.2f, BaseSpawnInterval - (m_currentWave * 0.04f));
			}

			// ===== CARGAR ESTADO COMPLETO DE LA BATALLA DE JEFES =====
			m_bossBattleActive = valuesDictionary.GetValue<bool>("BossBattleActive", false);
			m_hasSpawnedBossThisNight = valuesDictionary.GetValue<bool>("HasSpawnedBossThisNight", false);
			m_bossSpawnDelayed = valuesDictionary.GetValue<bool>("BossSpawnDelayed", false);
			m_bossSpawnDelayTimer = valuesDictionary.GetValue<float>("BossSpawnDelayTimer", 0f);
			m_extremeCompletionDialogShown = valuesDictionary.GetValue<bool>("ExtremeCompletionDialogShown", false);
			m_hasAcceptedImpossibleChallenge = valuesDictionary.GetValue<bool>("HasAcceptedImpossibleChallenge", false);

			if (m_bossSpawnDelayed)
			{
				m_bossSpawnDelayTimer = BossSpawnDelay;
			}

			string bossQueueStr = valuesDictionary.GetValue<string>("BossQueue", "");

			m_greenNightSpawnDelayActive = false;
			m_greenNightSpawnDelayTimer = 0f;

			m_bossQueue.Clear();
			if (!string.IsNullOrEmpty(bossQueueStr))
			{
				string[] bosses = bossQueueStr.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
				foreach (string boss in bosses)
				{
					string trimmed = boss.Trim();
					if (!string.IsNullOrWhiteSpace(trimmed))
					{
						m_bossQueue.Enqueue(trimmed);
					}
				}
			}

			m_wasGreenNightActive = m_subsystemGreenNightSky.IsGreenNightActive;
			m_needsBossStateVerification = m_bossBattleActive;
			m_currentBossEntity = null;

			m_constantSpawnCooldown = ConstantSpawnCooldownTime;
			m_spiderConstantSpawnCooldown = SpiderConstantSpawnCooldownTime;
			Instance = this;

			CreateCountdownLabel();

			// ===== OPTIMIZACIÓN: INICIALIZAR CACHÉ =====
			m_cachedSkeletonCount = CountSkeletonsFromBodies(false);
			m_cachedSpiderCount = CountSpidersFromBodies();
			m_skeletonNewChunkIndex = 0;
		}

		private void OnSpawningChunk(SpawnChunk chunk)
		{
			m_skeletonSpawnChunks.Add(chunk);
			if (!chunk.IsSpawned)
			{
				m_skeletonNewSpawnChunks.Add(chunk);
			}
		}

		private void InitializeAllowedBlockIndices()
		{
			foreach (var block in BlocksManager.Blocks)
			{
				if (block != null &&
					(block is GrassBlock ||
					 block is DirtBlock ||
					 block is SandBlock ||
					 block is GravelBlock))
				{
					m_allowedBlockIndices.Add(block.BlockIndex);
				}
			}
		}

		private void CreateCountdownLabel()
		{
			if (m_countdownLabel != null) return;

			var stackPanel = new StackPanelWidget
			{
				Direction = LayoutDirection.Vertical,
				IsInverted = false,
				HorizontalAlignment = WidgetAlignment.Far,
				VerticalAlignment = WidgetAlignment.Center,
				Margin = new Vector2(5f, 0f),
				IsHitTestVisible = false
			};

			m_countdownLabel = new LabelWidget
			{
				DropShadow = true,
				FontScale = 0.8f,
				Color = new Color(255, 255, 0),
				HorizontalAlignment = WidgetAlignment.Center,
				IsHitTestVisible = false
			};

			m_difficultyLabel = new LabelWidget
			{
				DropShadow = true,
				FontScale = 0.7f,
				Color = new Color(200, 200, 200),
				HorizontalAlignment = WidgetAlignment.Center,
				IsHitTestVisible = false
			};

			stackPanel.Children.Add(m_countdownLabel);
			stackPanel.Children.Add(m_difficultyLabel);

			m_countdownLabel.Tag = stackPanel;
			m_labelInitialized = false;
		}

		private void AttachLabelToPlayers()
		{
			if (m_countdownLabel == null || m_difficultyLabel == null) return;

			var stackPanel = m_countdownLabel.Tag as StackPanelWidget;
			if (stackPanel == null) return;

			bool attached = false;
			foreach (var player in m_subsystemPlayers.ComponentPlayers)
			{
				var controlsContainer = player.GuiWidget.Children.Find<ContainerWidget>("ControlsContainer", true);
				if (controlsContainer == null) continue;

				if (!controlsContainer.Children.Contains(stackPanel))
				{
					controlsContainer.AddChildren(stackPanel);
					attached = true;
				}
			}
			m_labelInitialized = attached;
		}

		private string GetDifficultyLocalizedName()
		{
			DifficultyMode mode = m_subsystemGreenNightSky.DifficultyMode;
			// El enum DifficultyMode coincide con el índice del array (VeryEasy=0 ... Impossible=6)
			string difficultyName = LanguageControl.Get(
				"ContentWidgets", "GreenNightDifficulty",
				"Difficulties", ((int)mode).ToString());
			return string.IsNullOrEmpty(difficultyName) ? mode.ToString() : difficultyName;
		}

		private void UpdateCountdownLabel()
		{
			if (m_countdownLabel == null || m_difficultyLabel == null)
			{
				CreateCountdownLabel();
				return;
			}

			var stackPanel = m_countdownLabel.Tag as StackPanelWidget;
			if (stackPanel == null) return;

			if (!m_labelInitialized || stackPanel.ParentWidget == null)
			{
				AttachLabelToPlayers();
			}

			if (!m_labelInitialized)
				return;

			bool visible = m_subsystemGreenNightSky.GreenNightEnabled &&
						   m_subsystemGameInfo.WorldSettings.TimeOfDayMode == TimeOfDayMode.Changing;

			if (!visible)
			{
				stackPanel.IsVisible = false;
				return;
			}

			int daysLeft = GetDaysUntilNextGreenNight();
			if (daysLeft == 0)
				m_countdownLabel.Text = LanguageControl.Get("ZombiesSpawn", "TheyComeTonight");
			else if (daysLeft == 1)
				m_countdownLabel.Text = LanguageControl.Get("ZombiesSpawn", "TheyComeIn1Day");
			else
				m_countdownLabel.Text = string.Format(LanguageControl.Get("ZombiesSpawn", "TheyComeInXDays"), daysLeft);

			string difficultyText = GetDifficultyLocalizedName();
			m_difficultyLabel.Text = string.Format(LanguageControl.Get("ZombiesSpawn", "CurrentDifficulty"), difficultyText);

			stackPanel.IsVisible = true;
		}

		private int GetDaysUntilNextGreenNight()
		{
			if (!m_subsystemGreenNightSky.GreenNightEnabled)
				return m_subsystemGreenNightSky.GreenNightIntervalDays;

			if (m_subsystemGreenNightSky.IsGreenNightActive)
				return 0;

			int daysSince = m_subsystemGreenNightSky.DaysSinceLastGreenNight;
			int interval = m_subsystemGreenNightSky.GreenNightIntervalDays;
			int daysLeft = interval - daysSince;

			return Math.Max(0, daysLeft);
		}

		private void PlayEvilLaugh()
		{
			if (m_subsystemAudio != null)
			{
				m_subsystemAudio.PlaySound("Audio/UI/mk-evil-laugh", 1f, 0f, 0f, 0f);
			}
		}

		private void OnNaturalNightEnded()
		{
			m_nightEndProcessed = true;
			int oldWave = m_currentWave;
			int maxWave = m_waves.Keys.Max();
			
			bool wasLastWave = (oldWave == maxWave);

			bool completed = AdvanceToNextWave();
			int newWave = m_currentWave;

			WaveAdvanced?.Invoke(oldWave, newWave);

			if (oldWave == maxWave && m_subsystemGreenNightSky.DifficultyMode == DifficultyMode.Impossible)
			{
				foreach (var player in m_subsystemPlayers.ComponentPlayers)
				{
					if (!AchievementsManager.IsAchievementUnlocked(player, 73))
					{
						string title = LanguageControl.Get(AchievementsWidget.fName, 142);
						AchievementsManager.UnlockAchievementStatic(player, 73, "AllWavesImpossible", title);
					}
				}
			}

			if (oldWave == 1 && newWave == 2)
			{
				foreach (var player in m_subsystemPlayers.ComponentPlayers)
				{
					AchievementsManager.UnlockAchievementStatic(player, 6, "FirstWaveSurvived", LanguageControl.Get(AchievementsWidget.fName, 16));
				}
			}

			if (m_subsystemGreenNightSky.DifficultyMode == DifficultyMode.Extreme && wasLastWave && !completed)
			{
				foreach (var player in m_subsystemPlayers.ComponentPlayers)
				{
					AchievementsManager.UnlockAchievementStatic(player, 52, "ExtremeNightSurvived",
						LanguageControl.Get(AchievementsWidget.fName, 108));
				}

				// ⬇️ AGREGAR ESTA LÍNEA
				m_extremeCompletionDialogShown = true;
			}

			if (m_subsystemGreenNightSky.DifficultyMode == DifficultyMode.Extreme && wasLastWave && newWave > maxWave)
			{
				foreach (var player in m_subsystemPlayers.ComponentPlayers)
				{
					AchievementsManager.UnlockAchievementStatic(player, 52, "ExtremeNightSurvived",
						LanguageControl.Get(AchievementsWidget.fName, 108));
				}

				// ⬇️ AGREGAR ESTA LÍNEA
				m_extremeCompletionDialogShown = true;
			}

			if (oldWave == maxWave)
			{
				ImpossibleBlockDisabledForAllies = true;
			}

			if (oldWave == maxWave && !m_hasShownUnlockMessageLocal)
			{
				foreach (var player in m_subsystemPlayers.ComponentPlayers)
				{
					AchievementsManager.UnlockAchievementStatic(player, 7, "AllWavesCompleted", LanguageControl.Get(AchievementsWidget.fName, 18));
				}

				if (m_subsystemTime != null)
				{
					System.Timers.Timer timer1 = new System.Timers.Timer(4000);
					timer1.Elapsed += (sender, e) =>
					{
						timer1.Stop();
						timer1.Dispose();
						Dispatcher.Dispatch(() =>
						{
							if (!m_hasShownUnlockMessageLocal)
							{
								m_hasShownUnlockMessageLocal = true;

								string largeMessage = LanguageControl.Get("UnlockedItems", "Unlocked");
								string smallMessage = LanguageControl.Get("UnlockedItems", "UnlockedInfo");

								foreach (var player in m_subsystemPlayers.ComponentPlayers)
								{
									player.ComponentGui.DisplayLargeMessage(largeMessage, smallMessage, 5f, 0f);
								}

								System.Timers.Timer timer2 = new System.Timers.Timer(5000);
								timer2.Elapsed += (sender2, e2) =>
								{
									timer2.Stop();
									timer2.Dispose();
									Dispatcher.Dispatch(() =>
									{
										if (!m_letterWarSpawned)
											ShowLetterAnnouncementAndSpawn();
									});
								};
								timer2.Start();
							}
						});
					};
					timer1.Start();
				}
				else
				{
					m_hasShownUnlockMessageLocal = true;
					string largeMessage = LanguageControl.Get("UnlockedItems", "Unlocked");
					string smallMessage = LanguageControl.Get("UnlockedItems", "UnlockedInfo");
					foreach (var player in m_subsystemPlayers.ComponentPlayers)
					{
						player.ComponentGui.DisplayLargeMessage(largeMessage, smallMessage, 5f, 0f);
					}
					if (!m_letterWarSpawned)
						ShowLetterAnnouncementAndSpawn();
				}
			}
		}

		private void ShowLetterAnnouncementAndSpawn()
		{
			var player = m_subsystemPlayers.ComponentPlayers.FirstOrDefault();
			if (player == null) return;

			string largeMessage = LanguageControl.Get("UnlockedItems", "ChestMessage");
			string smallMessage = LanguageControl.Get("UnlockedItems", "ChestInfo");

			player.ComponentGui.DisplayLargeMessage(largeMessage, smallMessage, 5f, 1f);

			m_subsystemAudio.PlaySound("Audio/Throw", 1f, m_random.Float(-0.2f, 0.2f), player.ComponentBody.Position, 10f, false);

			SpawnLetterChest(player);
		}

		private void SpawnLetterChest(ComponentPlayer player)
		{
			Vector3 playerPos = player.ComponentBody.Position;
			for (int attempt = 0; attempt < 50; attempt++)
			{
				float angle = m_random.Float(0, 2 * MathUtils.PI);
				float distance = m_random.Float(3f, 12f);
				int x = (int)(playerPos.X + MathF.Cos(angle) * distance);
				int z = (int)(playerPos.Z + MathF.Sin(angle) * distance);
				int groundY = m_subsystemTerrain.Terrain.GetTopHeight(x, z);

				if (groundY <= 0 || groundY >= 254) continue;

				int cellGround = m_subsystemTerrain.Terrain.GetCellValue(x, groundY, z);
				int contentsGround = Terrain.ExtractContents(cellGround);
				if (!m_allowedBlockIndices.Contains(contentsGround)) continue;

				int cellAbove = m_subsystemTerrain.Terrain.GetCellValue(x, groundY + 1, z);
				if (Terrain.ExtractContents(cellAbove) != 0) continue;

				int data = GetChestFacingData(playerPos, new Vector3(x + 0.5f, groundY + 1, z + 0.5f));
				int chestValue = Terrain.MakeBlockValue(ChestBlock.Index, 0, data);
				m_subsystemTerrain.ChangeCell(x, groundY + 1, z, chestValue);

				System.Timers.Timer timer = new System.Timers.Timer(100);
				timer.Elapsed += (sender, e) =>
				{
					timer.Stop();
					timer.Dispose();
					Dispatcher.Dispatch(() =>
					{
						var blockEntities = Project.FindSubsystem<SubsystemBlockEntities>(true);
						var blockEntity = blockEntities.GetBlockEntity(x, groundY + 1, z);
						if (blockEntity != null)
						{
							var chest = blockEntity.Entity.FindComponent<ComponentChest>();
							if (chest != null)
							{
								int letterIndex = BlocksManager.GetBlockIndex<LetterWarBlock>(false, false);
								if (letterIndex < 0) letterIndex = LetterWarBlock.Index;
								int letterValue = Terrain.MakeBlockValue(letterIndex, 0, 0);
								chest.AddSlotItems(0, letterValue, 1);
								m_letterWarSpawned = true;
								return;
							}
						}

						m_subsystemTerrain.ChangeCell(x, groundY + 1, z, 0);
						Log.Error($"[SubsystemZombiesSpawn] No se pudo agregar la carta al cofre en ({x},{groundY + 1},{z})");
					});
				};
				timer.Start();
				return;
			}

			Log.Error("[SubsystemZombiesSpawn] No se pudo colocar el cofre con la carta cerca del jugador.");
		}

		private int GetChestFacingData(Vector3 playerPos, Vector3 chestPos)
		{
			Vector3 dir = chestPos - playerPos;
			dir.Y = 0;
			dir = Vector3.Normalize(dir);
			float angle = MathF.Atan2(dir.X, dir.Z);
			if (angle < -0.785f) return 1;
			else if (angle < 0.785f) return 0;
			else if (angle < 2.356f) return 3;
			else return 2;
		}

		public override void Save(ValuesDictionary valuesDictionary)
		{
			valuesDictionary.SetValue("CurrentWave", m_currentWave);
			valuesDictionary.SetValue("LetterWarSpawned", m_letterWarSpawned);
			valuesDictionary.SetValue("HasShownUnlockMessage", m_hasShownUnlockMessageLocal);

			valuesDictionary.SetValue("BossBattleActive", m_bossBattleActive);
			valuesDictionary.SetValue("HasSpawnedBossThisNight", m_hasSpawnedBossThisNight);
			valuesDictionary.SetValue("BossSpawnDelayed", m_bossSpawnDelayed);
			valuesDictionary.SetValue("BossSpawnDelayTimer", m_bossSpawnDelayTimer);
			valuesDictionary.SetValue("MidnightBossesSpawnedThisNight", m_midnightBossesSpawnedThisNight);
			valuesDictionary.SetValue("ExtremeCompletionDialogShown", m_extremeCompletionDialogShown);
			valuesDictionary.SetValue("HasAcceptedImpossibleChallenge", m_hasAcceptedImpossibleChallenge);
			valuesDictionary.SetValue("ImpossibleBlockDisabledForAllies", ImpossibleBlockDisabledForAllies);
			valuesDictionary.SetValue("SpecialWaveActive", m_specialWaveActive);

			string bossQueueStr = m_bossQueue.Count > 0 ? string.Join(",", m_bossQueue) : "";
			valuesDictionary.SetValue("BossQueue", bossQueueStr);
		}

		private Entity FindAliveBoss()
		{
			foreach (Entity entity in Project.Entities)
			{
				if (entity.ValuesDictionary.DatabaseObject != null &&
					BossTemplates.Contains(entity.ValuesDictionary.DatabaseObject.Name))
				{
					var health = entity.FindComponent<ComponentHealth>();
					if (health != null && health.Health > 0f)
					{
						return entity;
					}
				}
			}
			return null;
		}

		private void VerifyAndRestoreBossState()
		{
			if (!m_needsBossStateVerification) return;
			m_needsBossStateVerification = false;

			if (!m_bossBattleActive) return;

			Entity aliveBoss = FindAliveBoss();

			if (aliveBoss != null)
			{
				m_currentBossEntity = aliveBoss;
				RebuildBossQueue();
			}
			else
			{
				m_currentBossEntity = null;

				if (m_bossQueue.Count > 0)
				{
					m_bossSpawnDelayed = true;
					m_bossSpawnDelayTimer = 0.5f;
				}
				else
				{
					m_bossBattleActive = false;
				}
			}
		}

		public void Update(float dt)
		{
			if (!m_subsystemGreenNightSky.GreenNightEnabled)
			{
				m_wasGreenNightActive = false;
				m_nightEndProcessed = false;
				m_midnightBossesSpawnedThisNight = false;
				m_greenNightSpawnDelayActive = false;
				m_greenNightSpawnDelayTimer = 0f;
			}

			UpdateCountdownLabel();

			bool isGreenNightActive = m_subsystemGreenNightSky.IsGreenNightActive;
			int maxWave = m_waves.Keys.Max();
			bool isNormalNight = IsNormalNight();

			if (m_needsBossStateVerification)
			{
				if (Project.Entities.Count > 0)
				{
					VerifyAndRestoreBossState();
				}
			}

			// ===== OPTIMIZACIÓN: ACTUALIZAR CACHÉ DE CONTADORES =====
			m_cacheUpdateTimer += dt;
			if (m_cacheUpdateTimer >= CacheUpdateInterval)
			{
				m_cacheUpdateTimer = 0f;
				m_cachedSkeletonCount = CountSkeletonsFromBodies(false);
				m_cachedSpiderCount = CountSpidersFromBodies();
			}

			// ===== SPAWN DE ARAÑAS (SOLO SUPERFICIE) =====
			if (ShittyCreaturesSettingsManager.SpiderSpawnEnabled)
			{
				if (m_skeletonNewSpawnChunks.Count > 0 && isNormalNight && !isGreenNightActive)
				{
					int processed = 0;
					for (int i = m_skeletonNewChunkIndex; i < m_skeletonNewSpawnChunks.Count && processed < 3; i++)
					{
						SpawnNormalSpidersInChunk(m_skeletonNewSpawnChunks[i], SpiderNormalNewChunkAttempts);
						processed++;
						m_skeletonNewChunkIndex++;
					}
					if (m_skeletonNewChunkIndex >= m_skeletonNewSpawnChunks.Count)
					{
						m_skeletonNewSpawnChunks.Clear();
						m_skeletonNewChunkIndex = 0;
					}
				}

				if (!isNormalNight || isGreenNightActive)
				{
					m_spiderConstantSpawnCooldown = SpiderConstantSpawnCooldownTime;
				}
				else
				{
					m_spiderConstantSpawnCooldown -= dt;
				}

				if (m_skeletonSpawnChunks.Count > 0 && isNormalNight && !isGreenNightActive && m_spiderConstantSpawnCooldown <= 0f)
				{
					foreach (SpawnChunk chunk in m_skeletonSpawnChunks)
					{
						SpawnConstantSpidersInChunk(chunk, SpiderConstantChunkAttempts);
					}
					m_spiderConstantSpawnCooldown = SpiderConstantSpawnCooldownTime;
				}
			}
			else
			{
				m_spiderConstantSpawnCooldown = SpiderConstantSpawnCooldownTime;
			}

			// ===== SPAWN DE ESQUELETOS =====
			if (ShittyCreaturesSettingsManager.SkeletonSpawnEnabled)
			{
				if (m_skeletonNewSpawnChunks.Count > 0)
				{
					if (isNormalNight && !isGreenNightActive)
					{
						m_skeletonNewSpawnChunks.RandomShuffle((int max) => m_random.Int(0, max - 1));
						int processed = 0;
						for (int i = m_skeletonNewChunkIndex; i < m_skeletonNewSpawnChunks.Count && processed < 3; i++)
						{
							SpawnNormalSkeletonsInChunk(m_skeletonNewSpawnChunks[i], SkeletonNormalNewChunkAttempts);
							processed++;
							m_skeletonNewChunkIndex++;
						}
						if (m_skeletonNewChunkIndex >= m_skeletonNewSpawnChunks.Count)
						{
							m_skeletonNewSpawnChunks.Clear();
							m_skeletonNewChunkIndex = 0;
						}
					}
					else
					{
						m_skeletonNewSpawnChunks.Clear();
						m_skeletonNewChunkIndex = 0;
					}
				}

				if (!isNormalNight || isGreenNightActive)
				{
					m_constantSpawnCooldown = ConstantSpawnCooldownTime;
				}
				else
				{
					m_constantSpawnCooldown -= dt;
				}

				if (m_skeletonSpawnChunks.Count > 0)
				{
					if (isNormalNight && !isGreenNightActive && m_constantSpawnCooldown <= 0f)
					{
						m_skeletonSpawnChunks.RandomShuffle((int max) => m_random.Int(0, max - 1));
						foreach (SpawnChunk chunk in m_skeletonSpawnChunks)
						{
							SpawnConstantSkeletonsInChunk(chunk, SkeletonConstantChunkAttempts);
						}
						m_constantSpawnCooldown = ConstantSpawnCooldownTime;
					}
					m_skeletonSpawnChunks.Clear();
				}
			}
			else
			{
				m_skeletonNewSpawnChunks.Clear();
				m_skeletonSpawnChunks.Clear();
			}

			bool wasGreenNightActive = m_wasGreenNightActive;

			if (!wasGreenNightActive && isGreenNightActive)
			{
				m_nightEndProcessed = false;
				m_midnightBossesSpawnedThisNight = false;
				PlayEvilLaugh();

				// ===== NUEVO: Verificar si debemos usar la ola especial =====
				bool banditInvasionActive = (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive && m_subsystemBanditInvasion.IsWarAccepted);
				bool isFinalWave = (m_currentWave == MaxWave);
				if (banditInvasionActive && isFinalWave && m_specialWaveEntries != null && !m_specialWaveActive)
				{
					m_specialWaveActive = true;
					m_currentWaveEntries = m_specialWaveEntries;
					m_spawnInterval = Math.Max(1.2f, BaseSpawnInterval - (m_currentWave * 0.04f));
				}

				// Mostrar mensaje de oleada (ahora maneja el mensaje especial internamente)
				SendWaveMessage();

				m_greenNightSpawnDelayActive = true;
				m_greenNightSpawnDelayTimer = GreenNightSpawnDelaySeconds;

				Entity existingBoss = FindAliveBoss();
				if (existingBoss != null)
				{
				}
				else if (m_bossBattleActive)
				{
				}

				if (m_currentWave == maxWave && !m_hasSpawnedBossThisNight && !m_bossBattleActive && !m_specialWaveActive)
				{
					StartBossBattle();
					m_bossSpawnDelayed = true;
					m_bossSpawnDelayTimer = GreenNightSpawnDelaySeconds;
				}
			}

			if (wasGreenNightActive && !isGreenNightActive && !m_nightEndProcessed)
			{
				m_nightEndProcessed = true;
			}

			m_wasGreenNightActive = isGreenNightActive;

			// ===== NUEVO: Activar ola especial si guerra aceptada durante Noche Verde activa =====
			if (isGreenNightActive && !m_specialWaveActive)
			{
				bool banditInvasionActive = (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive && m_subsystemBanditInvasion.IsWarAccepted);
				bool isFinalWave = (m_currentWave == MaxWave);
				if (banditInvasionActive && isFinalWave && m_specialWaveEntries != null)
				{
					m_specialWaveActive = true;
					m_currentWaveEntries = m_specialWaveEntries;
					m_spawnInterval = Math.Max(1.2f, BaseSpawnInterval - (m_currentWave * 0.04f));

					// La batalla de jefes infectados ya pudo arrancar al inicio
					// de la Noche Verde, antes de aceptar la guerra: cancelarla
					// completa, no solo cambiar la lista de entradas.
					if (m_currentBossEntity != null && IsEntityAlive(m_currentBossEntity))
					{
						Project.RemoveEntity(m_currentBossEntity, true);
					}
					m_currentBossEntity = null;
					m_bossBattleActive = false;
					m_bossSpawnDelayed = false;
					m_bossSpawnDelayTimer = 0f;
					m_bossQueue.Clear();

					SendWaveMessage(); // Muestra el mensaje especial
				}
			}

			float currentTimeOfDay = m_subsystemTimeOfDay.TimeOfDay;

			if (!isGreenNightActive)
			{
				m_lastTimeOfDay = currentTimeOfDay;
				return;
			}

			bool shouldSpawnMidnightBosses = !m_midnightBossesSpawnedThisNight;
			bool isSpecialWaveFinal = m_specialWaveActive && m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.BossPendingForMidnight;
			if (shouldSpawnMidnightBosses && (m_currentWave != maxWave || isSpecialWaveFinal))
			{
				float midnight = m_subsystemTimeOfDay.Midnight;
				bool passedMidnight = false;

				if (m_lastTimeOfDay < midnight && currentTimeOfDay >= midnight)
				{
					passedMidnight = true;
				}
				else if (m_lastTimeOfDay > 0.9f && currentTimeOfDay < 0.1f && midnight < 0.1f)
				{
					passedMidnight = true;
				}
				else if (Math.Abs(currentTimeOfDay - midnight) < MidnightDetectionTolerance)
				{
					passedMidnight = true;
				}

				if (passedMidnight)
				{
					SpawnMidnightBosses();
					m_midnightBossesSpawnedThisNight = true;
				}
			}

			m_lastTimeOfDay = currentTimeOfDay;

			if (m_bossSpawnDelayed)
			{
				m_bossSpawnDelayTimer -= dt;
				if (m_bossSpawnDelayTimer <= 0f)
				{
					m_bossSpawnDelayed = false;
					if (m_bossBattleActive && m_currentBossEntity == null)
					{
						SpawnNextBoss();
					}
				}
			}

			if (m_bossBattleActive)
			{
				if (m_currentBossEntity != null && !IsEntityAlive(m_currentBossEntity))
				{
					m_currentBossEntity = null;
					AdvanceBossBattle();
				}
				else if (m_currentBossEntity == null && m_bossQueue.Count > 0 && !m_bossSpawnDelayed)
				{
					m_bossSpawnDelayed = true;
					m_bossSpawnDelayTimer = 0.5f;
				}
			}

			if (m_greenNightSpawnDelayActive)
			{
				m_greenNightSpawnDelayTimer -= dt;
				if (m_greenNightSpawnDelayTimer <= 0f)
				{
					m_greenNightSpawnDelayActive = false;
					m_greenNightSpawnDelayTimer = 0f;
				}
			}

			if (!m_greenNightSpawnDelayActive)
			{
				int totalCreatures = m_subsystemCreatureSpawn.CountCreatures(false);
				float dynamicInterval = m_bossBattleActive ? m_spawnInterval * 2f : m_spawnInterval;
				if (totalCreatures > MaxGlobalCreatures * 0.8f)
					dynamicInterval *= 1.5f;
				else if (totalCreatures < MaxGlobalCreatures * 0.3f)
					dynamicInterval *= 0.8f;

				m_spawnTimer += dt;
				int spawnsThisFrame = 0;

				while (m_spawnTimer >= dynamicInterval && spawnsThisFrame < MaxSpawnsPerFrame)
				{
					m_spawnTimer -= dynamicInterval;

					int spawnedThisIteration = TrySpawnGroup();
					spawnsThisFrame += spawnedThisIteration;

					if (spawnedThisIteration == 0)
						break;
				}
			}
		}

		private void RebuildBossQueue()
		{
			m_bossQueue.Clear();
			if (m_currentBossEntity == null) return;

			string currentBossName = m_currentBossEntity.ValuesDictionary.DatabaseObject?.Name;
			if (string.IsNullOrEmpty(currentBossName)) return;

			var bosses = new List<string>();
			foreach (var entry in m_currentWaveEntries)
			{
				if (BossTemplates.Contains(entry.TemplateName) && !bosses.Contains(entry.TemplateName))
					bosses.Add(entry.TemplateName);
			}

			bool foundCurrent = false;
			foreach (string boss in bosses)
			{
				if (foundCurrent)
				{
					m_bossQueue.Enqueue(boss);
				}
				else if (boss == currentBossName)
				{
					foundCurrent = true;
				}
			}
		}

		// ===== SPAWN NORMAL DE ESQUELETOS =====
		private void SpawnNormalSkeletonsInChunk(SpawnChunk chunk, int maxAttempts)
		{
			int currentCount = m_cachedSkeletonCount;
			if (currentCount >= SkeletonNormalTotalLimit)
				return;

			Vector2 c1 = new Vector2(chunk.Point.X * 16, chunk.Point.Y * 16) - new Vector2(16);
			Vector2 c2 = new Vector2((chunk.Point.X + 1) * 16, (chunk.Point.Y + 1) * 16) + new Vector2(16);
			int areaCount = CountSkeletonsInArea(c1, c2, false);

			for (int i = 0; i < maxAttempts; i++)
			{
				if (currentCount >= SkeletonNormalTotalLimit || areaCount >= SkeletonNormalAreaLimit)
					break;

				Point3? spawnPoint = GetRandomChunkSpawnPoint(chunk);
				if (!spawnPoint.HasValue)
					continue;

				Point3 point = spawnPoint.Value;

				float suitability = CalculateNormalSkeletonSuitability(point);
				if (suitability <= 0f)
					continue;

				int spawned = SpawnSkeletonsAtPoint(point, false, 1);
				currentCount += spawned;
				areaCount += spawned;
			}
		}

		private float CalculateNormalSkeletonSuitability(Point3 point)
		{
			int x = point.X;
			int y = point.Y;
			int z = point.Z;

			if (m_subsystemSky.SkyLightIntensity >= NightLightThreshold)
				return 0f;

			TerrainChunk chunk = m_subsystemTerrain.Terrain.GetChunkAtCell(x, z);
			if (chunk == null || chunk.State <= TerrainChunkState.InvalidPropagatedLight)
				return 0f;

			int cellValueFast = m_subsystemTerrain.Terrain.GetCellValueFast(x, y - 1, z);
			int cellValueFast2 = m_subsystemTerrain.Terrain.GetCellValueFast(x, y, z);
			int cellValueFast3 = m_subsystemTerrain.Terrain.GetCellValueFast(x, y + 1, z);

			Block block = BlocksManager.Blocks[Terrain.ExtractContents(cellValueFast)];
			Block block2 = BlocksManager.Blocks[Terrain.ExtractContents(cellValueFast2)];
			Block block3 = BlocksManager.Blocks[Terrain.ExtractContents(cellValueFast3)];

			bool belowSolid = (block.IsCollidable_(cellValueFast) || block is WaterBlock);
			bool currentEmpty = (!block2.IsCollidable_(cellValueFast2) && !(block2 is WaterBlock));
			bool aboveEmpty = (!block3.IsCollidable_(cellValueFast3) && !(block3 is WaterBlock));

			if (!belowSolid || !currentEmpty || !aboveEmpty)
				return 0f;

			int belowContents = Terrain.ExtractContents(cellValueFast);

			if (!m_allowedBlockIndices.Contains(belowContents))
				return 0f;

			int topHeight = m_subsystemTerrain.Terrain.GetTopHeight(x, z);
			if (y > topHeight + 2)
				return 0f;

			return SkeletonNormalSuitability;
		}
		// ===== FIN SPAWN NORMAL =====

		// ===== SPAWN CONSTANTE DE ESQUELETOS =====
		private void SpawnConstantSkeletonsInChunk(SpawnChunk chunk, int maxAttempts)
		{
			int totalLimit = (m_subsystemGameInfo.WorldSettings.GameMode >= GameMode.Challenging)
				? SkeletonConstantTotalLimitChallenging
				: SkeletonConstantTotalLimitNormal;

			int currentCount = m_cachedSkeletonCount;
			if (currentCount >= totalLimit)
				return;

			Vector2 c1 = new Vector2(chunk.Point.X * 16, chunk.Point.Y * 16) - new Vector2(SkeletonConstantAreaRadius);
			Vector2 c2 = new Vector2((chunk.Point.X + 1) * 16, (chunk.Point.Y + 1) * 16) + new Vector2(SkeletonConstantAreaRadius);
			int areaCount = CountSkeletonsInArea(c1, c2, true);

			for (int i = 0; i < maxAttempts; i++)
			{
				if (currentCount >= totalLimit || areaCount >= SkeletonConstantAreaLimit)
					break;

				Point3? spawnPoint = GetRandomChunkSpawnPoint(chunk);
				if (!spawnPoint.HasValue)
					continue;

				Point3 point = spawnPoint.Value;

				float suitability = CalculateConstantSkeletonSuitability(point);
				if (suitability <= 0f)
					continue;

				int spawned = SpawnSkeletonsAtPoint(point, true, 1);
				currentCount += spawned;
				areaCount += spawned;
			}
		}

		private float CalculateConstantSkeletonSuitability(Point3 point)
		{
			int x = point.X;
			int y = point.Y;
			int z = point.Z;

			if (m_subsystemSky.SkyLightIntensity >= NightLightThreshold)
				return 0f;

			TerrainChunk chunk = m_subsystemTerrain.Terrain.GetChunkAtCell(x, z);
			if (chunk == null || chunk.State <= TerrainChunkState.InvalidPropagatedLight)
				return 0f;

			int cellValueFast = m_subsystemTerrain.Terrain.GetCellValueFast(x, y - 1, z);
			int cellValueFast2 = m_subsystemTerrain.Terrain.GetCellValueFast(x, y, z);
			int cellValueFast3 = m_subsystemTerrain.Terrain.GetCellValueFast(x, y + 1, z);

			Block block = BlocksManager.Blocks[Terrain.ExtractContents(cellValueFast)];
			Block block2 = BlocksManager.Blocks[Terrain.ExtractContents(cellValueFast2)];
			Block block3 = BlocksManager.Blocks[Terrain.ExtractContents(cellValueFast3)];

			bool belowSolid = (block.IsCollidable_(cellValueFast) || block is WaterBlock);
			bool currentEmpty = (!block2.IsCollidable_(cellValueFast2) && !(block2 is WaterBlock));
			bool aboveEmpty = (!block3.IsCollidable_(cellValueFast3) && !(block3 is WaterBlock));

			if (!belowSolid || !currentEmpty || !aboveEmpty)
				return 0f;

			int belowContents = Terrain.ExtractContents(cellValueFast);

			if (!m_allowedBlockIndices.Contains(belowContents))
				return 0f;

			int cellLightFast = m_subsystemTerrain.Terrain.GetCellLightFast(x, y + 1, z);
			if (cellLightFast > 7)
				return 0f;

			int topHeight = m_subsystemTerrain.Terrain.GetTopHeight(x, z);
			if (y > topHeight + 2)
				return 0f;

			int currentCount = m_cachedSkeletonCount;
			int totalLimit = (m_subsystemGameInfo.WorldSettings.GameMode >= GameMode.Challenging)
				? SkeletonConstantTotalLimitChallenging
				: SkeletonConstantTotalLimitNormal;

			float limitFactor = 1f - ((float)currentCount / totalLimit * 0.7f);

			return SkeletonConstantSuitability * limitFactor;
		}
		// ===== FIN SPAWN CONSTANTE =====

		// ===== MÉTODOS COMPARTIDOS PARA ESQUELETOS =====
		private Point3? GetRandomChunkSpawnPoint(SpawnChunk chunk)
		{
			for (int i = 0; i < 5; i++)
			{
				int x = 16 * chunk.Point.X + m_random.Int(0, 15);
				int y = m_random.Int(10, 246);
				int z = 16 * chunk.Point.Y + m_random.Int(0, 15);

				Point3? result = ProcessSkeletonSpawnPoint(new Point3(x, y, z));
				if (result.HasValue)
				{
					return result;
				}
			}
			return null;
		}

		private Point3? ProcessSkeletonSpawnPoint(Point3 spawnPoint)
		{
			int x = spawnPoint.X;
			int num = Math.Clamp(spawnPoint.Y, 1, 254);
			int z = spawnPoint.Z;

			TerrainChunk chunkAtCell = m_subsystemTerrain.Terrain.GetChunkAtCell(x, z);
			if (chunkAtCell == null || chunkAtCell.State <= TerrainChunkState.InvalidPropagatedLight)
				return null;

			for (int i = 0; i < 30; i++)
			{
				Point3 pointUp = new Point3(x, num + i, z);
				if (TestSkeletonSpawnPoint(pointUp))
				{
					return pointUp;
				}

				Point3 pointDown = new Point3(x, num - i, z);
				if (TestSkeletonSpawnPoint(pointDown))
				{
					return pointDown;
				}
			}
			return null;
		}

		private bool TestSkeletonSpawnPoint(Point3 spawnPoint)
		{
			int x = spawnPoint.X;
			int y = spawnPoint.Y;
			int z = spawnPoint.Z;

			if (y <= 3 || y >= 253)
				return false;

			int cellValueFast = m_subsystemTerrain.Terrain.GetCellValueFast(x, y - 1, z);
			int cellValueFast2 = m_subsystemTerrain.Terrain.GetCellValueFast(x, y, z);
			int cellValueFast3 = m_subsystemTerrain.Terrain.GetCellValueFast(x, y + 1, z);

			Block block = BlocksManager.Blocks[Terrain.ExtractContents(cellValueFast)];
			Block block2 = BlocksManager.Blocks[Terrain.ExtractContents(cellValueFast2)];
			Block block3 = BlocksManager.Blocks[Terrain.ExtractContents(cellValueFast3)];

			return (block.IsCollidable_(cellValueFast) || block is WaterBlock)
				&& !block2.IsCollidable_(cellValueFast2) && !(block2 is WaterBlock)
				&& !block3.IsCollidable_(cellValueFast3) && !(block3 is WaterBlock);
		}

		private int SpawnSkeletonsAtPoint(Point3 point, bool constantSpawn, int count)
		{
			int spawned = 0;
			int attempts = 0;

			while (count > 0 && attempts < 50)
			{
				Point3 spawnPoint = point;
				if (attempts > 0)
				{
					spawnPoint.X += m_random.Int(-8, 8);
					spawnPoint.Y += m_random.Int(-4, 8);
					spawnPoint.Z += m_random.Int(-8, 8);
				}

				Point3? processedPoint = ProcessSkeletonSpawnPoint(spawnPoint);
				if (processedPoint.HasValue)
				{
					Vector3 position = new Vector3(
						processedPoint.Value.X + m_random.Float(0.4f, 0.6f),
						processedPoint.Value.Y + 1.1f,
						processedPoint.Value.Z + m_random.Float(0.4f, 0.6f)
					);

					Entity entity = m_subsystemCreatureSpawn.SpawnCreature(
						SkeletonTemplateName,
						position,
						constantSpawn
					);

					if (entity != null)
					{
						spawned++;
						count--;
					}
				}
				attempts++;
			}
			return spawned;
		}

		private int CountSkeletons(bool constantSpawn)
		{
			return m_cachedSkeletonCount;
		}

		private int CountSkeletonsFromBodies(bool constantSpawn)
		{
			int count = 0;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature != null && creature.ConstantSpawn == constantSpawn)
				{
					if (body.Entity.ValuesDictionary.DatabaseObject?.Name == SkeletonTemplateName)
					{
						count++;
					}
				}
			}
			return count;
		}

		private int CountSkeletonsInArea(Vector2 c1, Vector2 c2, bool constantSpawn)
		{
			int count = 0;
			m_tempBodiesArray.Clear();
			m_subsystemBodies.FindBodiesInArea(c1, c2, m_tempBodiesArray);

			for (int i = 0; i < m_tempBodiesArray.Count; i++)
			{
				ComponentBody body = m_tempBodiesArray.Array[i];
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();

				if (creature != null && creature.ConstantSpawn == constantSpawn)
				{
					if (body.Entity.ValuesDictionary.DatabaseObject?.Name == SkeletonTemplateName)
					{
						Vector3 position = body.Position;
						if (position.X >= c1.X && position.X <= c2.X &&
							position.Z >= c1.Y && position.Z <= c2.Y)
						{
							count++;
						}
					}
				}
			}
			return count;
		}

		private bool IsNormalNight()
		{
			if (m_subsystemGreenNightSky.IsGreenNightActive)
				return false;

			TimeOfDayMode mode = m_subsystemGameInfo.WorldSettings.TimeOfDayMode;
			if (mode == TimeOfDayMode.Day || mode == TimeOfDayMode.Sunrise)
				return false;

			float timeOfDay = m_subsystemTimeOfDay.TimeOfDay;
			float dusk = m_subsystemTimeOfDay.DuskStart;
			float dawn = m_subsystemTimeOfDay.DawnStart;
			return timeOfDay >= dusk || timeOfDay < dawn;
		}
		// ===== FIN MÉTODOS COMPARTIDOS =====

		// ===== OPTIMIZACIÓN: VERSIÓN OPTIMIZADA DE GetRandomWeightedEntry =====
		private WavesData.WaveEntry GetRandomWeightedEntry(List<WavesData.WaveEntry> entries)
		{
			if (entries == null || entries.Count == 0) return null;

			int waveKey = m_currentWave;

			// Fallback (original)
			int totalWeightFallback = entries.Sum(e => e.Weight);
			if (totalWeightFallback <= 0) return null;

			int r = m_random.Int(0, totalWeightFallback - 1);
			int cumulative2 = 0;

			foreach (var e in entries)
			{
				cumulative2 += e.Weight;
				if (r < cumulative2)
					return e;
			}

			return entries.LastOrDefault();
		}

		private int TrySpawnGroup()
		{
			int spawned = 0;
			int totalCreatures = m_subsystemCreatureSpawn.CountCreatures(false);
			if (totalCreatures >= MaxGlobalCreatures)
				return 0;

			var entry = GetRandomWeightedEntry(m_currentWaveEntries);
			if (entry == null)
				return 0;

			// AHORA (CORREGIDO) - Bloquea jefes, deja pasar criaturas normales:
			if (BossTemplates.Contains(entry.TemplateName))
				return 0;

			// EXCLUIR esqueletos (ya tienen su propio sistema)
			if (entry.TemplateName == "HumanoidSkeleton" || entry.TemplateName == "InfectedSpider")
				return 0;

			Vector3 spawnPos;
			bool isFlying = FlyingTemplates.Contains(entry.TemplateName);
			if (isFlying)
				spawnPos = GetRandomFlyingSpawnPoint();
			else
				spawnPos = GetValidSpawnPoint();

			if (spawnPos == Vector3.Zero)
				return 0;

			Vector2 areaMin = new Vector2(spawnPos.X - 16, spawnPos.Z - 16);
			Vector2 areaMax = new Vector2(spawnPos.X + 16, spawnPos.Z + 16);
			int nearby = m_subsystemCreatureSpawn.CountCreaturesInArea(areaMin, areaMax, false);
			if (nearby >= MaxCreaturesPerArea)
				return 0;

			if (CanSpawnCreature(entry.TemplateName, spawnPos))
			{
				bool spawnedMounted = false;
				if (MountedZombiesEnabled &&
					!BossTemplates.Contains(entry.TemplateName) &&
					!MiniBossTemplates.Contains(entry.TemplateName) &&
					m_random.Float(0f, 1f) < MountedSpawnProbability &&
					m_currentWaveEntries.Any(e => e.TemplateName == "InfectedBear"))
				{
					spawnedMounted = TrySpawnMountedCreature(entry.TemplateName, spawnPos);
				}
				if (spawnedMounted)
				{
					spawned = 1;
				}
				else
				{
					m_subsystemCreatureSpawn.SpawnCreature(entry.TemplateName, spawnPos, false);
					spawned++;
				}
			}
			else
			{
				return 0;
			}

			int groupCount = m_random.Int(1, GroupSpawnCount);
			for (int i = 0; i < groupCount && spawned < MaxSpawnsPerFrame; i++)
			{
				var extraEntry = GetRandomWeightedEntry(m_currentWaveEntries);
				if (extraEntry == null || BossTemplates.Contains(extraEntry.TemplateName))
					continue;

				// EXCLUIR esqueletos y arañas también en el grupo
				if (extraEntry.TemplateName == "HumanoidSkeleton" || extraEntry.TemplateName == "InfectedSpider")
					continue;

				bool extraIsFlying = FlyingTemplates.Contains(extraEntry.TemplateName);
				Vector3 extraPos = GetNearbySpawnPoint(spawnPos, 5f, 15f, extraIsFlying);
				if (extraPos == Vector3.Zero)
					continue;

				Vector2 extraAreaMin = new Vector2(extraPos.X - 16, extraPos.Z - 16);
				Vector2 extraAreaMax = new Vector2(extraPos.X + 16, extraPos.Z + 16);
				int extraNearby = m_subsystemCreatureSpawn.CountCreaturesInArea(extraAreaMin, extraAreaMax, false);
				if (extraNearby >= MaxCreaturesPerArea)
					continue;

				if (CanSpawnCreature(extraEntry.TemplateName, extraPos))
				{
					m_subsystemCreatureSpawn.SpawnCreature(extraEntry.TemplateName, extraPos, false);
					spawned++;
				}
			}

			return spawned;
		}

		private bool CanSpawnCreature(string templateName, Vector3 pos)
		{
			if (ColdOnlyTemplates.Contains(templateName))
			{
				if (m_subsystemSeasons.Season == Season.Winter)
					return true;

				int x = Terrain.ToCell(pos.X);
				int z = Terrain.ToCell(pos.Z);
				int temperature = m_subsystemTerrain.Terrain.GetTemperature(x, z);
				return temperature < 8;
			}
			return true;
		}

		private Vector3 GetNearbySpawnPoint(Vector3 center, float minDistance, float maxDistance, bool isFlying)
		{
			for (int i = 0; i < 5; i++)
			{
				float angle = m_random.Float(0, 2 * MathUtils.PI);
				float distance = m_random.Float(minDistance, maxDistance);
				int x = (int)(center.X + MathF.Cos(angle) * distance);
				int z = (int)(center.Z + MathF.Sin(angle) * distance);

				if (isFlying)
				{
					int y = (int)center.Y + m_random.Int(-5, 5);
					if (y >= 10 && y <= 255)
						return new Vector3(x + 0.5f, y, z + 0.5f);
				}
				else
				{
					int y = m_subsystemTerrain.Terrain.GetTopHeight(x, z);
					if (y > 0 && y < 255)
					{
						int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y - 1, z);
						int contents = Terrain.ExtractContents(cellValue);
						if (m_allowedBlockIndices.Contains(contents))
						{
							Block block = BlocksManager.Blocks[contents];
							if (block.IsCollidable)
								return new Vector3(x + 0.5f, y, z + 0.5f);
						}
					}
				}
			}
			return Vector3.Zero;
		}

		private Vector3 GetBossSpawnPoint(float minDistance = 40f, float maxDistance = 70f)
		{
			foreach (var player in m_subsystemPlayers.ComponentPlayers)
			{
				Vector3 playerPos = player.ComponentBody.Position;
				for (int i = 0; i < 15; i++)
				{
					float angle = m_random.Float(0, 2 * MathUtils.PI);
					float distance = m_random.Float(minDistance, maxDistance);
					int x = (int)(playerPos.X + MathF.Cos(angle) * distance);
					int z = (int)(playerPos.Z + MathF.Sin(angle) * distance);
					int y = m_subsystemTerrain.Terrain.GetTopHeight(x, z);

					if (y > 0 && y < 255)
					{
						int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y - 1, z);
						int contents = Terrain.ExtractContents(cellValue);
						if (m_allowedBlockIndices.Contains(contents))
						{
							Block block = BlocksManager.Blocks[contents];
							if (block.IsCollidable)
								return new Vector3(x + 0.5f, y, z + 0.5f);
						}
					}
				}
			}
			return Vector3.Zero;
		}

		private Vector3 GetAlternativeBossSpawnPoint(float minDistance = 30f, float maxDistance = 80f)
		{
			foreach (var player in m_subsystemPlayers.ComponentPlayers)
			{
				Vector3 playerPos = player.ComponentBody.Position;
				for (int i = 0; i < 30; i++)
				{
					float angle = m_random.Float(0, 2 * MathUtils.PI);
					float distance = m_random.Float(minDistance, maxDistance);
					int x = (int)(playerPos.X + MathF.Cos(angle) * distance);
					int z = (int)(playerPos.Z + MathF.Sin(angle) * distance);
					int y = m_subsystemTerrain.Terrain.GetTopHeight(x, z);
					if (y > 0 && y < 255)
					{
						int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y - 1, z);
						int contents = Terrain.ExtractContents(cellValue);
						if (m_allowedBlockIndices.Contains(contents))
						{
							Block block = BlocksManager.Blocks[contents];
							if (block.IsCollidable)
								return new Vector3(x + 0.5f, y, z + 0.5f);
						}
					}
				}
			}
			return Vector3.Zero;
		}

		private Vector3 GetRandomFlyingBossSpawnPoint()
		{
			foreach (var player in m_subsystemPlayers.ComponentPlayers)
			{
				Vector3 playerPos = player.ComponentBody.Position;
				for (int i = 0; i < 8; i++)
				{
					float angle = m_random.Float(0, 2 * MathUtils.PI);
					float distance = m_random.Float(70, 100);
					int x = (int)(playerPos.X + MathF.Cos(angle) * distance);
					int z = (int)(playerPos.Z + MathF.Sin(angle) * distance);
					int y = m_random.Int(80, 120);

					if (y >= 10 && y <= 255)
					{
						return new Vector3(x + 0.5f, y, z + 0.5f);
					}
				}
			}
			return Vector3.Zero;
		}

		private void LoadWavesFromResources()
		{
			m_waves = WavesData.LoadFromXml();

			// Guardar la ola especial por separado
			if (m_waves.TryGetValue(-1, out var specialWave)) // -1 = clave para la ola especial
			{
				m_specialWaveEntries = specialWave;
				m_waves.Remove(-1);
			}
			else
			{
				m_specialWaveEntries = new List<WavesData.WaveEntry>
{
	new WavesData.WaveEntry("HumanoidSkeleton", 40),
	new WavesData.WaveEntry("InfectedBird", 35),
	new WavesData.WaveEntry("InfectedNormal1", 30),
	new WavesData.WaveEntry("InfectedNormal2", 30),
	new WavesData.WaveEntry("InfectedFast1", 25),
	new WavesData.WaveEntry("InfectedFast2", 25),
	new WavesData.WaveEntry("InfectedMuscle1", 20),
	new WavesData.WaveEntry("InfectedMuscle2", 20),
	new WavesData.WaveEntry("PoisonousInfected1", 15),
	new WavesData.WaveEntry("PoisonousInfected2", 15),
	new WavesData.WaveEntry("InfectedFly1", 10),
	new WavesData.WaveEntry("InfectedFly2", 10),
	new WavesData.WaveEntry("InfectedFly3", 10),
	new WavesData.WaveEntry("Boomer1", 8),
	new WavesData.WaveEntry("Boomer2", 8),
	new WavesData.WaveEntry("Boomer3", 8),
	new WavesData.WaveEntry("GhostBoomer1", 6),
	new WavesData.WaveEntry("Charger1", 5),
	new WavesData.WaveEntry("Charger2", 5),
	new WavesData.WaveEntry("InfectedHyena", 4),
	new WavesData.WaveEntry("InfectedWildboar", 4),
	new WavesData.WaveEntry("InfectedBear", 3),
	new WavesData.WaveEntry("PredatoryChameleon", 3),
	new WavesData.WaveEntry("InfectedWolf", 3),
	new WavesData.WaveEntry("InfectedWerewolf", 3),
	new WavesData.WaveEntry("InfectedSpider", 2),
	new WavesData.WaveEntry("InfectedFreezer", 1),
	new WavesData.WaveEntry("FrozenGhost", 1)
};
			}

			// Precalcular pesos acumulados
			m_waveCumulativeWeights.Clear();
			foreach (var kvp in m_waves)
			{
				var entries = kvp.Value;
				int[] cumulative = new int[entries.Count];
				int sum = 0;
				for (int i = 0; i < entries.Count; i++)
				{
					sum += entries[i].Weight;
					cumulative[i] = sum;
				}
				m_waveCumulativeWeights[kvp.Key] = cumulative;
			}

			// Precalcular pesos para la ola especial también
			if (m_specialWaveEntries != null && m_specialWaveEntries.Count > 0)
			{
				int[] cumulative = new int[m_specialWaveEntries.Count];
				int sum = 0;
				for (int i = 0; i < m_specialWaveEntries.Count; i++)
				{
					sum += m_specialWaveEntries[i].Weight;
					cumulative[i] = sum;
				}
				m_waveCumulativeWeights[-1] = cumulative;
			}
		}

		private void SetCurrentWave(int wave)
		{
			if (m_waves.TryGetValue(wave, out var entries))
			{
				m_currentWaveEntries = entries;
				m_currentWave = wave;
				m_spawnInterval = Math.Max(1.2f, BaseSpawnInterval - (wave * 0.04f));
			}
			else
			{
				m_currentWaveEntries = m_waves.ContainsKey(1) ? m_waves[1] : new List<WavesData.WaveEntry>();
				m_currentWave = 1;
				m_spawnInterval = BaseSpawnInterval;
			}
		}

		private void StartBossBattle()
		{
			if (m_bossBattleActive) return;

			m_hasSpawnedBossThisNight = true;
			m_bossBattleActive = true;
			m_bossQueue.Clear();

			var bosses = new List<string>();
			foreach (var entry in m_currentWaveEntries)
			{
				if (BossTemplates.Contains(entry.TemplateName) && !bosses.Contains(entry.TemplateName))
					bosses.Add(entry.TemplateName);
			}

			if (bosses.Count == 0)
			{
				m_bossBattleActive = false;
				return;
			}

			if (m_currentWave == MaxWave)
			{
				foreach (string boss in bosses)
					m_bossQueue.Enqueue(boss);
			}
			else
			{
				m_bossQueue.Enqueue(bosses[0]);
			}
		}

		private void SpawnNextBoss()
		{
			// Con la ola especial activa no sale ningún jefe infectado,
			// ni siquiera uno restaurado desde el guardado.
			if (m_specialWaveActive)
			{
				m_bossBattleActive = false;
				m_bossSpawnDelayed = false;
				m_bossSpawnDelayTimer = 0f;
				m_bossQueue.Clear();
				return;
			}

			if (m_bossQueue.Count == 0)
			{
				m_bossBattleActive = false;
				m_currentBossEntity = null;
				return;
			}

			string bossTemplate = m_bossQueue.Dequeue();
			Vector3 spawnPos = Vector3.Zero;

			bool isFlying = FlyingTemplates.Contains(bossTemplate);

			if (isFlying)
			{
				for (int attempt = 0; attempt < 3; attempt++)
				{
					spawnPos = GetRandomFlyingBossSpawnPoint();
					if (spawnPos != Vector3.Zero)
						break;
				}
				if (spawnPos == Vector3.Zero)
				{
					spawnPos = GetRandomFlyingSpawnPoint();
				}
			}
			else
			{
				for (int attempt = 0; attempt < 3; attempt++)
				{
					spawnPos = GetBossSpawnPoint(60f, 90f);
					if (spawnPos != Vector3.Zero)
						break;
				}
				if (spawnPos == Vector3.Zero)
				{
					spawnPos = GetAlternativeBossSpawnPoint(50f, 100f);
				}
			}

			if (spawnPos == Vector3.Zero)
			{
				foreach (var player in m_subsystemPlayers.ComponentPlayers)
				{
					var camera = player.GameWidget.ActiveCamera;
					var point = m_subsystemCreatureSpawn.GetRandomSpawnPoint(camera, SpawnLocationType.Surface);
					if (point.HasValue)
					{
						int x = point.Value.X;
						int y = point.Value.Y - 1;
						int z = point.Value.Z;
						int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
						int contents = Terrain.ExtractContents(cellValue);
						if (m_allowedBlockIndices.Contains(contents))
						{
							Block block = BlocksManager.Blocks[contents];
							if (block.IsCollidable)
							{
								spawnPos = new Vector3(point.Value.X + 0.5f, point.Value.Y, point.Value.Z + 0.5f);
								break;
							}
						}
					}
				}
			}

			if (spawnPos == Vector3.Zero)
			{
				m_bossQueue.Enqueue(bossTemplate);
				m_bossSpawnDelayed = true;
				m_bossSpawnDelayTimer = BossSpawnDelay;
				return;
			}

			m_currentBossEntity = m_subsystemCreatureSpawn.SpawnCreature(bossTemplate, spawnPos, false);
			if (m_currentBossEntity != null)
			{
				// Obtener nombre para mostrar
				string displayName = GetCreatureDisplayName(m_currentBossEntity);
				string message = string.Format(LanguageControl.Get("ZombiesSpawn", "BossAppeared"), displayName);
				SendMessageToAllPlayers(message, new Color(255, 0, 0));
			}
			else
			{
				AdvanceBossBattle();
			}
		}

		private void AdvanceBossBattle()
		{
			m_currentBossEntity = null;

			if (m_bossQueue.Count == 0)
			{
				m_bossBattleActive = false;
			}
			else
			{
				m_bossSpawnDelayed = true;
				m_bossSpawnDelayTimer = BossSpawnDelay;
			}
		}

		private bool IsEntityAlive(Entity entity)
		{
			if (entity == null) return false;
			if (!Project.Entities.Contains(entity))
				return false;
			var health = entity.FindComponent<ComponentHealth>();
			return health != null && health.Health > 0f;
		}

		private void SendWaveMessage()
		{
			int maxWave = m_waves.Keys.Max();

			// Si la ola especial está activa, mostrar solo el mensaje especial
			if (m_specialWaveActive)
			{
				bool banditInvasionActive = (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive && m_subsystemBanditInvasion.IsWarAccepted);
				bool isFinalWave = (m_currentWave == MaxWave);
				if (!banditInvasionActive || !isFinalWave || m_specialWaveEntries == null)
				{
					// Si las condiciones fallan, desactivar y continuar con el mensaje normal
					m_specialWaveActive = false;
					SetCurrentWave(m_currentWave);
					// No retornar, continuar con el mensaje normal
				}
				else
				{
					// Mostrar mensaje especial y retornar (no mostrar FinalWave)
					string largeText = LanguageControl.Get("ZombiesSpawn", "CombinedWave");
					foreach (var player in m_subsystemPlayers.ComponentPlayers)
					{
						player.ComponentGui.DisplayLargeMessage(largeText, "", 3f, 0f);
					}
					return; // <--- Asegurar que no se ejecute el resto
				}
			}

			// Mensaje normal de oleada (solo si no está activa la ola especial)
			string waveMessage = string.Format(LanguageControl.Get("ZombiesSpawn", "WaveMessage"), m_currentWave);
			foreach (var player in m_subsystemPlayers.ComponentPlayers)
			{
				player.ComponentGui.DisplayLargeMessage(waveMessage, "", 3f, 0f);
			}

			// Solo mostrar FinalWave si NO es la ola especial
			if (m_currentWave == maxWave)
			{
				string finalMessage = LanguageControl.Get("ZombiesSpawn", "FinalWave");
				foreach (var player in m_subsystemPlayers.ComponentPlayers)
				{
					player.ComponentGui.DisplaySmallMessage(finalMessage, new Color(255, 0, 0), true, true);
				}
			}
		}

		private bool AdvanceToNextWave()
		{
			if (m_isAdvancingWave) return false;
			m_isAdvancingWave = true;

			m_hasSpawnedBossThisNight = false;
			m_bossBattleActive = false;
			m_bossSpawnDelayed = false;
			m_bossQueue.Clear();
			m_currentBossEntity = null;

			int nextWave = m_currentWave + 1;
			int maxWave = m_waves.Keys.Max();

			bool advanced = false;
			if (nextWave <= maxWave && m_waves.ContainsKey(nextWave))
			{
				m_currentWave = nextWave;
				SetCurrentWave(m_currentWave);
				advanced = true;
			}

			m_isAdvancingWave = false;
			return advanced;
		}

		private Vector3 GetValidSpawnPoint()
		{
			foreach (var player in m_subsystemPlayers.ComponentPlayers)
			{
				var camera = player.GameWidget.ActiveCamera;
				for (int i = 0; i < 5; i++)
				{
					var point = m_subsystemCreatureSpawn.GetRandomSpawnPoint(camera, SpawnLocationType.Surface);
					if (point.HasValue)
					{
						int x = point.Value.X;
						int y = point.Value.Y - 1;
						int z = point.Value.Z;

						int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
						int contents = Terrain.ExtractContents(cellValue);
						if (m_allowedBlockIndices.Contains(contents))
						{
							Block block = BlocksManager.Blocks[contents];
							if (block.IsCollidable)
								return new Vector3(point.Value.X + 0.5f, point.Value.Y, point.Value.Z + 0.5f);
						}
					}
				}
			}
			return Vector3.Zero;
		}

		private Vector3 GetRandomFlyingSpawnPoint()
		{
			foreach (var player in m_subsystemPlayers.ComponentPlayers)
			{
				var camera = player.GameWidget.ActiveCamera;
				for (int i = 0; i < 5; i++)
				{
					var point = m_subsystemCreatureSpawn.GetRandomSpawnPoint(camera, SpawnLocationType.Surface);
					if (point.HasValue)
					{
						int groundY = point.Value.Y;
						int airY = groundY + m_random.Int(10, 30);

						if (airY >= 1 && airY <= 255)
						{
							return new Vector3(point.Value.X + 0.5f, airY, point.Value.Z + 0.5f);
						}
					}
				}

				Vector3 playerPos = player.ComponentBody.Position;
				for (int i = 0; i < 3; i++)
				{
					float angle = m_random.Float(0, 2 * MathUtils.PI);
					float distance = m_random.Float(20, 40);
					int x = (int)(playerPos.X + MathF.Cos(angle) * distance);
					int z = (int)(playerPos.Z + MathF.Sin(angle) * distance);
					int y = m_random.Int(70, 110);

					return new Vector3(x + 0.5f, y, z + 0.5f);
				}
			}
			return Vector3.Zero;
		}

		private void SendMessageToAllPlayers(string message, Color color)
		{
			foreach (var player in m_subsystemPlayers.ComponentPlayers)
			{
				player.ComponentGui.DisplaySmallMessage(message, color, false, true);
			}
		}

		private string GetRandomMountTemplateForZombie()
		{
			float roll = m_random.Float(0f, 1f);
			if (roll < m_flyMountProbability)
				return "InfectedFly1";
			if (roll < m_flyMountProbability + m_bearMountProbability)
				return "InfectedBear";
			if (roll < m_flyMountProbability + m_bearMountProbability + m_horseMountProbability)
			{
				List<string> horseList = new List<string>(MountableHorseTemplates);
				return horseList[m_random.Int(0, horseList.Count - 1)];
			}
			return null;
		}

		private bool TrySpawnMountedCreature(string zombieTemplate, Vector3 spawnPos)
		{
			if (!MountedZombiesEnabled) return false;

			string mountTemplate = GetRandomMountTemplateForZombie();
			if (string.IsNullOrEmpty(mountTemplate)) return false;

			int totalCreatures = m_subsystemCreatureSpawn.CountCreatures(false);
			if (totalCreatures + 2 > MaxGlobalCreatures) return false;

			Vector2 areaMin = new Vector2(spawnPos.X - 16, spawnPos.Z - 16);
			Vector2 areaMax = new Vector2(spawnPos.X + 16, spawnPos.Z + 16);
			int areaCount = m_subsystemCreatureSpawn.CountCreaturesInArea(areaMin, areaMax, false);
			if (areaCount + 2 > MaxCreaturesPerArea) return false;

			Entity mountEntity = m_subsystemCreatureSpawn.SpawnCreature(mountTemplate, spawnPos, false);
			if (mountEntity == null) return false;

			ComponentMount mountComp = mountEntity.FindComponent<ComponentMount>();
			if (mountComp == null)
			{
				Project.RemoveEntity(mountEntity, true);
				return false;
			}

			Entity zombieEntity = m_subsystemCreatureSpawn.SpawnCreature(zombieTemplate, spawnPos, false);
			if (zombieEntity == null)
			{
				Project.RemoveEntity(mountEntity, true);
				return false;
			}

			ComponentRider rider = zombieEntity.FindComponent<ComponentRider>();
			if (rider == null)
			{
				Project.RemoveEntity(zombieEntity, true);
				Project.RemoveEntity(mountEntity, true);
				return false;
			}

			rider.StartMounting(mountComp);
			return true;
		}

		// ===== SPAWN NORMAL DE INFECTED SPIDER (SUPERFICIE) =====
		private void SpawnNormalSpidersInChunk(SpawnChunk chunk, int maxAttempts)
		{
			int currentCount = m_cachedSpiderCount;
			if (currentCount >= SpiderNormalTotalLimit)
				return;

			Vector2 c1 = new Vector2(chunk.Point.X * 16, chunk.Point.Y * 16) - new Vector2(16);
			Vector2 c2 = new Vector2((chunk.Point.X + 1) * 16, (chunk.Point.Y + 1) * 16) + new Vector2(16);
			int areaCount = CountSpidersInArea(c1, c2);

			for (int i = 0; i < maxAttempts; i++)
			{
				if (currentCount >= SpiderNormalTotalLimit || areaCount >= SpiderNormalAreaLimit)
					break;

				Point3? spawnPoint = GetRandomSurfaceChunkSpawnPoint(chunk);
				if (!spawnPoint.HasValue)
					continue;

				int spawned = SpawnSpidersAtPoint(spawnPoint.Value, false);
				currentCount += spawned;
				areaCount += spawned;
			}
		}

		private float CalculateNormalSpiderSuitability(Point3 point)
		{
			int x = point.X;
			int y = point.Y;
			int z = point.Z;

			if (!TestSurfaceSpiderSpawnPoint(point))
				return 0f;

			if (m_subsystemSky.SkyLightIntensity >= NightLightThreshold)
				return 0f;

			return SpiderNormalSuitability;
		}

		// ===== SPAWN CONSTANTE DE INFECTED SPIDER (SUPERFICIE) =====
		private void SpawnConstantSpidersInChunk(SpawnChunk chunk, int maxAttempts)
		{
			int totalLimit = (m_subsystemGameInfo.WorldSettings.GameMode >= GameMode.Challenging)
				? SpiderConstantTotalLimitChallenging
				: SpiderConstantTotalLimitNormal;

			int currentCount = m_cachedSpiderCount;
			if (currentCount >= totalLimit)
				return;

			Vector2 c1 = new Vector2(chunk.Point.X * 16, chunk.Point.Y * 16) - new Vector2(SpiderConstantAreaRadius);
			Vector2 c2 = new Vector2((chunk.Point.X + 1) * 16, (chunk.Point.Y + 1) * 16) + new Vector2(SpiderConstantAreaRadius);
			int areaCount = CountSpidersInArea(c1, c2);

			for (int i = 0; i < maxAttempts; i++)
			{
				if (currentCount >= totalLimit || areaCount >= SpiderConstantAreaLimit)
					break;

				Point3? spawnPoint = GetRandomSurfaceChunkSpawnPoint(chunk);
				if (!spawnPoint.HasValue)
					continue;

				int spawned = SpawnSpidersAtPoint(spawnPoint.Value, true);
				currentCount += spawned;
				areaCount += spawned;
			}
		}

		private int SpawnSpidersAtPoint(Point3 point, bool constantSpawn)
		{
			Vector3 position = new Vector3(
				point.X + m_random.Float(0.4f, 0.6f),
				point.Y + 1.1f,
				point.Z + m_random.Float(0.4f, 0.6f)
			);

			Entity entity = m_subsystemCreatureSpawn.SpawnCreature(
				InfectedSpiderTemplateName,
				position,
				constantSpawn
			);

			return entity != null ? 1 : 0;
		}

		private int CountSpidersInWorld()
		{
			return m_cachedSpiderCount;
		}

		private int CountSpidersFromBodies()
		{
			int count = 0;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body.Entity.ValuesDictionary.DatabaseObject?.Name == InfectedSpiderTemplateName)
				{
					count++;
				}
			}
			return count;
		}

		private int CountSpidersInArea(Vector2 c1, Vector2 c2)
		{
			int count = 0;
			m_tempBodiesArray.Clear();
			m_subsystemBodies.FindBodiesInArea(c1, c2, m_tempBodiesArray);

			for (int i = 0; i < m_tempBodiesArray.Count; i++)
			{
				ComponentBody body = m_tempBodiesArray.Array[i];
				if (body.Entity.ValuesDictionary.DatabaseObject?.Name == InfectedSpiderTemplateName)
				{
					Vector3 position = body.Position;
					if (position.X >= c1.X && position.X <= c2.X &&
						position.Z >= c1.Y && position.Z <= c2.Y)
					{
						count++;
					}
				}
			}
			return count;
		}

		private Point3? GetRandomSurfaceChunkSpawnPoint(SpawnChunk chunk)
		{
			for (int i = 0; i < 5; i++)
			{
				int x = 16 * chunk.Point.X + m_random.Int(0, 15);
				int z = 16 * chunk.Point.Y + m_random.Int(0, 15);

				int topHeight = m_subsystemTerrain.Terrain.GetTopHeight(x, z);

				for (int offset = 0; offset <= 2; offset++)
				{
					int y = topHeight + offset;
					if (y > 0 && y < 255 && TestSurfaceSpiderSpawnPoint(new Point3(x, y, z)))
					{
						return new Point3(x, y, z);
					}
				}
			}
			return null;
		}

		private bool TestSurfaceSpiderSpawnPoint(Point3 spawnPoint)
		{
			int x = spawnPoint.X;
			int y = spawnPoint.Y;
			int z = spawnPoint.Z;

			if (y <= 3 || y >= 253)
				return false;

			int topHeight = m_subsystemTerrain.Terrain.GetTopHeight(x, z);
			if (y > topHeight + 1 || y < topHeight - 1)
				return false;

			int cellBelow = m_subsystemTerrain.Terrain.GetCellValueFast(x, y - 1, z);
			int cellCurrent = m_subsystemTerrain.Terrain.GetCellValueFast(x, y, z);
			int cellAbove = m_subsystemTerrain.Terrain.GetCellValueFast(x, y + 1, z);

			Block blockBelow = BlocksManager.Blocks[Terrain.ExtractContents(cellBelow)];
			Block blockCurrent = BlocksManager.Blocks[Terrain.ExtractContents(cellCurrent)];
			Block blockAbove = BlocksManager.Blocks[Terrain.ExtractContents(cellAbove)];

			if (blockBelow is WaterBlock || blockBelow is MagmaBlock) return false;
			if (blockCurrent is WaterBlock || blockCurrent is MagmaBlock) return false;
			if (blockAbove is WaterBlock || blockAbove is MagmaBlock) return false;

			int belowContents = Terrain.ExtractContents(cellBelow);
			if (!m_allowedBlockIndices.Contains(belowContents))
				return false;

			if (blockAbove is LeavesBlock)
				return false;

			if (!blockBelow.IsCollidable_(cellBelow)) return false;
			if (blockCurrent.IsCollidable_(cellCurrent)) return false;
			if (blockAbove.IsCollidable_(cellAbove)) return false;

			int cellLight = m_subsystemTerrain.Terrain.GetCellLightFast(x, y, z);
			if (m_subsystemSky.SkyLightValue - cellLight > 3)
				return false;

			return true;
		}
		// ===== FIN SPAWN DE INFECTED SPIDER =====

		private void SpawnMidnightBosses()
		{
			// Si la ola especial está activa, solo se permite la aparición de LaBandida
			if (m_specialWaveActive)
			{
				if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.BossPendingForMidnight)
				{
					m_subsystemBanditInvasion.SpawnBossNow();
				}
				// No spawnear ningún otro jefe en esta medianoche
				return;
			}

			// Comportamiento normal: spawnear jefes de la oleada actual
			if (m_currentWaveEntries == null || m_currentWaveEntries.Count == 0)
				return;

			var bossEntries = m_currentWaveEntries
				.Where(e => BossTemplates.Contains(e.TemplateName))
				.ToList();

			if (bossEntries.Count == 0)
				return;

			int bossesSpawned = 0;
			foreach (var bossEntry in bossEntries)
			{
				Vector3 spawnPos = GetBossSpawnPoint(40f, 70f);
				if (spawnPos == Vector3.Zero)
					spawnPos = GetAlternativeBossSpawnPoint(20f, 100f);
				if (spawnPos == Vector3.Zero)
					continue;
				if (!CanSpawnCreature(bossEntry.TemplateName, spawnPos))
					continue;
				Entity boss = m_subsystemCreatureSpawn.SpawnCreature(bossEntry.TemplateName, spawnPos, false);
				if (boss != null)
				{
					bossesSpawned++;
					string displayName = GetCreatureDisplayName(boss);
					string message = string.Format(LanguageControl.Get("ZombiesSpawn", "BossAppeared"), displayName);
					SendMessageToAllPlayers(message, new Color(255, 50, 50));
				}
			}
			if (bossesSpawned > 0 && m_subsystemAudio != null)
				m_subsystemAudio.PlaySound("Audio/UI/Tank Warning Sound", 1f, 0f, 0f, 0f);
		}

		private string GetCreatureDisplayName(Entity entity)
		{
			var creature = entity.FindComponent<ComponentCreature>();
			if (creature != null && !string.IsNullOrEmpty(creature.DisplayName))
				return creature.DisplayName;

			// Fallback: nombre de la plantilla
			return entity.ValuesDictionary.DatabaseObject?.Name ?? "Jefe desconocido";
		}
	}
}
