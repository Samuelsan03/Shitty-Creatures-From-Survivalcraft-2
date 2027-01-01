using System;
using System.Collections.Generic;
using Engine;
using Engine.Serialization;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentAimep3EvolutionBehavior : ComponentBehavior, IUpdateable
	{
		// ===== ENUMS INTERNOS =====
		public enum EvolutionStage
		{
			None,
			CommunityWatch,
			ScandalWave,
			EmergencySnack,
			ViralPresence
		}

		public enum AttentionState
		{
			Ignored,
			Noticed,
			Trending,
			Viral
		}

		// ===== ENUMS PROPIOS: TELETRANSPORTE =====
		public enum TeleportState
		{
			Inactive,
			Disappearing,
			Appearing
		}

		public enum TeleportReason
		{
			Chase,
			Rescue,
			Escape
		}

		// Animaciones de una sola vez para las mecánicas, enum dentro de la clase
		public enum MechanicAnimation
		{
			None,
			EvolutionFinish,
			ScandalWave,
			Snack,
			ViralShield,
			KillingMachine,
			Exhausted,
			Point,
			ChargedHit,
			ComboWave,
			HealPulse,
			HealRelease,
			Throw,
			TeleportArrive
		}

		// ===== COMPORTAMIENTO =====
		// Solo manda mientras evoluciona, el resto del tiempo no interrumpe a nadie
		public override float ImportanceLevel => m_isEvolving ? 100f : (m_isHealing ? 50f : 0f);

		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		// ===== PROPIEDADES PÚBLICAS =====
		public int EvolutionLevel { get; private set; } = 0;
		public int MaxEvolutionLevel { get; private set; } = 4;
		public bool HasEvolved => EvolutionLevel > 0;
		public bool IsEvolving => m_isEvolving;
		public bool IsKillingMachine => m_killingMachineActive;
		public float EvolutionMultiplier { get; set; } = 1.4f;
		public float Attention { get; private set; } = 0f;

		public EvolutionStage Stage =>
				(EvolutionStage)Math.Min(EvolutionLevel, (int)EvolutionStage.ViralPresence);

		public bool HasStage(EvolutionStage stage) => EvolutionLevel >= (int)stage;

		public AttentionState CurrentAttentionState
		{
			get
			{
				if (Attention >= 90f) return AttentionState.Viral;
				if (Attention >= 60f) return AttentionState.Trending;
				if (Attention >= 25f) return AttentionState.Noticed;
				return AttentionState.Ignored;
			}
		}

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
		// Teletransporte propio: Corte de cámara
		public float TeleportationDistance { get; set; } = 15f;
		public float TeleportationCooldown { get; set; } = 15f;
		public float DisappearanceTime { get; set; } = 0.75f;
		public float AppearanceTime { get; set; } = 0.75f;
		// Curación propia: Directo de sanación
		public float HealRadius { get; set; } = 16f;
		public float HealCooldown { get; set; } = 20f;
		public int CommentBlockValue { get; set; } = 0;
		public int SnackBlockValue { get; set; } = 0;
		public float CommentCooldown { get; set; } = 3.5f;
		public float CommentRange { get; set; } = 22f;
		public float CommentSpeed { get; set; } = 24f;
		// Explosión viral propia del clip
		public float ClipExplosionPressure { get; set; } = 36f;
		public float ClipExplosionRadius { get; set; } = 3.5f;
		public float ClipExplosionDamage { get; set; } = 0.12f;
		public float ClipExplosionPushForce { get; set; } = 42f;
		private SubsystemProjectiles m_subsystemProjectiles;
		private double m_nextCommentTime;
		private int m_commentCount;
		private double m_nextSnackThrowTime;
		private double m_nextInfectedTickTime;
		private double m_lastShieldReflectTime;
		private double m_lastStreamEndTime;
		private int m_hitEffectDepth;
		private Dictionary<ComponentCreature, double> m_infected = new Dictionary<ComponentCreature, double>();
		private List<ComponentCreature> m_infectedKeys = new List<ComponentCreature>();
		// Estelas de proyectiles en vuelo
		private class ProjectileTrail
		{
			public Projectile Projectile;
			public Aimep3EvolutionParticleSystem System;
		}
		private List<ProjectileTrail> m_projectileTrails = new List<ProjectileTrail>();

		private bool IsMaxLevel => EvolutionLevel >= MaxEvolutionLevel;
		private bool IsShieldActive => m_subsystemTime != null && m_subsystemTime.GameTime < m_shieldEndTime;
		private bool IsTeleporting => m_teleportState != TeleportState.Inactive;
		private bool IsHealing => m_isHealing;
		private bool IsExhausted => m_subsystemTime != null && m_subsystemTime.GameTime < m_exhaustedEndTime;
		private int MaxSnackCharges => HasStage(EvolutionStage.EmergencySnack) ? 2 : 0;
		private float PandemicRadius => m_killingMachineActive ? 10f : 7f;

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
		private SubsystemTerrain m_subsystemTerrain;
		private SubsystemNoise m_subsystemNoise;
		private Random m_random = new Random();
		private ComponentPathfinding m_componentPathfinding;
		private ComponentCreatureModel m_componentCreatureModel;
		public ComponentHumanModel m_humanModel;
		private ComponentRider m_componentRider;
		private ComponentMount m_componentMount;
		private ComponentNewMount m_componentNewMount;

		private float m_baseAttackPower;
		private bool m_hasSavedBaseValues = false;
		private bool m_statsInitialized = false;

		private Aimep3EvolutionParticleSystem m_particleSystem;
		private Aimep3EvolutionParticleSystem m_auraParticleSystem;
		private double m_evolutionParticleStartTime;
		private bool m_isEvolving;
		private bool m_pendingEvolution;
		private int m_queuedEvolutions;
		private const float EvolutionParticleDuration = 2.5f;

		private AttentionState m_lastAttentionState = AttentionState.Ignored;
		private double m_nextAttentionTickTime;
		private double m_nextCommunityCheckTime;
		private double m_nextCommunityAuraTime;
		private int m_scandalStacks;
		private bool m_scandalPending;
		private double m_lastInjuryTime;
		private double m_lastScandalTime;
		private ComponentCreature m_funado;
		private double m_funadoEndTime;
		private double m_nextFunadoCallTime;
		private int m_snackCharges;
		private double m_nextSnackChargeTime;
		private double m_snackBuffEndTime;
		private bool m_sweetRevenge;
		private double m_lastViralTime;
		private double m_shieldEndTime;
		private bool m_wasShieldActive;
		private double m_nextPandemicTickTime;
		private double m_nextPandemicRingTime;
		private bool m_killingMachineActive;
		private double m_killingMachineEndTime;
		private double m_exhaustedEndTime;
		private ComponentCreature m_hitTarget;
		private int m_combo;
		private double m_lastHitTime;
		// Teletransporte propio
		private TeleportState m_teleportState = TeleportState.Inactive;
		private TeleportReason m_teleportReason;
		private ComponentCreature m_teleportDestination;
		private Vector3 m_teleportDestinationPosition;
		private Vector3 m_teleportOriginalPosition;
		private bool m_teleportOriginalCollidable;
		private bool m_teleportOriginalRaycastTransparent;
		private float m_teleportStateTimer;
		private float m_teleportCooldownRemaining;
		// Curación propia
		private bool m_isHealing;
		private bool m_healWithAudience;
		private double m_healStartTime;
		private double m_nextHealCheckTime;
		private double m_nextHealTime;
		private Aimep3EvolutionParticleSystem m_healParticleSystem;
		// Animación de mecánicas en curso
		private MechanicAnimation m_mechanicAnimation = MechanicAnimation.None;
		private double m_mechanicAnimationStartTime;
		private float m_mechanicAnimationDuration;

		private DynamicArray<ComponentBody> m_componentBodies = new DynamicArray<ComponentBody>();
		private List<ComponentCreature> m_pandemicTargets = new List<ComponentCreature>();
		private List<ComponentCreature> m_pushWaveTargets = new List<ComponentCreature>();
		private List<ComponentCreature> m_healTargets = new List<ComponentCreature>();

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

		// ===== ATENCIÓN =====
		private void AddAttention(float amount)
		{
			if (m_killingMachineActive)
				return;
			if (amount > 0f && IsExhausted)
				amount *= 0.5f;

			Attention = Math.Max(0f, Math.Min(100f, Attention + amount));

			AttentionState state = CurrentAttentionState;
			if (state != m_lastAttentionState)
			{
				m_lastAttentionState = state;
				RecalculateStats();
			}
		}

		private void UpdateAttention()
		{
			if (m_subsystemTime.GameTime < m_nextAttentionTickTime) return;
			m_nextAttentionTickTime = m_subsystemTime.GameTime + 1.0;

			if (m_killingMachineActive)
			{
				Attention = Math.Max(0f, Attention - 8.5f);
				m_lastAttentionState = CurrentAttentionState;
				return;
			}

			if (m_subsystemCreatureSpawn == null) return;

			Vector3 position = m_componentCreature.ComponentBody.Position;
			int allies = 0;
			int enemies = 0;
			foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
			{
				if (creature == m_componentCreature) continue;
				if (creature.ComponentHealth.Health <= 0f) continue;
				if (Vector3.DistanceSquared(position, creature.ComponentBody.Position) > 256f) continue;

				if (IsAlly(creature))
					allies++;
				else if (IsEnemy(creature))
					enemies++;
			}

			if (allies == 0 && enemies == 0)
				AddAttention(-2f);
			else
				AddAttention(Math.Min(allies, 4) * 1f + (enemies > 0 ? 1f : 0f));

			bool playerLooking = false;
			if (m_subsystemPlayers != null)
				foreach (ComponentPlayer player in m_subsystemPlayers.ComponentPlayers)
				{
					if (player == null || player.ComponentHealth == null || player.ComponentHealth.Health <= 0f) continue;
					Vector3 toHer = position - player.ComponentBody.Position;
					float distanceSquared = Vector3.DistanceSquared(position, player.ComponentBody.Position);
					if (distanceSquared < 4f || distanceSquared > 400f) continue;
					float length = (float)Math.Sqrt(distanceSquared);
					toHer = toHer / length;
					Vector3 forward = player.ComponentBody.Matrix.Forward;
					float dot = forward.X * toHer.X + forward.Y * toHer.Y + forward.Z * toHer.Z;
					if (dot > 0.75f)
					{
						playerLooking = true;
						break;
					}
				}
			if (playerLooking)
			{
				AddAttention(3f);
				StartBurstParticles(position + Vector3.UnitY * 1.8f, EvolutionStage.CommunityWatch, 0.7f);
			}

			// Máquina de matar: Atención al máximo en el nivel final
			if (HasStage(EvolutionStage.ViralPresence) && Attention >= 100f && !IsExhausted)
				StartKillingMachine();
		}

		private void StartKillingMachine()
		{
			m_killingMachineActive = true;
			PlayMechanicAnimation(MechanicAnimation.KillingMachine, 1f);
			m_killingMachineEndTime = m_subsystemTime.GameTime + 12.0;
			RecalculateStats();
			StartBurstParticles(m_componentCreature.ComponentBody.Position, EvolutionStage.ViralPresence, 1.8f);

			if (m_subsystemAudio != null)
			{
				m_subsystemAudio.PlaySound("Audio/Creatures/aime", 1f, 0.5f,
						m_componentCreature.ComponentBody.Position, 5f, false);
			}
		}

		private void EndKillingMachine()
		{
			m_killingMachineActive = false;
			Attention = 0f;
			m_lastAttentionState = AttentionState.Ignored;
			m_exhaustedEndTime = m_subsystemTime.GameTime + 20.0;
			PlayMechanicAnimation(MechanicAnimation.Exhausted, 1.2f);
			RecalculateStats();
		}

		// ===== EVOLUCIÓN =====
		private void StartEvolution()
		{
			CancelHealingChannel();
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

		private Aimep3EvolutionParticleSystem StartTimedParticles(
				Aimep3EvolutionParticleSystem.ParticleMode mode, Vector3 position,
				EvolutionStage stage, float orbitRadius, float seconds)
		{
			if (m_subsystemParticles == null)
				return null;

			Aimep3EvolutionParticleSystem system = new Aimep3EvolutionParticleSystem();
			system.Mode = mode;
			system.Position = position;
			system.Tint = GetStageColor(stage);
			system.OrbitRadius = orbitRadius;
			system.Stopped = false;
			m_subsystemParticles.AddParticleSystem(system, false);

			double stopTime = m_subsystemTime.GameTime + seconds;
			m_subsystemTime.QueueGameTimeDelayedExecution(stopTime, () =>
			{
				system.Stopped = true;
			});
			return system;
		}

		// Cada burst y cada ring es su propio sistema: no se apagan entre ellos,
		// que el clip, los infectados y la merienda pueden explotar a la vez
		private void StartBurstParticles(Vector3 position, EvolutionStage stage, float orbitRadius)
		{
			StartTimedParticles(
					Aimep3EvolutionParticleSystem.ParticleMode.Burst, position, stage, orbitRadius, 0.8f);
		}

		private void StartRingParticles(Vector3 position, EvolutionStage stage, float orbitRadius)
		{
			StartTimedParticles(
					Aimep3EvolutionParticleSystem.ParticleMode.Ring, position, stage, orbitRadius, 0.8f);
		}

		private void StartRainParticles(Vector3 position, EvolutionStage stage, float orbitRadius, float seconds)
		{
			StartTimedParticles(
					Aimep3EvolutionParticleSystem.ParticleMode.Rain, position, stage, orbitRadius, seconds);
		}

		// Explosión viral: modo propio de partículas, no burst ni ring ni rain
		private void StartExplosionParticles(Vector3 position, float radius)
		{
			StartTimedParticles(
					Aimep3EvolutionParticleSystem.ParticleMode.Explosion, position,
					EvolutionStage.ViralPresence, radius, 0.35f);
		}

		// Estela pegada al proyectil: el sistema lo sigue y se apaga cuando cae
		private void StartProjectileTrail(Projectile projectile, EvolutionStage stage, float orbitRadius)
		{
			if (m_subsystemParticles == null || projectile == null) return;

			Aimep3EvolutionParticleSystem system = new Aimep3EvolutionParticleSystem();
			system.Mode = Aimep3EvolutionParticleSystem.ParticleMode.Trail;
			system.Position = projectile.Position;
			system.Tint = GetStageColor(stage);
			system.OrbitRadius = orbitRadius;
			system.Stopped = false;
			m_subsystemParticles.AddParticleSystem(system, false);
			m_projectileTrails.Add(new ProjectileTrail { Projectile = projectile, System = system });
		}

		private void UpdateProjectileTrails()
		{
			for (int i = m_projectileTrails.Count - 1; i >= 0; i--)
			{
				ProjectileTrail trail = m_projectileTrails[i];
				if (trail.Projectile == null || trail.Projectile.ToRemove)
				{
					trail.System.Stopped = true;
					m_projectileTrails.RemoveAt(i);
				}
				else
				{
					trail.System.Position = trail.Projectile.Position;
				}
			}
		}

		private void StopProjectileTrails()
		{
			for (int i = 0; i < m_projectileTrails.Count; i++)
				m_projectileTrails[i].System.Stopped = true;
			m_projectileTrails.Clear();
		}

		private void UpdateAttentionAuraParticles()
		{
			bool show = !m_isEvolving && !IsTeleporting && m_componentHealth.Health > 0f &&
					(m_killingMachineActive || CurrentAttentionState >= AttentionState.Trending);

			if (!show)
			{
				if (m_auraParticleSystem != null)
				{
					m_auraParticleSystem.Stopped = true;
					m_auraParticleSystem = null;
				}
				return;
			}

			if (m_auraParticleSystem == null)
			{
				m_auraParticleSystem = new Aimep3EvolutionParticleSystem();
				m_subsystemParticles.AddParticleSystem(m_auraParticleSystem, false);
			}

			m_auraParticleSystem.Mode = m_killingMachineActive
					? Aimep3EvolutionParticleSystem.ParticleMode.Rain
					: Aimep3EvolutionParticleSystem.ParticleMode.Aura;
			m_auraParticleSystem.Tint = m_killingMachineActive
					? GetStageColor(EvolutionStage.ViralPresence)
					: GetStageColor(Stage);
			m_auraParticleSystem.OrbitRadius = m_killingMachineActive ? 1.6f : 1.2f;
			m_auraParticleSystem.Position = m_componentCreature.ComponentBody.Position;
			m_auraParticleSystem.Stopped = false;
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
			PlayMechanicAnimation(MechanicAnimation.EvolutionFinish, 0.6f);
			RecalculateStats();
			AddAttention(25f);

			// Curación directa, sin Heal(): su HealFactor es 666 y la llenaría entera
			m_componentHealth.Health = MathUtils.Saturate(m_componentHealth.Health + 0.15f);

			// Al evolucionar aparta a los enemigos que tenga encima
			DoPushWave(m_componentCreature.ComponentBody.Position, 5f, 40f, Stage);
			SuppressTeleport(2f);

			if (EvolutionLevel == (int)EvolutionStage.EmergencySnack)
				m_snackCharges = MaxSnackCharges;

			AchievementsManager.OnAimep3Evolution(Project, EvolutionLevel, MaxEvolutionLevel);

			if (m_subsystemPlayers != null)
			{
				foreach (ComponentPlayer player in m_subsystemPlayers.ComponentPlayers)
				{
					if (player?.ComponentGui != null)
					{
						if (IsMaxLevel)
							player.ComponentGui.DisplaySmallMessage(string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "1" }), m_componentCreature.DisplayName, EvolutionLevel), GetStageColor(Stage), false, true);
						else
							player.ComponentGui.DisplaySmallMessage(string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "0" }), m_componentCreature.DisplayName, EvolutionLevel), GetStageColor(Stage), false, true);
					}
				}
			}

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

			float attentionBonus = 1f;
			if (CurrentAttentionState == AttentionState.Noticed) attentionBonus = 1.05f;
			else if (CurrentAttentionState == AttentionState.Trending) attentionBonus = 1.12f;
			else if (CurrentAttentionState == AttentionState.Viral) attentionBonus = 1.2f;

			float controversyBonus = 1f + 0.03f * Math.Min(m_scandalStacks, 5);
			float killingBonus = m_killingMachineActive ? 1.5f : 1f;

			// EvolutionMultiplier es el multiplicador TOTAL al nivel máximo,
			// no un multiplicador acumulativo por nivel.
			// Ejemplo: con EvolutionMultiplier = 5 y MaxEvolutionLevel = 4,
			// el nivel 4 tendrá x5, no x625.
			float levelFactor = MaxEvolutionLevel > 0
					? (float)EvolutionLevel / MaxEvolutionLevel
					: 0f;

			float attackMultiplier = 1f + (EvolutionMultiplier - 1f) * levelFactor;

			m_componentMiner.AttackPower = m_baseAttackPower * attackMultiplier *
					attentionBonus * controversyBonus * killingBonus;

			// La resistencia base ya es 666, solo crece un porcentaje por nivel
			float resilienceFactor = 1f + 0.5f * EvolutionLevel;
			if (IsShieldActive)
				resilienceFactor *= 2.5f;
			if (m_killingMachineActive)
				resilienceFactor *= 1.5f;
			m_componentHealth.AttackResilienceFactor = resilienceFactor;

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

		// ===== TERRITORIO Y VIGILANCIA DE LA COMUNIDAD =====
		private void UpdateCommunityWatch()
		{
			if (m_subsystemTime.GameTime < m_nextCommunityCheckTime) return;
			bool evolved = HasStage(EvolutionStage.CommunityWatch);
			m_nextCommunityCheckTime = m_subsystemTime.GameTime + (evolved ? 1.5 : 3.0);

			if (m_componentChase == null || m_subsystemCreatureSpawn == null) return;

			ComponentCreature currentTarget = m_componentChase.Target;
			if (currentTarget != null && currentTarget.ComponentHealth.Health > 0f)
				return;

			Vector3 position = m_componentCreature.ComponentBody.Position;
			float range = evolved ? EffectiveCommunityRange : 16f;
			ComponentCreature bestEnemy = null;
			float bestDistSq = range * range;

			foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
			{
				if (!IsEnemy(creature)) continue;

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

				if (evolved)
				{
					if (m_componentHerd != null)
						m_componentHerd.CallNearbyCreaturesHelp(bestEnemy, 16f, 30f, false, true);
					AddAttention(10f);
				}

				// Que corra a defender, no que se teletransporte encima al instante
				SuppressTeleport(4f);
			}
		}

		private void UpdateCommunityAura()
		{
			if (!HasStage(EvolutionStage.CommunityWatch)) return;
			if (m_subsystemTime.GameTime < m_nextCommunityAuraTime) return;
			m_nextCommunityAuraTime = m_subsystemTime.GameTime + 2.0;

			// Bien alimentados tras la merienda: curación más fuerte y al jugador también
			if (m_subsystemTime.GameTime < m_snackBuffEndTime)
				HealNearbyAllies(8f, 0.02f, true);
			else
				HealNearbyAllies(10f, 0.01f, false);
		}

		// ===== CONTROVERSIA, FUNA Y ONDA DE ESCÁNDALO =====
		private void OnInjured(Injury injury)
		{
			if (m_componentHealth.Health <= 0f) return;
			if (IsTeleporting) return;

			ComponentCreature attacker = injury.Attacker;
			if (attacker == null || IsAlly(attacker)) return;

			AddAttention(8f);

			// Le interrumpen el directo de sanación, salvo que el escudo viral la cubra
			if (m_isHealing && !IsShieldActive)
			{
				CancelHealingChannel();
				m_nextHealTime = m_subsystemTime.GameTime + 8.0;
			}

			double now = m_subsystemTime.GameTime;

			// Escudo viral: devuelve el golpe al atacante
			if (IsShieldActive && now - m_lastShieldReflectTime >= 1.0 && Vector3.Distance(m_componentCreature.ComponentBody.Position, attacker.ComponentBody.Position) < 8f)
			{
				m_lastShieldReflectTime = now;
				Vector3 direction = attacker.ComponentBody.Position - m_componentCreature.ComponentBody.Position;
				direction.Y = 0f;
				direction = direction.LengthSquared() > 0f ? Vector3.Normalize(direction) : m_componentCreature.ComponentBody.Matrix.Forward;
				direction.Y = 0.45f;
				float maxSpeed = attacker.ComponentBody.MaxSpeed;
				attacker.ComponentBody.MaxSpeed = 1e9f;
				attacker.ComponentBody.ApplyImpulse(direction * 35f);
				attacker.ComponentBody.MaxSpeed = maxSpeed;
				attacker.ComponentHealth.Injure(0.02f, m_componentCreature, false, string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "7" }), m_componentCreature.DisplayName));
				StartRingParticles(attacker.ComponentBody.Position, EvolutionStage.ViralPresence, 2f);
				StartBurstParticles(m_componentCreature.ComponentBody.Position, EvolutionStage.ViralPresence, 1.2f);
				AddAttention(3f);
			}

			// No se apaga el directo: la audiencia lo sostiene
			if (m_componentHealth.Health < 0.15f && Attention >= 60f && now - m_lastStreamEndTime >= 120.0)
			{
				m_lastStreamEndTime = now;
				Attention = 0f;
				m_lastAttentionState = AttentionState.Ignored;
				m_componentHealth.Health = MathUtils.Saturate(m_componentHealth.Health + 0.25f);
				DoPushWave(m_componentCreature.ComponentBody.Position, 6f, 55f, Stage);
				PlayMechanicAnimation(MechanicAnimation.ViralShield, 0.7f);
				StartBurstParticles(m_componentCreature.ComponentBody.Position, Stage, 1.6f);
				StartRingParticles(m_componentCreature.ComponentBody.Position, Stage, 3f);
				StartRainParticles(m_componentCreature.ComponentBody.Position, Stage, 2.5f, 1.2f);
				RecalculateStats();
				if (m_subsystemPlayers != null)
				{
					foreach (ComponentPlayer player in m_subsystemPlayers.ComponentPlayers)
					{
						if (player?.ComponentGui != null)
							player.ComponentGui.DisplaySmallMessage(string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "8" }), m_componentCreature.DisplayName), GetStageColor(Stage), false, true);
					}
				}
			}

			if (!HasStage(EvolutionStage.ScandalWave)) return;

			m_lastInjuryTime = m_subsystemTime.GameTime;
			if (m_scandalStacks < 6)
			{
				m_scandalStacks++;
				RecalculateStats();
			}

			// Funa: al tercer golpe la comunidad va por él
			if (m_scandalStacks == 3)
			{
				PlayMechanicAnimation(MechanicAnimation.Point, 0.6f);
				m_funado = attacker;
				m_funadoEndTime = m_subsystemTime.GameTime + 20.0;
				m_nextFunadoCallTime = m_subsystemTime.GameTime + 5.0;
				if (m_componentHerd != null)
					m_componentHerd.CallNearbyCreaturesHelp(attacker, 24f, 20f, false, true);
			}

			bool cooldownReady = m_subsystemTime.GameTime - m_lastScandalTime >= ScandalCooldown;
			if (cooldownReady && (m_scandalStacks >= 3 || m_componentHealth.Health < 0.35f))
			{
				// Se ejecuta en el Update, no dentro del evento de daño
				m_scandalPending = true;
			}
		}

		private void UpdateFunado()
		{
			if (m_funado == null) return;

			if (m_funado.ComponentHealth.Health <= 0f || m_subsystemTime.GameTime >= m_funadoEndTime)
			{
				m_funado = null;
				return;
			}

			if (m_subsystemTime.GameTime < m_nextFunadoCallTime) return;
			m_nextFunadoCallTime = m_subsystemTime.GameTime + 5.0;

			PlayMechanicAnimation(MechanicAnimation.Point, 0.6f);
			if (m_componentHerd != null)
				m_componentHerd.CallNearbyCreaturesHelp(m_funado, 24f, 10f, false, true);
		}

		private List<ComponentCreature> DoPushWave(Vector3 position, float radius, float pushForce, EvolutionStage stage)
		{
			m_pushWaveTargets.Clear();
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

				m_pushWaveTargets.Add(creature);
			}

			StartRingParticles(position, stage, radius);
			return m_pushWaveTargets;
		}

		private void DoScandalWave()
		{
			PlayMechanicAnimation(MechanicAnimation.ScandalWave, 0.65f);
			m_scandalPending = false;
			m_lastScandalTime = m_subsystemTime.GameTime;

			// Plena potencia si gasta Atención o si viene de la merienda
			bool fullPower = m_sweetRevenge || Attention >= 30f;
			if (m_sweetRevenge)
				m_sweetRevenge = false;
			else if (fullPower)
				AddAttention(-30f);

			float radius = EffectiveScandalRadius + (fullPower ? 1.5f : 0f);
			float force = fullPower ? ScandalPushForce : ScandalPushForce * 0.5f;
			List<ComponentCreature> pushed = DoPushWave(
		m_componentCreature.ComponentBody.Position,
		radius,
		force,
		EvolutionStage.ScandalWave);

			if (fullPower)
			{
				for (int i = 0; i < pushed.Count; i++)
				{
					if (pushed[i].ComponentHealth.Health <= 0f) continue;
					pushed[i].ComponentHealth.Injure(0.03f, m_componentCreature, false,
							string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "3" }), m_componentCreature.DisplayName));
				}
			}

			m_componentHealth.Health = MathUtils.Saturate(m_componentHealth.Health + 0.04f);

			// Los stacks se gastan, pero en el nivel final la controversia no baja de 2
			m_scandalStacks = HasStage(EvolutionStage.ViralPresence) ? 2 : 0;
			RecalculateStats();

			SuppressTeleport(3f);

			if (m_subsystemAudio != null)
			{
				m_subsystemAudio.PlaySound("Audio/Creatures/aime", 1f, -0.2f,
						m_componentCreature.ComponentBody.Position, 5f, false);
			}
		}

		// ===== MERIENDA DE EMERGENCIA =====
		private void UpdateEmergencySnack()
		{
			if (!HasStage(EvolutionStage.EmergencySnack)) return;

			// Recarga de cargas, una por una
			if (m_snackCharges < MaxSnackCharges && m_subsystemTime.GameTime >= m_nextSnackChargeTime)
			{
				m_snackCharges++;
				if (m_snackCharges < MaxSnackCharges)
					m_nextSnackChargeTime = m_subsystemTime.GameTime + SnackCooldown;
			}

			if (m_snackCharges <= 0) return;
			if (m_componentHealth.Health <= 0f || m_componentHealth.Health > 0.3f) return;

			m_snackCharges--;
			if (m_snackCharges == MaxSnackCharges - 1)
				m_nextSnackChargeTime = m_subsystemTime.GameTime + SnackCooldown;

			m_componentHealth.Health = MathUtils.Saturate(m_componentHealth.Health + SnackHeal);
			HealNearbyAllies(8f, 0.1f, true);
			m_snackBuffEndTime = m_subsystemTime.GameTime + 10.0;
			m_sweetRevenge = true;
			AddAttention(15f);
			PlayMechanicAnimation(MechanicAnimation.Snack, 0.8f);

			StartBurstParticles(m_componentCreature.ComponentBody.Position, EvolutionStage.EmergencySnack, 1.1f);

			if (m_subsystemAudio != null)
			{
				m_subsystemAudio.PlaySound("Audio/Creatures/aime", 1f, 0.3f,
						m_componentCreature.ComponentBody.Position, 5f, false);
			}
		}

		// ===== PRESENCIA VIRAL Y PANDEMIA =====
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
			PlayMechanicAnimation(MechanicAnimation.ViralShield, 0.7f);
			RecalculateStats();
			AddAttention(10f);

			if (m_componentHerd != null)
				m_componentHerd.CallNearbyCreaturesHelp(target, ViralRange, 45f, true, true);

			StartBurstParticles(m_componentCreature.ComponentBody.Position, EvolutionStage.ViralPresence, 1.6f);

			if (m_subsystemAudio != null)
			{
				m_subsystemAudio.PlaySound("Audio/Creatures/aime", 1f, 0.4f,
						m_componentCreature.ComponentBody.Position, 5f, false);
			}
		}

		private void UpdatePandemic()
		{
			if (!HasStage(EvolutionStage.ViralPresence)) return;
			if (m_subsystemTime.GameTime < m_nextPandemicTickTime) return;
			m_nextPandemicTickTime = m_subsystemTime.GameTime + 1.0;

			if (m_subsystemCreatureSpawn == null) return;

			Vector3 position = m_componentCreature.ComponentBody.Position;
			float radius = PandemicRadius;
			float radiusSq = radius * radius;

			// Primero se juntan, dañar dentro del foreach puede modificar la lista
			m_pandemicTargets.Clear();
			foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
			{
				if (!IsEnemy(creature)) continue;
				if (Vector3.DistanceSquared(position, creature.ComponentBody.Position) > radiusSq) continue;
				m_pandemicTargets.Add(creature);
				InfectCreature(creature);
			}

			float damage = (m_killingMachineActive || CurrentAttentionState == AttentionState.Viral) ? 0.025f : 0.012f;
			for (int i = 0; i < m_pandemicTargets.Count; i++)
			{
				ComponentCreature creature = m_pandemicTargets[i];
				if (creature.ComponentHealth.Health <= 0f) continue;
				StartBurstParticles(creature.ComponentBody.Position, EvolutionStage.ViralPresence, 0.7f);
				creature.ComponentHealth.Injure(damage, m_componentCreature, false,
						string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "2" }), m_componentCreature.DisplayName));
			}

			if (m_pandemicTargets.Count > 0 && m_subsystemTime.GameTime >= m_nextPandemicRingTime)
			{
				m_nextPandemicRingTime = m_subsystemTime.GameTime + 2.0;
				StartRingParticles(position, EvolutionStage.ViralPresence, radius);
			}
		}

		private void OnTeleportFinished(TeleportReason reason)
		{
			if (m_isEvolving || m_componentHealth.Health <= 0f) return;
			PlayMechanicAnimation(MechanicAnimation.TeleportArrive, 0.5f);

			Vector3 position = m_componentCreature.ComponentBody.Position;

			// Llegada de rescate: cura a los de alrededor y deja el directo listo
			if (reason == TeleportReason.Rescue)
			{
				HealNearbyAllies(8f, 0.05f, true);
				StartBurstParticles(position, EvolutionStage.CommunityWatch, 1.4f);
				AddAttention(10f);
				m_nextHealTime = m_subsystemTime.GameTime;
			}

			// Salida del directo: deja el anillo y la controversia sube
			if (reason == TeleportReason.Escape)
			{
				StartRingParticles(position, EvolutionStage.ScandalWave, 3f);
				AddAttention(5f);
				if (HasStage(EvolutionStage.ScandalWave) && m_scandalStacks < 6)
				{
					m_scandalStacks++;
					m_lastInjuryTime = m_subsystemTime.GameTime;
					RecalculateStats();
				}
				return;
			}

			if (HasStage(EvolutionStage.ViralPresence))
			{
				// Llegada viral: empuja y daña a los que tenga encima
				List<ComponentCreature> pushed = DoPushWave(position, 4.5f, 35f, EvolutionStage.ViralPresence);
				for (int i = 0; i < pushed.Count; i++)
				{
					if (pushed[i].ComponentHealth.Health <= 0f) continue;
					pushed[i].ComponentHealth.Injure(0.04f, m_componentCreature, false,
						string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "2" }), m_componentCreature.DisplayName));
				}
			}
			else if (HasStage(EvolutionStage.EmergencySnack))
			{
				// Llegada con merienda: los aliados cercanos comen algo
				HealNearbyAllies(8f, 0.03f, true);
				StartBurstParticles(position, EvolutionStage.EmergencySnack, 1.2f);
			}
			else if (HasStage(EvolutionStage.ScandalWave))
			{
				StartBurstParticles(position, Stage, 1.2f);
			}
		}
		// ===== TELETRANSPORTE PROPIO: CORTE DE CÁMARA =====
		private float EffectiveTeleportCooldown
		{
			get
			{
				float cooldown = TeleportationCooldown * (1f - 0.1f * EvolutionLevel);
				if (m_killingMachineActive)
					cooldown *= 0.5f;
				return Math.Max(m_killingMachineActive ? 1f : 2f, cooldown);
			}
		}

		private void SuppressTeleport(float seconds)
		{
			if (m_teleportState != TeleportState.Inactive) return;
			if (seconds > m_teleportCooldownRemaining)
				m_teleportCooldownRemaining = seconds;
		}

		private bool IsMountedOrMounting()
		{
			if (m_componentRider != null && m_componentRider.Mount != null) return true;
			if (m_componentMount != null && m_componentMount.Rider != null) return true;
			if (m_componentNewMount != null && m_componentNewMount.Rider != null) return true;
			return false;
		}

		private void UpdateTeleportTriggers()
		{
			if (m_teleportCooldownRemaining > 0f || m_isEvolving || m_isHealing) return;
			if (IsMountedOrMounting()) return;
			if (m_subsystemCreatureSpawn == null) return;

			Vector3 position = m_componentCreature.ComponentBody.Position;

			// Salir del directo: poca salud y un enemigo encima, se va con la comunidad
			if (HasStage(EvolutionStage.ScandalWave) && m_componentHealth.Health < 0.25f)
			{
				ComponentCreature nearestEnemy = null;
				float nearestEnemyDistSq = 25f;
				ComponentCreature nearestAlly = null;
				float nearestAllyDistSq = 1600f;

				foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
				{
					if (creature == m_componentCreature) continue;
					if (creature.ComponentHealth.Health <= 0f) continue;
					float distSq = Vector3.DistanceSquared(position, creature.ComponentBody.Position);

					if (IsEnemy(creature) && distSq < nearestEnemyDistSq)
					{
						nearestEnemyDistSq = distSq;
						nearestEnemy = creature;
					}
					else if (IsAlly(creature) && distSq > 64f && distSq < nearestAllyDistSq)
					{
						nearestAllyDistSq = distSq;
						nearestAlly = creature;
					}
				}

				if (nearestEnemy != null)
				{
					if (nearestAlly != null)
					{
						StartTeleport(TeleportReason.Escape, nearestAlly, Vector3.Zero);
					}
					else
					{
						Vector3 away = position - nearestEnemy.ComponentBody.Position;
						away.Y = 0f;
						if (away.LengthSquared() > 0.001f)
							away = Vector3.Normalize(away);
						else
							away = m_componentCreature.ComponentBody.Matrix.Forward;
						StartTeleport(TeleportReason.Escape, null, position + away * 12f);
					}
					return;
				}
			}

			// Rescate: un aliado lejos está mal y ella no está peleando de cerca
			if (HasStage(EvolutionStage.CommunityWatch))
			{
				bool fightingClose = m_componentChase != null && m_componentChase.Target != null &&
					m_componentChase.Target.ComponentHealth.Health > 0f &&
					Vector3.DistanceSquared(position, m_componentChase.Target.ComponentBody.Position) < 64f;

				if (!fightingClose)
				{
					ComponentCreature worstAlly = null;
					float worstHealth = 0.4f;

					foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
					{
						if (creature == m_componentCreature) continue;
						if (!IsAlly(creature)) continue;
						if (creature.ComponentHealth.Health <= 0f || creature.ComponentHealth.Health >= worstHealth) continue;
						float distSq = Vector3.DistanceSquared(position, creature.ComponentBody.Position);
						if (distSq < 324f || distSq > 3600f) continue;

						worstHealth = creature.ComponentHealth.Health;
						worstAlly = creature;
					}

					if (worstAlly != null)
					{
						StartTeleport(TeleportReason.Rescue, worstAlly, Vector3.Zero);
						return;
					}
				}
			}

			// Persecución: el objetivo se le escapó lejos
			if (m_componentChase != null && m_componentChase.IsActive && m_componentChase.Target != null &&
				m_componentChase.Target.ComponentHealth.Health > 0f)
			{
				float distance = Vector3.Distance(position, m_componentChase.Target.ComponentBody.Position);
				if (distance >= TeleportationDistance)
					StartTeleport(TeleportReason.Chase, m_componentChase.Target, Vector3.Zero);
			}
		}

		private void StartTeleport(TeleportReason reason, ComponentCreature destination, Vector3 destinationPosition)
		{
			if (m_teleportState != TeleportState.Inactive || m_isEvolving) return;
			if (IsMountedOrMounting()) return;

			CancelHealingChannel();

			m_teleportReason = reason;
			m_teleportDestination = destination;
			m_teleportDestinationPosition = destinationPosition;
			m_teleportOriginalPosition = m_componentCreature.ComponentBody.Position;
			m_teleportOriginalCollidable = m_componentCreature.ComponentBody.BodyCollidable;
			m_teleportOriginalRaycastTransparent = m_componentCreature.ComponentBody.IsRaycastTransparent;

			StartBurstParticles(m_teleportOriginalPosition, Stage, 1.1f);
			StartRingParticles(m_teleportOriginalPosition, Stage, 1.6f);
			if (m_subsystemAudio != null)
				m_subsystemAudio.PlaySound("Audio/teleport 1", 1f, 0f, m_teleportOriginalPosition, 4f, false);

			m_componentCreature.ComponentBody.BodyCollidable = false;
			m_componentCreature.ComponentBody.IsRaycastTransparent = true;
			if (m_componentPathfinding != null)
				m_componentPathfinding.Stop();

			m_teleportState = TeleportState.Disappearing;
			m_teleportStateTimer = DisappearanceTime;
		}

		private void UpdateTeleport(float dt)
		{
			if (m_teleportCooldownRemaining > 0f)
				m_teleportCooldownRemaining -= dt;

			if (m_teleportState == TeleportState.Disappearing)
			{
				m_teleportStateTimer -= dt;
				if (m_componentPathfinding != null)
					m_componentPathfinding.Stop();
				if (m_componentCreatureModel != null && DisappearanceTime > 0f)
					m_componentCreatureModel.Opacity = MathUtils.Saturate(m_teleportStateTimer / DisappearanceTime);

				if (m_teleportStateTimer <= 0f)
					BeginAppearing();
			}
			else if (m_teleportState == TeleportState.Appearing)
			{
				m_teleportStateTimer -= dt;
				if (m_componentCreatureModel != null && AppearanceTime > 0f)
					m_componentCreatureModel.Opacity = MathUtils.Saturate(1f - m_teleportStateTimer / AppearanceTime);

				if (m_teleportStateTimer <= 0f)
				{
					RestoreTeleportState();
					m_teleportCooldownRemaining = EffectiveTeleportCooldown;
					m_teleportState = TeleportState.Inactive;
					m_teleportDestination = null;
					OnTeleportFinished(m_teleportReason);
				}
			}
		}

		private void BeginAppearing()
		{
			Vector3 targetPosition;
			if (m_teleportDestination != null && m_teleportDestination.ComponentHealth.Health > 0f)
				targetPosition = m_teleportDestination.ComponentBody.Position;
			else if (m_teleportReason == TeleportReason.Escape)
				targetPosition = m_teleportDestinationPosition;
			else
				targetPosition = m_teleportOriginalPosition;

			Vector3 finalPosition = FindTeleportPositionNear(targetPosition);
			m_componentCreature.ComponentBody.Position = finalPosition;
			m_componentCreature.ComponentBody.MoveToFreeSpace();

			StartBurstParticles(finalPosition, Stage, 1.1f);
			if (m_subsystemAudio != null)
				m_subsystemAudio.PlaySound("Audio/teleport 2", 1f, 0f, finalPosition, 4f, false);
			if (m_componentCreatureModel != null)
				m_componentCreatureModel.Opacity = 0f;

			m_teleportState = TeleportState.Appearing;
			m_teleportStateTimer = AppearanceTime;
		}

		private void RestoreTeleportState()
		{
			m_componentCreature.ComponentBody.BodyCollidable = m_teleportOriginalCollidable;
			m_componentCreature.ComponentBody.IsRaycastTransparent = m_teleportOriginalRaycastTransparent;
			if (m_componentCreatureModel != null)
				m_componentCreatureModel.Opacity = null;
		}

		private Vector3 FindTeleportPositionNear(Vector3 targetPosition)
		{
			if (m_subsystemTerrain == null)
				return targetPosition + new Vector3(2f, 0f, 0f);

			Vector3 boxSize = m_componentCreature.ComponentBody.StanceBoxSize;
			float bestScore = float.MaxValue;
			Vector3 bestPosition = m_teleportOriginalPosition;

			int cx = Terrain.ToCell(targetPosition.X);
			int cy = Terrain.ToCell(targetPosition.Y);
			int cz = Terrain.ToCell(targetPosition.Z);

			for (int dx = -3; dx <= 3; dx++)
			{
				for (int dz = -3; dz <= 3; dz++)
				{
					for (int dy = -2; dy <= 3; dy++)
					{
						int y = cy + dy;
						if (y < 0 || y > 255) continue;

						Vector3 candidate = new Vector3(cx + dx + 0.5f, y, cz + dz + 0.5f);
						if (!IsTeleportPositionFree(candidate, boxSize)) continue;

						// Ni encima del objetivo ni lejos: a unos dos bloques y medio
						float distance = Vector3.Distance(candidate, targetPosition);
						float score = Math.Abs(distance - 2.5f) + Math.Abs(dy) * 0.5f;
						if (score < bestScore)
						{
							bestScore = score;
							bestPosition = candidate;
						}
					}
				}
			}

			return bestPosition;
		}

		private bool IsTeleportPositionFree(Vector3 position, Vector3 boxSize)
		{
			BoundingBox box = new BoundingBox(
				position - new Vector3(boxSize.X / 2f, 0f, boxSize.Z / 2f),
				position + new Vector3(boxSize.X / 2f, boxSize.Y, boxSize.Z / 2f));
			box.Min += new Vector3(0.05f, 0.05f, 0.05f);
			box.Max -= new Vector3(0.05f, 0.05f, 0.05f);

			Point3 minCell = Terrain.ToCell(box.Min);
			Point3 maxCell = Terrain.ToCell(box.Max);
			minCell.Y = MathUtils.Max(minCell.Y, 0);
			maxCell.Y = MathUtils.Min(maxCell.Y, 255);
			if (minCell.Y > maxCell.Y) return false;

			for (int x = minCell.X; x <= maxCell.X; x++)
			{
				for (int y = minCell.Y; y <= maxCell.Y; y++)
				{
					for (int z = minCell.Z; z <= maxCell.Z; z++)
					{
						int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
						int contents = Terrain.ExtractContents(cellValue);
						if (contents == 0) continue;

						Block block = BlocksManager.Blocks[contents];
						if (!block.IsCollidable_(cellValue)) continue;

						BoundingBox[] customBoxes = block.GetCustomCollisionBoxes(m_subsystemTerrain, cellValue);
						Vector3 cellPosition = new Vector3(x, y, z);
						for (int i = 0; i < customBoxes.Length; i++)
						{
							BoundingBox blockBox = new BoundingBox(cellPosition + customBoxes[i].Min, cellPosition + customBoxes[i].Max);
							if (box.Intersection(blockBox))
								return false;
						}
					}
				}
			}

			return true;
		}
		// ===== CURACIÓN PROPIA: DIRECTO DE SANACIÓN =====
		private bool IsDiseased(ComponentCreature creature)
		{
			if (creature == null) return false;
			return (creature.Entity.FindComponent<ComponentFluInfected>()?.IsInfected == true)
				|| (creature.Entity.FindComponent<ComponentPoisonInfected>()?.IsInfected == true)
				|| (creature.Entity.FindComponent<ComponentFlu>()?.HasFlu == true)
				|| (creature.Entity.FindComponent<ComponentSickness>()?.IsSick == true);
		}

		private void UpdateHealing()
		{
			double now = m_subsystemTime.GameTime;
			if (now < m_nextHealCheckTime || now < m_nextHealTime) return;
			m_nextHealCheckTime = now + 1.0;
			if (IsMountedOrMounting() || m_subsystemCreatureSpawn == null) return;

			Vector3 position = m_componentCreature.ComponentBody.Position;
			float radius = HealRadius + 2f * EvolutionLevel;
			float radiusSq = radius * radius;
			bool cureDiseases = HasStage(EvolutionStage.EmergencySnack);

			m_healTargets.Clear();
			foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
			{
				if (creature == m_componentCreature) continue;
				if (!IsAlly(creature)) continue;
				if (creature.ComponentHealth.Health <= 0f) continue;
				if (Vector3.DistanceSquared(position, creature.ComponentBody.Position) > radiusSq) continue;

				ComponentInfiniteChallenge infiniteChallenge = creature.Entity.FindComponent<ComponentInfiniteChallenge>();
				if (infiniteChallenge != null && !infiniteChallenge.HasBeenDefeated) continue;

				if (creature.ComponentHealth.Health < 0.4f || (cureDiseases && IsDiseased(creature)))
					m_healTargets.Add(creature);
			}

			// Si nadie más lo necesita y ella está mal, se cura a sí misma
			if (m_healTargets.Count == 0 && m_componentHealth.Health < 0.2f)
				m_healTargets.Add(m_componentCreature);
			if (m_healTargets.Count == 0) return;

			// No canalizar con un enemigo encima, salvo que un aliado esté crítico
			bool critical = false;
			for (int i = 0; i < m_healTargets.Count; i++)
			{
				if (m_healTargets[i].ComponentHealth.Health < 0.15f)
					critical = true;
			}
			if (!critical && m_componentChase != null && m_componentChase.Target != null &&
				m_componentChase.Target.ComponentHealth.Health > 0f &&
				Vector3.DistanceSquared(position, m_componentChase.Target.ComponentBody.Position) < 36f)
				return;

			// Primero el que peor está, y solo los que alcanza a atender
			m_healTargets.Sort((a, b) => a.ComponentHealth.Health.CompareTo(b.ComponentHealth.Health));
			int maxTargets = 3 + EvolutionLevel;
			if (m_healTargets.Count > maxTargets)
				m_healTargets.RemoveRange(maxTargets, m_healTargets.Count - maxTargets);

			StartHealingChannel();
		}

		private void StartHealingChannel()
		{
			m_isHealing = true;
			m_healStartTime = m_subsystemTime.GameTime;

			// Con audiencia cura más fuerte, pero gasta Atención
			m_healWithAudience = Attention >= 15f;
			if (m_healWithAudience)
				AddAttention(-15f);

			if (m_componentChase != null)
				m_componentChase.Suppressed = true;
			if (m_componentPathfinding != null)
				m_componentPathfinding.Stop();

			if (m_healParticleSystem != null)
				m_healParticleSystem.Stopped = true;
			m_healParticleSystem = new Aimep3EvolutionParticleSystem();
			m_healParticleSystem.Mode = Aimep3EvolutionParticleSystem.ParticleMode.Spiral;
			m_healParticleSystem.Position = m_componentCreature.ComponentBody.Position;
			m_healParticleSystem.Tint = new Color(120, 255, 190);
			m_healParticleSystem.OrbitRadius = 0.9f;
			m_healParticleSystem.Stopped = false;
			m_subsystemParticles.AddParticleSystem(m_healParticleSystem, false);

			if (m_subsystemAudio != null)
				m_subsystemAudio.PlaySound("Audio/Creatures/aime", 1f, 0.2f,
					m_componentCreature.ComponentBody.Position, 4f, false);
		}

		private void UpdateHealingChannel()
		{
			if (m_healParticleSystem != null)
				m_healParticleSystem.Position = m_componentCreature.ComponentBody.Position;
			if (m_componentPathfinding != null)
				m_componentPathfinding.Stop();

			if (m_subsystemTime.GameTime - m_healStartTime < 1.5)
				return;

			Vector3 position = m_componentCreature.ComponentBody.Position;
			float radius = HealRadius + 2f * EvolutionLevel + 5f;
			float amount = (0.25f + 0.08f * EvolutionLevel) * (m_healWithAudience ? 1.5f : 1f);
			bool cureDiseases = HasStage(EvolutionStage.EmergencySnack);
			bool healedAny = false;

			for (int i = 0; i < m_healTargets.Count; i++)
			{
				ComponentCreature target = m_healTargets[i];
				if (target == null || target.ComponentHealth.Health <= 0f) continue;
				if (Vector3.DistanceSquared(position, target.ComponentBody.Position) > radius * radius) continue;

				bool curedFlu = false;
				bool curedPoison = false;

				// Desde la merienda también cura enfermedades, antes solo heridas
				if (cureDiseases)
				{
					ComponentFluInfected fluInfected = target.Entity.FindComponent<ComponentFluInfected>();
					if (fluInfected != null && fluInfected.IsInfected)
					{
						fluInfected.m_fluDuration = 0f;
						curedFlu = true;
					}

					ComponentPoisonInfected poisonInfected = target.Entity.FindComponent<ComponentPoisonInfected>();
					if (poisonInfected != null && poisonInfected.IsInfected)
					{
						poisonInfected.m_InfectDuration = 0f;
						curedPoison = true;
					}

					ComponentFlu playerFlu = target.Entity.FindComponent<ComponentFlu>();
					if (playerFlu != null && playerFlu.HasFlu)
					{
						playerFlu.m_fluDuration = 0f;
						curedFlu = true;
						ComponentVitalStats vitalStats = target.Entity.FindComponent<ComponentVitalStats>();
						if (vitalStats != null)
							vitalStats.Temperature = 12f;
					}

					ComponentSickness playerSickness = target.Entity.FindComponent<ComponentSickness>();
					if (playerSickness != null && playerSickness.IsSick)
					{
						playerSickness.m_sicknessDuration = 0f;
						curedPoison = true;
					}
				}

				bool healed = false;
				if (target.ComponentHealth.Health < 1f)
				{
					float targetAmount = target == m_componentCreature ? amount * 0.8f : amount;
					target.ComponentHealth.Health = MathUtils.Saturate(target.ComponentHealth.Health + targetAmount);
					healed = true;
					healedAny = true;
				}
				if (curedFlu || curedPoison)
					healedAny = true;

				if (target is ComponentPlayer player)
				{
					if (curedFlu)
						player.ComponentGui.DisplaySmallMessage(
							string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "5" }), m_componentCreature.DisplayName),
							new Color(100, 150, 255), false, false);
					else if (curedPoison)
						player.ComponentGui.DisplaySmallMessage(
							string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "6" }), m_componentCreature.DisplayName),
							new Color(200, 100, 255), false, false);
					else if (healed)
						player.ComponentGui.DisplaySmallMessage(
							string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "4" }), m_componentCreature.DisplayName),
							new Color(50, 200, 50), false, false);
				}
			}

			StartRingParticles(position, EvolutionStage.EmergencySnack, 3f);
			if (healedAny)
				AddAttention(10f);

			PlayMechanicAnimation(MechanicAnimation.HealRelease, 0.45f);
			float cooldown = HealCooldown * (1f - 0.1f * EvolutionLevel) * (m_healWithAudience ? 0.7f : 1f);
			m_nextHealTime = m_subsystemTime.GameTime + cooldown;
			EndHealingChannel();
		}

		private void EndHealingChannel()
		{
			m_isHealing = false;
			m_healTargets.Clear();
			if (m_componentChase != null)
				m_componentChase.Suppressed = false;
			if (m_healParticleSystem != null)
			{
				m_healParticleSystem.Stopped = true;
				m_healParticleSystem = null;
			}
		}

		private void CancelHealingChannel()
		{
			if (!m_isHealing) return;
			EndHealingChannel();
		}
		// ===== GOLPES: COMBO DE LA COMUNIDAD =====
		private void UpdateHitTracking()
		{
			if (m_componentChase == null) return;

			// Confirmación: el objetivo murió con combo activo
			if (m_hitTarget != null && m_hitTarget.ComponentHealth.Health <= 0f)
			{
				if (m_combo > 0)
				{
					AddAttention(15f);
					StartBurstParticles(m_hitTarget.ComponentBody.Position, Stage, 1.4f);
				}
				m_hitTarget.ComponentHealth.Injured -= OnTargetInjured;
				m_hitTarget = null;
				m_combo = 0;
			}

			ComponentCreature target = m_componentChase.Target;
			if (target != null && target.ComponentHealth.Health <= 0f)
				target = null;

			if (target != m_hitTarget)
			{
				if (m_hitTarget != null)
					m_hitTarget.ComponentHealth.Injured -= OnTargetInjured;
				m_hitTarget = target;
				m_combo = 0;
				if (m_hitTarget != null)
					m_hitTarget.ComponentHealth.Injured += OnTargetInjured;
			}
		}

		private void OnTargetInjured(Injury injury)
		{
			if (injury.Attacker != m_componentCreature) return;
			if (m_hitTarget == null || m_componentHealth.Health <= 0f) return;
			if (m_isEvolving || IsTeleporting) return;
			if (m_hitEffectDepth > 0) return;
			m_hitEffectDepth++;

			double now = m_subsystemTime.GameTime;
			bool chargedHit = now - m_lastHitTime >= 6.0;
			if (now - m_lastHitTime > 4.0)
				m_combo = 0;
			m_combo++;
			m_lastHitTime = now;
			m_nextHealCheckTime = now + 2.0;
			m_nextHealTime = now;
			AddAttention(2f);

			Vector3 targetPosition = m_hitTarget.ComponentBody.Position;

			// Golpe de entrada: llevaba rato sin pegar, sale cargado
			if (chargedHit)
			{
				PlayMechanicAnimation(MechanicAnimation.ChargedHit, 0.5f);
				ComponentBody body = m_hitTarget.ComponentBody;
				Vector3 direction = body.Position - m_componentCreature.ComponentBody.Position;
				direction.Y = 0f;
				if (direction.LengthSquared() > 0.001f)
					direction = Vector3.Normalize(direction);
				else
					direction = m_componentCreature.ComponentBody.Matrix.Forward;
				direction.Y = 0.4f;

				float originalMaxSpeed = body.MaxSpeed;
				body.MaxSpeed = 1e9f;
				body.ApplyImpulse(direction * 60f);
				body.MaxSpeed = originalMaxSpeed;

				StartRingParticles(targetPosition, Stage, 2f);
				AddAttention(5f);
			}

			// Defensora: primer golpe a quien perseguía a un aliado
			if (m_combo == 1 && HasStage(EvolutionStage.CommunityWatch))
			{
				ComponentCreature victim = null;
				ComponentNewChaseBehavior newChase = m_hitTarget.Entity.FindComponent<ComponentNewChaseBehavior>();
				if (newChase != null)
					victim = newChase.Target;
				if (victim == null)
				{
					ComponentZombieChaseBehavior zombieChase = m_hitTarget.Entity.FindComponent<ComponentZombieChaseBehavior>();
					if (zombieChase != null)
						victim = zombieChase.Target;
				}

				if (victim != null && victim != m_componentCreature && IsAlly(victim))
					AddAttention(10f);
			}

			// Tercer golpe: onda alrededor del objetivo
			if (m_combo % 3 == 0)
			{
				PlayMechanicAnimation(MechanicAnimation.ComboWave, 0.45f);
				if (HasStage(EvolutionStage.ViralPresence))
				{
					List<ComponentCreature> pushed = DoPushWave(targetPosition, 4.5f, 45f, EvolutionStage.ViralPresence);
					for (int i = 0; i < pushed.Count; i++)
					{
						if (pushed[i].ComponentHealth.Health <= 0f) continue;
						pushed[i].ComponentHealth.Injure(0.03f, m_componentCreature, false,
								string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "2" }), m_componentCreature.DisplayName));
					}
				}
				else if (HasStage(EvolutionStage.ScandalWave))
				{
					List<ComponentCreature> pushed = DoPushWave(targetPosition, 3f, 40f, EvolutionStage.ScandalWave);
					for (int i = 0; i < pushed.Count; i++)
					{
						if (pushed[i].ComponentHealth.Health <= 0f) continue;
						pushed[i].ComponentHealth.Injure(0.02f, m_componentCreature, false,
								string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "3" }), m_componentCreature.DisplayName));
					}
				}
				else
				{
					DoPushWave(targetPosition, 2.5f, 40f, Stage);
				}
			}

			// Golpe que alimenta: pega y reparte merienda
			if (m_combo % 5 == 0 && HasStage(EvolutionStage.EmergencySnack))
			{
				PlayMechanicAnimation(MechanicAnimation.HealPulse, 0.5f);
				HealNearbyAllies(8f, 0.03f, true);
				StartBurstParticles(m_componentCreature.ComponentBody.Position, EvolutionStage.EmergencySnack, 1.1f);
				AddAttention(5f);
			}

			// Controversia ofensiva: la onda también se carga pegando
			if (m_combo % 6 == 0 && HasStage(EvolutionStage.ScandalWave) && m_scandalStacks < 6)
			{
				m_scandalStacks++;
				m_lastInjuryTime = now;
				RecalculateStats();
			}
			m_hitEffectDepth--;
		}

		// ===== PROYECTILES: COMENTARIOS Y MERIENDA ARROJADA =====
		private Vector3 AimVelocity(Vector3 from, ComponentCreature target, float speed, float spread)
		{
			Vector3 targetPosition = target.ComponentBody.Position + Vector3.UnitY * 0.9f;
			float flightTime = Vector3.Distance(from, targetPosition) / speed;
			// Apunta a donde va a estar, no a donde está
			targetPosition += target.ComponentBody.Velocity * flightTime * 0.8f;

			Vector3 toTarget = targetPosition - from;
			Vector3 horizontal = new Vector3(toTarget.X, 0f, toTarget.Z);
			if (horizontal.LengthSquared() > 0.001f)
				horizontal = Vector3.Normalize(horizontal);
			else
				horizontal = m_componentCreature.ComponentBody.Matrix.Forward;

			if (spread != 0f)
			{
				float cos = MathF.Cos(spread);
				float sin = MathF.Sin(spread);
				horizontal = new Vector3(horizontal.X * cos - horizontal.Z * sin, 0f,
					horizontal.X * sin + horizontal.Z * cos);
			}

			// Compensa la caída: la gravedad del proyectil es 10
			return horizontal * speed + new Vector3(0f, toTarget.Y / flightTime + 5f * flightTime, 0f);
		}

		private void UpdateCommentThrow()
		{
			if (!HasStage(EvolutionStage.ScandalWave)) return;
			if (m_subsystemProjectiles == null || CommentBlockValue <= 0 || m_componentChase == null) return;
			if (IsMountedOrMounting()) return;

			double now = m_subsystemTime.GameTime;
			if (now < m_nextCommentTime) return;

			ComponentCreature target = m_componentChase.Target;
			if (!IsEnemy(target)) return;

			float distance = Vector3.Distance(m_componentCreature.ComponentBody.Position, target.ComponentBody.Position);
			if (distance < 6f || distance > CommentRange) return;

			float cooldown = m_killingMachineActive ? 1.2f : CommentCooldown;
			if (target == m_funado)
				cooldown *= 0.5f;
			m_nextCommentTime = now + cooldown;

			m_commentCount++;
			bool clip = HasStage(EvolutionStage.ViralPresence) && m_commentCount % 4 == 0;
			ThrowComment(target, 0f, clip ? 2f : 1f, clip);
			if (m_killingMachineActive)
			{
				ThrowComment(target, -0.12f, 0.7f, false);
				ThrowComment(target, 0.12f, 0.7f, false);
			}
			if (clip)
				AddAttention(5f);

			PlayMechanicAnimation(MechanicAnimation.Throw, 0.45f);
			// Que el proyectil tenga sentido: no teletransportarse encima al instante
			SuppressTeleport(2f);
		}

		private void ThrowComment(ComponentCreature target, float spread, float powerFactor, bool clip)
		{
			Vector3 from = m_componentCreature.ComponentBody.Position + Vector3.UnitY * 1.4f;
			Vector3 velocity = AimVelocity(from, target, CommentSpeed, spread);
			Projectile projectile = m_subsystemProjectiles.FireProjectile(
				CommentBlockValue, from, velocity, Vector3.Zero, m_componentCreature);
			if (projectile == null) return;

			projectile.AttackPower = m_componentMiner.AttackPower * 0.35f * powerFactor;
			projectile.ProjectileStoppedAction = ProjectileStoppedAction.Disappear;
			StartProjectileTrail(projectile,
				clip ? EvolutionStage.ViralPresence : EvolutionStage.ScandalWave, clip ? 0.55f : 0.35f);
			StartBurstParticles(from,
				clip ? EvolutionStage.ViralPresence : EvolutionStage.ScandalWave, clip ? 0.9f : 0.6f);

			// Atraviesa aliados, solo pega enemigos
			if (m_subsystemCreatureSpawn != null)
			{
				foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
				{
					if (IsAlly(creature))
						projectile.BodiesToIgnore.Add(creature.ComponentBody);
				}
			}

			// Impacto: el comentario normal revienta chiquito, el clip explota
			projectile.OnRemove = () =>
			{
				Vector3 splash = projectile.Position;
				if (!clip)
				{
					StartBurstParticles(splash, EvolutionStage.ScandalWave, 0.8f);
					return;
				}
				ExplodeViralClip(splash);
			};
		}

		// ===== EXPLOSIÓN VIRAL PROPIA =====
		// No usa el sistema de explosiones del juego: es presión propia que se
		// expande celda a celda. Los bloques que aguantan la frenan y hacen
		// sombra detrás de ellos, los que no aguantan se destruyen y sus restos
		// salen volando. Solo daña enemigos, su manada queda fuera.
		private void ExplodeViralClip(Vector3 center)
		{
			float pressure = ClipExplosionPressure;
			float radius = ClipExplosionRadius;
			Dictionary<Vector3, float> pressureByPoint = new Dictionary<Vector3, float>();
			Queue<Vector3> toProcess = new Queue<Vector3>();
			int destroyedBlocks = 0;

			Point3 centerCell = Terrain.ToCell(center);
			Vector3 start = new Vector3(centerCell.X, centerCell.Y, centerCell.Z);
			TryDestroyExplosionCell(start, pressure, center, ref destroyedBlocks);
			pressureByPoint[start] = pressure;
			toProcess.Enqueue(start);

			int processed = 0;
			while (toProcess.Count > 0 && processed < 600)
			{
				Vector3 point = toProcess.Dequeue();
				processed++;
				float currentPressure;
				if (!pressureByPoint.TryGetValue(point, out currentPressure)) continue;

				for (int i = 0; i < 6; i++)
				{
					Vector3 neighbor = point;
					if (i == 0) neighbor.X += 1f;
					else if (i == 1) neighbor.X -= 1f;
					else if (i == 2) neighbor.Y += 1f;
					else if (i == 3) neighbor.Y -= 1f;
					else if (i == 4) neighbor.Z += 1f;
					else neighbor.Z -= 1f;
					if (neighbor.Y < 0f || neighbor.Y > 255f) continue;

					Vector3 neighborCenter = neighbor + new Vector3(0.5f);
					if (Vector3.Distance(neighborCenter, center) > radius) continue;

					float candidate = currentPressure * 0.68f;
					if (candidate < 2f) continue;
					float existing;
					if (pressureByPoint.TryGetValue(neighbor, out existing) && existing >= candidate) continue;

					if (m_subsystemTerrain != null)
					{
						int cellValue = m_subsystemTerrain.Terrain.GetCellValue(
							(int)neighbor.X, (int)neighbor.Y, (int)neighbor.Z);
						int contents = Terrain.ExtractContents(cellValue);
						if (contents != 0)
						{
							Block block = BlocksManager.Blocks[contents];
							if (TryDestroyExplosionCell(neighbor, candidate, center, ref destroyedBlocks))
								candidate *= 0.45f;
							else if (block.IsCollidable_(cellValue))
								continue;
							else
								candidate *= 0.8f;
						}
					}

					if (candidate < 2f) continue;
					if (pressureByPoint.TryGetValue(neighbor, out existing) && existing >= candidate) continue;
					pressureByPoint[neighbor] = candidate;
					toProcess.Enqueue(neighbor);
				}
			}

			// Cuerpos alcanzados por la presión: primero se juntan, dañar en el
			// mismo recorrido puede disparar otras mecánicas que reutilizan la lista
			List<ComponentCreature> hitCreatures = new List<ComponentCreature>();
			List<float> hitPressures = new List<float>();
			List<Vector3> hitCenters = new List<Vector3>();
			if (m_subsystemBodies != null)
			{
				m_componentBodies.Clear();
				m_subsystemBodies.FindBodiesAroundPoint(
					new Vector2(center.X, center.Z), radius + 1f, m_componentBodies);
				for (int i = 0; i < m_componentBodies.Count; i++)
				{
					ComponentBody body = m_componentBodies.Array[i];
					body.UnderExplosionStart(center, pressure);
					ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
					if (!IsEnemy(creature)) continue;

					Vector3 bodyCenter = 0.5f * (body.BoundingBox.Min + body.BoundingBox.Max);
					float bodyPressure = ExplosionPressureAt(pressureByPoint, bodyCenter);
					if (bodyPressure <= 0f) continue;

					hitCreatures.Add(creature);
					hitPressures.Add(bodyPressure);
					hitCenters.Add(bodyCenter);
				}
			}

			for (int i = 0; i < hitCreatures.Count; i++)
			{
				ComponentCreature creature = hitCreatures[i];
				if (creature.ComponentHealth.Health <= 0f) continue;

				float falloff = MathUtils.Saturate(hitPressures[i] / pressure);
				float resilience = Math.Max(creature.ComponentHealth.ExplosionResilience, 0.25f);

				Vector3 direction = hitCenters[i] - center;
				if (direction.LengthSquared() > 0.001f)
					direction = Vector3.Normalize(direction);
				else
					direction = m_componentCreature.ComponentBody.Matrix.Forward;
				direction.Y += 0.45f;

				ComponentBody body = creature.ComponentBody;
				float originalMaxSpeed = body.MaxSpeed;
				body.MaxSpeed = 1e9f;
				body.ApplyImpulse(direction * ClipExplosionPushForce * (0.35f + 0.65f * falloff) / resilience);
				body.MaxSpeed = originalMaxSpeed;

				float damage = ClipExplosionDamage * falloff / resilience;
				if (damage > 0f)
					creature.ComponentHealth.Injure(damage, m_componentCreature, false,
						string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "9" }), m_componentCreature.DisplayName));
			}
			if (hitCreatures.Count > 0)
				AddAttention(2f);

			StartExplosionParticles(center, radius);
			StartRingParticles(center, EvolutionStage.ViralPresence, radius);
			if (m_subsystemAudio != null)
				m_subsystemAudio.PlaySound("Audio/Creatures/aime", 1f, -0.4f, center, 8f, false);
			if (m_subsystemNoise != null)
				m_subsystemNoise.MakeNoise(center, 1f, 32f);
		}

		// La presión que le llega a un cuerpo es la mayor de las celdas que lo rodean
		private float ExplosionPressureAt(Dictionary<Vector3, float> pressureByPoint, Vector3 position)
		{
			Point3 cell = Terrain.ToCell(position);
			float best = 0f;
			for (int dx = -1; dx <= 1; dx++)
				for (int dy = -1; dy <= 1; dy++)
					for (int dz = -1; dz <= 1; dz++)
					{
						float cellPressure;
						if (pressureByPoint.TryGetValue(
							new Vector3(cell.X + dx, cell.Y + dy, cell.Z + dz), out cellPressure)
							&& cellPressure > best)
							best = cellPressure;
					}
			return best;
		}

		// Destruye la celda si la presión supera su resistencia explosiva y
		// manda sus restos volando como escombros
		private bool TryDestroyExplosionCell(Vector3 cell, float pressure, Vector3 center, ref int destroyedBlocks)
		{
			if (m_subsystemTerrain == null) return false;
			int x = (int)cell.X;
			int y = (int)cell.Y;
			int z = (int)cell.Z;
			int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
			int contents = Terrain.ExtractContents(cellValue);
			if (contents == 0) return false;

			Block block = BlocksManager.Blocks[contents];
			float resilience = Math.Max(block.GetExplosionResilience(cellValue), 0.1f);
			if (pressure <= resilience * 1.25f) return false;

			List<BlockDropValue> drops = new List<BlockDropValue>();
			bool dropsFlag;
			block.GetDropValues(m_subsystemTerrain, cellValue, Terrain.MakeBlockValue(0), 0, drops, out dropsFlag);
			m_subsystemTerrain.DestroyCell(0, x, y, z, Terrain.MakeBlockValue(0), true, true, null);
			destroyedBlocks++;

			Vector3 cellCenter = cell + new Vector3(0.5f);
			if (destroyedBlocks % 3 == 1)
				StartExplosionParticles(cellCenter, 1.2f);

			if (m_subsystemProjectiles != null && destroyedBlocks <= 24)
			{
				Vector3 direction = cellCenter - center;
				direction.Y += 0.6f;
				if (direction.LengthSquared() > 0.001f)
					direction = Vector3.Normalize(direction);
				else
					direction = Vector3.UnitY;

				for (int i = 0; i < drops.Count; i++)
				{
					int dropContents = Terrain.ExtractContents(drops[i].Value);
					if (dropContents == 0) continue;
					if (BlocksManager.Blocks[dropContents] is FluidBlock) continue;

					Projectile debris = m_subsystemProjectiles.AddProjectile(drops[i].Value, cellCenter,
						direction * m_random.Float(4f, 9f) + m_random.Vector3(1.5f),
						m_random.Vector3(0f, 12f), null);
					if (debris != null)
						debris.ProjectileStoppedAction = m_random.Bool(0.6f)
							? ProjectileStoppedAction.TurnIntoPickable
							: ProjectileStoppedAction.Disappear;
				}
			}
			return true;
		}

		private ComponentPlayer HealAlliesAround(Vector3 center, float radius, float amount)
		{
			ComponentPlayer healedPlayer = null;
			if (m_subsystemCreatureSpawn == null) return null;

			float radiusSq = radius * radius;
			foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
			{
				if (!IsAlly(creature)) continue;
				if (creature.ComponentHealth.Health <= 0f || creature.ComponentHealth.Health >= 1f) continue;
				if (Vector3.DistanceSquared(center, creature.ComponentBody.Position) > radiusSq) continue;

				creature.ComponentHealth.Health = MathUtils.Saturate(creature.ComponentHealth.Health + amount);
				ComponentPlayer player = creature.Entity.FindComponent<ComponentPlayer>();
				if (player != null)
					healedPlayer = player;
			}
			return healedPlayer;
		}

		private void UpdateSnackThrow()
		{
			if (!HasStage(EvolutionStage.EmergencySnack)) return;
			if (m_subsystemProjectiles == null || m_snackCharges <= 0) return;
			if (IsMountedOrMounting() || m_subsystemCreatureSpawn == null) return;
			// Si ella está mal, la merienda se la guarda
			if (m_componentHealth.Health < 0.3f) return;

			int value = SnackBlockValue > 0 ? SnackBlockValue : CommentBlockValue;
			if (value <= 0) return;

			double now = m_subsystemTime.GameTime;
			if (now < m_nextSnackThrowTime) return;
			m_nextSnackThrowTime = now + 1.0;

			Vector3 position = m_componentCreature.ComponentBody.Position;
			ComponentCreature bestAlly = null;
			float bestScore = 0.35f;
			foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
			{
				if (creature == m_componentCreature) continue;
				if (!IsAlly(creature)) continue;
				if (creature.ComponentHealth.Health <= 0f || creature.ComponentHealth.Health >= 0.35f) continue;
				float distSq = Vector3.DistanceSquared(position, creature.ComponentBody.Position);
				if (distSq < 64f || distSq > 576f) continue;

				// El jugador tiene prioridad
				float score = creature.ComponentHealth.Health -
					(creature.Entity.FindComponent<ComponentPlayer>() != null ? 0.2f : 0f);
				if (score < bestScore)
				{
					bestScore = score;
					bestAlly = creature;
				}
			}
			if (bestAlly == null) return;

			m_snackCharges--;
			if (m_snackCharges == MaxSnackCharges - 1)
				m_nextSnackChargeTime = now + SnackCooldown;
			m_nextSnackThrowTime = now + 10.0;

			Vector3 from = position + Vector3.UnitY * 1.4f;
			Vector3 velocity = AimVelocity(from, bestAlly, 18f, 0f);
			Projectile snack = m_subsystemProjectiles.FireProjectile(
				value, from, velocity, Vector3.Zero, m_componentCreature);
			if (snack == null)
			{
				m_snackCharges++;
				return;
			}

			snack.AttackPower = 0f;
			snack.ProjectileStoppedAction = ProjectileStoppedAction.Disappear;
			StartProjectileTrail(snack, EvolutionStage.EmergencySnack, 0.45f);
			StartBurstParticles(from, EvolutionStage.EmergencySnack, 0.7f);
			foreach (ComponentCreature creature in m_subsystemCreatureSpawn.Creatures)
			{
				if (creature == m_componentCreature || IsEnemy(creature))
					snack.BodiesToIgnore.Add(creature.ComponentBody);
			}

			snack.OnRemove = () =>
			{
				Vector3 splash = snack.Position;
				StartBurstParticles(splash, EvolutionStage.EmergencySnack, 1.2f);
				StartRingParticles(splash, EvolutionStage.EmergencySnack, 2.5f);
				if (m_componentHealth == null || m_componentHealth.Health <= 0f) return;
				ComponentPlayer healedPlayer = HealAlliesAround(splash, 5f, 0.15f);
				if (healedPlayer?.ComponentGui != null)
				{
					healedPlayer.ComponentGui.DisplaySmallMessage(
						string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "10" }), m_componentCreature.DisplayName),
						new Color(120, 255, 190), false, false);
				}
			};

			PlayMechanicAnimation(MechanicAnimation.Throw, 0.45f);
			AddAttention(5f);
		}

		// ===== PANDEMIA CONTAGIOSA =====
		private void InfectCreature(ComponentCreature creature)
		{
			if (creature == null || !IsEnemy(creature)) return;

			double now = m_subsystemTime.GameTime;
			if (m_infected.ContainsKey(creature))
			{
				m_infected[creature] = now + 6.0;
				StartBurstParticles(creature.ComponentBody.Position, EvolutionStage.ViralPresence, 0.6f);
				return;
			}
			if (m_infected.Count >= 12) return;

			m_infected[creature] = now + 6.0;
			StartBurstParticles(creature.ComponentBody.Position, EvolutionStage.ViralPresence, 0.9f);
			AddAttention(2f);
		}

		private void UpdateInfected()
		{
			if (m_infected.Count == 0) return;

			double now = m_subsystemTime.GameTime;
			if (now < m_nextInfectedTickTime) return;
			m_nextInfectedTickTime = now + 1.0;

			m_infectedKeys.Clear();
			foreach (KeyValuePair<ComponentCreature, double> pair in m_infected)
				m_infectedKeys.Add(pair.Key);

			float damage = m_killingMachineActive ? 0.018f : 0.01f;
			for (int i = 0; i < m_infectedKeys.Count; i++)
			{
				ComponentCreature creature = m_infectedKeys[i];
				if (creature == null || creature.ComponentHealth == null || creature.ComponentHealth.Health <= 0f)
				{
					m_infected.Remove(creature);
					if (creature != null)
						AddAttention(5f);
					continue;
				}
				if (now >= m_infected[creature])
				{
					m_infected.Remove(creature);
					continue;
				}

				creature.ComponentHealth.Injure(damage, m_componentCreature, false,
					string.Format(LanguageControl.Get(new string[] { "ComponentAimep3Evolution", "2" }), m_componentCreature.DisplayName));
				if (creature.ComponentHealth.Health <= 0f) continue;

				// Contagia a un enemigo cercano por segundo
				if (m_subsystemCreatureSpawn == null) continue;
				foreach (ComponentCreature other in m_subsystemCreatureSpawn.Creatures)
				{
					if (!IsEnemy(other) || m_infected.ContainsKey(other)) continue;
					if (Vector3.DistanceSquared(creature.ComponentBody.Position, other.ComponentBody.Position) > 16f) continue;
					InfectCreature(other);
					break;
				}
			}
		}

		// ===== ANIMACIONES DE MECÁNICAS =====
		// Animación manual por el hook OnAnimateModel del loader, igual que
		// Walter y Tumbas Moradas. Sin AimHand ni órdenes del modelo:
		// AnimateMechanics pone los huesos a mano solo durante la mecánica
		// y el resto del tiempo devuelve false para que anime lo normal.
		// Convenciones leídas del modelo: mano X positivo sube hacia adelante,
		// mano Y hacia afuera es positivo en la 1 y negativo en la 2,
		// cabeza Y positivo mira hacia arriba, pitch negativo inclina adelante.
		private void PlayMechanicAnimation(MechanicAnimation animation, float duration)
		{
			m_mechanicAnimation = animation;
			m_mechanicAnimationStartTime = m_subsystemTime != null ? m_subsystemTime.GameTime : 0.0;
			m_mechanicAnimationDuration = duration;
		}

		private void ClearMechanicAnimation()
		{
			m_mechanicAnimation = MechanicAnimation.None;
		}

		private bool ComputeMechanicPose(out Vector2 head, out Vector2 hand1, out Vector2 hand2,
			out Vector2 leg1, out Vector2 leg2, out float height, out float pitch)
		{
			head = Vector2.Zero;
			hand1 = Vector2.Zero;
			hand2 = Vector2.Zero;
			leg1 = Vector2.Zero;
			leg2 = Vector2.Zero;
			height = 0f;
			pitch = 0f;
			double now = m_subsystemTime.GameTime;
			bool active = false;

			if (m_isEvolving)
			{
				active = true;
				// Evolución: brazos al cielo, se eleva un poco y mira arriba
				float p = MathUtils.Saturate((float)((now - m_evolutionParticleStartTime) / EvolutionParticleDuration));
				float rise = MathUtils.Saturate(p * 2f);
				hand1 = new Vector2(2.7f * rise, 0.45f * rise);
				hand2 = new Vector2(2.7f * rise, -0.45f * rise);
				head = new Vector2(0f, 0.35f * rise);
				leg1 = new Vector2(0.25f * rise, -0.1f * rise);
				leg2 = new Vector2(0.25f * rise, 0.1f * rise);
				height = 0.18f * MathF.Sin(3.1415927f * p);
				pitch = 0.08f * rise;
			}
			else if (m_teleportState == TeleportState.Disappearing)
			{
				active = true;
				// Corte de cámara: se encoge y cruza los brazos
				float p = DisappearanceTime > 0f ? MathUtils.Saturate(1f - m_teleportStateTimer / DisappearanceTime) : 1f;
				hand1 = new Vector2(1.3f * p, -0.85f * p);
				hand2 = new Vector2(1.3f * p, 0.85f * p);
				head = new Vector2(0f, -0.35f * p);
				leg1 = new Vector2(0.5f * p, 0f);
				leg2 = new Vector2(0.5f * p, 0f);
				height = -0.28f * p;
				pitch = -0.18f * p;
			}
			else if (m_teleportState == TeleportState.Appearing)
			{
				active = true;
				// Aparece con los brazos abiertos y se acomoda
				float p = AppearanceTime > 0f ? MathUtils.Saturate(1f - m_teleportStateTimer / AppearanceTime) : 1f;
				float q = 1f - p;
				hand1 = new Vector2(2f * q, 0.8f * q);
				hand2 = new Vector2(2f * q, -0.8f * q);
				head = new Vector2(0f, 0.25f * q);
				height = 0.12f * q;
			}
			else if (m_isHealing)
			{
				active = true;
				// Directo de sanación: ambas manos arriba meciéndose,
				// con audiencia el gesto es más amplio
				float sway = MathF.Sin((float)now * 4f) * 0.12f;
				float amp = m_healWithAudience ? 1.2f : 1f;
				hand1 = new Vector2((1.7f + sway) * amp, 0.35f * amp);
				hand2 = new Vector2((2f + sway) * amp, -0.35f * amp);
				head = new Vector2(0f, -0.25f);
				height = -0.04f + MathF.Sin((float)now * 4f) * 0.02f;
				pitch = -0.08f;
			}
			else if (m_mechanicAnimation != MechanicAnimation.None)
			{
				active = true;
				float p = m_mechanicAnimationDuration > 0f
					? MathUtils.Saturate((float)((now - m_mechanicAnimationStartTime) / m_mechanicAnimationDuration))
					: 1f;
				float pulse = MathF.Sin(3.1415927f * p);

				switch (m_mechanicAnimation)
				{
					case MechanicAnimation.EvolutionFinish:
						// Baja los brazos de golpe al terminar de evolucionar
						float drop = MathUtils.Lerp(2.4f, -0.4f, p);
						hand1 = new Vector2(drop, 0.9f * pulse);
						hand2 = new Vector2(drop, -0.9f * pulse);
						head = new Vector2(0f, 0.3f * pulse);
						leg1 = new Vector2(0f, 0.25f * pulse);
						leg2 = new Vector2(0f, -0.25f * pulse);
						height = 0.1f * pulse;
						break;
					case MechanicAnimation.ScandalWave:
						// Grita la onda con los brazos abiertos, echada atrás
						hand1 = new Vector2(2.3f * pulse, 1f * pulse);
						hand2 = new Vector2(2.3f * pulse, -1f * pulse);
						head = new Vector2(0f, 0.35f * pulse);
						leg1 = new Vector2(0f, 0.3f * pulse);
						leg2 = new Vector2(0f, -0.3f * pulse);
						height = 0.09f * pulse;
						pitch = 0.12f * pulse;
						break;
					case MechanicAnimation.Snack:
						// Mano a la boca, cabecea comiendo
						hand2 = new Vector2(2.1f * pulse, -0.25f * pulse);
						hand1 = new Vector2(0.7f * pulse, 0.2f * pulse);
						head = new Vector2(0f, -0.35f * pulse);
						height = 0.05f * MathF.Abs(MathF.Sin(6.2831855f * p));
						break;
					case MechanicAnimation.ViralShield:
						// Se presenta: brazos arriba y abiertos
						hand1 = new Vector2(2.5f * pulse, 0.7f * pulse);
						hand2 = new Vector2(2.5f * pulse, -0.7f * pulse);
						head = new Vector2(0f, 0.3f * pulse);
						height = 0.12f * pulse;
						break;
					case MechanicAnimation.KillingMachine:
						// Sube los brazos y los baja de un tajo
						float slash = p < 0.4f
							? MathUtils.Lerp(0f, 2.8f, p / 0.4f)
							: MathUtils.Lerp(2.8f, -0.6f, (p - 0.4f) / 0.6f);
						hand1 = new Vector2(slash, 0.5f * pulse);
						hand2 = new Vector2(slash, -0.5f * pulse);
						head = new Vector2(0f, -0.2f * pulse);
						leg1 = new Vector2(0.3f * pulse, 0.25f * pulse);
						leg2 = new Vector2(-0.3f * pulse, -0.25f * pulse);
						pitch = -0.2f * pulse;
						break;
					case MechanicAnimation.Exhausted:
						// Se le cae todo al terminar la máquina de matar
						hand1 = new Vector2(-0.7f * pulse, 0.15f * pulse);
						hand2 = new Vector2(-0.7f * pulse, -0.15f * pulse);
						head = new Vector2(0f, -0.45f * pulse);
						height = -0.12f * pulse;
						pitch = -0.15f * pulse;
						break;
					case MechanicAnimation.Point:
						// Señala al funado con la mano 2
						hand2 = new Vector2(1.7f * pulse, -0.1f * pulse);
						hand1 = new Vector2(-0.3f * pulse, 0.2f * pulse);
						pitch = -0.06f * pulse;
						break;
					case MechanicAnimation.ChargedHit:
						// Embiste: cuerpo adelante, una pierna de apoyo
						hand1 = new Vector2(-1f * pulse, 0.3f * pulse);
						hand2 = new Vector2(0.8f * pulse, -0.3f * pulse);
						leg1 = new Vector2(0.5f * pulse, 0f);
						leg2 = new Vector2(-0.4f * pulse, 0f);
						height = -0.06f * pulse;
						pitch = -0.22f * pulse;
						break;
					case MechanicAnimation.ComboWave:
						// Empuja la onda del tercer golpe con ambas manos
						hand1 = new Vector2(1.5f * pulse, -0.2f * pulse);
						hand2 = new Vector2(1.5f * pulse, 0.2f * pulse);
						height = -0.04f * pulse;
						pitch = -0.15f * pulse;
						break;
					case MechanicAnimation.HealPulse:
						// Reparte merienda al quinto golpe
						hand1 = new Vector2(1.9f * pulse, 0.4f * pulse);
						hand2 = new Vector2(1.9f * pulse, -0.4f * pulse);
						head = new Vector2(0f, 0.2f * pulse);
						height = 0.06f * pulse;
						break;
					case MechanicAnimation.HealRelease:
						// Suelta la curación empujando hacia adelante
						hand1 = new Vector2(1.2f * pulse, 0.25f * pulse);
						hand2 = new Vector2(1.2f * pulse, -0.25f * pulse);
						head = new Vector2(0f, -0.15f * pulse);
						pitch = -0.12f * pulse;
						break;
					case MechanicAnimation.Throw:
						// Echa la mano 2 atrás y la suelta hacia adelante, como el picado
						hand2 = new Vector2(MathUtils.Lerp(-0.8f, 1.4f, p), -0.3f * pulse);
						hand1 = new Vector2(-0.5f * pulse, 0.4f * pulse);
						pitch = -0.15f * pulse;
						break;
					case MechanicAnimation.TeleportArrive:
						hand1 = new Vector2(1.4f * pulse, 0.6f * pulse);
						hand2 = new Vector2(1.4f * pulse, -0.6f * pulse);
						height = 0.05f * pulse;
						break;
				}

				if (p >= 1f)
					m_mechanicAnimation = MechanicAnimation.None;
			}
			else if (m_killingMachineActive)
			{
				active = true;
				// Postura de máquina de matar: inclinada, manos listas
				hand1 = new Vector2(0.4f, 0.2f);
				hand2 = new Vector2(0.4f, -0.2f);
				head = new Vector2(0f, -0.15f);
				height = -0.03f;
				pitch = -0.12f;
			}
			else if (IsExhausted)
			{
				active = true;
				// Agotada después de la máquina de matar
				hand1 = new Vector2(-0.3f, 0.1f);
				hand2 = new Vector2(-0.3f, -0.1f);
				head = new Vector2(0f, -0.3f);
				height = -0.06f;
				pitch = -0.1f;
			}

			return active;
		}
		// Lo llama el loader desde OnAnimateModel. True solo mientras hay
		// mecánica animándose: ahí pone los huesos a mano replicando las
		// básicas (caminar, golpe alternado, cabeza, agacharse) y sumando
		// la pose de la mecánica. False deja la animación normal intacta.
		public bool AnimateMechanics()
		{
			if (m_humanModel == null || m_componentCreature == null || m_subsystemTime == null)
				return false;
			if (m_componentHealth == null || m_componentHealth.Health <= 0f)
				return false;
			if (m_humanModel.m_bodyBone == null || m_humanModel.m_headBone == null ||
				m_humanModel.m_hand1Bone == null || m_humanModel.m_hand2Bone == null ||
				m_humanModel.m_leg1Bone == null || m_humanModel.m_leg2Bone == null)
				return false;
			// Acostada o montada anima lo normal, no se toca
			if (m_humanModel.m_lieDownFactorModel != 0f)
				return false;
			if (m_componentRider != null && m_componentRider.Mount != null)
				return false;

			Vector2 headOffset, hand1Offset, hand2Offset, leg1Offset, leg2Offset;
			float heightOffset, pitchOffset;
			if (!ComputeMechanicPose(out headOffset, out hand1Offset, out hand2Offset,
					out leg1Offset, out leg2Offset, out heightOffset, out pitchOffset))
				return false;

			ComponentBody body = m_componentCreature.ComponentBody;
			ComponentLocomotion locomotion = m_componentCreature.ComponentLocomotion;
			Vector3 position = body.Position;
			Vector3 yawPitchRoll = body.Rotation.ToYawPitchRoll();
			position.Y += m_humanModel.Bob + heightOffset;
			yawPitchRoll.X += m_humanModel.m_headingOffset;

			// Cabeza: ruido idle + mirada, igual que la básica
			float noiseTime = (float)MathUtils.Remainder(0.75 * m_subsystemTime.GameTime + (double)(GetHashCode() & 65535), 10000.0);
			float headX = Math.Clamp(MathUtils.Lerp(-0.3f, 0.3f, SimplexNoise.Noise(1.02f * noiseTime - 100f)) + locomotion.LookAngles.X + locomotion.LastTurnOrder.X + m_humanModel.m_headingOffset, -MathUtils.DegToRad(80f), MathUtils.DegToRad(80f));
			float headY = Math.Clamp(MathUtils.Lerp(-0.3f, 0.3f, SimplexNoise.Noise(0.96f * noiseTime - 200f)) + locomotion.LookAngles.Y, -MathUtils.DegToRad(45f), MathUtils.DegToRad(45f));

			// Caminar: manos y piernas opuestas con la fase de movimiento
			float walk = MathF.Sin(6.2831855f * m_humanModel.MovementAnimationPhase);
			float hand1X = 0f, hand1Y = 0f, hand2X = 0f, hand2Y = 0f;
			float leg1X = 0f, leg1Y = 0f, leg2X = 0f, leg2Y = 0f;
			if (locomotion.IsCreativeFlyEnabled)
			{
				float fly = locomotion.LastWalkOrder != null
					? MathUtils.Min(0.03f * body.Velocity.XZ.LengthSquared(), 0.5f) : 0f;
				leg1X = -0.1f - fly;
				leg2X = leg1X;
				leg1Y = MathUtils.Lerp(0f, 0.25f, SimplexNoise.Noise(1.07f * noiseTime + 400f));
				leg2Y = -MathUtils.Lerp(0f, 0.25f, SimplexNoise.Noise(0.93f * noiseTime + 500f));
			}
			else if (m_humanModel.MovementAnimationPhase != 0f)
			{
				hand1X = -0.5f * walk;
				hand2X = 0.5f * walk;
				leg1X = m_humanModel.m_walkLegsAngle * walk;
				leg2X = -leg1X;
			}

			// Picado con la mano 2 si trae algo en la mano
			if (m_componentMiner != null)
			{
				float poke = MathF.Sin(MathF.Sqrt(m_componentMiner.PokingPhase) * 3.1415927f);
				hand2X += m_componentMiner.ActiveBlockValue == 0 ? poke : 0.3f + poke;
			}

			// Golpe alternado, igual que la básica
			float punch = m_humanModel.m_punchPhase != 0f
				? -MathUtils.DegToRad(90f) * MathF.Sin(6.2831855f * MathUtils.Sigmoid(m_humanModel.m_punchPhase, 4f))
				: 0f;
			if ((m_humanModel.m_punchCounter & 1) == 0)
				hand1X += punch;
			else
				hand2X += punch;

			// Ruido idle de manos
			hand1X += MathUtils.Lerp(-0.1f, 0.1f, SimplexNoise.Noise(noiseTime));
			hand1Y += MathUtils.Lerp(0f, 0.15f, SimplexNoise.Noise(1.1f * noiseTime + 100f));
			hand2X += MathUtils.Lerp(-0.1f, 0.1f, SimplexNoise.Noise(0.9f * noiseTime + 200f));
			hand2Y += -MathUtils.Lerp(0f, 0.15f, SimplexNoise.Noise(1.05f * noiseTime + 300f));

			// Suavizado igual que la básica, con la pose de la mecánica sumada
			float s = MathUtils.Min(12f * m_subsystemTime.GameTimeDelta, 1f);
			m_humanModel.m_headAngles += s * (new Vector2(headX, headY) + headOffset - m_humanModel.m_headAngles);
			m_humanModel.m_handAngles1 += s * (new Vector2(hand1X, hand1Y) + hand1Offset - m_humanModel.m_handAngles1);
			m_humanModel.m_handAngles2 += s * (new Vector2(hand2X, hand2Y) + hand2Offset - m_humanModel.m_handAngles2);
			m_humanModel.m_legAngles1 += s * (new Vector2(leg1X, leg1Y) + leg1Offset - m_humanModel.m_legAngles1);
			m_humanModel.m_legAngles2 += s * (new Vector2(leg2X, leg2Y) + leg2Offset - m_humanModel.m_legAngles2);

			// Agacharse, igual que la básica
			if (body.CrouchFactor == 1f)
			{
				m_humanModel.m_legAngles1 *= 0.5f;
				m_humanModel.m_legAngles2 *= 0.5f;
			}
			float crouch = MathUtils.Sigmoid(body.CrouchFactor, 4f);
			Vector3 bodyPosition = new Vector3(position.X, position.Y - MathUtils.Lerp(0f, 0.7f, crouch), position.Z);
			Vector3 boneScale = m_humanModel.m_bodyBone.Transform.Scale;
			Vector3 legPosition = new Vector3(0f, MathUtils.Lerp(0f, 0.16891f / boneScale.Y, crouch), MathUtils.Lerp(0f, 0.67564f / boneScale.Z, crouch));
			Vector3 legScale = new Vector3(1f, 1f, MathUtils.Lerp(1f, 0.5f, crouch));

			m_humanModel.SetBoneTransform(m_humanModel.m_bodyBone.Index, new Matrix?(Matrix.CreateRotationX(pitchOffset) * Matrix.CreateRotationY(yawPitchRoll.X) * Matrix.CreateTranslation(bodyPosition)));
			m_humanModel.SetBoneTransform(m_humanModel.m_headBone.Index, new Matrix?(Matrix.CreateRotationX(m_humanModel.m_headAngles.Y) * Matrix.CreateRotationZ(-m_humanModel.m_headAngles.X)));
			m_humanModel.SetBoneTransform(m_humanModel.m_hand1Bone.Index, new Matrix?(Matrix.CreateRotationY(m_humanModel.m_handAngles1.Y) * Matrix.CreateRotationX(m_humanModel.m_handAngles1.X)));
			m_humanModel.SetBoneTransform(m_humanModel.m_hand2Bone.Index, new Matrix?(Matrix.CreateRotationY(m_humanModel.m_handAngles2.Y) * Matrix.CreateRotationX(m_humanModel.m_handAngles2.X)));
			m_humanModel.SetBoneTransform(m_humanModel.m_leg1Bone.Index, new Matrix?(Matrix.CreateRotationY(m_humanModel.m_legAngles1.Y) * Matrix.CreateRotationX(m_humanModel.m_legAngles1.X) * Matrix.CreateTranslation(legPosition) * Matrix.CreateScale(legScale)));
			m_humanModel.SetBoneTransform(m_humanModel.m_leg2Bone.Index, new Matrix?(Matrix.CreateRotationY(m_humanModel.m_legAngles2.Y) * Matrix.CreateRotationX(m_humanModel.m_legAngles2.X) * Matrix.CreateTranslation(legPosition) * Matrix.CreateScale(legScale)));
			return true;
		}   // ===== UPDATE =====
		public void Update(float dt)
		{
			UpdateProjectileTrails();

			// Primer frame: todos los Load ya corrieron, aquí sí se captura la base real
			if (!m_statsInitialized)
			{
				m_statsInitialized = true;
				if (!m_hasSavedBaseValues || m_baseAttackPower <= 0f)
				{
					m_baseAttackPower = m_componentMiner.AttackPower;
					m_hasSavedBaseValues = m_baseAttackPower > 0f;
				}
				m_lastAttentionState = CurrentAttentionState;
				RecalculateStats();
			}

			if (m_componentHealth.Health <= 0f)
			{
				if (m_particleSystem != null)
				{
					m_particleSystem.Stopped = true;
					m_particleSystem = null;
				}
				if (m_auraParticleSystem != null)
				{
					m_auraParticleSystem.Stopped = true;
					m_auraParticleSystem = null;
				}
				m_isEvolving = false;
				m_pendingEvolution = false;
				m_queuedEvolutions = 0;
				m_killingMachineActive = false;
				m_funado = null;
				m_infected.Clear();
				ClearMechanicAnimation();
				CancelHealingChannel();
				if (IsTeleporting)
				{
					if (m_teleportState == TeleportState.Disappearing)
						m_componentCreature.ComponentBody.Position = m_teleportOriginalPosition;
					RestoreTeleportState();
					m_teleportState = TeleportState.Inactive;
					m_teleportDestination = null;
				}
				return;
			}

			bool shieldActive = IsShieldActive;
			if (m_wasShieldActive && !shieldActive)
				RecalculateStats();
			m_wasShieldActive = shieldActive;

			if (m_killingMachineActive && m_subsystemTime.GameTime >= m_killingMachineEndTime)
				EndKillingMachine();

			UpdateTeleport(dt);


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

			// La controversia se enfría si nadie la toca, menos en el nivel final
			if (m_scandalStacks > 0 && m_subsystemTime.GameTime - m_lastInjuryTime > 10.0)
			{
				int cooledStacks = HasStage(EvolutionStage.ViralPresence) ? Math.Min(m_scandalStacks, 2) : 0;
				if (cooledStacks != m_scandalStacks)
				{
					m_scandalStacks = cooledStacks;
					RecalculateStats();
				}
			}

			// Mecánicas pasivas: nunca evolucionando ni desaparecida
			if (!m_isEvolving && !IsTeleporting)
			{
				UpdateAttention();
				UpdateHitTracking();

				if (m_isHealing)
				{
					UpdateHealingChannel();
				}
				else
				{
					if (m_scandalPending)
						DoScandalWave();

					UpdateCommunityWatch();
					UpdateCommunityAura();
					UpdateFunado();
					UpdateEmergencySnack();
					UpdateViralPresence();
					UpdatePandemic();
					UpdateInfected();
					UpdateCommentThrow();
					UpdateSnackThrow();
					UpdateHealing();
					UpdateTeleportTriggers();
				}
			}

			UpdateAttentionAuraParticles();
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
			m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemProjectiles = Project.FindSubsystem<SubsystemProjectiles>();
			m_subsystemNoise = Project.FindSubsystem<SubsystemNoise>();

			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_componentHealth = Entity.FindComponent<ComponentHealth>(true);
			m_componentMiner = Entity.FindComponent<ComponentMiner>(true);
			m_componentHerd = Entity.FindComponent<ComponentNewHerdBehavior>();
			m_componentChase = Entity.FindComponent<ComponentNewChaseBehavior>();
			m_componentPathfinding = Entity.FindComponent<ComponentPathfinding>();
			m_componentCreatureModel = Entity.FindComponent<ComponentCreatureModel>();
			m_componentRider = Entity.FindComponent<ComponentRider>();
			m_componentMount = Entity.FindComponent<ComponentMount>();
			m_componentNewMount = Entity.FindComponent<ComponentNewMount>();

			EvolutionLevel = valuesDictionary.GetValue<int>("EvolutionLevel", 0);
			MaxEvolutionLevel = valuesDictionary.GetValue<int>("MaxEvolutionLevel", 4);
			EvolutionMultiplier = valuesDictionary.GetValue<float>("EvolutionMultiplier", 1.4f);
			Attention = Math.Max(0f, Math.Min(100f, valuesDictionary.GetValue<float>("Attention", 0f)));

			CommunityRange = valuesDictionary.GetValue<float>("CommunityRange", 24f);
			ScandalRadius = valuesDictionary.GetValue<float>("ScandalRadius", 6f);
			ScandalCooldown = valuesDictionary.GetValue<float>("ScandalCooldown", 20f);
			ScandalPushForce = valuesDictionary.GetValue<float>("ScandalPushForce", 50f);
			SnackHeal = valuesDictionary.GetValue<float>("SnackHeal", 0.35f);
			SnackCooldown = valuesDictionary.GetValue<float>("SnackCooldown", 90f);
			ViralRange = valuesDictionary.GetValue<float>("ViralRange", 32f);
			ViralCooldown = valuesDictionary.GetValue<float>("ViralCooldown", 18f);
			ViralShieldDuration = valuesDictionary.GetValue<float>("ViralShieldDuration", 6f);
			TeleportationDistance = valuesDictionary.GetValue<float>("TeleportationDistance", 15f);
			TeleportationCooldown = valuesDictionary.GetValue<float>("TeleportationCooldown", 15f);
			DisappearanceTime = valuesDictionary.GetValue<float>("DisappearanceTime", 0.75f);
			AppearanceTime = valuesDictionary.GetValue<float>("AppearanceTime", 0.75f);
			HealRadius = valuesDictionary.GetValue<float>("HealRadius", 16f);
			HealCooldown = valuesDictionary.GetValue<float>("HealCooldown", 20f);
			CommentBlockValue = valuesDictionary.GetValue<int>("CommentBlockValue", 0);
			SnackBlockValue = valuesDictionary.GetValue<int>("SnackBlockValue", 0);
			CommentCooldown = valuesDictionary.GetValue<float>("CommentCooldown", 3.5f);
			CommentRange = valuesDictionary.GetValue<float>("CommentRange", 22f);
			CommentSpeed = valuesDictionary.GetValue<float>("CommentSpeed", 24f);
			ClipExplosionPressure = valuesDictionary.GetValue<float>("ClipExplosionPressure", 36f);
			ClipExplosionRadius = valuesDictionary.GetValue<float>("ClipExplosionRadius", 3.5f);
			ClipExplosionDamage = valuesDictionary.GetValue<float>("ClipExplosionDamage", 0.12f);
			ClipExplosionPushForce = valuesDictionary.GetValue<float>("ClipExplosionPushForce", 42f);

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
			m_nextAttentionTickTime = now + 1.0;
			m_nextCommunityCheckTime = now;
			m_nextCommunityAuraTime = now + 2.0;
			m_lastScandalTime = now - ScandalCooldown;
			m_snackCharges = MaxSnackCharges;
			m_nextSnackChargeTime = now + SnackCooldown;
			m_lastViralTime = now - ViralCooldown + 5.0;
			m_nextPandemicTickTime = now + 1.0;
			m_nextPandemicRingTime = now;
			m_lastHitTime = now;
			m_nextCommentTime = now + 2.0;
			m_nextSnackThrowTime = now + 5.0;
			m_nextInfectedTickTime = now + 1.0;
			m_lastShieldReflectTime = now - 999.0;
			m_lastStreamEndTime = now - 999.0;
			m_shieldEndTime = 0.0;

			m_componentHealth.Injured += OnInjured;
		}

		// ===== SAVE =====
		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			valuesDictionary.SetValue("EvolutionLevel", EvolutionLevel);
			valuesDictionary.SetValue("Attention", Attention);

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
			if (m_hitTarget != null)
			{
				m_hitTarget.ComponentHealth.Injured -= OnTargetInjured;
				m_hitTarget = null;
			}
			if (m_particleSystem != null)
			{
				m_particleSystem.Stopped = true;
				m_particleSystem = null;
			}
			if (m_auraParticleSystem != null)
			{
				m_auraParticleSystem.Stopped = true;
				m_auraParticleSystem = null;
			}
			StopProjectileTrails();
			ClearMechanicAnimation();
			CancelHealingChannel();
			if (IsTeleporting)
			{
				RestoreTeleportState();
				m_teleportState = TeleportState.Inactive;
			}
			base.Dispose();
		}
	}
}
