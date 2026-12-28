using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentAimep3EvolutionBehavior : ComponentBehavior, IUpdateable
	{
		// ===== ENUM INTERNO: ETAPAS DE EVOLUCIÓN =====
		public enum EvolutionStage
		{
			None,
			CommunityWatch,
			ScandalWave,
			EmergencySnack,
			ViralPresence
		}

		// ===== COMPORTAMIENTO =====
		// Solo manda mientras evoluciona, el resto del tiempo no interrumpe a nadie
		public override float ImportanceLevel => m_isEvolving ? 100f : 0f;

		public override string DebugInfo => $"Evolution {EvolutionLevel}/{MaxEvolutionLevel} ({Stage})";

		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		// ===== PROPIEDADES PÚBLICAS =====
		public int EvolutionLevel { get; private set; } = 0;
		public int MaxEvolutionLevel { get; private set; } = 4;
		public bool HasEvolved => EvolutionLevel > 0;
		public bool IsEvolving => m_isEvolving;
		public float EvolutionMultiplier { get; set; } = 1.4f;

		public EvolutionStage Stage =>
				(EvolutionStage)Math.Min(EvolutionLevel, (int)EvolutionStage.ViralPresence);

		public bool HasStage(EvolutionStage stage) => EvolutionLevel >= (int)stage;

		// ===== CONFIGURACIÓN (xdb) =====
		// CommunityWatch: Vigilancia de la comunidad
		public float CommunityRange { get; set; } = 24f;
		// ScandalWave: Onda de escándalo
		public float ScandalRadius { get; set; } = 6f;
		public float ScandalCooldown { get; set; } = 20f;
		public float ScandalPushForce { get; set; } = 50f;
		// EmergencySnack: Merienda de emergencia
		public float SnackHeal { get; set; } = 0.35f;
		public float SnackCooldown { get; set; } = 90f;
		// ViralPresence: Presencia viral
		public float ViralRange { get; set; } = 32f;
		public float ViralCooldown { get; set; } = 18f;
		public float ViralShieldDuration { get; set; } = 6f;

		private bool IsMaxLevel => EvolutionLevel >= MaxEvolutionLevel;
		private bool IsShieldActive => m_subsystemTime != null && m_subsystemTime.GameTime < m_shieldEndTime;
		private bool IsTeleporting => m_teleport != null && m_teleport.State != Teleport.TeleportState.Inactive;

		// El territorio y la onda crecen con la etapa, sin parámetros extra
		private float EffectiveCommunityRange =>
				CommunityRange * (HasStage(EvolutionStage.ViralPresence) ? 1.5f : 1f);
		private float EffectiveScandalRadius =>
				ScandalRadius + Math.Max(0, EvolutionLevel - (int)EvolutionStage.ScandalWave) * 1.5f;

		// ===== CAMPOS PRIVADOS =====
		private SubsystemParticles m_subsystemParticles;
		private SubsystemTime m_subsystemTime;
		private SubsystemPlayers m_subsystemPlayers;
		private SubsystemCreatureSpawn m_subsystemCreatureSpawn;
		private SubsystemBodies m_subsystemBodies;
		private SubsystemAudio m_subsystemAudio;
		private ComponentCreature m_componentCreature;
		private ComponentHealth m_componentHealth;
		private ComponentMiner m_componentMiner;
		private ComponentNewHerdBehavior m_componentHerd;
		private ComponentNewChaseBehavior m_componentChase;
		private Teleport m_teleport;

		private float m_baseAttackPower;
		private float m_baseTeleportCooldown;
		private bool m_hasSavedBaseValues = false;
		private bool m_statsInitialized = false;

		private Aimep3EvolutionParticleSystem m_particleSystem;
		private Aimep3EvolutionParticleSystem m_burstParticleSystem;
		private double m_evolutionParticleStartTime;
		private bool m_isEvolving;
		private bool m_pendingEvolution;
		private int m_queuedEvolutions;
		private const float EvolutionParticleDuration = 2.5f;

		private double m_nextCommunityCheckTime;
		private double m_nextCommunityAuraTime;
		private int m_scandalStacks;
		private bool m_scandalPending;
		private double m_lastInjuryTime;
		private double m_lastScandalTime;
		private double m_lastSnackTime;
		private double m_lastViralTime;
		private double m_shieldEndTime;
		private bool m_wasShieldActive;
		private bool m_wasTeleporting;

		private DynamicArray<ComponentBody> m_componentBodies = new DynamicArray<ComponentBody>();

		// ===== MÉTODOS PÚBLICOS =====
		public bool TryEvolve()
		{
			if (m_componentHealth == null || m_componentHealth.Health <= 0f)
				return false;

			int reserved = EvolutionLevel + m_queuedEvolutions + (m_isEvolving ? 1 : 0);
			if (reserved >= MaxEvolutionLevel)
				return false;

			// Si está evolucionando o teletransportándose, el pan queda en cola
			if (m_isEvolving || IsTeleporting)
			{
				m_queuedEvolutions++;
				return true;
			}

			StartEvolution();
			return true;
		}

		public float GetEvolutionProgress()
		{
			if (MaxEvolutionLevel <= 0) return 0f;
			return (float)EvolutionLevel / MaxEvolutionLevel;
		}

		// ===== EVOLUCIÓN =====
		private void StartEvolution()
		{
			m_isEvolving = true;
			m_pendingEvolution = true;
			StartEvolutionParticles();
		}

		private void StartEvolutionParticles()
		{
			if (m_subsystemParticles == null || m_componentCreature == null)
				return;

			if (m_particleSystem != null)
			{
				m_particleSystem.Stopped = true;
				m_particleSystem = null;
			}

			EvolutionStage nextStage = (EvolutionStage)Math.Min(
					EvolutionLevel + 1, (int)EvolutionStage.ViralPresence);

			m_particleSystem = new Aimep3EvolutionParticleSystem();
			m_particleSystem.Mode = Aimep3EvolutionParticleSystem.ParticleMode.Spiral;
			m_particleSystem.Position = m_componentCreature.ComponentBody.Position;
			m_particleSystem.Tint = GetStageColor(nextStage);
			m_particleSystem.OrbitRadius = 0.9f;
			m_particleSystem.Stopped = false;
			m_subsystemParticles.AddParticleSystem(m_particleSystem, false);
			m_evolutionParticleStartTime = m_subsystemTime.GameTime;

			if (m_subsystemAudio != null)
			{
				m_subsystemAudio.PlaySound("Audio/Creatures/aime", 1f, 0.1f * (int)nextStage,
						m_componentCreature.ComponentBody.Position, 5f, false);
			}
		}

		private void StartBurstParticles(Vector3 position, EvolutionStage stage, float orbitRadius)
		{
			if (m_subsystemParticles == null)
				return;

			if (m_burstParticleSystem != null)
			{
				m_burstParticleSystem.Stopped = true;
				m_burstParticleSystem = null;
			}

			m_burstParticleSystem = new Aimep3EvolutionParticleSystem();
			m_burstParticleSystem.Mode = Aimep3EvolutionParticleSystem.ParticleMode.Burst;
			m_burstParticleSystem.Position = position;
			m_burstParticleSystem.Tint = GetStageColor(stage);
			m_burstParticleSystem.OrbitRadius = orbitRadius;
			m_burstParticleSystem.Stopped = false;
			m_subsystemParticles.AddParticleSystem(m_burstParticleSystem, false);

			// La ráfaga dura poco, se detiene sola
			double stopTime = m_subsystemTime.GameTime + 0.8;
			Aimep3EvolutionParticleSystem burst = m_burstParticleSystem;
			m_subsystemTime.QueueGameTimeDelayedExecution(stopTime, () =>
			{
				if (burst != null)
					burst.Stopped = true;
			});
		}

		private Color GetStageColor(EvolutionStage stage)
		{
			switch (stage)
			{
				case EvolutionStage.CommunityWatch:
					return new Color(255, 105, 180);
				case EvolutionStage.ScandalWave:
					return new Color(255, 200, 60);
				case EvolutionStage.EmergencySnack:
					return new Color(120, 255, 190);
				case EvolutionStage.ViralPresence:
					return new Color(180, 110, 255);
				default:
					return Color.White;
			}
		}

		private void ApplyEvolution()
		{
			if (!m_pendingEvolution) return;
			m_pendingEvolution = false;

			if (EvolutionLevel >= MaxEvolutionLevel)
			{
				m_queuedEvolutions = 0;
				return;
			}

			EvolutionLevel++;
			RecalculateStats();

			// Curación directa, sin Heal(): su HealFactor es 666 y la llenaría entera
			m_componentHealth.Health = MathUtils.Saturate(m_componentHealth.Health + 0.15f);

			AchievementsManager.OnAimep3Evolution(Project, EvolutionLevel, MaxEvolutionLevel);
			NotifyPlayers();

			if (m_queuedEvolutions > 0 && EvolutionLevel < MaxEvolutionLevel && !IsTeleporting)
			{
				m_queuedEvolutions--;
				StartEvolution();
			}
		}

		private void RecalculateStats()
		{
			if (m_componentHealth == null || m_componentMiner == null)
				return;
			if (m_baseAttackPower <= 0f)
				return;

			float attackMultiplier = (float)Math.Pow(EvolutionMultiplier, EvolutionLevel);
			m_componentMiner.AttackPower = m_baseAttackPower * attackMultiplier;

			// La resistencia base ya es 666, solo crece un porcentaje por nivel
			float resilienceFactor = 1f + 0.5f * EvolutionLevel;
			if (IsShieldActive)
				resilienceFactor *= 2.5f;
			m_componentHealth.AttackResilienceFactor = resilienceFactor;

			// Cada nivel el teletransporte recarga 10% más rápido, mínimo 2s
			if (m_teleport != null && m_baseTeleportCooldown > 0f)
			{
				m_teleport.TeleportationCooldown =
						Math.Max(2f, m_baseTeleportCooldown * (1f - 0.1f * EvolutionLevel));
			}
		}

		private void NotifyPlayers()
		{
			if (m_subsystemPlayers == null) return;

			string message;
			if (IsMaxLevel)
				message = string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "1" }), m_componentCreature.DisplayName, EvolutionLevel);
			else
				message = string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "0" }), m_componentCreature.DisplayName, EvolutionLevel);

			Color color = GetStageColor(Stage);

			foreach (ComponentPlayer player in m_subsystemPlayers.ComponentPlayers)
			{
				if (player?.ComponentGui != null)
				{
					player.ComponentGui.DisplaySmallMessage(message, color, false, true);
				}
			}
		}

		// ===== ALIADOS Y ENEMIGOS =====
		private bool IsAlly(ComponentCreature creature)
		{
			if (creature == null) return false;
			if (creature == m_componentCreature) return true;
			if (creature.Entity.FindComponent<ComponentPlayer>() != null) return true;
			if (m_componentHerd != null && m_componentHerd.IsSameHerdOrGuardian(creature)) return true;
			return false;
		}

		private bool IsEnemy(ComponentCreature creature)
		{
			if (creature == null || creature.ComponentHealth == null) return false;
			if (creature.ComponentHealth.Health <= 0f) return false;
			if (IsAlly(creature)) return false;
			if (m_componentHerd != null && !m_componentHerd.CanAttackCreature(creature)) return false;
			return true;
		}

		private void HealNearbyAllies(float radius, float amount, bool includePlayer)
		{
			if (m_subsystemCreatureSpawn == null) return;

			Vector3 position = m_componentCreature.ComponentBody.Position;
			float radiusSq = radius * radius;

			foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
			{
				if (creature == m_componentCreature) continue;
				if (!IsAlly(creature)) continue;
				if (!includePlayer && creature.Entity.FindComponent<ComponentPlayer>() != null) continue;
				if (creature.ComponentHealth.Health <= 0f || creature.ComponentHealth.Health >= 1f) continue;
				if (Vector3.DistanceSquared(position, creature.ComponentBody.Position) > radiusSq) continue;

				creature.ComponentHealth.Health =
						MathUtils.Saturate(creature.ComponentHealth.Health + amount);
			}
		}

		// ===== COMMUNITY WATCH: VIGILANCIA + AURA DE COMUNIDAD =====
		private void UpdateCommunityWatch()
		{
			if (!HasStage(EvolutionStage.CommunityWatch)) return;
			if (m_subsystemTime.GameTime < m_nextCommunityCheckTime) return;
			m_nextCommunityCheckTime = m_subsystemTime.GameTime + 1.5;

			if (m_componentChase == null || m_subsystemCreatureSpawn == null) return;

			// Si ya tiene objetivo vivo, no se lo quitamos
			ComponentCreature currentTarget = m_componentChase.Target;
			if (currentTarget != null && currentTarget.ComponentHealth.Health > 0f)
				return;

			Vector3 position = m_componentCreature.ComponentBody.Position;
			float range = EffectiveCommunityRange;
			ComponentCreature bestEnemy = null;
			float bestDistSq = range * range;

			foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
			{
				if (!IsEnemy(creature)) continue;

				// ¿A quién está persiguiendo este enemigo?
				ComponentCreature victim = null;
				ComponentNewChaseBehavior newChase = creature.Entity.FindComponent<ComponentNewChaseBehavior>();
				if (newChase != null)
					victim = newChase.Target;
				if (victim == null)
				{
					ComponentZombieChaseBehavior zombieChase = creature.Entity.FindComponent<ComponentZombieChaseBehavior>();
					if (zombieChase != null)
						victim = zombieChase.Target;
				}

				// Solo interviene si la víctima es de su comunidad, no ella misma
				if (victim == null || victim == m_componentCreature) continue;
				if (!IsAlly(victim)) continue;
				if (victim.ComponentHealth.Health <= 0f) continue;

				float distSq = Vector3.DistanceSquared(position, creature.ComponentBody.Position);
				if (distSq < bestDistSq)
				{
					bestDistSq = distSq;
					bestEnemy = creature;
				}
			}

			if (bestEnemy != null)
			{
				m_componentChase.Attack(bestEnemy, range, 30f, false, true);
				if (m_componentHerd != null)
					m_componentHerd.CallNearbyCreaturesHelp(bestEnemy, 16f, 30f, false, true);

				// Que corra a defender, no que se teletransporte encima al instante
				if (m_teleport != null)
					m_teleport.SuppressTeleport(4f);
			}
		}

		private void UpdateCommunityAura()
		{
			if (!HasStage(EvolutionStage.CommunityWatch)) return;
			if (m_subsystemTime.GameTime < m_nextCommunityAuraTime) return;
			m_nextCommunityAuraTime = m_subsystemTime.GameTime + 2.0;

			HealNearbyAllies(10f, 0.01f, false);
		}

		// ===== SCANDAL WAVE: ONDA DE ESCÁNDALO =====
		private void OnInjured(Injury injury)
		{
			if (!HasStage(EvolutionStage.ScandalWave)) return;
			if (m_componentHealth.Health <= 0f) return;
			if (IsTeleporting) return;

			ComponentCreature attacker = injury.Attacker;
			if (attacker == null || IsAlly(attacker)) return;

			m_scandalStacks++;
			m_lastInjuryTime = m_subsystemTime.GameTime;

			bool cooldownReady = m_subsystemTime.GameTime - m_lastScandalTime >= ScandalCooldown;
			if (cooldownReady && (m_scandalStacks >= 3 || m_componentHealth.Health < 0.35f))
			{
				// Se ejecuta en el Update, no dentro del evento de daño
				m_scandalPending = true;
			}
		}

		private void DoPushWave(float radius, float pushForce, EvolutionStage stage)
		{
			Vector3 position = m_componentCreature.ComponentBody.Position;

			m_componentBodies.Clear();
			m_subsystemBodies.FindBodiesAroundPoint(new Vector2(position.X, position.Z), radius, m_componentBodies);

			for (int i = 0; i < m_componentBodies.Count; i++)
			{
				ComponentBody body = m_componentBodies.Array[i];
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (!IsEnemy(creature)) continue;

				Vector3 toEnemy = body.Position - position;
				float distance = toEnemy.Length();
				if (distance > radius) continue;

				Vector3 direction = new Vector3(toEnemy.X, 0f, toEnemy.Z);
				if (direction.LengthSquared() > 0.001f)
					direction = Vector3.Normalize(direction);
				else
					direction = m_componentCreature.ComponentBody.Matrix.Forward;
				direction.Y = 0.55f;

				float falloff = 1f - 0.5f * (distance / radius);
				float originalMaxSpeed = body.MaxSpeed;
				body.MaxSpeed = 1e9f;
				body.ApplyImpulse(direction * pushForce * falloff);
				body.MaxSpeed = originalMaxSpeed;
			}

			StartBurstParticles(position, stage, radius * 0.7f);
		}

		private void DoScandalWave()
		{
			m_scandalPending = false;
			m_scandalStacks = 0;
			m_lastScandalTime = m_subsystemTime.GameTime;

			DoPushWave(EffectiveScandalRadius, ScandalPushForce, EvolutionStage.ScandalWave);
			m_componentHealth.Health = MathUtils.Saturate(m_componentHealth.Health + 0.04f);

			// Que no se teletransporte detrás del enemigo que acaba de empujar
			if (m_teleport != null)
				m_teleport.SuppressTeleport(3f);

			if (m_subsystemAudio != null)
			{
				m_subsystemAudio.PlaySound("Audio/Creatures/aime", 1f, -0.2f,
						m_componentCreature.ComponentBody.Position, 5f, false);
			}
		}

		// ===== EMERGENCY SNACK: MERIENDA DE EMERGENCIA =====
		private void UpdateEmergencySnack()
		{
			if (!HasStage(EvolutionStage.EmergencySnack)) return;
			if (m_componentHealth.Health <= 0f || m_componentHealth.Health > 0.3f) return;
			if (m_subsystemTime.GameTime - m_lastSnackTime < SnackCooldown) return;

			m_lastSnackTime = m_subsystemTime.GameTime;
			m_componentHealth.Health = MathUtils.Saturate(m_componentHealth.Health + SnackHeal);

			// Comparte la merienda con la comunidad cercana, jugador incluido
			HealNearbyAllies(8f, 0.1f, true);

			StartBurstParticles(m_componentCreature.ComponentBody.Position, EvolutionStage.EmergencySnack, 1.1f);

			if (m_subsystemAudio != null)
			{
				m_subsystemAudio.PlaySound("Audio/Creatures/aime", 1f, 0.3f,
						m_componentCreature.ComponentBody.Position, 5f, false);
			}
		}

		// ===== VIRAL PRESENCE: PRESENCIA VIRAL + LLEGADA VIRAL =====
		private void UpdateViralPresence()
		{
			if (!HasStage(EvolutionStage.ViralPresence)) return;
			if (m_componentChase == null) return;
			if (m_subsystemTime.GameTime - m_lastViralTime < ViralCooldown) return;

			ComponentCreature target = m_componentChase.Target;
			if (!IsEnemy(target)) return;

			float distSq = Vector3.DistanceSquared(
					m_componentCreature.ComponentBody.Position, target.ComponentBody.Position);
			if (distSq > ViralRange * ViralRange) return;

			m_lastViralTime = m_subsystemTime.GameTime;
			m_shieldEndTime = m_subsystemTime.GameTime + ViralShieldDuration;
			RecalculateStats();

			if (m_componentHerd != null)
				m_componentHerd.CallNearbyCreaturesHelp(target, ViralRange, 45f, true, true);

			StartBurstParticles(m_componentCreature.ComponentBody.Position, EvolutionStage.ViralPresence, 1.6f);

			if (m_subsystemAudio != null)
			{
				m_subsystemAudio.PlaySound("Audio/Creatures/aime", 1f, 0.4f,
						m_componentCreature.ComponentBody.Position, 5f, false);
			}
		}

		private void OnTeleportFinished()
		{
			// Llegada viral: al aparecer empuja a los enemigos que tenga encima
			if (!HasStage(EvolutionStage.ViralPresence)) return;
			if (m_isEvolving || m_componentHealth.Health <= 0f) return;

			DoPushWave(4.5f, 35f, EvolutionStage.ViralPresence);
		}

		// ===== UPDATE =====
		public void Update(float dt)
		{
			// Primer frame: todos los Load ya corrieron, aquí sí se captura la base real
			if (!m_statsInitialized)
			{
				m_statsInitialized = true;
				if (!m_hasSavedBaseValues || m_baseAttackPower <= 0f)
				{
					m_baseAttackPower = m_componentMiner.AttackPower;
					m_hasSavedBaseValues = m_baseAttackPower > 0f;
				}
				if (m_teleport != null)
					m_baseTeleportCooldown = m_teleport.TeleportationCooldown;
				RecalculateStats();
			}

			if (m_componentHealth.Health <= 0f)
			{
				if (m_particleSystem != null)
				{
					m_particleSystem.Stopped = true;
					m_particleSystem = null;
				}
				m_isEvolving = false;
				m_pendingEvolution = false;
				m_queuedEvolutions = 0;
				return;
			}

			// Fin del escudo viral: restaurar resistencia
			bool shieldActive = IsShieldActive;
			if (m_wasShieldActive && !shieldActive)
				RecalculateStats();
			m_wasShieldActive = shieldActive;

			// Fin del teletransporte: llegada viral
			bool teleporting = IsTeleporting;
			if (m_wasTeleporting && !teleporting)
				OnTeleportFinished();
			m_wasTeleporting = teleporting;

			if (m_isEvolving && m_particleSystem != null)
			{
				double elapsed = m_subsystemTime.GameTime - m_evolutionParticleStartTime;
				if (elapsed >= EvolutionParticleDuration)
				{
					m_particleSystem.Stopped = true;
					m_particleSystem = null;
					m_isEvolving = false;
					ApplyEvolution();
				}
				else
				{
					m_particleSystem.Position = m_componentCreature.ComponentBody.Position;
				}
			}

			// Evolución en cola que esperaba a que apareciera del teletransporte
			if (m_queuedEvolutions > 0 && !m_isEvolving && !IsTeleporting && EvolutionLevel < MaxEvolutionLevel)
			{
				m_queuedEvolutions--;
				StartEvolution();
			}

			// El escándalo se enfría si nadie la toca
			if (m_scandalStacks > 0 && m_subsystemTime.GameTime - m_lastInjuryTime > 10.0)
				m_scandalStacks = 0;

			// Mecánicas pasivas: nunca evolucionando ni desaparecida
			if (!m_isEvolving && !IsTeleporting)
			{
				if (m_scandalPending)
					DoScandalWave();

				UpdateCommunityWatch();
				UpdateCommunityAura();
				UpdateEmergencySnack();
				UpdateViralPresence();
			}
		}

		// ===== LOAD =====
		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemPlayers = Project.FindSubsystem<SubsystemPlayers>(true);
			m_subsystemCreatureSpawn = Project.FindSubsystem<SubsystemCreatureSpawn>(true);
			m_subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);
			m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);

			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_componentHealth = Entity.FindComponent<ComponentHealth>(true);
			m_componentMiner = Entity.FindComponent<ComponentMiner>(true);
			m_componentHerd = Entity.FindComponent<ComponentNewHerdBehavior>();
			m_componentChase = Entity.FindComponent<ComponentNewChaseBehavior>();
			m_teleport = Entity.FindComponent<Teleport>();

			EvolutionLevel = valuesDictionary.GetValue<int>("EvolutionLevel", 0);
			MaxEvolutionLevel = valuesDictionary.GetValue<int>("MaxEvolutionLevel", 4);
			EvolutionMultiplier = valuesDictionary.GetValue<float>("EvolutionMultiplier", 1.4f);

			CommunityRange = valuesDictionary.GetValue<float>("CommunityRange", 24f);
			ScandalRadius = valuesDictionary.GetValue<float>("ScandalRadius", 6f);
			ScandalCooldown = valuesDictionary.GetValue<float>("ScandalCooldown", 20f);
			ScandalPushForce = valuesDictionary.GetValue<float>("ScandalPushForce", 50f);
			SnackHeal = valuesDictionary.GetValue<float>("SnackHeal", 0.35f);
			SnackCooldown = valuesDictionary.GetValue<float>("SnackCooldown", 90f);
			ViralRange = valuesDictionary.GetValue<float>("ViralRange", 32f);
			ViralCooldown = valuesDictionary.GetValue<float>("ViralCooldown", 18f);
			ViralShieldDuration = valuesDictionary.GetValue<float>("ViralShieldDuration", 6f);

			m_hasSavedBaseValues = valuesDictionary.GetValue<bool>("HasSavedBaseValues", false);
			if (m_hasSavedBaseValues)
			{
				m_baseAttackPower = valuesDictionary.GetValue<float>("BaseAttackPower", 0f);
				if (m_baseAttackPower <= 0f)
					m_hasSavedBaseValues = false;
			}

			if (EvolutionLevel > MaxEvolutionLevel)
				EvolutionLevel = MaxEvolutionLevel;
			if (EvolutionLevel < 0)
				EvolutionLevel = 0;

			double now = m_subsystemTime.GameTime;
			m_nextCommunityCheckTime = now;
			m_nextCommunityAuraTime = now + 2.0;
			m_lastScandalTime = now - ScandalCooldown;
			m_lastSnackTime = now;
			m_lastViralTime = now - ViralCooldown + 5.0;
			m_shieldEndTime = 0.0;

			m_componentHealth.Injured += OnInjured;
		}

		// ===== SAVE =====
		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			valuesDictionary.SetValue("EvolutionLevel", EvolutionLevel);

			if (m_hasSavedBaseValues && m_baseAttackPower > 0f)
			{
				valuesDictionary.SetValue("HasSavedBaseValues", true);
				valuesDictionary.SetValue("BaseAttackPower", m_baseAttackPower);
			}
			else
			{
				valuesDictionary.SetValue("HasSavedBaseValues", false);
			}
		}

		// ===== DISPOSE =====
		public override void Dispose()
		{
			if (m_componentHealth != null)
				m_componentHealth.Injured -= OnInjured;
			if (m_particleSystem != null)
			{
				m_particleSystem.Stopped = true;
				m_particleSystem = null;
			}
			if (m_burstParticleSystem != null)
			{
				m_burstParticleSystem.Stopped = true;
				m_burstParticleSystem = null;
			}
			base.Dispose();
		}
	}
}
