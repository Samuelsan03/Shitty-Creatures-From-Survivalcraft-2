using System;
using System.Collections.Generic;
using System.Linq;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentSpecialInfectedAbilityBehavior : ComponentBehavior, IUpdateable
	{
		// ==================== Boomer: tipos y criaturas ====================
		public enum BoomerExplosionType
		{
			Normal,
			Fire,
			Poison,
			Frozen
		}

		public static class BoomerExplosionCreatures
		{
			public static readonly string[] NormalExplosion = { "Boomer1", "BoomerTamed1", "GhostBoomer1", "GhostBoomerTamed1" };
			public static readonly string[] FireExplosion = { "Boomer2", "BoomerTamed2", "GhostBoomer2", "GhostBoomerTamed2" };
			public static readonly string[] PoisonExplosion = { "Boomer3", "GhostBoomer3", "GhostBoomerTamed3" };
			public static readonly string[] FrozenExplosion = { "BoomerFrozen", "BoomerFrozenTamed", "FrozenGhostBoomer", "FrozenGhostBoomerTamed" };

			public static BoomerExplosionType GetExplosionType(string creatureName)
			{
				if (NormalExplosion.Contains(creatureName)) return BoomerExplosionType.Normal;
				if (FireExplosion.Contains(creatureName)) return BoomerExplosionType.Fire;
				if (PoisonExplosion.Contains(creatureName)) return BoomerExplosionType.Poison;
				if (FrozenExplosion.Contains(creatureName)) return BoomerExplosionType.Frozen;
				return BoomerExplosionType.Normal;
			}
		}

		public SpecialInfectedType AbilityType { get; set; }

		// ==================== Tank ====================
		public string m_itemsToLaunch = "";
		public List<int> m_launchItemIndices = new List<int>();
		public int m_currentItemIndex = 0;
		public double m_nextUpdateTime;
		public double m_ChargeTime;
		public float m_distance = 5f;
		public Vector2 m_minimumLaunchDistance = new Vector2(5f, 100f); // X = min, Y = max
		public float m_launchAnimationTimer = 0f;
		public bool m_isLaunching = false;

		// ==================== Tank: cerebro de combate estilo Left 4 Dead ====================
		// El chase behavior (Zombie/New/normal) sigue siendo el dueño del objetivo y del
		// movimiento: este componente solo añade, ENCIMA de esa persecución, un repertorio de
		// habilidades con fases telegrafiadas, recargas e ira. Ninguna mecánica rompe el
		// lanzamiento de objetos original (ItemsToLaunch) ni sus animaciones.
		private enum TankPhase
		{
			None,           // Sin objetivo
			Combat,         // Persecución normal + toma de decisiones periódica
			RockWindup,     // Armando el lanzamiento de roca (telegrafiado y esquivable, como en L4D)
			RockRelease,    // Liberación del proyectil
			RockRecover,    // Recuperación tras lanzar
			SlamWindup,     // Preparación del golpe al suelo (respuesta al ser rodeado)
			SlamImpact,     // Impacto del golpe al suelo
			SlamRecover,    // Recuperación del golpe al suelo
			ChargeWindup,   // Preparación de la embestida
			ChargeDash,     // Sprint de embestida hacia el objetivo
			ChargeAir,      // Salto de derribo de la embestida
			ChargeRecover   // Recuperación tras la embestida (ventana de vulnerabilidad)
		}

		// --- Lanzamiento de rocas (mecánica original mejorada: telegrafiado + predicción) ---
		public float MinRockThrowRange = 6f;
		public float MaxRockThrowRange = 100f;
		public float RockWindupDuration = 0.8f;
		public float RockRecoverDuration = 0.5f;
		public float RockCooldownMin = 4.5f;
		public float RockCooldownMax = 7f;
		public bool RipRocksFromTerrain = true;    // Arranca rocas del propio terreno si no hay ItemsToLaunch

		// --- Golpe al suelo (contra grupos que lo rodean) ---
		public float SlamRadius = 4f;
		public float SlamDamage = 0.16f;           // La vida del ComponentHealth es normalizada (0..1)
		public float SlamForce = 34f;
		public float SlamCooldown = 14f;
		public float SlamMinTargets = 2f;
		public bool SlamBreaksBlocks = true;       // Solo rompe bloques frágiles (cristal, plantas...)
		public float SlamWindupDuration = 0.6f;
		public float SlamRecoverDuration = 0.6f;

		// --- Embestida con salto y puño demoledor ---
		public float ChargeCooldown = 12f;
		public float ChargeMinRange = 7f;
		public float ChargeMaxRange = 20f;
		public float ChargeWindupDuration = 0.4f;
		public float ChargeDashForce = 140f;
		public float ChargeDashDuration = 1.2f;
		public float ChargeLeapRange = 3.8f;
		public float ChargeLeapForce = 12f;
		public float ChargeRecoverDuration = 0.9f;
		public float MegaPunchForce = 42f;

		// --- Puños mejorados (el puño del Tank manda a la víctima por los aires, como en L4D) ---
		public bool EnhancedPunches = true;
		public float PunchKnockbackForce = 24f;

		// --- Derribo de barricadas (el Tank NO rodea: atraviesa muros y puertas) ---
		public bool BreaksBarricades = true;
		public float BarricadePunchInterval = 0.55f;

		// --- Ira (frustración acumulada cuando no puede alcanzar al objetivo) ---
		public float RageDuration = 10f;

		// --- Estado interno del Tank ---
		private TankPhase m_tankPhase = TankPhase.None;
		private float m_tankPhaseTimer;
		private float m_decisionTimer;
		private float m_rockCooldown;
		private float m_slamCooldown;
		private float m_chargeCooldown;
		private float m_retargetCooldown;
		private float m_roarCooldown;
		private float m_frustration;                // 0..100
		private float m_frustrationProbeTimer;
		private Vector3 m_frustrationLastPosition;
		private float m_rageTimer;
		private float m_rageSprintTimer;
		private float m_barricadeTimer;
		private int m_rockBlockIndex;               // 0 = sin resolver aún
		private bool m_chargeSpeedBoosted;
		private float m_chargeSavedMaxSpeed;

		// ==================== Charger ====================
		public float Probability = 1f;
		public float Force = 10f;
		private double m_lastHitTime;
		private bool m_hasHit;
		private float m_originalMaxSpeed;
		private ComponentBody m_currentVictimBody;

		// ==================== Boomer ====================
		private BoomerExplosionType m_boomerExplosionType;

		public float ActivationRange = 3f;
		public bool UseStandardExplosion = true;
		public bool UseCustomShockwave = false;
		public float ExplosionPressure = 80f;
		public bool IsIncendiary = false;
		public float ExplosionRadius = 10f;
		public float BlockDamageRadius = 8f;
		public float EntityDamageRadius = 10f;
		public float ShockwaveDamage = 100f;
		public float ShockwaveForce = 50f;
		public bool DestroyBlocks = true;
		public bool PreventExplosion = false;

		public float FireSpreadChance = 0.4f;
		public float FireDuration = 10f;

		public float PoisonRadius = 15f;
		public float PoisonIntensity = 300f;
		public float CloudDuration = 20.0f;
		public float CloudRadius = 12f;

		public float FreezePressure = 50f;
		public float FluDuration = 300f;
		public bool NoExplosionSound = false;

		public bool m_boomerExploded = false;
		public float m_boomerLastHealth = 0f;

		// ==================== Componentes ====================
		public ComponentCreature m_componentCreature;
		public ComponentHealth m_componentHealth;
		public ComponentBody m_componentBody;
		public ComponentMiner m_miner;
		public ComponentLocomotion m_componentLocomotion;
		public ComponentZombieChaseBehavior m_componentZombieChaseBehavior;
		public ComponentChaseBehavior m_componentChaseBehavior;
		public ComponentNewChaseBehavior m_componentNewChaseBehavior;
		public ComponentPathfinding m_componentPathfinding;
		public ComponentOnFire m_componentOnFire;

		// ==================== Subsistemas ====================
		public SubsystemProjectiles m_subsystemProjectiles;
		public SubsystemTime m_subsystemTime;
		public SubsystemBodies m_subsystemBodies;

		public SubsystemAttractNoise m_subsystemAttractNoise;
		public SubsystemExplosions m_subsystemExplosions;
		public SubsystemTerrain m_subsystemTerrain;
		public SubsystemFireBlockBehavior m_subsystemFire;
		public SubsystemFreezeExplosions m_subsystemFreezeExplosions;
		public SubsystemPoisonExplosions m_subsystemPoisonExplosions;
		public SubsystemNoise m_subsystemNoise;
		public SubsystemSoundMaterials m_subsystemSoundMaterials;

		public Random m_random = new Random();
		public StateMachine m_stateMachine = new StateMachine();

		public override float ImportanceLevel => 0f;
		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			base.Load(valuesDictionary, idToEntityMap);

			m_subsystemTime = base.Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemProjectiles = base.Project.FindSubsystem<SubsystemProjectiles>(true);
			m_subsystemBodies = base.Project.FindSubsystem<SubsystemBodies>(true);

			m_componentCreature = base.Entity.FindComponent<ComponentCreature>(true);
			m_componentHealth = base.Entity.FindComponent<ComponentHealth>(false);
			m_componentBody = base.Entity.FindComponent<ComponentBody>(false);
			m_componentZombieChaseBehavior = base.Entity.FindComponent<ComponentZombieChaseBehavior>(false);
			m_componentChaseBehavior = base.Entity.FindComponent<ComponentChaseBehavior>(false);
			m_componentNewChaseBehavior = base.Entity.FindComponent<ComponentNewChaseBehavior>(false);
			m_miner = base.Entity.FindComponent<ComponentMiner>(false);

			if (m_componentCreature != null)
				m_componentLocomotion = m_componentCreature.ComponentLocomotion;

			this.AbilityType = valuesDictionary.GetValue<SpecialInfectedType>("AbilityType");

			m_itemsToLaunch = valuesDictionary.GetValue<string>("ItemsToLaunch", "");
			Probability = valuesDictionary.GetValue<float>("Probability", 1f);
			Force = valuesDictionary.GetValue<float>("Force", 10f);

			ParseTankItems();

			// --- Inicialización específica del Boomer ---
			if (AbilityType == SpecialInfectedType.Boomer)
			{
				m_subsystemExplosions = base.Project.FindSubsystem<SubsystemExplosions>(true);
				m_subsystemAttractNoise = base.Project.FindSubsystem<SubsystemAttractNoise>(false);
				m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
				m_subsystemFire = base.Project.FindSubsystem<SubsystemFireBlockBehavior>(true);
				m_subsystemFreezeExplosions = base.Project.FindSubsystem<SubsystemFreezeExplosions>(true);
				m_subsystemPoisonExplosions = base.Project.FindSubsystem<SubsystemPoisonExplosions>(false);

				string entityName = Entity.ValuesDictionary.DatabaseObject.Name;
				m_boomerExplosionType = BoomerExplosionCreatures.GetExplosionType(entityName);

				ClampBoomerValues();

				if (m_componentHealth != null)
					m_boomerLastHealth = m_componentHealth.Health;
			}

			// --- Inicialización específica del Tank: cerebro de combate estilo L4D ---
			if (AbilityType == SpecialInfectedType.Tank)
			{
				m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
				m_subsystemNoise = base.Project.FindSubsystem<SubsystemNoise>(true);
				m_subsystemSoundMaterials = base.Project.FindSubsystem<SubsystemSoundMaterials>(false);
				m_componentPathfinding = base.Entity.FindComponent<ComponentPathfinding>(false);
				m_componentOnFire = base.Entity.FindComponent<ComponentOnFire>(false);

				// Lanzamiento de rocas (mantiene compatibilidad total con ItemsToLaunch original)
				MinRockThrowRange = valuesDictionary.GetValue<float>("MinRockThrowRange", MinRockThrowRange);
				MaxRockThrowRange = valuesDictionary.GetValue<float>("MaxRockThrowRange", MaxRockThrowRange);
				RockWindupDuration = valuesDictionary.GetValue<float>("RockWindupDuration", RockWindupDuration);
				RockRecoverDuration = valuesDictionary.GetValue<float>("RockRecoverDuration", RockRecoverDuration);
				RockCooldownMin = valuesDictionary.GetValue<float>("RockCooldownMin", RockCooldownMin);
				RockCooldownMax = valuesDictionary.GetValue<float>("RockCooldownMax", RockCooldownMax);
				RipRocksFromTerrain = valuesDictionary.GetValue<bool>("RipRocksFromTerrain", RipRocksFromTerrain);

				// Golpe al suelo
				SlamRadius = valuesDictionary.GetValue<float>("SlamRadius", SlamRadius);
				SlamDamage = valuesDictionary.GetValue<float>("SlamDamage", SlamDamage);
				SlamForce = valuesDictionary.GetValue<float>("SlamForce", SlamForce);
				SlamCooldown = valuesDictionary.GetValue<float>("SlamCooldown", SlamCooldown);
				SlamMinTargets = valuesDictionary.GetValue<float>("SlamMinTargets", SlamMinTargets);
				SlamBreaksBlocks = valuesDictionary.GetValue<bool>("SlamBreaksBlocks", SlamBreaksBlocks);
				SlamWindupDuration = valuesDictionary.GetValue<float>("SlamWindupDuration", SlamWindupDuration);
				SlamRecoverDuration = valuesDictionary.GetValue<float>("SlamRecoverDuration", SlamRecoverDuration);

				// Embestida
				ChargeCooldown = valuesDictionary.GetValue<float>("ChargeCooldown", ChargeCooldown);
				ChargeMinRange = valuesDictionary.GetValue<float>("ChargeMinRange", ChargeMinRange);
				ChargeMaxRange = valuesDictionary.GetValue<float>("ChargeMaxRange", ChargeMaxRange);
				ChargeWindupDuration = valuesDictionary.GetValue<float>("ChargeWindupDuration", ChargeWindupDuration);
				ChargeDashForce = valuesDictionary.GetValue<float>("ChargeDashForce", ChargeDashForce);
				ChargeDashDuration = valuesDictionary.GetValue<float>("ChargeDashDuration", ChargeDashDuration);
				ChargeLeapRange = valuesDictionary.GetValue<float>("ChargeLeapRange", ChargeLeapRange);
				ChargeLeapForce = valuesDictionary.GetValue<float>("ChargeLeapForce", ChargeLeapForce);
				ChargeRecoverDuration = valuesDictionary.GetValue<float>("ChargeRecoverDuration", ChargeRecoverDuration);
				MegaPunchForce = valuesDictionary.GetValue<float>("MegaPunchForce", MegaPunchForce);

				// Puños y barricadas
				EnhancedPunches = valuesDictionary.GetValue<bool>("EnhancedPunches", EnhancedPunches);
				PunchKnockbackForce = valuesDictionary.GetValue<float>("PunchKnockbackForce", PunchKnockbackForce);
				BreaksBarricades = valuesDictionary.GetValue<bool>("BreaksBarricades", BreaksBarricades);
				BarricadePunchInterval = valuesDictionary.GetValue<float>("BarricadePunchInterval", BarricadePunchInterval);

				// Ira
				RageDuration = valuesDictionary.GetValue<float>("RageDuration", RageDuration);

				// Reacción a recibir daño: cambia de objetivo si le pegan desde mucho más cerca
				if (m_componentHealth != null)
					m_componentHealth.Injured += OnTankInjured;

				if (m_componentBody != null)
					m_frustrationLastPosition = m_componentBody.Position;
				m_nextUpdateTime = 0.0;
			}

			m_stateMachine.AddState("Idle", null, null, null);
			m_stateMachine.AddState("Hit", null, null, null);
			m_stateMachine.TransitionTo("Idle");

			IsActive = true;
		}

		private void ClampBoomerValues()
		{
			switch (m_boomerExplosionType)
			{
				case BoomerExplosionType.Normal:
				case BoomerExplosionType.Fire:
					ActivationRange = MathUtils.Clamp(ActivationRange, 0.5f, 20f);
					ExplosionRadius = MathUtils.Clamp(ExplosionRadius, 1f, 50f);
					BlockDamageRadius = MathUtils.Clamp(BlockDamageRadius, 0f, ExplosionRadius);
					EntityDamageRadius = MathUtils.Clamp(EntityDamageRadius, 0f, ExplosionRadius * 1.5f);
					if (ExplosionRadius > 15f) ExplosionPressure = MathUtils.Max(ExplosionPressure, 60f);
					else if (ExplosionRadius > 8f) ExplosionPressure = MathUtils.Max(ExplosionPressure, 40f);
					ExplosionPressure = MathUtils.Clamp(ExplosionPressure, 10f, 200f);
					ShockwaveDamage = MathUtils.Clamp(ShockwaveDamage, 0f, 1000f);
					ShockwaveForce = MathUtils.Clamp(ShockwaveForce, 0f, 300f);
					if (m_boomerExplosionType == BoomerExplosionType.Fire)
					{
						FireSpreadChance = MathUtils.Clamp(FireSpreadChance, 0f, 1f);
						FireDuration = MathUtils.Clamp(FireDuration, 1f, 60f);
					}
					break;

				case BoomerExplosionType.Poison:
					PoisonRadius = MathUtils.Clamp(PoisonRadius, 1f, 20f);
					PoisonIntensity = MathUtils.Clamp(PoisonIntensity, 10f, 600f);
					CloudDuration = MathUtils.Clamp(CloudDuration, 2f, 60f);
					CloudRadius = MathUtils.Clamp(CloudRadius, 2f, 15f);
					ExplosionPressure = MathUtils.Clamp(ExplosionPressure, 10f, 100f);
					break;

				case BoomerExplosionType.Frozen:
					FreezePressure = MathUtils.Clamp(FreezePressure, 10f, 200f);
					FluDuration = MathUtils.Clamp(FluDuration, 0f, 600f);
					break;
			}
		}

		private void ParseTankItems()
		{
			m_launchItemIndices.Clear();
			if (!string.IsNullOrEmpty(m_itemsToLaunch))
			{
				string[] items = m_itemsToLaunch.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
				foreach (string item in items)
				{
					string trimmedItem = item.Trim();
					if (string.IsNullOrEmpty(trimmedItem)) continue;
					if (trimmedItem.Contains(":"))
					{
						string[] parts = trimmedItem.Split(':');
						string blockName = parts[0].Trim();
						string variantStr = parts[1].Trim();
						int blockIndex = BlocksManager.GetBlockIndex(blockName, false);
						if (blockIndex <= 0) continue;
						if (int.TryParse(variantStr, out int variant))
							m_launchItemIndices.Add(Terrain.MakeBlockValue(blockIndex, 0, variant));
						else
							m_launchItemIndices.Add(Terrain.MakeBlockValue(blockIndex, 0, 0));
					}
					else
					{
						if (int.TryParse(trimmedItem, out int directIndex))
						{
							if (directIndex <= 0) continue;
							if (Terrain.ExtractContents(directIndex) <= 0) continue;
							m_launchItemIndices.Add(directIndex);
						}
						else
						{
							int blockIndex = BlocksManager.GetBlockIndex(trimmedItem, false);
							if (blockIndex <= 0) continue;
							m_launchItemIndices.Add(Terrain.MakeBlockValue(blockIndex, 0, 0));
						}
					}
				}
			}
			// Sin fallback a 0: si no hay items validos, la lista queda vacia y el Tank no lanza nada.
			m_currentItemIndex = 0;
		}

		public void Update(float dt)
		{
			if (AchievementsManager.IsCelebrationActive) return;
			if (m_componentCreature == null) return;

			switch (AbilityType)
			{
				case SpecialInfectedType.Tank:
					UpdateTank(dt);
					break;
				case SpecialInfectedType.Charger:
					UpdateCharger(dt);
					break;
				case SpecialInfectedType.Boomer:
					UpdateBoomer();
					break;
			}
		}

		// ==================== Tank ====================
		// Sustituye el antiguo "lanzar cada segundo" por un cerebro de combate con fases
		// telegrafiadas, recargas e ira. El chase behavior (Zombie/New/normal) sigue
		// controlando la persecución y el melee básico (AttackOrder + m_miner.Hit);
		// este componente añade el repertorio L4D encima, sin pelearse con él.
		private void UpdateTank(float dt)
		{
			if (m_componentBody == null) return;
			if (m_componentHealth != null && m_componentHealth.Health <= 0f)
			{
				ResetTankCombat();
				return;
			}

			// Enfriamiento global de recargas
			m_roarCooldown -= dt;
			m_retargetCooldown -= dt;
			m_rockCooldown -= dt;
			m_slamCooldown -= dt;
			m_chargeCooldown -= dt;

			ComponentCreature target = GetTarget();
			bool targetValid = (target != null && target.ComponentHealth != null && target.ComponentHealth.Health > 0f);

			// La ira activa acelera las recargas mientras dura
			if (m_rageTimer > 0f)
			{
				m_rageTimer -= dt;
				m_rockCooldown -= dt * 1.2f;
				m_slamCooldown -= dt * 0.5f;
				m_chargeCooldown -= dt * 0.6f;
				if (m_rageTimer <= 0f)
					m_frustration = MathUtils.Min(m_frustration, 25f);
			}

			switch (m_tankPhase)
			{
				case TankPhase.None:
					{
						if (targetValid)
						{
							EnterPhase(TankPhase.Combat);
							// Rugido de entrada en combate (limitado para no saturar el audio)
							if (m_roarCooldown <= 0f)
							{
								m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
								if (m_subsystemNoise != null)
									m_subsystemNoise.MakeNoise(m_componentBody, 0.6f, 18f);
								m_roarCooldown = 10f;
							}
						}
						break;
					}
				case TankPhase.Combat:
					{
						if (!targetValid)
						{
							EnterPhase(TankPhase.None);
							break;
						}
						// Toma de decisiones periódica (no cada frame: impredecible pero estable)
						m_decisionTimer += dt;
						if (m_decisionTimer < 0.25f) break;
						m_decisionTimer = 0f;
						m_distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
						// Prioridad de decisión: grupo (slam) > embestida > roca
						if (ShouldGroundSlam())
							EnterPhase(TankPhase.SlamWindup);
						else if (ShouldCharge(target, m_distance))
							EnterPhase(TankPhase.ChargeWindup);
						else if (ShouldThrowRock(target, m_distance))
							EnterPhase(TankPhase.RockWindup);
						break;
					}
				case TankPhase.RockWindup:
					{
						if (!targetValid)
						{
							EnterPhase(TankPhase.RockRecover);
							break;
						}
						// El Tank se planta para lanzar (deja de avanzar un instante)
						SuppressMovementFrame();
						TrackTarget(target);
						m_tankPhaseTimer += dt;
						// Si el objetivo se cuela a melee, el puño gana (como en L4D)
						float distNow = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
						if (distNow < 3.2f)
						{
							EnterPhase(TankPhase.RockRecover);
							break;
						}
						float windup = (m_rageTimer > 0f) ? RockWindupDuration * 0.6f : RockWindupDuration;
						if (m_tankPhaseTimer >= windup)
						{
							if (FireRockAt(target))
								m_rockCooldown = m_random.Float(RockCooldownMin, RockCooldownMax);
							else
								m_rockCooldown = 1.5f; // Sin roca disponible: reintento pronto
							EnterPhase(TankPhase.RockRelease);
						}
						break;
					}
				case TankPhase.RockRelease:
					{
						SuppressMovementFrame();
						if (targetValid) TrackTarget(target);
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= 0.25f)
							EnterPhase(TankPhase.RockRecover);
						break;
					}
				case TankPhase.RockRecover:
					{
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= RockRecoverDuration)
							EnterPhase(TankPhase.Combat);
						break;
					}
				case TankPhase.SlamWindup:
					{
						SuppressMovementFrame();
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= SlamWindupDuration)
						{
							DoGroundSlam();
							m_slamCooldown = SlamCooldown;
							EnterPhase(TankPhase.SlamImpact);
						}
						break;
					}
				case TankPhase.SlamImpact:
					{
						SuppressMovementFrame();
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= 0.2f)
							EnterPhase(TankPhase.SlamRecover);
						break;
					}
				case TankPhase.SlamRecover:
					{
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= SlamRecoverDuration)
							EnterPhase(TankPhase.Combat);
						break;
					}
				case TankPhase.ChargeWindup:
					{
						m_tankPhaseTimer += dt;
						if (!targetValid)
						{
							EnterPhase(TankPhase.ChargeRecover);
							break;
						}
						// Baja el hombro mientras el pathfinding sigue girándolo hacia el objetivo
						if (m_tankPhaseTimer >= ChargeWindupDuration)
						{
							BeginChargeSpeedBoost();
							EnterPhase(TankPhase.ChargeDash);
						}
						break;
					}
				case TankPhase.ChargeDash:
					{
						if (!targetValid)
						{
							EnterPhase(TankPhase.ChargeRecover);
							break;
						}
						m_tankPhaseTimer += dt;
						// Sprint directo hacia el objetivo: impulsos por frame, mientras el
						// pathfinding (sin suprimir) sigue girando el cuerpo y animando las piernas
						Vector3 toTarget = target.ComponentBody.Position - m_componentBody.Position;
						toTarget.Y = 0f;
						float flat = toTarget.Length();
						if (flat > 0.01f)
							m_componentBody.ApplyImpulse(toTarget / flat * ChargeDashForce * dt);
						float d3 = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
						if (d3 <= ChargeLeapRange)
						{
							// Salto de derribo hacia el objetivo
							Vector3 leapDir = target.ComponentBody.Position + Vector3.UnitY * 0.6f - m_componentBody.Position;
							if (leapDir.LengthSquared() > 0.01f)
								m_componentBody.ApplyImpulse(Vector3.Normalize(leapDir) * ChargeLeapForce);
							EnterPhase(TankPhase.ChargeAir);
						}
						else if (m_tankPhaseTimer >= ChargeDashDuration)
						{
							EnterPhase(TankPhase.ChargeRecover);
						}
						break;
					}
				case TankPhase.ChargeAir:
					{
						m_tankPhaseTimer += dt;
						bool landed = (m_componentBody.StandingOnValue != null || m_componentBody.StandingOnBody != null);
						if (targetValid)
						{
							float d3 = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
							if (d3 <= 2.8f)
							{
								MegaPunch(target);
								EnterPhase(TankPhase.ChargeRecover);
								break;
							}
						}
						if (landed && m_tankPhaseTimer > 0.25f)
						{
							if (targetValid && Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) <= 3.4f)
								MegaPunch(target);
							EnterPhase(TankPhase.ChargeRecover);
						}
						else if (m_tankPhaseTimer >= 1.3f)
						{
							EnterPhase(TankPhase.ChargeRecover);
						}
						break;
					}
				case TankPhase.ChargeRecover:
					{
						// Ventana deliberada de vulnerabilidad tras la embestida (equilibrio)
						SuppressMovementFrame();
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= ChargeRecoverDuration)
						{
							FinishCharge();
							EnterPhase(TankPhase.Combat);
						}
						break;
					}
			}

			DriveTankAnimation();
			UpdateFrustration(dt, targetValid ? target : null);
			UpdateBarricadeBreaking(dt);
			UpdateMeleePunchEnhancer();
			UpdateRageSprint(dt, targetValid ? target : null);
		}

		// ---------- Tank: gestión de fases ----------

		private void EnterPhase(TankPhase phase)
		{
			m_tankPhase = phase;
			m_tankPhaseTimer = 0f;
			if (phase == TankPhase.Combat)
				m_decisionTimer = 0f;
		}

		private void ResetTankCombat()
		{
			m_tankPhase = TankPhase.None;
			m_tankPhaseTimer = 0f;
			m_decisionTimer = 0f;
			m_frustration = 0f;
			m_rageTimer = 0f;
			m_barricadeTimer = 0f;
			m_rageSprintTimer = 0f;
			EndChargeSpeedBoost();
		}

		private void TrackTarget(ComponentCreature target)
		{
			if (target != null && m_componentCreature.ComponentCreatureModel != null && target.ComponentCreatureModel != null)
				m_componentCreature.ComponentCreatureModel.LookAtOrder = new Vector3?(target.ComponentCreatureModel.EyePosition);
		}

		// Detiene el avance durante los windups/recuperaciones: para el pathfinding y
		// limpia las órdenes de movimiento del frame. El chase behavior vuelve a fijar
		// destino en su siguiente tick, pero el efecto neto es que el Tank "se planta".
		private void SuppressMovementFrame()
		{
			if (m_componentPathfinding != null)
				m_componentPathfinding.Stop();
			if (m_componentLocomotion != null)
			{
				m_componentLocomotion.WalkOrder = null;
				m_componentLocomotion.FlyOrder = null;
				m_componentLocomotion.SwimOrder = null;
			}
		}

		// ---------- Tank: decisiones ----------

		private bool ShouldGroundSlam()
		{
			if (m_slamCooldown > 0f) return false;
			return CountHostilesAround(SlamRadius * 0.95f) >= SlamMinTargets;
		}

		private bool ShouldCharge(ComponentCreature target, float dist)
		{
			if (m_chargeCooldown > 0f) return false;
			if (dist < ChargeMinRange || dist > ChargeMaxRange) return false;
			float dy = target.ComponentBody.Position.Y - m_componentBody.Position.Y;
			if (MathF.Abs(dy) > 6f) return false;
			// No embestir contra una pared: si está atascado, mejor roca o derribar la barricada
			if (m_componentPathfinding != null && m_componentPathfinding.IsStuck) return false;
			// Con probabilidad: cada enfrentamiento debe sentirse distinto
			return m_rageTimer > 0f || m_random.Float(0f, 1f) < 0.55f;
		}

		private bool ShouldThrowRock(ComponentCreature target, float dist)
		{
			if (m_rockCooldown > 0f) return false;
			if (!HasRockAmmo()) return false;
			// Respeta los rangos originales de m_minimumLaunchDistance si son más estrictos
			float minRange = MathUtils.Max(MinRockThrowRange, m_minimumLaunchDistance.X);
			float maxRange = MathUtils.Min(MaxRockThrowRange, MathUtils.Max(m_minimumLaunchDistance.Y, minRange + 5f));
			if (dist > maxRange) return false;
			float dy = target.ComponentBody.Position.Y - m_componentBody.Position.Y;
			bool elevated = dy > 2.5f;
			// Objetivo en altura (inalcansable a puño): la roca vuela aunque esté cerca
			if (elevated && dist >= MathUtils.Max(4f, minRange * 0.6f)) return true;
			if (dist < minRange) return false;
			bool stuck = m_componentPathfinding != null && m_componentPathfinding.IsStuck;
			// Lejos, atascado o enfurecido: la roca es la respuesta natural del Tank
			if (dist > 14f || stuck || m_rageTimer > 0f) return true;
			// Rango medio: no siempre (evita el patrón repetitivo de antes)
			return m_random.Float(0f, 1f) < 0.55f;
		}

		private int CountHostilesAround(float radius)
		{
			if (m_componentBody == null || m_subsystemBodies == null) return 0;
			int count = 0;
			float radiusSq = radius * radius;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
				ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
				if (health == null || health.Health <= 0f) continue;
				if (Vector3.DistanceSquared(m_componentBody.Position, body.Position) <= radiusSq)
					count++;
			}
			return count;
		}

		// ---------- Tank: lanzamiento de rocas (mecánica original mejorada) ----------

		private bool HasRockAmmo()
		{
			if (m_launchItemIndices != null && m_launchItemIndices.Count > 0) return true;
			if (!RipRocksFromTerrain || m_subsystemTerrain == null) return false;
			return GetRockBlockIndex() > 0;
		}

		private int GetRockBlockIndex()
		{
			if (m_rockBlockIndex != 0) return m_rockBlockIndex;
			string[] rockNames = new string[] { "Stone", "Basalt", "Granite", "Sandstone", "Gravel" };
			foreach (string name in rockNames)
			{
				int idx = BlocksManager.GetBlockIndex(name, false);
				if (idx > 0)
				{
					m_rockBlockIndex = idx;
					break;
				}
			}
			return m_rockBlockIndex;
		}

		// Interacción con el entorno: si no hay ItemsToLaunch configurados, el Tank
		// ARRANCA un bloque de roca del propio terreno y lo usa como proyectil.
		private int TryRipRockFromTerrain()
		{
			int rockIndex = GetRockBlockIndex();
			if (rockIndex <= 0 || m_subsystemTerrain == null) return 0;
			Vector3 pos = m_componentBody.Position;
			int cx = Terrain.ToCell(pos.X);
			int cy = Terrain.ToCell(pos.Y);
			int cz = Terrain.ToCell(pos.Z);
			// Escanea un pequeño volumen alrededor del Tank: primero a la altura del pecho
			// (muros), luego a los pies y por último el suelo (para no socavarse antes de tiempo)
			for (int dy = 1; dy >= -2; dy--)
			{
				for (int dx = -2; dx <= 2; dx++)
				{
					for (int dz = -2; dz <= 2; dz++)
					{
						int x = cx + dx;
						int y = cy + dy;
						int z = cz + dz;
						if (!m_subsystemTerrain.Terrain.IsCellValid(x, y, z)) continue;
						int value = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
						if (Terrain.ExtractContents(value) == rockIndex)
						{
							m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
							PlayBlockBreakSound(value, x, y, z);
							return value;
						}
					}
				}
			}
			return 0;
		}

		private bool FireRockAt(ComponentCreature target)
		{
			if (target == null || target.ComponentBody == null) return false;
			int itemToLaunch = 0;
			if (m_launchItemIndices != null && m_launchItemIndices.Count > 0)
			{
				// Validar el item ANTES de animar o disparar (misma regla que el código original)
				if (m_currentItemIndex < 0 || m_currentItemIndex >= m_launchItemIndices.Count)
					m_currentItemIndex = 0;
				itemToLaunch = m_launchItemIndices[m_currentItemIndex];
				if (Terrain.ExtractContents(itemToLaunch) <= 0)
				{
					m_currentItemIndex = (m_currentItemIndex + 1) % m_launchItemIndices.Count;
					return false;
				}
				m_currentItemIndex = (m_currentItemIndex + 1) % m_launchItemIndices.Count;
			}
			else if (RipRocksFromTerrain)
			{
				itemToLaunch = TryRipRockFromTerrain();
				if (itemToLaunch == 0) return false;
			}
			else
			{
				return false;
			}

			// Misma posición de lanzamiento que la implementación original
			Vector3 launchPosition = m_componentCreature.ComponentCreatureModel.EyePosition
											+ m_componentCreature.ComponentBody.Matrix.Right * 0.3f
											- m_componentCreature.ComponentBody.Matrix.Up * 0.2f
											+ m_componentCreature.ComponentBody.Matrix.Forward * 0.2f;

			Vector3 aimPoint = target.ComponentBody.Position + new Vector3(0f, target.ComponentBody.StanceBoxSize.Y * 0.75f, 0f);
			m_distance = (aimPoint - launchPosition).Length();
			float speed = MathUtils.Lerp(20f, 35f, m_distance / 20f) * ((m_rageTimer > 0f) ? 1.15f : 1f);

			// Predicción de movimiento (dos pasadas): la roca ya no sale "a ciegas"
			Vector3 direction = aimPoint - launchPosition;
			for (int pass = 0; pass < 2; pass++)
			{
				float flightTime = (direction.Length() + 1f) / MathUtils.Max(speed, 1f);
				Vector3 predicted = target.ComponentBody.Position
						+ target.ComponentBody.Velocity * flightTime * 0.85f
						+ new Vector3(0f, target.ComponentBody.StanceBoxSize.Y * 0.75f, 0f);
				direction = predicted - launchPosition;
			}
			if (direction.LengthSquared() < 0.001f) return false;
			Vector3 velocity = Vector3.Normalize(direction) * speed + new Vector3(0f, 2f, 0f);

			m_subsystemProjectiles.FireProjectile(itemToLaunch, launchPosition, velocity, Vector3.Zero, m_componentCreature);
			return true;
		}

		// ---------- Tank: golpe al suelo ----------

		private void DoGroundSlam()
		{
			Vector3 center = m_componentBody.Position;
			if (m_subsystemBodies != null)
			{
				foreach (ComponentBody body in m_subsystemBodies.Bodies)
				{
					if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
					Vector3 offset = body.Position - center;
					float dist = offset.Length();
					if (dist > SlamRadius || dist < 0.001f) continue;
					float falloff = 1f - (dist / SlamRadius);
					ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
					if (health != null && health.Health > 0f)
						health.Injure(SlamDamage * (0.45f + 0.55f * falloff), m_componentCreature, false, "Crushed by a raging Tank");
					Vector3 dir = offset / dist;
					dir.Y += 0.45f;
					dir = (dir.LengthSquared() > 0.001f) ? Vector3.Normalize(dir) : Vector3.UnitY;
					body.ApplyImpulse(dir * SlamForce * (0.4f + 0.6f * falloff));
				}
			}
			m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			if (m_subsystemNoise != null)
				m_subsystemNoise.MakeNoise(m_componentBody, 0.6f, 16f);
			if (SlamBreaksBlocks)
				BreakFragileBlocksAround(center);
		}

		// Solo revienta bloques frágiles (cristal, hojas, decorativos): no socava el terreno
		private void BreakFragileBlocksAround(Vector3 center)
		{
			if (m_subsystemTerrain == null) return;
			int cx = Terrain.ToCell(center.X);
			int cy = Terrain.ToCell(center.Y);
			int cz = Terrain.ToCell(center.Z);
			for (int dx = -2; dx <= 2; dx++)
			{
				for (int dz = -2; dz <= 2; dz++)
				{
					for (int dy = 0; dy <= 1; dy++)
					{
						int x = cx + dx;
						int y = cy + dy;
						int z = cz + dz;
						if (!m_subsystemTerrain.Terrain.IsCellValid(x, y, z)) continue;
						int value = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
						if (value == 0) continue;
						Block block = BlocksManager.Blocks[Terrain.ExtractContents(value)];
						if (block.IsCollidable_(value) && block.DigResilience >= 0f && block.DigResilience <= 0.1f && block.GetExplosionResilience(value) < float.MaxValue)
						{
							m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
							PlayBlockBreakSound(value, x, y, z);
						}
					}
				}
			}
		}

		// ---------- Tank: embestida ----------

		private void BeginChargeSpeedBoost()
		{
			if (m_componentBody == null || m_chargeSpeedBoosted) return;
			m_chargeSavedMaxSpeed = m_componentBody.MaxSpeed;
			m_componentBody.MaxSpeed = MathUtils.Max(m_componentBody.MaxSpeed, 11f);
			m_chargeSpeedBoosted = true;
		}

		private void EndChargeSpeedBoost()
		{
			if (!m_chargeSpeedBoosted) return;
			if (m_componentBody != null)
				m_componentBody.MaxSpeed = m_chargeSavedMaxSpeed;
			m_chargeSpeedBoosted = false;
		}

		private void FinishCharge()
		{
			EndChargeSpeedBoost();
			m_chargeCooldown = ChargeCooldown;
		}

		// El puño demoledor: daño melee estándar (m_miner.Hit) + impulso enorme, como
		// el puño del Tank de L4D que manda al superviviente por los aires.
		private void MegaPunch(ComponentCreature target)
		{
			if (target == null || target.ComponentBody == null) return;
			Vector3 dir = target.ComponentBody.Position - m_componentBody.Position;
			dir.Y = MathUtils.Max(dir.Y, 0.55f);
			dir = (dir.LengthSquared() > 0.001f) ? Vector3.Normalize(dir) : Vector3.UnitY;
			if (m_miner != null)
				m_miner.Hit(target.ComponentBody, target.ComponentBody.Position, dir);
			target.ComponentBody.ApplyImpulse(dir * MegaPunchForce);
			ComponentTankModel tankModel = (m_componentCreature.ComponentCreatureModel as ComponentTankModel);
			if (tankModel != null)
				tankModel.FireMainCannon(); // usa el retroceso de torreta ya existente en el modelo
			m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			if (m_subsystemNoise != null)
				m_subsystemNoise.MakeNoise(m_componentBody, 0.5f, 12f);
		}

		// ---------- Tank: puños mejorados (melee del chase, amplificado) ----------

		// El chase behavior ya daña en IsAttackHitMoment (m_miner.Hit). Aquí solo se añade
		// el envío por los aires característico del Tank, sin duplicar daño.
		private void UpdateMeleePunchEnhancer()
		{
			if (!EnhancedPunches) return;
			bool meleeAllowed = (m_tankPhase == TankPhase.Combat ||
													 m_tankPhase == TankPhase.RockRecover ||
													 m_tankPhase == TankPhase.SlamRecover ||
													 m_tankPhase == TankPhase.ChargeRecover);
			if (!meleeAllowed) return;
			if (m_componentCreature.ComponentCreatureModel == null || !m_componentCreature.ComponentCreatureModel.IsAttackHitMoment) return;
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f) return;
			if (!IsBodyInAttackRange(target.ComponentBody)) return;
			Vector3 dir = target.ComponentBody.Position - m_componentBody.Position;
			dir.Y = MathUtils.Max(dir.Y, 0.6f);
			dir = (dir.LengthSquared() > 0.001f) ? Vector3.Normalize(dir) : Vector3.UnitY;
			target.ComponentBody.ApplyImpulse(dir * PunchKnockbackForce);
			ComponentTankModel tankModel = (m_componentCreature.ComponentCreatureModel as ComponentTankModel);
			if (tankModel != null)
				tankModel.FireMainCannon();
		}

		// ---------- Tank: derribo de barricadas ----------

		// "El Tank NO rodea: atraviesa." Adaptación del patrón de
		// ComponentNewChaseBehavior.TryDestroyBlocksToFree: si está atascado persiguiendo,
		// puñetea los bloques que hay entre él y su objetivo (arriba/abajo/lateral).
		private void UpdateBarricadeBreaking(float dt)
		{
			if (m_tankPhase != TankPhase.Combat || !BreaksBarricades || m_componentPathfinding == null)
			{
				m_barricadeTimer = 0f;
				return;
			}
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f) return;
			if (!m_componentPathfinding.IsStuck)
			{
				m_barricadeTimer = 0f;
				return;
			}
			m_barricadeTimer += dt;
			if (m_barricadeTimer < BarricadePunchInterval) return;
			m_barricadeTimer = 0f;

			Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
			Vector3 toTarget = target.ComponentCreatureModel.EyePosition - eyePos;
			float distance = toTarget.Length();
			if (distance < 0.1f) return;
			toTarget /= distance;
			Vector3 pos = m_componentBody.Position;
			float verticalAngle = (float)Math.Asin(Math.Clamp(toTarget.Y, -1f, 1f));
			float threshold = MathUtils.DegToRad(25f);
			if (verticalAngle > threshold)
			{
				// Objetivo por encima: puñetea hacia arriba y salta
				float headHeight = pos.Y + m_componentBody.BoxSize.Y;
				Vector3 headPos = new Vector3(pos.X, headHeight, pos.Z);
				TankPunchBlock(headPos + Vector3.UnitY * 0.2f);
				TankPunchBlock(headPos + Vector3.UnitY * 1.2f);
				if (m_componentLocomotion != null)
					m_componentLocomotion.JumpOrder = 1f;
			}
			else if (verticalAngle < -threshold)
			{
				// Objetivo por debajo: puñetea el suelo
				float feetY = pos.Y + 0.2f;
				TankPunchBlock(new Vector3(pos.X, feetY, pos.Z) - Vector3.UnitY * 0.5f);
				TankPunchBlock(new Vector3(pos.X, feetY, pos.Z) - Vector3.UnitY * 1.6f);
			}
			else
			{
				// Objetivo lateral: puñetea a la altura de pies y cabeza
				Vector3 horizDir = new Vector3(toTarget.X, 0f, toTarget.Z);
				if (horizDir.LengthSquared() > 0.001f)
				{
					horizDir = Vector3.Normalize(horizDir);
					float feetY = pos.Y + 0.2f;
					float headY = pos.Y + m_componentBody.StanceBoxSize.Y - 0.2f;
					TankPunchBlock(new Vector3(pos.X, feetY, pos.Z) + horizDir * 0.6f);
					TankPunchBlock(new Vector3(pos.X, headY, pos.Z) + horizDir * 0.6f);
				}
			}
			// Animación de golpe (reutiliza el sistema de puño del modelo)
			m_componentCreature.ComponentCreatureModel.AttackOrder = true;
		}

		// Rompe solo bloques rompibles (misma regla que el chase): los indestructibles
		// (resistencia de explosión máxima, p. ej. bedrock) sobreviven al Tank.
		private void TankPunchBlock(Vector3 worldPos)
		{
			if (m_subsystemTerrain == null) return;
			int x = Terrain.ToCell(worldPos.X);
			int y = Terrain.ToCell(worldPos.Y);
			int z = Terrain.ToCell(worldPos.Z);
			if (!m_subsystemTerrain.Terrain.IsCellValid(x, y, z)) return;
			int value = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
			if (value == 0) return;
			int contents = Terrain.ExtractContents(value);
			Block block = BlocksManager.Blocks[contents];
			if (block.GetExplosionResilience(value) < float.MaxValue && block.IsCollidable_(value) && block.DigResilience >= 0f)
			{
				m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
				PlayBlockBreakSound(value, x, y, z);
			}
		}

		private void PlayBlockBreakSound(int value, int x, int y, int z)
		{
			if (m_subsystemSoundMaterials != null)
				m_subsystemSoundMaterials.PlayImpactSound(value, new Vector3((float)x, (float)y, (float)z), 1f);
		}

		// ---------- Tank: frustración e ira ----------

		// Medidor 0..100: crece si el Tank no progresa (atascado o sin cerrar distancia),
		// si arde o si le pegan sin poder responder. A 100 estalla en IRA: recargas casi
		// nulas, rocas más rápidas, sprints de acoso. Es la respuesta al "kiteo" clásico.
		private void UpdateFrustration(float dt, ComponentCreature target)
		{
			if (m_rageTimer > 0f)
			{
				m_frustration = MathUtils.Max(m_frustration - dt * 8f, 20f);
				return;
			}

			if (target != null && m_tankPhase != TankPhase.None)
			{
				m_frustrationProbeTimer += dt;
				if (m_frustrationProbeTimer >= 3f)
				{
					m_frustrationProbeTimer = 0f;
					Vector3 pos = m_componentBody.Position;
					float moved = Vector3.Distance(pos, m_frustrationLastPosition);
					m_frustrationLastPosition = pos;
					float targetDist = Vector3.Distance(pos, target.ComponentBody.Position);
					if (targetDist > 5f && moved < 0.8f)
						m_frustration += 25f;   // Bloqueado: se frustra rápido
					else if (targetDist > 5f && moved < 1.8f)
						m_frustration += 10f;
					else
						m_frustration = MathUtils.Max(m_frustration - 15f, 0f);
				}
				if (m_componentPathfinding != null && m_componentPathfinding.IsStuck)
					m_frustration += dt * 12f;
				// Un Tank ardiendo se vuelve loco antes (guiño a L4D)
				if (m_componentOnFire != null && m_componentOnFire.IsOnFire)
					m_frustration += dt * 8f;
			}
			else
			{
				m_frustration = MathUtils.Max(m_frustration - dt * 4f, 0f);
			}

			m_frustration = MathUtils.Clamp(m_frustration, 0f, 100f);
			if (m_frustration >= 100f)
				StartRage();
		}

		private void StartRage()
		{
			if (m_rageTimer > 0f) return;
			m_rageTimer = RageDuration;
			m_rockCooldown = MathUtils.Min(m_rockCooldown, 0.5f);
			m_frustration = 100f;
			m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			if (m_subsystemNoise != null)
				m_subsystemNoise.MakeNoise(m_componentBody, 0.8f, 20f);
		}

		// Durante la ira, si el objetivo sigue lejos, el Tank pega sprints de acoso
		private void UpdateRageSprint(float dt, ComponentCreature target)
		{
			if (m_rageTimer <= 0f || target == null || m_componentBody == null) return;
			if (m_tankPhase != TankPhase.Combat) return;
			m_rageSprintTimer += dt;
			if (m_rageSprintTimer < 0.6f) return;
			m_rageSprintTimer = 0f;
			Vector3 dir = target.ComponentBody.Position - m_componentBody.Position;
			dir.Y = 0f;
			if (dir.LengthSquared() > 36f)
				m_componentBody.ApplyImpulse(Vector3.Normalize(dir) * 4.5f);
		}

		// ---------- Tank: cambio de objetivo inteligente ----------

		// Si alguien le pega desde mucho más cerca que su objetivo actual, el Tank gira
		// su atención hacia él (reutilizando la API Attack del chase behavior activo).
		private void OnTankInjured(Injury injury)
		{
			if (AbilityType != SpecialInfectedType.Tank) return;
			if (injury == null || injury.Attacker == null) return;
			ComponentCreature attacker = injury.Attacker;
			if (attacker == m_componentCreature || attacker.ComponentBody == null) return;
			if (attacker.ComponentHealth == null || attacker.ComponentHealth.Health <= 0f) return;

			// Le pegan sin poder responder: más frustración
			m_frustration = MathUtils.Min(m_frustration + 6f, 100f);

			ComponentCreature current = GetTarget();
			if (current == null || current == attacker) return;
			if (current.ComponentHealth == null || current.ComponentHealth.Health <= 0f)
			{
				RedirectChase(attacker);
				return;
			}
			if (m_retargetCooldown > 0f) return;
			float dAtt = Vector3.Distance(m_componentBody.Position, attacker.ComponentBody.Position);
			float dCur = Vector3.Distance(m_componentBody.Position, current.ComponentBody.Position);
			if (dAtt < dCur * 0.6f)
			{
				RedirectChase(attacker);
				m_retargetCooldown = 5f;
			}
		}

		private void RedirectChase(ComponentCreature target)
		{
			if (target == null) return;
			if (m_componentZombieChaseBehavior != null)
				m_componentZombieChaseBehavior.Attack(target, 40f, 60f, true);
			else if (m_componentNewChaseBehavior != null)
				m_componentNewChaseBehavior.Attack(target, 40f, 60f, true);
			else if (m_componentChaseBehavior != null)
				m_componentChaseBehavior.Attack(target, 40f, 60f, true);
		}

		// ---------- Tank: animaciones ----------

		// Conduce los ángulos de brazos CADA FRAME durante las fases especiales (misma
		// técnica que el lanzamiento original, pero sostenida, para convivir con el
		// suavizado por lerp de ComponentTankModel/ComponentHumanModel sin ser borrada).
		// Fuera de esas fases no se toca nada: el modelo corre con su propia animación.
		private void DriveTankAnimation()
		{
			ComponentHumanModel humanModel = (m_componentCreature.ComponentCreatureModel as ComponentHumanModel);
			if (humanModel == null) return;
			bool driving = false;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			switch (m_tankPhase)
			{
				case TankPhase.RockWindup:
					hand1 = new Vector2(4f, 3f);      // Pose original de armado del lanzamiento
					hand2 = new Vector2(4f, -5f);
					driving = true;
					break;
				case TankPhase.RockRelease:
					hand1 = new Vector2(-2.5f, 0f);    // Brazo lanzado hacia delante
					hand2 = new Vector2(-2.5f, 0f);
					driving = true;
					break;
				case TankPhase.SlamWindup:
					hand1 = new Vector2(5f, 4f);       // Ambos brazos en alto
					hand2 = new Vector2(5f, -4f);
					driving = true;
					break;
				case TankPhase.SlamImpact:
					hand1 = new Vector2(-3f, 0f);      // Puñetazo al suelo
					hand2 = new Vector2(-3f, 0f);
					driving = true;
					break;
				case TankPhase.ChargeWindup:
					hand1 = new Vector2(-1.2f, 2.5f);  // Brazos atrás, listo para embestir
					hand2 = new Vector2(-1.2f, -2.5f);
					driving = true;
					break;
			}
			if (driving)
			{
				humanModel.m_handAngles1 = hand1;
				humanModel.m_handAngles2 = hand2;
			}
			// Compatibilidad con el flag histórico de lanzamiento
			m_isLaunching = (m_tankPhase == TankPhase.RockWindup || m_tankPhase == TankPhase.RockRelease);
			if (m_isLaunching)
				m_launchAnimationTimer = m_tankPhaseTimer;
		}

		// ==================== Charger ====================
		private void UpdateCharger(float dt)
		{
			if (m_componentHealth != null && m_componentHealth.Health <= 0f)
			{
				RestoreVictimMaxSpeed();
				if (m_stateMachine.CurrentState == "Hit")
				{
					m_stateMachine.TransitionTo("Idle");
					m_hasHit = false;
				}
				return;
			}

			m_stateMachine.Update();

			if (m_currentVictimBody != null && m_subsystemTime.GameTime - m_lastHitTime > 0.2)
				RestoreVictimMaxSpeed();

			if (m_miner == null) return;

			ComponentCreature victim = GetTarget();
			if (victim != null && victim.ComponentBody != null)
			{
				if (victim.ComponentHealth != null && victim.ComponentHealth.Health <= 0f)
					return;

				if (IsTargetInAttackRange(victim.ComponentBody))
				{
					if (m_random.Float(0f, 1f) <= Probability && m_subsystemTime.GameTime - m_lastHitTime > m_miner.HitInterval)
					{
						Vector3 attackerCenter = m_componentBody.BoundingBox.Center();
						Vector3 victimCenter = victim.ComponentBody.BoundingBox.Center();
						Vector3 toVictim = victimCenter - attackerCenter;
						Vector3 direction = (toVictim.LengthSquared() > 0.0001f) ? Vector3.Normalize(toVictim) : Vector3.UnitY;
						direction.Y = Math.Max(direction.Y, 0.5f);
						if (direction.LengthSquared() > 0.001f)
							direction = Vector3.Normalize(direction);

						Vector3 hitPoint = victim.ComponentBody.Position;
						StopAttackBehaviors();
						StopVictimChaseBehaviors(victim);

						if (m_currentVictimBody != null && m_currentVictimBody != victim.ComponentBody)
							RestoreVictimMaxSpeed();

						m_currentVictimBody = victim.ComponentBody;
						m_originalMaxSpeed = m_currentVictimBody.MaxSpeed;
						m_currentVictimBody.MaxSpeed = 1e9f;

						m_miner.Hit(victim.ComponentBody, hitPoint, direction);
						victim.ComponentBody.ApplyImpulse(direction * Force);

						m_lastHitTime = m_subsystemTime.GameTime;
						m_stateMachine.TransitionTo("Hit");
						m_hasHit = true;
					}
				}
			}

			if (m_stateMachine.CurrentState == "Hit" && m_hasHit)
			{
				if (m_subsystemTime.GameTime - m_lastHitTime > 0)
				{
					m_stateMachine.TransitionTo("Idle");
					m_hasHit = false;
				}
			}
		}

		// ==================== Boomer ====================
		private void UpdateBoomer()
		{
			if (m_componentHealth == null || m_componentBody == null) return;
			if (m_boomerExploded) return;
			CheckBoomerDeath();
		}

		private void CheckBoomerDeath()
		{
			if (m_componentHealth == null) return;

			bool isDead = (m_boomerLastHealth > 0 && m_componentHealth.Health <= 0 && !m_boomerExploded)
							   || (m_componentHealth.Health <= 0 && !m_boomerExploded);

			if (!PreventExplosion && isDead)
			{
				switch (m_boomerExplosionType)
				{
					case BoomerExplosionType.Normal: CreateNormalExplosion(); break;
					case BoomerExplosionType.Fire: CreateFireExplosion(); break;
					case BoomerExplosionType.Poison: CreatePoisonExplosion(); break;
					case BoomerExplosionType.Frozen: CreateFrozenExplosion(); break;
				}
			}

			m_boomerLastHealth = m_componentHealth.Health;
		}

		// ---------- Explosión Normal ----------
		public void CreateNormalExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, damageMult = 1f, forceMult = 1f, radiusMult = 1f;
			float lureRange = 15f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; damageMult = 0.3f; forceMult = 0.5f; radiusMult = 0.7f; lureRange = 5f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; damageMult = 0.5f; forceMult = 0.7f; radiusMult = 0.8f; lureRange = 10f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; damageMult = 1.0f; forceMult = 1.0f; radiusMult = 1.0f; lureRange = 15f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; damageMult = 1.3f; forceMult = 1.2f; radiusMult = 1.1f; lureRange = 22f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; damageMult = 1.6f; forceMult = 1.5f; radiusMult = 1.25f; lureRange = 35f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; damageMult = 2.0f; forceMult = 2.0f; radiusMult = 1.5f; lureRange = 55f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; damageMult = 3.0f; forceMult = 2.5f; radiusMult = 2.0f; lureRange = 100f; break;
			}

			float finalPressure = ExplosionPressure * pressureMult;
			float finalShockwaveDamage = ShockwaveDamage * damageMult;
			float finalShockwaveForce = ShockwaveForce * forceMult;
			float finalEntityRadius = EntityDamageRadius * radiusMult;
			float finalBlockRadius = BlockDamageRadius * radiusMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (UseStandardExplosion && m_subsystemExplosions != null && finalPressure > 0)
			{
				m_subsystemExplosions.AddExplosion(x, y, z, finalPressure, IsIncendiary, false);
				CreateNormalScaledExplosion(x, y, z, finalPressure);
			}

			if (UseCustomShockwave)
			{
				if (finalShockwaveDamage > 0 && finalEntityRadius > 0)
					DamageNormalNearbyEntities(position, finalShockwaveDamage, finalShockwaveForce, finalEntityRadius);
				if (DestroyBlocks && finalBlockRadius > 0 && m_subsystemTerrain != null)
					DamageNormalNearbyBlocks(position, finalBlockRadius);
			}

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 10f, lureRange);
		}

		public void CreateNormalScaledExplosion(int centerX, int centerY, int centerZ, float basePressure)
		{
			if (m_subsystemExplosions == null || ExplosionRadius <= 6f) return;
			int extraExplosions = (int)(ExplosionRadius / 4f);
			for (int i = 0; i < extraExplosions; i++)
			{
				float angle = (float)i * (MathUtils.PI * 2f / extraExplosions);
				float distance = MathUtils.Lerp(2f, ExplosionRadius * 0.7f, (float)i / extraExplosions);
				int offsetX = (int)(MathUtils.Cos(angle) * distance);
				int offsetZ = (int)(MathUtils.Sin(angle) * distance);
				float secondaryPressure = basePressure * MathUtils.Lerp(0.7f, 0.3f, distance / ExplosionRadius);
				if (secondaryPressure > 10f)
					m_subsystemExplosions.AddExplosion(centerX + offsetX, centerY, centerZ + offsetZ, secondaryPressure, IsIncendiary, false);
			}
		}

		public void DamageNormalNearbyEntities(Vector3 center, float damage, float force, float radius)
		{
			if (m_subsystemBodies == null || radius <= 0) return;
			float radiusSquared = radius * radius;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;
				Vector3 offset = body.Position - center;
				float distanceSquared = offset.LengthSquared();
				if (distanceSquared <= radiusSquared)
				{
					float distance = MathUtils.Sqrt(distanceSquared);
					float finalDamage = damage * (1f - (distance / radius));
					ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
					if (health != null && finalDamage > 1f)
						health.Injure(finalDamage, null, false, LanguageControl.Get("DeathByBoomer", "Blown to pieces by a Boomer"));
					if (force > 0 && body.Entity != base.Entity && distance > 0.1f)
					{
						Vector3 forceDirection = offset / distance;
						forceDirection.Y += 0.3f;
						body.ApplyImpulse(forceDirection * force * (1f - (distance / radius)));
					}
				}
			}
		}

		public void DamageNormalNearbyBlocks(Vector3 center, float radius)
		{
			if (m_subsystemTerrain == null || radius <= 0) return;
			int centerX = (int)center.X, centerY = (int)center.Y, centerZ = (int)center.Z, r = (int)MathUtils.Ceiling(radius);
			float radiusSquared = radius * radius;
			for (int dx = -r; dx <= r; dx++) for (int dy = -r; dy <= r; dy++) for (int dz = -r; dz <= r; dz++)
			{
				float distanceSquared = dx * dx + dy * dy + dz * dz;
				if (distanceSquared <= radiusSquared)
				{
					int x = centerX + dx, y = centerY + dy, z = centerZ + dz;
					int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
					if (cellValue != 0)
					{
						float destructionChance = 1f - (MathUtils.Sqrt(distanceSquared) / radius);
						if (destructionChance > 0.5f) m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
						else if (destructionChance > 0.2f) m_subsystemTerrain.ChangeCell(x, y, z, 0, false);
					}
				}
			}
		}

		// ---------- Explosión Fuego ----------
		public void CreateFireExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, damageMult = 1f, forceMult = 1f, radiusMult = 1f;
			float fireChanceMult = 1f, fireDurationMult = 1f;
			float lureRange = 20f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; damageMult = 0.3f; forceMult = 0.5f; radiusMult = 0.7f; fireChanceMult = 0.5f; fireDurationMult = 0.6f; lureRange = 7f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; damageMult = 0.5f; forceMult = 0.7f; radiusMult = 0.8f; fireChanceMult = 0.7f; fireDurationMult = 0.8f; lureRange = 12f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; damageMult = 1.0f; forceMult = 1.0f; radiusMult = 1.0f; fireChanceMult = 1.0f; fireDurationMult = 1.0f; lureRange = 20f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; damageMult = 1.3f; forceMult = 1.2f; radiusMult = 1.1f; fireChanceMult = 1.2f; fireDurationMult = 1.2f; lureRange = 28f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; damageMult = 1.6f; forceMult = 1.5f; radiusMult = 1.25f; fireChanceMult = 1.5f; fireDurationMult = 1.4f; lureRange = 40f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; damageMult = 2.0f; forceMult = 2.0f; radiusMult = 1.5f; fireChanceMult = 2.0f; fireDurationMult = 1.8f; lureRange = 60f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; damageMult = 3.0f; forceMult = 2.5f; radiusMult = 2.0f; lureRange = 110f; break;
			}

			float finalPressure = ExplosionPressure * pressureMult;
			float finalDamage = ShockwaveDamage * damageMult;
			float finalForce = ShockwaveForce * forceMult;
			float finalEntityRadius = EntityDamageRadius * radiusMult;
			float finalBlockRadius = BlockDamageRadius * radiusMult;
			float finalFireChance = FireSpreadChance * fireChanceMult;
			float finalFireDuration = FireDuration * fireDurationMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (UseStandardExplosion && m_subsystemExplosions != null && finalPressure > 0)
			{
				m_subsystemExplosions.AddExplosion(x, y, z, finalPressure, IsIncendiary, false);
				CreateFireScaledExplosion(x, y, z, finalPressure, IsIncendiary);
			}

			if (UseCustomShockwave)
			{
				if (finalDamage > 0 && finalEntityRadius > 0)
					DamageFireNearbyEntities(position, finalDamage, finalForce, finalEntityRadius);
				if (DestroyBlocks && finalBlockRadius > 0 && m_subsystemTerrain != null)
					DamageFireNearbyBlocks(position, finalBlockRadius);
			}

			if (IsIncendiary && m_subsystemFire != null)
				SpreadFire(position, finalFireChance, finalFireDuration);

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 15f, lureRange);
		}

		public void CreateFireScaledExplosion(int centerX, int centerY, int centerZ, float basePressure, bool isIncendiary)
		{
			if (m_subsystemExplosions == null) return;
			if (ExplosionRadius > 6f)
			{
				int extraExplosions = (int)(ExplosionRadius / 4f);
				for (int i = 0; i < extraExplosions; i++)
				{
					float angle = (float)i * (MathUtils.PI * 2f / extraExplosions);
					float distance = MathUtils.Lerp(2f, ExplosionRadius * 0.7f, (float)i / extraExplosions);
					int offsetX = (int)(MathUtils.Cos(angle) * distance);
					int offsetZ = (int)(MathUtils.Sin(angle) * distance);
					float secondaryPressure = basePressure * MathUtils.Lerp(0.7f, 0.3f, distance / ExplosionRadius);
					if (secondaryPressure > 10f)
						m_subsystemExplosions.AddExplosion(centerX + offsetX, centerY, centerZ + offsetZ, secondaryPressure, isIncendiary, false);
				}
			}
		}

		public void DamageFireNearbyEntities(Vector3 center, float currentDamage, float currentForce, float radius)
		{
			if (m_subsystemBodies == null || radius <= 0) return;
			float radiusSquared = radius * radius;

			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;
				Vector3 offset = body.Position - center;
				float distanceSquared = offset.LengthSquared();
				if (distanceSquared <= radiusSquared)
				{
					float distance = MathUtils.Sqrt(distanceSquared);
					float damageMultiplier = 1f - (distance / radius);
					float damage = currentDamage * damageMultiplier;
					ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
					if (health != null && damage > 1f)
					{
						if (IsIncendiary) damage *= 1.3f;
						health.Injure(damage, null, false, "Incinerated by a fiery Boomer explosion");
					}
					if (currentForce > 0 && body.Entity != base.Entity && distance > 0.1f)
					{
						Vector3 forceDirection = offset / distance;
						forceDirection.Y += 0.3f;
						float forceMultiplier = 1f - (distance / radius);
						body.ApplyImpulse(forceDirection * currentForce * forceMultiplier);
					}
				}
			}
		}

		public void DamageFireNearbyBlocks(Vector3 center, float radius)
		{
			if (m_subsystemTerrain == null || radius <= 0) return;
			int centerX = (int)center.X, centerY = (int)center.Y, centerZ = (int)center.Z;
			int r = (int)MathUtils.Ceiling(radius);
			float radiusSquared = radius * radius;

			for (int dx = -r; dx <= r; dx++)
				for (int dy = -r; dy <= r; dy++)
					for (int dz = -r; dz <= r; dz++)
					{
						float distanceSquared = dx * dx + dy * dy + dz * dz;
						if (distanceSquared <= radiusSquared)
						{
							int x = centerX + dx, y = centerY + dy, z = centerZ + dz;
							int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
							if (cellValue != 0)
							{
								float distance = MathUtils.Sqrt(distanceSquared);
								float destructionChance = 1f - (distance / radius);
								if (destructionChance > 0.5f)
									m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
								else if (destructionChance > 0.2f)
									m_subsystemTerrain.ChangeCell(x, y, z, 0, false);
							}
						}
					}
		}

		public void SpreadFire(Vector3 center, float fireChance, float fireDur)
		{
			if (m_subsystemFire == null || m_subsystemTerrain == null || fireChance <= 0) return;
			int centerX = (int)center.X, centerY = (int)center.Y, centerZ = (int)center.Z;
			int fireRadius = (int)MathUtils.Ceiling(BlockDamageRadius * 1.2f);
			float radiusSquared = fireRadius * fireRadius;

			for (int dx = -fireRadius; dx <= fireRadius; dx++)
				for (int dy = -fireRadius; dy <= fireRadius; dy++)
					for (int dz = -fireRadius; dz <= fireRadius; dz++)
					{
						float distanceSquared = dx * dx + dy * dy + dz * dz;
						if (distanceSquared <= radiusSquared)
						{
							int x = centerX + dx, y = centerY + dy, z = centerZ + dz;
							if (!m_subsystemFire.IsCellOnFire(x, y, z))
							{
								float distance = MathUtils.Sqrt(distanceSquared);
								float chance = fireChance * (1f - (distance / fireRadius));
								if (m_random.Float(0f, 1f) < chance)
								{
									int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
									int blockId = Terrain.ExtractContents(cellValue);
									if (blockId != 0)
									{
										Block block = BlocksManager.Blocks[blockId];
										if (block.GetFireDuration(cellValue) > 0f)
											m_subsystemFire.SetCellOnFire(x, y, z, fireDur);
										else if (IsNextToAir(x, y, z))
											m_subsystemFire.SetCellOnFire(x, y + 1, z, fireDur * 0.5f);
									}
									else
									{
										m_subsystemFire.SetCellOnFire(x, y, z, fireDur);
									}
								}
							}
						}
					}
		}

		private bool IsNextToAir(int x, int y, int z)
		{
			if (m_subsystemTerrain == null) return false;
			return m_subsystemTerrain.Terrain.GetCellContents(x + 1, y, z) == 0 ||
					   m_subsystemTerrain.Terrain.GetCellContents(x - 1, y, z) == 0 ||
					   m_subsystemTerrain.Terrain.GetCellContents(x, y + 1, z) == 0 ||
					   m_subsystemTerrain.Terrain.GetCellContents(x, y - 1, z) == 0 ||
					   m_subsystemTerrain.Terrain.GetCellContents(x, y, z + 1) == 0 ||
					   m_subsystemTerrain.Terrain.GetCellContents(x, y, z - 1) == 0;
		}

		// ---------- Explosión Veneno ----------
		public void CreatePoisonExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, poisonIntensityMult = 1f, poisonRadiusMult = 1f;
			float lureRange = 25f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; poisonIntensityMult = 0.3f; poisonRadiusMult = 0.7f; lureRange = 8f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; poisonIntensityMult = 0.5f; poisonRadiusMult = 0.8f; lureRange = 15f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; poisonIntensityMult = 1.0f; poisonRadiusMult = 1.0f; lureRange = 25f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; poisonIntensityMult = 1.3f; poisonRadiusMult = 1.1f; lureRange = 35f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; poisonIntensityMult = 1.6f; poisonRadiusMult = 1.25f; lureRange = 45f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; poisonIntensityMult = 2.0f; poisonRadiusMult = 1.5f; lureRange = 65f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; poisonIntensityMult = 3.0f; poisonRadiusMult = 2.0f; lureRange = 120f; break;
			}

			float finalPressure = ExplosionPressure * pressureMult;
			float finalPoisonIntensity = PoisonIntensity * poisonIntensityMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (m_subsystemPoisonExplosions != null)
			{
				m_subsystemPoisonExplosions.AddPoisonExplosion(x, y, z, finalPressure, finalPoisonIntensity, false);
			}
			else
			{
				CreatePoisonPressureEffect(position);
				float finalPoisonRadius = PoisonRadius * poisonRadiusMult;
				InfectNearbyEntities(position, finalPoisonIntensity, finalPoisonRadius);
			}

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 20f, lureRange);
		}

		public void CreatePoisonPressureEffect(Vector3 center)
		{
			if (m_subsystemBodies == null) return;

			float radius = CloudRadius;
			float pressure = ExplosionPressure;

			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;

				Vector3 bodyPos = body.Position;
				float distance = Vector3.Distance(bodyPos, center);

				if (distance <= radius && distance > 0.5f)
				{
					float forceMultiplier = 1f - (distance / radius);
					Vector3 direction = Vector3.Normalize(bodyPos - center);

					float force = pressure * forceMultiplier * 3f;
					body.ApplyImpulse(direction * force);
					body.ApplyImpulse(new Vector3(0f, force * 0.3f, 0f));
				}
			}
		}

		public void InfectNearbyEntities(Vector3 center, float poisonIntensity, float poisonRadius)
		{
			if (m_subsystemBodies == null || poisonRadius <= 0) return;

			float radiusSquared = poisonRadius * poisonRadius;

			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;

				Vector3 offset = body.Position - center;
				float distanceSquared = offset.LengthSquared();

				if (distanceSquared <= radiusSquared)
				{
					float distance = MathUtils.Sqrt(distanceSquared);
					float intensityMultiplier = 1f - (distance / poisonRadius);
					float finalIntensity = poisonIntensity * intensityMultiplier;

					ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
					if (creature != null)
					{
						ComponentPoisonInfected poisonInfected = body.Entity.FindComponent<ComponentPoisonInfected>();
						if (poisonInfected != null)
						{
							if (!poisonInfected.IsInfected)
								poisonInfected.StartInfect(finalIntensity);
							else
								poisonInfected.m_InfectDuration = MathUtils.Max(poisonInfected.m_InfectDuration, finalIntensity);
						}
					}
				}
			}
		}

		// ---------- Explosión Congelada ----------
		private void CreateFrozenExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, fluDurationMult = 1f;
			float lureRange = 15f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; fluDurationMult = 0.4f; lureRange = 5f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; fluDurationMult = 0.5f; lureRange = 10f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; fluDurationMult = 1.0f; lureRange = 15f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; fluDurationMult = 1.2f; lureRange = 22f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; fluDurationMult = 1.5f; lureRange = 35f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; fluDurationMult = 2.0f; lureRange = 55f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; fluDurationMult = 3.0f; lureRange = 100f; break;
			}

			float finalPressure = FreezePressure * pressureMult;
			float finalFluDuration = FluDuration * fluDurationMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (m_subsystemFreezeExplosions != null)
				m_subsystemFreezeExplosions.AddFreezeExplosion(x, y, z, finalPressure, finalFluDuration, NoExplosionSound);

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 10f, lureRange);
		}

		// ==================== Utilidades comunes ====================
		private ComponentCreature GetTarget()
		{
			if (m_componentZombieChaseBehavior != null && m_componentZombieChaseBehavior.Target != null)
				return m_componentZombieChaseBehavior.Target;
			if (m_componentNewChaseBehavior != null && m_componentNewChaseBehavior.Target != null)
				return m_componentNewChaseBehavior.Target;
			if (m_componentChaseBehavior != null && m_componentChaseBehavior.Target != null)
				return m_componentChaseBehavior.Target;
			return null;
		}

		private bool IsTargetInAttackRange(ComponentBody target)
		{
			if (target == null) return false;
			if (IsBodyInAttackRange(target)) return true;
			if (target.ParentBody != null && IsTargetInAttackRange(target.ParentBody)) return true;
			if (target.StandingOnBody != null && target.StandingOnBody.Position.Y < target.Position.Y && IsTargetInAttackRange(target.StandingOnBody)) return true;
			return false;
		}

		private bool IsBodyInAttackRange(ComponentBody target)
		{
			BoundingBox myBox = m_componentBody.BoundingBox;
			BoundingBox targetBox = target.BoundingBox;
			Vector3 myCenter = 0.5f * (myBox.Min + myBox.Max);
			Vector3 delta = 0.5f * (targetBox.Min + targetBox.Max) - myCenter;
			float distance = delta.Length();
			if (distance <= 0f) return false;
			Vector3 dir = delta / distance;
			float combinedWidthX = 0.5f * (myBox.Max.X - myBox.Min.X + targetBox.Max.X - targetBox.Min.X);
			float combinedHeightY = 0.5f * (myBox.Max.Y - myBox.Min.Y + targetBox.Max.Y - targetBox.Min.Y);
			if (MathF.Abs(delta.Y) < combinedHeightY * 0.99f)
			{
				if (distance < combinedWidthX + 0.99f && Vector3.Dot(dir, m_componentBody.Matrix.Forward) > 0.25f)
					return true;
			}
			else if (distance < combinedHeightY + 0.3f && MathF.Abs(Vector3.Dot(dir, Vector3.UnitY)) > 0.8f)
			{
				return true;
			}
			return false;
		}

		private void RestoreVictimMaxSpeed()
		{
			if (m_currentVictimBody != null)
			{
				m_currentVictimBody.MaxSpeed = m_originalMaxSpeed;
				m_currentVictimBody = null;
			}
		}

		private void StopAttackBehaviors()
		{
			if (m_componentChaseBehavior != null && m_componentChaseBehavior.IsActive)
				m_componentChaseBehavior.StopAttack();
			if (m_componentNewChaseBehavior != null && m_componentNewChaseBehavior.IsActive)
				m_componentNewChaseBehavior.StopAttack();
			if (m_componentZombieChaseBehavior != null && m_componentZombieChaseBehavior.IsActive)
				m_componentZombieChaseBehavior.StopAttack();
		}

		private void StopVictimChaseBehaviors(ComponentCreature victim)
		{
			var chase = victim.Entity.FindComponent<ComponentChaseBehavior>();
			if (chase != null && chase.IsActive) chase.StopAttack();
			var newChase = victim.Entity.FindComponent<ComponentNewChaseBehavior>();
			if (newChase != null && newChase.IsActive) newChase.StopAttack();
			var zombieChase = victim.Entity.FindComponent<ComponentZombieChaseBehavior>();
			if (zombieChase != null && zombieChase.IsActive) zombieChase.StopAttack();
		}

		public override void OnEntityRemoved()
		{
			base.OnEntityRemoved();

			if (AbilityType == SpecialInfectedType.Boomer && !PreventExplosion && !m_boomerExploded && m_componentBody != null)
			{
				switch (m_boomerExplosionType)
				{
					case BoomerExplosionType.Normal: CreateNormalExplosion(); break;
					case BoomerExplosionType.Fire: CreateFireExplosion(); break;
					case BoomerExplosionType.Poison: CreatePoisonExplosion(); break;
					case BoomerExplosionType.Frozen: CreateFrozenExplosion(); break;
				}
			}
		}

		public override void Dispose()
		{
			RestoreVictimMaxSpeed();
			// Tank: limpieza del estado de combate (restaurar MaxSpeed si murió a mitad de
			// una embestida y quitar la suscripción al evento de daño)
			if (AbilityType == SpecialInfectedType.Tank)
			{
				EndChargeSpeedBoost();
				if (m_componentHealth != null)
					m_componentHealth.Injured -= OnTankInjured;
			}
			base.Dispose();
		}
	}
}
