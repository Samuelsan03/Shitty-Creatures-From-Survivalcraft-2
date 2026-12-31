using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class SubsystemBanditInvasion : Subsystem, IUpdateable
	{
		private SubsystemGameInfo m_subsystemGameInfo;
		private SubsystemTimeOfDay m_subsystemTimeOfDay;
		private SubsystemBodies m_subsystemBodies;
		private SubsystemPlayers m_subsystemPlayers;
		private SubsystemGreenNightSky m_subsystemGreenNightSky;
		// Referencia al loader de criaturas (SubsystemCreatureSpawn).
		// Se usa para que el spawn de los narcos de la invasión pase por el loader
		// (ProcessSpawnPoint / TestSpawnPoint / CalculateSpawnSuitability / SpawnCreatures)
		// y así se mantenga integrado con el sistema de SpawnChunks del SubsystemSpawn
		// (guardado/carga/despawn/respawn).
		private SubsystemCreatureSpawn m_subsystemCreatureSpawn;
		private Random m_random = new Random();

		public event Action InvasionCompleted;

		private List<BanditSpawnData> m_bandits = new List<BanditSpawnData>();

		private bool m_acceptedWar;
		private bool m_invasionActive;
		private bool m_invasionStarted;
		private bool m_invasionCompleted;
		private bool m_wasRejected;

		private bool m_greenNightWasActiveDuringInvasion;

		private bool m_needsInitialSync;
		private bool m_restoredFromSave;
		private bool m_wasEffectiveInvasionTime;

		private bool m_bossSpawnedThisWar;

		// Cara a cara: la invasión termina al amanecer y la cita queda
		// pendiente hasta que el jugador la llama con la carta de día.
		private bool m_faceToFacePending;
		private bool m_faceToFaceActive;
		private bool m_faceEscortSpawned;
		private bool m_faceReinforcementsSpawned;
		private float m_faceStandoffTimer;
		private Entity m_bossEntity;
		private List<Entity> m_faceBandits = new List<Entity>();

		private const float FaceStandoffTime = 3f;
		private const int FaceEscortCount = 4;
		private const int FaceReinforcementCount = 3;
		// Spawn activo de invasión (intervalo y límite se mantienen,
		// pero ahora el spawn se enruta a través del loader).
		private const float InvasionSpawnInterval = 2.5f;
		private float m_invasionSpawnTimer;
		private const int MaxInvasionBandits = 15;

		private static readonly HashSet<string> m_banditNames = new HashSet<string>
				{
						"Bandit1", "Bandit2", "Bandit3", "Bandit4", "Bandit5",
						"Bandit6", "Bandit7", "Bandit8", "Bandit9", "Bandit10",
						"Bandit11", "Bandit12", "Bandit13", "Bandit14", "Bandit15",
						"Bandit16", "Bandit17", "FirearmsDealer"
				};

		public bool IsWarAccepted => m_acceptedWar;
		public bool IsWarRejected => m_wasRejected;
		public bool IsWarCompleted => m_invasionCompleted;
		public bool WasGreenNightActiveDuringInvasion => m_greenNightWasActiveDuringInvasion;
		public bool IsFaceToFacePending => m_faceToFacePending;
		public bool IsFaceToFaceActive => m_faceToFaceActive;
		public bool BossSpawnedThisWar => m_bossSpawnedThisWar;

		public UpdateOrder UpdateOrder => UpdateOrder.Default;
		public bool IsInvasionActive => m_invasionActive;

		public float GetBanditProbability(string name)
		{
			var data = m_bandits.FirstOrDefault(b => b.Name == name);
			return data != null ? data.Probability : 1.0f;
		}

		public void AcceptWar()
		{
			if (m_invasionCompleted)
			{
				m_invasionCompleted = false;
				m_invasionActive = false;
				m_invasionStarted = false;
				m_acceptedWar = true;
				m_wasRejected = false;
				m_greenNightWasActiveDuringInvasion = false;
				m_bossSpawnedThisWar = false;
				m_faceToFacePending = false;
				m_faceToFaceActive = false;
				m_faceEscortSpawned = false;
				m_faceReinforcementsSpawned = false;
				m_faceStandoffTimer = 0f;
				m_bossEntity = null;
				m_faceBandits.Clear();
				m_needsInitialSync = false;
				m_restoredFromSave = false;
				m_invasionSpawnTimer = 0f;
				m_wasEffectiveInvasionTime = CalculateEffectiveInvasionTime();
				return;
			}

			if (!m_acceptedWar)
			{
				m_acceptedWar = true;
				m_wasRejected = false;
				m_greenNightWasActiveDuringInvasion = false;
				m_bossSpawnedThisWar = false;
				m_faceToFacePending = false;
				m_faceToFaceActive = false;
				m_faceEscortSpawned = false;
				m_faceReinforcementsSpawned = false;
				m_faceStandoffTimer = 0f;
				m_bossEntity = null;
				m_faceBandits.Clear();
				m_restoredFromSave = false;
				m_invasionSpawnTimer = 0f;
				m_wasEffectiveInvasionTime = CalculateEffectiveInvasionTime();
			}
		}
		private void SetAllBanditsDrugTraffickerMode(bool enabled)
		{
			foreach (var body in m_subsystemBodies.Bodies)
			{
				var banditChase = body.Entity.FindComponent<ComponentBanditChaseBehavior>();
				if (banditChase != null)
				{
					banditChase.IsDrugTraffickerMode = enabled;
					if (!enabled)
						banditChase.StopAttack();
				}
			}
		}

		private void SyncBanditsDrugTraffickerMode()
		{
			foreach (var body in m_subsystemBodies.Bodies)
			{
				var banditChase = body.Entity.FindComponent<ComponentBanditChaseBehavior>();
				if (banditChase != null)
				{
					banditChase.IsDrugTraffickerMode = m_invasionActive;
					if (!m_invasionActive)
						banditChase.StopAttack();
				}
			}
		}

		public override void Load(ValuesDictionary valuesDictionary)
		{
			m_subsystemGameInfo = Project.FindSubsystem<SubsystemGameInfo>(true);
			m_subsystemTimeOfDay = Project.FindSubsystem<SubsystemTimeOfDay>(true);
			m_subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);
			m_subsystemPlayers = Project.FindSubsystem<SubsystemPlayers>(true);
			m_subsystemGreenNightSky = Project.FindSubsystem<SubsystemGreenNightSky>(false);
			// Obtenemos la referencia al loader de criaturas para enrutar el spawn
			// de la invasión a través de SpawnCreatures() (manteniendo el loader del spawn).
			m_subsystemCreatureSpawn = Project.FindSubsystem<SubsystemCreatureSpawn>(true);

			LoadBanditsFromXml();

			m_acceptedWar = valuesDictionary.GetValue<bool>("AcceptedWar", false);
			m_invasionCompleted = valuesDictionary.GetValue<bool>("InvasionCompleted", false);
			m_wasRejected = valuesDictionary.GetValue<bool>("WasRejected", false);
			m_greenNightWasActiveDuringInvasion = valuesDictionary.GetValue<bool>("GreenNightWasActiveDuringInvasion", false);
			m_invasionActive = valuesDictionary.GetValue<bool>("InvasionActive", false);
			m_invasionStarted = valuesDictionary.GetValue<bool>("InvasionStarted", false);
			m_bossSpawnedThisWar = valuesDictionary.GetValue<bool>("BossSpawnedThisWar", false);
			m_faceToFacePending = valuesDictionary.GetValue<bool>("FaceToFacePending", false);
			m_faceToFaceActive = valuesDictionary.GetValue<bool>("FaceToFaceActive", false);
			m_faceEscortSpawned = valuesDictionary.GetValue<bool>("FaceEscortSpawned", false);
			m_faceReinforcementsSpawned = valuesDictionary.GetValue<bool>("FaceReinforcementsSpawned", false);

			m_wasEffectiveInvasionTime = CalculateEffectiveInvasionTime();
			m_restoredFromSave = true;

			if (m_invasionCompleted)
			{
				m_invasionActive = false;
				m_invasionStarted = false;
				m_faceToFacePending = false;
				m_faceToFaceActive = false;
				m_needsInitialSync = false;
			}
			else if (m_faceToFaceActive)
			{
				m_invasionActive = true;
				m_invasionStarted = true;
				m_needsInitialSync = true;
			}
			else if (m_acceptedWar && !m_faceToFacePending && !m_invasionActive && m_wasEffectiveInvasionTime)
			{
				m_invasionActive = true;
				m_invasionStarted = true;
				m_needsInitialSync = true;
			}
			else
			{
				m_needsInitialSync = m_invasionActive;
			}
		}

		public override void Save(ValuesDictionary valuesDictionary)
		{
			valuesDictionary.SetValue("AcceptedWar", m_acceptedWar);
			valuesDictionary.SetValue("InvasionCompleted", m_invasionCompleted);
			valuesDictionary.SetValue("WasRejected", m_wasRejected);
			valuesDictionary.SetValue("GreenNightWasActiveDuringInvasion", m_greenNightWasActiveDuringInvasion);
			valuesDictionary.SetValue("InvasionActive", m_invasionActive);
			valuesDictionary.SetValue("InvasionStarted", m_invasionStarted);
			valuesDictionary.SetValue("BossSpawnedThisWar", m_bossSpawnedThisWar);
			valuesDictionary.SetValue("FaceToFacePending", m_faceToFacePending);
			valuesDictionary.SetValue("FaceToFaceActive", m_faceToFaceActive);
			valuesDictionary.SetValue("FaceEscortSpawned", m_faceEscortSpawned);
			valuesDictionary.SetValue("FaceReinforcementsSpawned", m_faceReinforcementsSpawned);
		}

		public void CancelWar()
		{
			if (m_invasionCompleted) return;

			m_acceptedWar = false;
			m_wasRejected = true;
			m_greenNightWasActiveDuringInvasion = false;
			m_restoredFromSave = false;

			if (m_faceToFaceActive)
			{
				RemoveFaceBandits();
				if (m_bossEntity != null && m_bossEntity.IsAddedToProject)
				{
					Project.RemoveEntity(m_bossEntity, true);
				}
			}
			m_faceToFacePending = false;
			m_faceToFaceActive = false;
			m_faceEscortSpawned = false;
			m_faceReinforcementsSpawned = false;
			m_faceStandoffTimer = 0f;
			m_bossEntity = null;
			m_bossSpawnedThisWar = false;

			if (m_invasionActive)
			{
				m_invasionActive = false;
				m_invasionStarted = false;
				m_invasionSpawnTimer = 0f;
				SetAllBanditsDrugTraffickerMode(false);
			}

			m_wasEffectiveInvasionTime = CalculateEffectiveInvasionTime();
		}
		private bool CalculateEffectiveInvasionTime()
		{
			float timeOfDay = m_subsystemTimeOfDay.TimeOfDay;
			float middawn = m_subsystemTimeOfDay.Middawn;
			const float dawnTolerance = 0.005f;
			bool isEndMoment = Math.Abs(timeOfDay - middawn) < dawnTolerance;

			if (isEndMoment)
				return false;

			if (m_subsystemGreenNightSky != null && m_subsystemGreenNightSky.IsGreenNightActive)
				return true;

			return IsInvasionTime();
		}

		private bool IsInvasionTime()
		{
			TimeOfDayMode mode = m_subsystemGameInfo.WorldSettings.TimeOfDayMode;

			if (mode == TimeOfDayMode.Day || mode == TimeOfDayMode.Sunrise)
				return false;

			if (mode == TimeOfDayMode.Night || mode == TimeOfDayMode.Sunset)
				return true;

			if (mode == TimeOfDayMode.Changing)
			{
				float timeOfDay = m_subsystemTimeOfDay.TimeOfDay;
				float duskStart = m_subsystemTimeOfDay.DuskStart;
				float middawn = m_subsystemTimeOfDay.Middawn;

				return timeOfDay >= duskStart || timeOfDay < middawn;
			}

			return false;
		}

		private void LoadBanditsFromXml()
		{
			XElement root = null;
			try
			{
				root = ContentManager.Get<XElement>("Waves/BanditInvasion");
			}
			catch (Exception ex)
			{
				Log.Error($"Error cargando BanditInvasion.xml: {ex.Message}");
			}

			if (root == null)
			{
				m_bandits.Add(new BanditSpawnData("Bandit1", 0.45f));
				m_bandits.Add(new BanditSpawnData("Bandit2", 0.40f));
				m_bandits.Add(new BanditSpawnData("Bandit3", 0.25f));
				m_bandits.Add(new BanditSpawnData("Bandit8", 0.55f));
				m_bandits.Add(new BanditSpawnData("Bandit9", 0.45f));
			}
			else
			{
				foreach (var element in root.Elements("Bandit"))
				{
					string name = (string)element.Attribute("name");
					float probability = (float)element.Attribute("probability");

					if (!string.IsNullOrEmpty(name) && name != "LaBandida" && probability > 0f)
					{
						m_bandits.Add(new BanditSpawnData(name, probability));
					}
				}
			}
		}

		private int CountInvasionBandits()
		{
			int count = 0;
			foreach (var body in m_subsystemBodies.Bodies)
			{
				if (body.Entity?.ValuesDictionary?.DatabaseObject?.Name != null)
				{
					string name = body.Entity.ValuesDictionary.DatabaseObject.Name;
					if (m_banditNames.Contains(name))
					{
						count++;
					}
				}
			}
			return count;
		}

		// ============================================================
		// SPAWN DE NARCOS DE LA INVASIÓN A TRAVÉS DEL LOADER
		// ------------------------------------------------------------
		// Antes este método llamaba directamente a DatabaseManager.CreateEntity
		// + Project.AddEntity, lo cual BYPASSABA el loader del spawn
		// (SubsystemCreatureSpawn) y los CreatureType registrados en
		// GenerationShittyCreaturesLoader.cs. Eso hacía que los narcos
		// no se integraran correctamente con el sistema de SpawnChunks del
		// SubsystemSpawn (guardado/carga/despawn/respawn).
		//
		// Ahora el spawn se enruta a través de SubsystemCreatureSpawn.SpawnCreatures,
		// que internamente:
		//   1. Llama a ProcessSpawnPoint -> TestSpawnPoint (valida iluminación,
		//      bloques colisionables, agua, etc.).
		//   2. Llama a CalculateSpawnSuitability -> SpawnSuitabilityFunction del
		//      CreatureType registrado (que valida IsInvasionActive + isValidGround
		//      y respeta la probabilidad del XML).
		//   3. Llama a SpawnCreature -> DatabaseManager.CreateEntity + Project.AddEntity
		//      (sigue siendo trackeado por SubsystemSpawn.OnEntityAdded, por lo que
		//      el despawn/respawn del loader funciona normalmente).
		//   4. Aplica el límite de población (CountCreatures > 8 => *0.25).
		//
		// Se mantiene el IsDrugTraffickerMode=true después del spawn (igual que
		// hace spawnBanditWithMode en GenerationShittyCreaturesLoader.cs).
		// ============================================================
		private void SpawnInvasionBandit()
		{
			ComponentPlayer targetPlayer = m_subsystemPlayers.ComponentPlayers.FirstOrDefault();
			if (targetPlayer != null)
			{
				SpawnInvasionBandit(targetPlayer.ComponentBody.Position, 25f, 45f);
			}
		}

		private Entity SpawnInvasionBandit(Vector3 center, float minDistance, float maxDistance)
		{
			if (m_bandits.Count == 0) return null;
			if (m_subsystemCreatureSpawn == null) return null;

			// Seleccionar bandido aleatorio basado en probabilidad del XML
			float totalWeight = 0f;
			for (int i = 0; i < m_bandits.Count; i++)
			{
				totalWeight += m_bandits[i].Probability;
			}

			float roll = m_random.Float(0f, totalWeight);
			float cumulative = 0f;
			string selectedName = null;
			for (int i = 0; i < m_bandits.Count; i++)
			{
				cumulative += m_bandits[i].Probability;
				if (roll < cumulative)
				{
					selectedName = m_bandits[i].Name;
					break;
				}
			}
			if (selectedName == null) return null;

			// Buscar el CreatureType registrado en el loader (GenerationShittyCreaturesLoader.cs)
			// que corresponde al bandido seleccionado. Esto asegura que el spawn use el
			// SpawnSuitabilityFunction y SpawnFunction correctos del loader.
			SubsystemCreatureSpawn.CreatureType creatureType = null;
			foreach (var ct in m_subsystemCreatureSpawn.m_creatureTypes)
			{
				if (ct.Name == selectedName)
				{
					creatureType = ct;
					break;
				}
			}
			if (creatureType == null) return null;

			Vector3 centerPos = center;
			SubsystemTerrain terrain = Project.FindSubsystem<SubsystemTerrain>(true);

			// Intentar encontrar punto de spawn válido.
			// El spawn final lo decide el loader vía SpawnCreatures -> ProcessSpawnPoint +
			// CalculateSpawnSuitability, así que aquí sólo proveemos puntos candidatos.
			for (int attempt = 0; attempt < 5; attempt++)
			{
				float angle = m_random.Float(0f, 2f * MathF.PI);
				float distance = m_random.Float(minDistance, maxDistance);
				int targetX = (int)(centerPos.X + MathF.Cos(angle) * distance);
				int targetZ = (int)(centerPos.Z + MathF.Sin(angle) * distance);

				TerrainChunk chunk = terrain.Terrain.GetChunkAtCell(targetX, targetZ);
				if (chunk == null || chunk.State <= TerrainChunkState.InvalidPropagatedLight)
					continue;

				int topY = terrain.Terrain.GetTopHeight(targetX, targetZ);
				if (topY <= 3 || topY >= 253)
					continue;

				// Punto candidato en la superficie. SpawnCreatures internamente
				// hará ProcessSpawnPoint (busca Y válido cerca) y validará la
				// idoneidad con la SpawnSuitabilityFunction del CreatureType.
				Point3 spawnPoint = new Point3(targetX, topY, targetZ);

				List<Entity> entities = m_subsystemCreatureSpawn.SpawnCreatures(
						creatureType, selectedName, spawnPoint, 1);

				if (entities.Count > 0)
				{
					// El loader creó la entidad vía SpawnCreature (que ya hace
					// Project.AddEntity, por lo que SubsystemSpawn la trackea
					// automáticamente para despawn/respawn). Ahora aplicamos
					// el modo narco igual que hace spawnBanditWithMode.
					Entity entity = entities[0];
					var banditChase = entity.FindComponent<ComponentBanditChaseBehavior>();
					if (banditChase != null)
					{
						banditChase.IsDrugTraffickerMode = true;
					}
					return entity; // Spawn exitoso, salimos.
				}
			}
			return null;
		}

		public void Update(float dt)
		{
			if (m_needsInitialSync)
			{
				m_needsInitialSync = false;
				SyncBanditsDrugTraffickerMode();
			}

			if (m_invasionCompleted)
				return;

			bool effectiveInvasionTime = CalculateEffectiveInvasionTime();

			if (m_faceToFaceActive)
			{
				UpdateFaceToFace(dt, effectiveInvasionTime);
				m_restoredFromSave = false;
				m_wasEffectiveInvasionTime = effectiveInvasionTime;
				return;
			}

			if (!m_acceptedWar)
			{
				if (m_invasionActive)
				{
					m_invasionActive = false;
					m_invasionSpawnTimer = 0f;
					SetAllBanditsDrugTraffickerMode(false);
				}
				m_wasEffectiveInvasionTime = effectiveInvasionTime;
				m_restoredFromSave = false;
				return;
			}

			// La cita está pendiente: la invasión no se reinicia de noche,
			// se espera a que el jugador la llame con la carta de día.
			if (m_faceToFacePending)
			{
				m_wasEffectiveInvasionTime = effectiveInvasionTime;
				m_restoredFromSave = false;
				return;
			}

			if (!m_invasionActive && effectiveInvasionTime)
			{
				m_invasionActive = true;
				m_invasionStarted = true;
				m_invasionSpawnTimer = 0f;
				m_bossSpawnedThisWar = false;
				SetAllBanditsDrugTraffickerMode(true);
			}

			if (m_invasionActive && m_subsystemGreenNightSky != null && m_subsystemGreenNightSky.IsGreenNightActive)
			{
				m_greenNightWasActiveDuringInvasion = true;
			}

			// Amanecer: la invasión termina, pero la guerra no. Queda
			// pendiente el cara a cara con la líder.
			if (m_invasionActive && !effectiveInvasionTime)
			{
				m_invasionActive = false;
				m_invasionStarted = false;
				m_faceToFacePending = true;
				m_bossSpawnedThisWar = false;
				m_invasionSpawnTimer = 0f;
				SetAllBanditsDrugTraffickerMode(false);

				foreach (var player in m_subsystemPlayers.ComponentPlayers)
				{
					player.ComponentGui.DisplaySmallMessage(LanguageControl.Get("SubsystemBanditInvasion", 5), new Color(255, 50, 50), false, true);
				}

				InvasionCompleted?.Invoke();
			}

			m_restoredFromSave = false;
			m_wasEffectiveInvasionTime = effectiveInvasionTime;

			if (!m_invasionActive)
				return;

			m_invasionSpawnTimer += dt;
			if (m_invasionSpawnTimer >= InvasionSpawnInterval)
			{
				m_invasionSpawnTimer -= InvasionSpawnInterval;

				if (CountInvasionBandits() < MaxInvasionBandits)
				{
					SpawnInvasionBandit();
				}
			}
		}

		public bool StartFaceToFace(ComponentPlayer player)
		{
			if (!m_faceToFacePending || m_faceToFaceActive || player == null)
				return false;

			bool isGreenNightActive = m_subsystemGreenNightSky != null && m_subsystemGreenNightSky.IsGreenNightActive;
			bool isNight = m_subsystemGameInfo.WorldSettings.TimeOfDayMode == TimeOfDayMode.Changing && IsInvasionTime();
			if (isGreenNightActive || isNight)
			{
				player.ComponentGui.DisplaySmallMessage(LanguageControl.Get("SubsystemBanditInvasion", 8), new Color(255, 200, 0), false, true);
				return false;
			}

			Vector3 spawnPos = FindFaceToFaceSpawnPoint(player);
			if (spawnPos == Vector3.Zero)
			{
				player.ComponentGui.DisplaySmallMessage(LanguageControl.Get("SubsystemBanditInvasion", 9), new Color(255, 200, 0), false, true);
				return false;
			}

			m_faceToFacePending = false;
			m_faceToFaceActive = true;
			m_faceEscortSpawned = false;
			m_faceReinforcementsSpawned = false;
			m_faceBandits.Clear();
			m_invasionActive = true;
			m_invasionStarted = true;
			m_bossSpawnedThisWar = true;

			if (!SpawnBoss(player, spawnPos))
			{
				m_faceToFacePending = true;
				m_faceToFaceActive = false;
				m_invasionActive = false;
				m_invasionStarted = false;
				m_bossSpawnedThisWar = false;
				return false;
			}

			m_faceStandoffTimer = FaceStandoffTime;
			SetAllBanditsDrugTraffickerMode(true);
			return true;
		}

		private void UpdateFaceToFace(float dt, bool effectiveInvasionTime)
		{
			if (m_bossEntity == null)
			{
				m_bossEntity = FindBossEntity();
			}
			if (m_bossEntity == null)
			{
				m_faceToFaceActive = false;
				m_faceToFacePending = true;
				m_invasionActive = false;
				m_invasionStarted = false;
				m_bossSpawnedThisWar = false;
				m_faceStandoffTimer = 0f;
				SetAllBanditsDrugTraffickerMode(false);
				return;
			}

			ComponentHealth health = m_bossEntity.FindComponent<ComponentHealth>();
			if (health != null && health.Health <= 0f)
			{
				CompleteFaceToFace();
				return;
			}

			if (!m_bossEntity.IsAddedToProject)
			{
				m_bossEntity = null;
				m_faceToFaceActive = false;
				m_faceToFacePending = true;
				m_invasionActive = false;
				m_invasionStarted = false;
				m_bossSpawnedThisWar = false;
				m_faceStandoffTimer = 0f;
				SetAllBanditsDrugTraffickerMode(false);
				return;
			}

			RemoveDuplicateBosses();

			if (m_subsystemGameInfo.WorldSettings.TimeOfDayMode == TimeOfDayMode.Changing && effectiveInvasionTime)
			{
				WithdrawFaceToFace();
				return;
			}

			if (m_faceStandoffTimer > 0f)
			{
				m_faceStandoffTimer -= dt;
				if (m_faceStandoffTimer <= 0f)
				{
					ReleaseFaceToFace();
				}
				return;
			}

			if (!m_faceEscortSpawned)
			{
				ReleaseFaceToFace();
				return;
			}

			ComponentBanditChaseBehavior bossChase = m_bossEntity.FindComponent<ComponentBanditChaseBehavior>();
			if (bossChase != null && bossChase.Target == null)
			{
				ComponentPlayer targetPlayer = m_subsystemPlayers.ComponentPlayers.FirstOrDefault();
				if (targetPlayer != null)
				{
					ComponentCreature playerCreature = targetPlayer.Entity.FindComponent<ComponentCreature>();
					if (playerCreature != null)
					{
						bossChase.Attack(playerCreature, 999f, 999f, true);
					}
				}
			}
		}

		private void ReleaseFaceToFace()
		{
			m_faceStandoffTimer = 0f;

			if (m_bossEntity != null)
			{
				ComponentBanditChaseBehavior bossChase = m_bossEntity.FindComponent<ComponentBanditChaseBehavior>();
				if (bossChase != null)
				{
					bossChase.EndFaceToFace();
				}
			}

			if (!m_faceEscortSpawned)
			{
				m_faceEscortSpawned = true;
				SpawnFaceBandits(FaceEscortCount);
			}
		}

		private void SpawnFaceBandits(int count)
		{
			if (m_bossEntity == null) return;
			ComponentBody bossBody = m_bossEntity.FindComponent<ComponentBody>();
			if (bossBody == null) return;

			int spawned = 0;
			for (int attempt = 0; attempt < count * 3 && spawned < count; attempt++)
			{
				Entity entity = SpawnInvasionBandit(bossBody.Position, 6f, 12f);
				if (entity != null)
				{
					m_faceBandits.Add(entity);
					spawned++;
				}
			}
		}

		public void SpawnFaceToFaceReinforcements()
		{
			if (!m_faceToFaceActive || m_faceReinforcementsSpawned || m_bossEntity == null)
				return;

			m_faceReinforcementsSpawned = true;
			SpawnFaceBandits(FaceReinforcementCount);
		}

		private void CompleteFaceToFace()
		{
			ComponentCreature creature = m_bossEntity != null ? m_bossEntity.FindComponent<ComponentCreature>() : null;
			string displayName = creature != null ? creature.DisplayName : string.Empty;

			m_faceToFaceActive = false;
			m_faceToFacePending = false;
			m_invasionActive = false;
			m_invasionStarted = false;
			m_invasionCompleted = true;
			m_bossSpawnedThisWar = false;
			m_faceStandoffTimer = 0f;
			m_faceBandits.Clear();
			m_bossEntity = null;
			SetAllBanditsDrugTraffickerMode(false);

			foreach (var player in m_subsystemPlayers.ComponentPlayers)
			{
				player.ComponentGui.DisplaySmallMessage(string.Format(LanguageControl.Get("SubsystemBanditInvasion", 7), displayName), new Color(255, 200, 0), false, true);
			}
		}

		private void WithdrawFaceToFace()
		{
			ComponentCreature creature = m_bossEntity != null ? m_bossEntity.FindComponent<ComponentCreature>() : null;
			string displayName = creature != null ? creature.DisplayName : string.Empty;

			RemoveFaceBandits();
			if (m_bossEntity != null && m_bossEntity.IsAddedToProject)
			{
				Project.RemoveEntity(m_bossEntity, true);
			}

			m_faceToFacePending = true;
			m_faceToFaceActive = false;
			m_invasionActive = false;
			m_invasionStarted = false;
			m_bossSpawnedThisWar = false;
			m_faceEscortSpawned = false;
			m_faceReinforcementsSpawned = false;
			m_faceStandoffTimer = 0f;
			m_bossEntity = null;
			SetAllBanditsDrugTraffickerMode(false);

			foreach (var player in m_subsystemPlayers.ComponentPlayers)
			{
				player.ComponentGui.DisplaySmallMessage(string.Format(LanguageControl.Get("SubsystemBanditInvasion", 6), displayName), new Color(255, 200, 0), false, true);
			}
		}

		private void RemoveFaceBandits()
		{
			foreach (Entity entity in m_faceBandits)
			{
				if (entity != null && entity.IsAddedToProject)
				{
					Project.RemoveEntity(entity, true);
				}
			}
			m_faceBandits.Clear();
		}

		private void RemoveDuplicateBosses()
		{
			List<Entity> duplicates = new List<Entity>();
			foreach (Entity entity in Project.Entities)
			{
				if (entity != m_bossEntity && entity.ValuesDictionary?.DatabaseObject?.Name == "LaBandida")
				{
					ComponentHealth health = entity.FindComponent<ComponentHealth>();
					if (health != null && health.Health > 0f)
					{
						duplicates.Add(entity);
					}
				}
			}
			foreach (Entity entity in duplicates)
			{
				if (entity.IsAddedToProject)
				{
					Project.RemoveEntity(entity, true);
				}
			}
		}

		private Entity FindBossEntity()
		{
			foreach (Entity entity in Project.Entities)
			{
				if (entity.ValuesDictionary?.DatabaseObject?.Name == "LaBandida")
				{
					ComponentHealth health = entity.FindComponent<ComponentHealth>();
					if (health != null && health.Health > 0f)
					{
						return entity;
					}
				}
			}
			return null;
		}
		private bool SpawnBoss(ComponentPlayer targetPlayer, Vector3 spawnPos)
		{
			try
			{
				Entity entity = FindBossEntity();
				bool reused = entity != null;
				if (!reused)
				{
					entity = DatabaseManager.CreateEntity(Project, "LaBandida", true);
				}
				var body = entity.FindComponent<ComponentBody>(true);
				body.Position = spawnPos;
				Vector3 toPlayer = targetPlayer.ComponentBody.Position - spawnPos;
				toPlayer.Y = 0f;
				if (toPlayer.Length() > 0.01f)
				{
					body.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(toPlayer.X, toPlayer.Z));
				}
				var creature = entity.FindComponent<ComponentCreature>(true);
				creature.ConstantSpawn = true;

				var banditChase = entity.FindComponent<ComponentBanditChaseBehavior>();
				if (banditChase != null)
				{
					banditChase.IsDrugTraffickerMode = true;
				}

				if (!reused)
				{
					Project.AddEntity(entity);
				}
				m_bossEntity = entity;

				ComponentCreature playerCreature = targetPlayer.Entity.FindComponent<ComponentCreature>();
				if (banditChase != null && playerCreature != null)
				{
					banditChase.BeginFaceToFace(playerCreature);
				}

				foreach (var player in m_subsystemPlayers.ComponentPlayers)
				{
					player.ComponentGui.DisplayLargeMessage(LanguageControl.Get("SubsystemBanditInvasion", 0), LanguageControl.Get("SubsystemBanditInvasion", 1), 5f, 0f);
				}
				return true;
			}
			catch (Exception ex)
			{
				Log.Error($"Error spawning boss LaBandida: {ex.Message}");
				return false;
			}
		}
		private Vector3 FindFaceToFaceSpawnPoint(ComponentPlayer player)
		{
			Vector3 playerPos = player.ComponentBody.Position;
			SubsystemTerrain terrain = Project.FindSubsystem<SubsystemTerrain>(true);

			Vector3 forward = player.ComponentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.Length() < 0.01f)
			{
				forward = new Vector3(0f, 0f, 1f);
			}
			else
			{
				forward = Vector3.Normalize(forward);
			}
			Vector3 side = new Vector3(-forward.Z, 0f, forward.X);

			float[] distances = { 18f, 16f, 20f, 14f, 22f };
			float[] offsets = { 0f, -3f, 3f, -6f, 6f, -9f, 9f };
			foreach (float distance in distances)
			{
				foreach (float offset in offsets)
				{
					Vector3 candidate = playerPos + forward * distance + side * offset;
					Vector3 pos = FindValidSpawnAtColumn(terrain, (int)candidate.X, (int)candidate.Z, playerPos.Y);
					if (pos != Vector3.Zero)
					{
						return pos;
					}
				}
			}
			return Vector3.Zero;
		}
		private Vector3 FindValidSpawnAtColumn(SubsystemTerrain terrain, int x, int z, float referenceY)
		{
			int baseY = (int)referenceY;

			for (int i = 0; i < 30; i++)
			{
				int yUp = baseY + i;
				if (yUp > 3 && yUp < 253 && IsValidSpawnBlock(terrain, x, yUp, z))
					return new Vector3(x + 0.5f, yUp + 1.1f, z + 0.5f);

				int yDown = baseY - i;
				if (yDown > 3 && yDown < 253 && IsValidSpawnBlock(terrain, x, yDown, z))
					return new Vector3(x + 0.5f, yDown + 1.1f, z + 0.5f);
			}

			int topY = terrain.Terrain.GetTopHeight(x, z);
			if (topY > 3 && topY < 253)
			{
				for (int i = 0; i < 10; i++)
				{
					int y = topY - i;
					if (y > 3 && IsValidSpawnBlock(terrain, x, y, z))
						return new Vector3(x + 0.5f, y + 1.1f, z + 0.5f);
				}
			}

			return Vector3.Zero;
		}

		private bool IsValidSpawnBlock(SubsystemTerrain terrain, int x, int y, int z)
		{
			int below = terrain.Terrain.GetCellValueFast(x, y - 1, z);
			int current = terrain.Terrain.GetCellValueFast(x, y, z);
			int above = terrain.Terrain.GetCellValueFast(x, y + 1, z);

			Block blockBelow = BlocksManager.Blocks[Terrain.ExtractContents(below)];
			Block blockCurrent = BlocksManager.Blocks[Terrain.ExtractContents(current)];
			Block blockAbove = BlocksManager.Blocks[Terrain.ExtractContents(above)];

			bool validGround = blockBelow is GrassBlock || blockBelow is DirtBlock || blockBelow is SandBlock || blockBelow is GravelBlock;
			bool currentEmpty = !blockCurrent.IsCollidable_(current) && !(blockCurrent is WaterBlock);
			bool aboveEmpty = !blockAbove.IsCollidable_(above) && !(blockAbove is WaterBlock);

			return validGround && currentEmpty && aboveEmpty;
		}

		public bool IsBanditTemplate(string name)
		{
			if (string.IsNullOrEmpty(name)) return false;
			return m_banditNames.Contains(name);
		}

		private class BanditSpawnData
		{
			public string Name { get; }
			public float Probability { get; }

			public BanditSpawnData(string name, float probability)
			{
				Name = name;
				Probability = probability;
			}
		}
	}
}
