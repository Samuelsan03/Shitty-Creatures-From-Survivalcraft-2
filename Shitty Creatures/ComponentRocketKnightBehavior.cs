using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentRocketKnightBehavior : ComponentBehavior, IUpdateable
	{
		public enum RocketKnight
		{
			Sparkster,
			AxelGear
		}

		public enum RocketMove
		{
			Slash,
			Projectile,
			Charge,
			Dash,
			RocketKick,
			Spin,
			ParryCounter,
			Teleport
		}

		// ===== EFECTO DE ESPADA =====
		// BUG FIX (duplicado de sword.index): antes había un "int SwordBlockIndex"
		// que replicaba el valor de SparksterSwordBlock.Index / AxelGearSwordBlock.Index
		// (campos estáticos seteados por reflexión en BlocksManager.AllocateBlock).
		// Ahora guardamos el Type real del Block y resolvemos el índice UNA vez en
		// Load() vía BlocksManager.GetBlockIndex(...). Fuente única de verdad.
		public struct SwordEffect
		{
			public string EffectName;
			public float ProjectileRange;
			public float ProjectileDamageMultiplier;
			public float BurnDuration;
			public float DashSpeed;
			public float ChargeTime;
			public float SlashDamageMultiplier;
			public float SpinDamageMultiplier;
			// Block (MacheteBlock recoloreado) que se usa como espada.
			public Type SwordBlockType;
			public Color SwordColor;
			public Color ChargeColor;
			public Color TeleportColor;
			public float JetpackFlySpeed;
		}

		// ===== DICCIONARIO (lazy: se construye en Load, cuando los Blocks ya existen) =====
		private static Dictionary<RocketKnight, SwordEffect> SwordEffects;

		private static Dictionary<RocketKnight, SwordEffect> BuildSwordEffects()
		{
			return new Dictionary<RocketKnight, SwordEffect>
			{
				{
					RocketKnight.Sparkster,
					new SwordEffect
					{
						EffectName = "EnergySlash",
						ProjectileRange = 9f,
						ProjectileDamageMultiplier = 1f,
						BurnDuration = 0f,
						DashSpeed = 18f,
						ChargeTime = 0.9f,
						SlashDamageMultiplier = 1f,
						SpinDamageMultiplier = 1.2f,
						SwordBlockType = typeof(SparksterSwordBlock),
						SwordColor = new Color(120, 200, 255),
						ChargeColor = new Color(255, 180, 40),
						TeleportColor = new Color(120, 200, 255),
						JetpackFlySpeed = 8f
					}
				},
				{
					RocketKnight.AxelGear,
					new SwordEffect
					{
						EffectName = "FireSlash",
						ProjectileRange = 10f,
						ProjectileDamageMultiplier = 1.15f,
						BurnDuration = 2f,
						DashSpeed = 21f,
						ChargeTime = 0.7f,
						SlashDamageMultiplier = 1.3f,
						SpinDamageMultiplier = 1.4f,
						SwordBlockType = typeof(AxelGearSwordBlock),
						SwordColor = new Color(190, 90, 255),
						ChargeColor = new Color(255, 90, 20),
						TeleportColor = new Color(220, 180, 255),
						JetpackFlySpeed = 9.5f
					}
				}
			};
		}

		// ===== PUBLICAS =====
		public UpdateOrder UpdateOrder => UpdateOrder.Default;
		public override float ImportanceLevel => m_importanceLevel;
		public string CurrentEffect => m_effect.EffectName;
		public int CurrentSwordBlockIndex => m_swordBlockIndex;
		public Color CurrentSwordColor => m_effect.SwordColor;
		public string CurrentSwordBlockName => m_effect.SwordBlockType != null ? m_effect.SwordBlockType.Name : null;
		public bool HasSword => m_hasSword;
		public bool IsGoldArmor => m_isGold;
		public RocketMove CurrentMove => m_currentMove;
		public string CurrentState => m_stateMachine.CurrentState;
		public bool IsInSpecialMove => CurrentState == "Charging" || CurrentState == "Dashing" || CurrentState == "Spinning" || CurrentState == "Parrying" || CurrentState == "Teleporting";

		// ===== PARAMETROS =====
		public RocketKnight KnightType = RocketKnight.Sparkster;
		public float SwordSlashRange = 2.2f;
		public float SpinRange = 2f;
		public float RocketDashDuration = 0.35f;
		public float RocketDashCooldown = 3f;
		public float SwordProjectileCooldown = 1.1f;
		public float SwordSlashCooldown = 0.65f;
		public float SpinCooldown = 4f;
		public float ParryCooldown = 6f;
		public float ParryWindow = 0.45f;
		public float TeleportCooldown = 12f;
		public float GoldArmorDuration = 12f;
		public int DashesForGoldArmor = 3;

		// ===== PRIVADOS - SUBSYSTEMS / COMPONENTS =====
		private SubsystemTime m_subsystemTime;
		private ComponentCreature m_componentCreature;
		private ComponentBody m_componentBody;
		private ComponentMiner m_componentMiner;
		private ComponentHealth m_componentHealth;
		private ComponentNewChaseBehavior m_componentChase;
		private ComponentCreatureModel m_componentModel;
		private ComponentPathfinding m_componentPathfinding;
		private SubsystemParticles m_subsystemParticles;
		private RocketKnightParticleSystem m_particleSystem;
		private float m_jetpackFlySpeed;
		private float m_originalFlySpeed;
		private bool m_hasOriginalFlySpeed;

		// ===== PRIVADOS - ESTADO =====
		private RocketKnight m_knight = RocketKnight.Sparkster;
		private SwordEffect m_effect;
		// BUG FIX (duplicado de sword.index): único lugar donde se guarda el
		// índice del Block espada. Se resuelve UNA vez desde m_effect.SwordBlockType
		// usando BlocksManager.GetBlockIndex(...). -1 = no encontrado (sin ataques).
		private int m_swordBlockIndex = -1;
		private StateMachine m_stateMachine = new StateMachine();
		private Random m_random = new Random();
		private float m_dt;
		private float m_importanceLevel;
		private RocketMove m_currentMove = RocketMove.Slash;

		private float m_chargeTimer;
		private float m_dashTimer;
		private float m_recoverTimer;
		private float m_spinTimer;
		private float m_parryTimer;
		private float m_slashCooldown;
		private float m_projectileCooldown;
		private float m_dashCooldown;
		private float m_spinCooldown;
		private float m_parryCooldown;
		private float m_teleportCooldown;
		private bool m_isCounterDash;

		private ComponentCreature m_burnTarget;
		private float m_burnTimer;
		private float m_burnTick;

		private int m_successfulDashes;
		private bool m_isGold;
		private bool m_hasSword;
		private float m_goldTimer;
		private double m_lastMinerHitTime = -100.0;
		private bool m_spinHitDone;
		private float m_globalHitCooldown;
		// BALANCE ANTI ONE-SHOT: la vida en SC2 va de 0 a 1 y Injure divide por AttackResilience.
		// Sin tope, AttackPower x 2.0 x dorado 1.5 = 3x ya mataba. Ningun golpe directo puede quitar mas que esto.

		// ===== LOAD =====
		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_componentBody = Entity.FindComponent<ComponentBody>(true);
			m_componentMiner = Entity.FindComponent<ComponentMiner>(true);
			m_componentHealth = Entity.FindComponent<ComponentHealth>(true);
			m_componentChase = Entity.FindComponent<ComponentNewChaseBehavior>();
			m_componentModel = Entity.FindComponent<ComponentCreatureModel>();
			m_componentPathfinding = Entity.FindComponent<ComponentPathfinding>();
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			if (m_subsystemParticles != null)
			{
				m_particleSystem = new RocketKnightParticleSystem();
				m_subsystemParticles.AddParticleSystem(m_particleSystem, false);
			}

			// BUG FIX (crítico — NullReferenceException del log):
			// inicializar SwordEffects ANTES de indexarlo.
			if (SwordEffects == null)
			{
				SwordEffects = BuildSwordEffects();
			}

			// BUG FIX: leer RocketKnightType (no "KnightType") desde el XDB.
			KnightType = valuesDictionary.GetValue<RocketKnight>("RocketKnightType", KnightType);
			m_knight = KnightType;
			m_effect = SwordEffects[m_knight];

			// BUG FIX (duplicado de sword.index): resolver el índice del Block
			// espada UNA vez aquí, con BlocksManager.GetBlockIndex(Type). Ya no
			// se replica en múltiples sitios con "if (x < 0) x = mismo valor".
			// -1 = no encontrado (la entidad igual carga; sin espada no ataca).
			m_swordBlockIndex = BlocksManager.GetBlockIndex(m_effect.SwordBlockType, false);
			if (m_swordBlockIndex < 0)
			{
				Log.Warning("ComponentRocketKnightBehavior: no se encontró el Block espada <" +
							m_effect.SwordBlockType.Name + "> para " + m_knight + ". El caballero no atacará.");
			}

			// BUG FIX: leer overrides del XDB (antes se ignoraban).
			SwordSlashRange = valuesDictionary.GetValue<float>("SwordSlashRange", SwordSlashRange);
			SpinRange = valuesDictionary.GetValue<float>("SpinRange", SpinRange);
			RocketDashDuration = valuesDictionary.GetValue<float>("RocketDashDuration", RocketDashDuration);
			RocketDashCooldown = valuesDictionary.GetValue<float>("RocketDashCooldown", RocketDashCooldown);
			SwordProjectileCooldown = valuesDictionary.GetValue<float>("SwordProjectileCooldown", SwordProjectileCooldown);
			SwordSlashCooldown = valuesDictionary.GetValue<float>("SwordSlashCooldown", SwordSlashCooldown);
			SpinCooldown = valuesDictionary.GetValue<float>("SpinCooldown", SpinCooldown);
			ParryCooldown = valuesDictionary.GetValue<float>("ParryCooldown", ParryCooldown);
			ParryWindow = valuesDictionary.GetValue<float>("ParryWindow", ParryWindow);
			TeleportCooldown = valuesDictionary.GetValue<float>("TeleportCooldown", TeleportCooldown);
			GoldArmorDuration = valuesDictionary.GetValue<float>("GoldArmorDuration", GoldArmorDuration);
			DashesForGoldArmor = valuesDictionary.GetValue<int>("DashesForGoldArmor", DashesForGoldArmor);

			m_jetpackFlySpeed = m_effect.JetpackFlySpeed;
			if (m_componentCreature != null && m_componentCreature.ComponentLocomotion != null)
			{
				if (!m_hasOriginalFlySpeed)
				{
					m_originalFlySpeed = m_componentCreature.ComponentLocomotion.FlySpeed;
					m_hasOriginalFlySpeed = true;
				}
				if (m_componentCreature.ComponentLocomotion.FlySpeed < m_jetpackFlySpeed)
				{
					m_componentCreature.ComponentLocomotion.FlySpeed = m_jetpackFlySpeed;
				}
			}

			SetupStateMachine();
		}

		// ===== STATE MACHINE =====
		private void SetupStateMachine()
		{
			m_stateMachine.AddState("Idle", () =>
			{
				m_importanceLevel = 0f;
				m_currentMove = RocketMove.Slash;
				IsActive = false;
			},
			() =>
			{
				ComponentCreature target = GetTarget();
				if (target != null && m_componentHealth.Health > 0f)
				{
					m_stateMachine.TransitionTo("Combat");
				}
			}, null);

			m_stateMachine.AddState("Combat", () =>
			{
				IsActive = true;
				m_importanceLevel = 0f;
			},
			() =>
			{
				ComponentCreature target = GetTarget();
				if (target == null || m_componentHealth.Health <= 0f || !m_hasSword)
				{
					m_stateMachine.TransitionTo("Idle");
					return;
				}

				float dist = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

				if (m_knight == RocketKnight.AxelGear && m_teleportCooldown <= 0f && (dist > 8f || m_componentHealth.Health < 0.35f)) // ANTES 35f: Health va de 0 a 1, asi que siempre era true y teletransportaba hasta pegado))
				{
					m_stateMachine.TransitionTo("Teleporting");
					return;
				}

				if (dist <= SpinRange && m_spinCooldown <= 0f)
				{
					m_stateMachine.TransitionTo("Spinning");
					return;
				}

				if (m_knight == RocketKnight.AxelGear && m_parryCooldown <= 0f && dist <= SwordSlashRange + 0.3f && IsTargetInFront(target))
				{
					m_stateMachine.TransitionTo("Parrying");
					return;
				}

				if (dist >= 4f && dist <= 14f && m_dashCooldown <= 0f)
				{
					m_stateMachine.TransitionTo("Charging");
					return;
				}

				if (dist <= SwordSlashRange)
				{
					TrySwordSlash(target);
				}
				else if (dist <= m_effect.ProjectileRange)
				{
					TrySwordProjectile(target);
				}
				// ✅ FALLBACK (ahora sí: target y dist están en scope)
				// Si estamos lejos y el dash no está listo, aseguramos que el
				// jetpack siga acercándonos aunque UpdateJetpackFlight haya
				// reseteado por algún motivo. No hace falta SetDestination:
				// UpdateJetpackFlight ya vuela hacia el target.
				if (dist > 14f && m_dashCooldown > 0f
					&& m_componentCreature != null
					&& m_componentCreature.ComponentLocomotion != null)
				{
					Vector3 toT = target.ComponentBody.Position - m_componentBody.Position;
					toT.Y = 0f;
					if (toT.LengthSquared() > 0.001f)
					{
						toT = Vector3.Normalize(toT);
						m_componentCreature.ComponentLocomotion.FlyOrder = toT;
					}
				}
			}, null);

			m_stateMachine.AddState("Charging", () =>
			{
				m_currentMove = RocketMove.Charge;
				m_importanceLevel = 250f;
				IsActive = true;
				float charge = m_effect.ChargeTime;
				if (m_isGold) charge *= 0.5f;
				m_chargeTimer = charge;
				if (m_componentCreature.ComponentLocomotion != null)
				{
					m_componentCreature.ComponentLocomotion.WalkOrder = null;
				}
			},
			() =>
			{
				ComponentCreature target = GetTarget();
				if (target == null || m_componentHealth.Health <= 0f)
				{
					m_stateMachine.TransitionTo("Idle");
					return;
				}
				SpawnChargeEffect();
				m_chargeTimer -= m_dt;
				if (m_chargeTimer <= 0f)
				{
					m_stateMachine.TransitionTo("Dashing");
				}
			}, null);

			m_stateMachine.AddState("Dashing", () =>
			{
				// ANIMACION: Axel no hace Rocket Burst con espada, hace su Rocket Kick
				// (patada con jetpack, su firma en RKA). Mismo estado/dano, distinto CurrentMove
				// para que HUD/debug y el modelo sepan que animar.
				m_currentMove = m_knight == RocketKnight.AxelGear ? RocketMove.RocketKick : RocketMove.Dash;
				m_importanceLevel = 250f;
				IsActive = true;
				m_dashTimer = RocketDashDuration;
			},
			() =>
			{
				ComponentCreature target = GetTarget();
				if (target == null || m_componentHealth.Health <= 0f)
				{
					m_stateMachine.TransitionTo("Idle");
					return;
				}
				StopMovement();
				m_dashTimer -= m_dt;
				SpawnDashTrailEffect();

				Vector3 dir = target.ComponentBody.Position - m_componentBody.Position;
				dir.Y = 0f;
				if (dir.LengthSquared() > 0.001f) dir = Vector3.Normalize(dir);
				else
				{
					dir = m_componentBody.Matrix.Forward;
					dir.Y = 0f;
					dir = Vector3.Normalize(dir);
				}
				float speed = m_effect.DashSpeed * (m_isGold ? 1.3f : 1f);
				if (m_componentCreature != null && m_componentCreature.ComponentLocomotion != null)
				{
					m_componentCreature.ComponentLocomotion.FlySpeed = speed;
					m_componentCreature.ComponentLocomotion.FlyOrder = dir;
				}
				m_componentBody.Velocity = new Vector3(dir.X * speed, 2f, dir.Z * speed);

				float dist = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
				if (dist <= 2.2f)
				{
					float mult = m_isCounterDash ? 1.45f : 1.3f; // ANTES 2.0 / 1.8: con dorado era 3.0x = one-shot. El tope de HitWithMultiplier (38%) lo refuerza.
					if (IsTargetInFront(target) && HitWithMultiplier(target, mult, 0.38f))
					{
						PushTarget(target, dir, m_isCounterDash ? 18f : 12f);
						m_successfulDashes++;
						TryActivateGoldArmor();
						m_slashCooldown = MathUtils.Max(m_slashCooldown, 0.45f);
						m_projectileCooldown = MathUtils.Max(m_projectileCooldown, 0.45f);
						m_dashTimer = 0f; // solo se consume el dash si pego; si el global cooldown lo freno, sigue dasheando hasta que expire
					}
				}

				if (m_dashTimer <= 0f)
				{
					m_dashCooldown = RocketDashCooldown;
					m_isCounterDash = false;
					m_stateMachine.TransitionTo("Recovering");
				}
			}, null);

			m_stateMachine.AddState("Spinning", () =>
			{
				m_currentMove = RocketMove.Spin;
				m_importanceLevel = 250f;
				IsActive = true;
				m_spinTimer = 0.4f;
				// BUG FIX: reset del flag al entrar para garantizar 1 solo golpe.
				m_spinHitDone = false;
			},
			() =>
			{
				ComponentCreature target = GetTarget();
				if (target == null || m_componentHealth.Health <= 0f)
				{
					m_stateMachine.TransitionTo("Idle");
					return;
				}
				// BUG FIX (multi-golpe a alto FPS): antes era "if (m_spinTimer >= 0.39f)"
				// con ventana de 0.01s → a 120/240 Hz pegaba 2–3 veces. Ahora el flag
				// m_spinHitDone garantiza UN solo HitWithMultiplier por spin.
				if (!m_spinHitDone)
				{
					// ANTES: se marcaba done aunque el golpe fallara. Ahora reintenta cada frame
					// mientras dure el spin (0.4s) por si el global cooldown lo freno.
					if (!HitWithMultiplier(target, m_effect.SpinDamageMultiplier, 0.30f)) return;
					m_spinHitDone = true;
					m_slashCooldown = MathUtils.Max(m_slashCooldown, 0.45f);
					m_projectileCooldown = MathUtils.Max(m_projectileCooldown, 0.45f);
					SpawnSpinEffect();
					if (m_knight == RocketKnight.AxelGear)
					{
						Vector3 fwd = m_componentBody.Matrix.Forward;
						fwd.Y = 0f;
						if (fwd.LengthSquared() > 0.001f)
						{
							fwd = Vector3.Normalize(fwd);
							m_componentBody.Velocity = new Vector3(fwd.X * 6f, 1f, fwd.Z * 6f);
						}
					}
				}
				m_spinTimer -= m_dt;
				if (m_spinTimer <= 0f)
				{
					m_spinCooldown = SpinCooldown;
					m_stateMachine.TransitionTo("Recovering");
				}
			}, null);

			m_stateMachine.AddState("Parrying", () =>
			{
				m_currentMove = RocketMove.ParryCounter;
				m_importanceLevel = 250f;
				IsActive = true;
				m_parryTimer = ParryWindow;
			},
			() =>
			{
				ComponentCreature target = GetTarget();
				if (target == null || m_componentHealth.Health <= 0f)
				{
					m_stateMachine.TransitionTo("Idle");
					return;
				}
				StopMovement();
				m_parryTimer -= m_dt;
				float dist = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
				if (dist > 3.5f)
				{
					m_parryCooldown = 2f;
					m_stateMachine.TransitionTo("Recovering");
					return;
				}
				if (dist <= SwordSlashRange && IsTargetInFront(target))
				{
					SpawnParryEffect();
					m_isCounterDash = true;
					m_parryCooldown = ParryCooldown;
					m_stateMachine.TransitionTo("Dashing");
					return;
				}
				if (m_parryTimer <= 0f)
				{
					m_parryCooldown = 2f;
					m_stateMachine.TransitionTo("Recovering");
				}
			}, null);

			m_stateMachine.AddState("Teleporting", () =>
			{
				m_currentMove = RocketMove.Teleport;
				m_importanceLevel = 250f;
				IsActive = true;
			},
			() =>
			{
				ComponentCreature target = GetTarget();
				if (target == null || m_componentHealth.Health <= 0f)
				{
					m_stateMachine.TransitionTo("Idle");
					return;
				}
				Vector3 targetFwd = target.ComponentBody.Matrix.Forward;
				targetFwd.Y = 0f;
				if (targetFwd.LengthSquared() > 0.001f) targetFwd = Vector3.Normalize(targetFwd);
				SpawnTeleportEffect(m_componentBody.Position);
				Vector3 behind = target.ComponentBody.Position - targetFwd * 2f;
				behind.Y = target.ComponentBody.Position.Y + 0.2f;
				m_componentBody.Position = behind;
				m_componentBody.Velocity = Vector3.Zero;
				SpawnTeleportEffect(behind);
				TriggerAttackAnimation(); // ANIMACION: reaparece con espada en alto (rayo + slash)
				m_teleportCooldown = TeleportCooldown;
				m_slashCooldown = MathUtils.Max(m_slashCooldown, 0.4f); // ANTES: al aparecer pegaba al instante
				m_projectileCooldown = MathUtils.Max(m_projectileCooldown, 0.4f);
				m_globalHitCooldown = MathUtils.Max(m_globalHitCooldown, 0.25f);
				m_stateMachine.TransitionTo("Combat");
			}, null);

			m_stateMachine.AddState("Recovering", () =>
			{
				m_importanceLevel = 0f;
				m_recoverTimer = 0.5f;
			},
			() =>
			{
				m_recoverTimer -= m_dt;
				if (m_recoverTimer <= 0f)
				{
					ComponentCreature target = GetTarget();
					if (target == null || m_componentHealth.Health <= 0f)
						m_stateMachine.TransitionTo("Idle");
					else
						m_stateMachine.TransitionTo("Combat");
				}
			}, null);

			m_stateMachine.TransitionTo("Idle");
		}

		// ===== UPDATE =====
		public virtual void Update(float dt)
		{
			m_dt = dt;
			if (m_componentCreature == null || m_componentHealth == null) return;

			if (m_componentHealth.Health <= 0f)
			{
				m_importanceLevel = 0f;
				IsActive = false;
				if (m_particleSystem != null) m_particleSystem.Stopped = true;
				ClearAnimationOrders();
				ReleaseJetpack();
				return;
			}

			m_hasSword = HasSwordInInventory();
			if (!m_hasSword)
			{
				m_importanceLevel = 0f;
				IsActive = false;
				m_isGold = false;
				m_burnTarget = null;
				m_burnTimer = 0f;
				if (m_stateMachine.CurrentState != "Idle")
				{
					m_stateMachine.TransitionTo("Idle");
				}
				ClearAnimationOrders();
				ReleaseJetpack();
				return;
			}

			if (m_slashCooldown > 0f) m_slashCooldown -= dt;
			if (m_projectileCooldown > 0f) m_projectileCooldown -= dt;
			if (m_dashCooldown > 0f) m_dashCooldown -= dt;
			if (m_spinCooldown > 0f) m_spinCooldown -= dt;
			if (m_parryCooldown > 0f) m_parryCooldown -= dt;
			if (m_teleportCooldown > 0f) m_teleportCooldown -= dt;
			if (m_globalHitCooldown > 0f) m_globalHitCooldown -= dt;

			if (m_isGold)
			{
				m_goldTimer -= dt;
				if (m_goldTimer <= 0f) m_isGold = false;
			}
			if (m_isGold) SpawnGoldAmbientEffect();

			UpdateBurn(dt);

			if (GetTarget() != null || m_stateMachine.CurrentState != "Idle")
			{
				UpdateJetpackFlight();
			}
			else
			{
				ReleaseJetpack();
			}

			m_stateMachine.Update();
			UpdateAnimation(); // ANIMACION: despues de la state machine, con el estado final de este frame
		}

		// ===== MOVES =====
		private bool TrySwordSlash(ComponentCreature target)
		{
			if (target == null || m_slashCooldown > 0f) return false;
			if (!TryHitWithMultiplier(target, m_effect.SlashDamageMultiplier)) return false;
			m_currentMove = RocketMove.Slash;
			m_slashCooldown = m_knight == RocketKnight.AxelGear ? SwordSlashCooldown + 0.15f : SwordSlashCooldown;
			m_projectileCooldown = MathUtils.Max(m_projectileCooldown, 0.3f); // ANTES: Slash y Proyectil podian entrar casi juntos
			SpawnSlashEffect(target);
			TriggerAttackAnimation(); // ANIMACION: swing de espada (PunchPhase en HumanModel)
			return true;
		}

		private bool TrySwordProjectile(ComponentCreature target)
		{
			if (target == null || m_projectileCooldown > 0f) return false;
			if (!TryHitWithMultiplier(target, m_effect.ProjectileDamageMultiplier)) return false;
			m_currentMove = RocketMove.Projectile;
			if (m_effect.BurnDuration > 0f)
			{
				m_burnTarget = target;
				m_burnTimer = m_effect.BurnDuration;
				m_burnTick = 0f;
			}
			m_projectileCooldown = SwordProjectileCooldown;
			m_slashCooldown = MathUtils.Max(m_slashCooldown, 0.3f);
			SpawnProjectileEffect(target);
			TriggerAttackAnimation(); // ANIMACION: Burst Shot - swing que suelta el proyectil
			return true;
		}

		private void TryActivateGoldArmor()
		{
			if (m_knight != RocketKnight.Sparkster) return;
			if (m_isGold) return;
			if (m_successfulDashes >= DashesForGoldArmor)
			{
				m_isGold = true;
				m_goldTimer = GoldArmorDuration;
				m_successfulDashes = 0;
				SpawnGoldBurstEffect();
			}
		}

		private void UpdateBurn(float dt)
		{
			if (m_burnTarget == null || m_burnTimer <= 0f)
			{
				m_burnTarget = null;
				return;
			}
			m_burnTimer -= dt;
			m_burnTick -= dt;
			if (m_burnTick <= 0f && m_burnTarget.ComponentHealth != null && m_burnTarget.ComponentHealth.Health > 0f)
			{
				float dist = Vector3.Distance(m_componentBody.Position, m_burnTarget.ComponentBody.Position);
				if (dist <= m_effect.ProjectileRange + 2f)
				{
					float burnDamage = CappedDamageAmount(m_burnTarget, 0.05f); // ANTES AttackPower x 0.25 por tick = +1.0x en 2s. Ahora 5% por tick, 20% total, sin dorado
					m_burnTarget.ComponentHealth.Injure(burnDamage, m_componentCreature, false, "FireSlash");
					SpawnBurnEffect(m_burnTarget);
				}
				m_burnTick = 0.5f;
			}
			if (m_burnTimer <= 0f) m_burnTarget = null;
		}

		// ===== ANIMACIONES =====
		// En los juegos originales CADA movimiento tiene su animacion con sprites:
		// Slash (swing), Burst Shot (swing + proyectil), Charge (espada en alto /
		// agachado cargando jetpack), Rocket Burst (espada al frente, cuerpo
		// horizontal), Burst Vortex / Spinning Slash (giro en el sitio con la
		// espada como sierra, ~1s, refleja bombas), Burst Drill (giro como
		// taladro mientras avanza, doble dano), Rocket Kick de Axel (patada
		// con jetpack), Parry/Guard de Axel (bloquea de frente y contraataca),
		// Teleport de Axel (desaparece con explosion de rayo y reaparece).
		// En Survivalcraft NO hay sprites: el modelo es procedural (huesos).
		// La unica via que ya existe es ComponentCreatureModel.AttackOrder ->
		// ComponentHumanModel lo consume como PunchPhase / PunchFactor
		// (alternando mano por PunchCounter) y ComponentCreatureModel.LookAtOrder
		// / AimHandAngleOrder para cabeza y guardia. No se inventa un sistema
		// nuevo ni se tocan huesos: se disparan esas ordenes en cada estado.
		// Nota: no existe canal de patada de pierna en HumanModel, asi que el
		// Rocket Kick de Axel se anima como thrust/drill con AttackOrder en
		// bucle + el empuje que ya tenia el Dash. El Burst Drill de Sparkster
		// es el mismo bucle (Dashing) con particulas de estela.
		private void TriggerAttackAnimation()
		{
			if (m_componentModel != null)
			{
				m_componentModel.AttackOrder = true;
			}
		}

		private void ClearAnimationOrders()
		{
			if (m_componentModel == null) return;
			m_componentModel.AttackOrder = false;
			m_componentModel.LookAtOrder = null;
			m_componentModel.AimHandAngleOrder = 0f;
		}

		private void UpdateAnimation()
		{
			if (m_componentModel == null) return;
			if (m_componentHealth == null || m_componentHealth.Health <= 0f || !m_hasSword)
			{
				ClearAnimationOrders();
				return;
			}
			ComponentCreature target = GetTarget();
			string state = m_stateMachine.CurrentState;
			// Cabeza sigue al objetivo en combate: en el original ambos giran
			// para encarar antes de cada ataque. LookAtOrder lo hace gratis.
			if (target != null && (state == "Combat" || state == "Charging" || state == "Dashing" || state == "Spinning" || state == "Parrying"))
			{
				m_componentModel.LookAtOrder = target.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
			}
			else
			{
				m_componentModel.LookAtOrder = null;
			}
			if (state == "Spinning" || state == "Dashing")
			{
				// Burst Vortex (Spinning) y Rocket Burst / Drill / Rocket Kick
				// (Dashing): AttackOrder CADA frame. HumanModel lo consume y
				// resetea a false al final de su Update, asi que en bucle el
				// PunchPhase no para y se ve como giro / thrust continuo.
				// En un solo pulso se veria un unico punch y se cortaria.
				m_componentModel.AttackOrder = true;
				m_componentModel.AimHandAngleOrder = 0f;
			}
			else if (state == "Parrying")
			{
				// Guardia de Axel: espada en alto, sin bucle de punch.
				// AimHandAngleOrder levanta la mano en HumanModel.Animate().
				m_componentModel.AttackOrder = false;
				m_componentModel.AimHandAngleOrder = 1.2f;
			}
			else if (state == "Charging")
			{
				// Carga del jetpack: espada sostenida, sin punch. El brillo y
				// las particulas de SpawnChargeEffect ya muestran la carga,
				// como el gauge parpadeando en el original.
				m_componentModel.AttackOrder = false;
				m_componentModel.AimHandAngleOrder = 0.6f;
			}
			else
			{
				// Combat / Idle / Recovering / Teleporting: no forzar nada.
				// Los one-shot (Slash, Projectile, Teleport) ya pusieron su
				// AttackOrder en su momento, y HumanModel lo consume solo.
				m_componentModel.AimHandAngleOrder = 0f;
			}
		}

		// ===== JETPACK =====
		private void ReleaseJetpack()
		{
			if (m_componentCreature != null && m_componentCreature.ComponentLocomotion != null)
			{
				m_componentCreature.ComponentLocomotion.FlyOrder = null;
				if (m_hasOriginalFlySpeed)
				{
					m_componentCreature.ComponentLocomotion.FlySpeed = m_originalFlySpeed;
				}
			}
		}

		private void UpdateJetpackFlight()
		{
			if (m_componentCreature == null || m_componentCreature.ComponentLocomotion == null || m_componentBody == null) return;
			if (!m_hasSword)
			{
				ReleaseJetpack();
				return;
			}
			var locomotion = m_componentCreature.ComponentLocomotion;
			string state = m_stateMachine.CurrentState;
			if (state == "Dashing") return;

			locomotion.FlySpeed = m_jetpackFlySpeed;
			ComponentCreature target = GetTarget();
			Vector3 pos = m_componentBody.Position;
			if (target == null || target.ComponentBody == null)
			{
				ReleaseJetpack();
				return;
			}
			Vector3 targetPos = target.ComponentBody.Position;
			float desiredY = targetPos.Y + 1.6f;
			Vector3 toTarget = new Vector3(targetPos.X - pos.X, 0f, targetPos.Z - pos.Z);
			float distXZ = toTarget.Length();
			float dy2 = desiredY - pos.Y;
			Vector3 fly;
			if (distXZ > SwordSlashRange + 0.5f)
			{
				Vector3 horiz = toTarget / MathUtils.Max(distXZ, 0.001f);
				fly = new Vector3(horiz.X, Math.Clamp(dy2, -0.5f, 0.8f), horiz.Z);
			}
			else
			{
				fly = new Vector3(0f, Math.Clamp(dy2, -0.5f, 0.8f), 0f);
			}
			if (state == "Teleporting" || state == "Parrying" || state == "Charging" || state == "Spinning")
			{
				fly = new Vector3(0f, Math.Clamp(dy2, -0.5f, 0.8f), 0f);
			}
			locomotion.FlyOrder = fly;
			SpawnJetpackHoverEffect();
		}

		private void SpawnJetpackHoverEffect()
		{
			Vector3 back = BodyCenter() - BodyForward() * 0.3f + new Vector3(0f, -0.5f, 0f);
			Burst(back, m_effect.ChargeColor, 1, 0.2f, 0.25f, 1f, 0.15f, 0f, new Vector3(0f, -1f, 0f));
		}

		// ===== HELPERS DE POSICIÓN =====
		private Vector3 BodyCenter()
		{
			if (m_componentBody == null) return Vector3.Zero;
			return m_componentBody.Position + new Vector3(0f, 0.8f, 0f);
		}

		private Vector3 BodyForward()
		{
			if (m_componentBody == null) return new Vector3(0f, 0f, 1f);
			Vector3 fwd = m_componentBody.Matrix.Forward;
			fwd.Y = 0f;
			if (fwd.LengthSquared() < 0.001f) return new Vector3(0f, 0f, 1f);
			return Vector3.Normalize(fwd);
		}

		private void Burst(Vector3 center, Color color, int count, float size, float duration, float speed, float spread, float gravity, Vector3 bias)
		{
			if (m_particleSystem != null && !m_particleSystem.Stopped)
			{
				m_particleSystem.Burst(center, color, count, size, duration, speed, spread, gravity, bias);
			}
		}

		// ===== EFECTOS =====
		private void SpawnSlashEffect(ComponentCreature target)
		{
			Vector3 center = BodyCenter() + BodyForward() * 1f;
			Burst(center, m_effect.SwordColor, 10, 0.35f, 0.25f, 4f, 0.6f, 0f, BodyForward() * 2f);
			if (m_knight == RocketKnight.AxelGear)
			{
				Burst(center, new Color(255, 120, 20), 6, 0.3f, 0.3f, 3f, 0.5f, -1f, BodyForward() * 1f);
			}
		}

		private void SpawnProjectileEffect(ComponentCreature target)
		{
			if (target == null) return;
			Vector3 from = BodyCenter();
			Vector3 to = target.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
			Vector3 dir = to - from;
			if (dir.LengthSquared() < 0.001f) return;
			dir = Vector3.Normalize(dir);
			for (int i = 0; i < 8; i++)
			{
				Vector3 p = from + dir * (0.5f + i * 0.8f);
				Burst(p, m_effect.SwordColor, 2, 0.3f, 0.4f, 1f, 0.15f, 0f, dir * 3f);
			}
			if (m_knight == RocketKnight.AxelGear)
			{
				Burst(to, new Color(255, 120, 20), 6, 0.3f, 0.35f, 2f, 0.4f, -1f, Vector3.Zero);
			}
		}

		private void SpawnChargeEffect()
		{
			Vector3 back = BodyCenter() - BodyForward() * 0.7f + new Vector3(0f, -0.3f, 0f);
			Burst(back, m_effect.ChargeColor, 2, 0.25f, 0.3f, 2f, 0.2f, 0f, -BodyForward() * 3f + new Vector3(0f, -0.5f, 0f));
			Burst(back, m_effect.SwordColor, 1, 0.2f, 0.2f, 1f, 0.15f, 0f, -BodyForward() * 2f);
		}

		private void SpawnDashTrailEffect()
		{
			Vector3 center = BodyCenter() - BodyForward() * 0.5f;
			Burst(center, m_effect.SwordColor, 3, 0.3f, 0.35f, 1f, 0.25f, 0f, -BodyForward() * 2f);
			if (m_isGold)
			{
				Burst(center, new Color(255, 215, 0), 2, 0.25f, 0.3f, 1f, 0.2f, 0f, -BodyForward() * 1f);
			}
		}

		private void SpawnSpinEffect()
		{
			Vector3 center = BodyCenter();
			for (int i = 0; i < 12; i++)
			{
				float a = i * 6.28318f / 12f;
				Vector3 p = center + new Vector3((float)System.Math.Cos(a) * 1.2f, 0f, (float)System.Math.Sin(a) * 1.2f);
				Vector3 tangent = new Vector3((float)-System.Math.Sin(a), 0f, (float)System.Math.Cos(a));
				Burst(p, m_effect.SwordColor, 1, 0.35f, 0.3f, 1f, 0.1f, 0f, tangent * 4f);
			}
			if (m_knight == RocketKnight.AxelGear)
			{
				Burst(center, new Color(255, 120, 20), 6, 0.3f, 0.3f, 2f, 0.5f, -1f, BodyForward() * 2f);
			}
		}

		private void SpawnParryEffect()
		{
			Vector3 center = BodyCenter() + BodyForward() * 1f;
			Burst(center, new Color(255, 255, 200), 8, 0.25f, 0.3f, 5f, 0.2f, 3f, BodyForward() * 2f);
			Burst(center, new Color(255, 215, 0), 4, 0.2f, 0.25f, 3f, 0.15f, 3f, BodyForward() * 1f);
		}

		private void SpawnTeleportEffect(Vector3 pos)
		{
			Vector3 center = pos + new Vector3(0f, 0.8f, 0f);
			Burst(center, m_effect.TeleportColor, 12, 0.4f, 0.5f, 3f, 0.5f, 0f, new Vector3(0f, 1f, 0f));
			Burst(center, new Color(255, 255, 255), 4, 0.25f, 0.3f, 2f, 0.3f, 0f, new Vector3(0f, -1f, 0f));
		}

		private void SpawnGoldBurstEffect()
		{
			Burst(BodyCenter(), new Color(255, 215, 0), 20, 0.35f, 0.6f, 4f, 0.6f, -0.5f, Vector3.Zero);
			Burst(BodyCenter(), new Color(255, 255, 200), 8, 0.25f, 0.4f, 2f, 0.4f, 0f, Vector3.Zero);
		}

		private void SpawnGoldAmbientEffect()
		{
			Burst(BodyCenter(), new Color(255, 215, 0), 1, 0.25f, 0.5f, 1f, 0.5f, -0.5f, new Vector3(0f, 1f, 0f));
		}

		private void SpawnBurnEffect(ComponentCreature target)
		{
			if (target == null) return;
			Vector3 center = target.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
			Burst(center, new Color(255, 120, 20), 3, 0.3f, 0.4f, 1f, 0.3f, -1f, new Vector3(0f, 1.5f, 0f));
			Burst(center, new Color(255, 60, 0), 2, 0.25f, 0.35f, 1f, 0.25f, -1f, new Vector3(0f, 1f, 0f));
		}

		// ===== ESPADA EN INVENTARIO =====
		// BUG FIX (duplicado de sword.index): antes había
		//   int swordIndex = GetSwordBlockIndex();
		//   if (swordIndex < 0) swordIndex = m_effect.SwordBlockIndex;  ← mismo valor
		// Ahora solo m_swordBlockIndex, resuelto 1 vez en Load(). Sin duplicados.
		public bool HasSwordInInventory()
		{
			if (m_componentMiner == null || m_componentMiner.Inventory == null) return false;
			int swordIndex = m_swordBlockIndex;
			if (swordIndex < 0) return false;
			IInventory inventory = m_componentMiner.Inventory;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (inventory.GetSlotCount(i) <= 0) continue;
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == swordIndex) return true;
			}
			return false;
		}

		// ===== HELPERS =====
		private void StopMovement()
		{
			if (m_componentPathfinding != null) m_componentPathfinding.Stop();
			if (m_componentCreature != null && m_componentCreature.ComponentLocomotion != null)
			{
				m_componentCreature.ComponentLocomotion.WalkOrder = null;
			}
		}

		private bool CanMinerHit()
		{
			if (m_componentMiner == null || m_subsystemTime == null) return false;
			if (m_subsystemTime.GameTime - m_lastMinerHitTime < 0.25) return false; // ANTES 0.1: Slash+Proyectil entraban con 0.1s de diferencia
			return true;
		}

		private bool TryHitWithMultiplier(ComponentCreature target, float multiplier)
		{
			return TryHitWithMultiplier(target, multiplier, 0.30f);
		}

		private bool TryHitWithMultiplier(ComponentCreature target, float multiplier, float maxHealthLoss)
		{
			if (target == null || m_componentMiner == null || !m_hasSword) return false;
			if (!CanMinerHit()) return false;
			EnsureSwordActive();
			if (!HitWithMultiplier(target, multiplier, maxHealthLoss)) return false;
			m_lastMinerHitTime = m_subsystemTime.GameTime;
			return true;
		}

		private void EnsureSwordActive()
		{
			if (m_componentMiner == null || m_componentMiner.Inventory == null) return;
			int swordIndex = m_swordBlockIndex;
			if (swordIndex < 0) return;
			IInventory inventory = m_componentMiner.Inventory;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (inventory.GetSlotCount(i) <= 0) continue;
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == swordIndex)
				{
					if (inventory.ActiveSlotIndex != i) inventory.ActiveSlotIndex = i;
					return;
				}
			}
		}

		// ===== DANO / HELPERS =====
		// Tope en dano: Injure(dano) quita dano / AttackResilience de vida (vida 0-1).
		// Para que un golpe nunca mate de lleno, dano <= maxHealthLoss * AttackResilience.
		// Ej: AttackResilience 12, tope 0.30 -> dano max 3.6 -> quita 30% de vida, minimo 4 golpes.
		private float CappedDamageAmount(ComponentCreature target, float maxHealthLoss)
		{
			if (target == null || target.ComponentHealth == null) return 0f;
			float res = target.ComponentHealth.AttackResilience;
			if (res <= 0.01f) res = 12f; // fallback tipo cerdo si el template no trae resiliencia
			return res * maxHealthLoss;
		}

		private bool HitWithMultiplier(ComponentCreature target, float multiplier)
		{
			return HitWithMultiplier(target, multiplier, 0.30f);
		}

		private bool HitWithMultiplier(ComponentCreature target, float multiplier, float maxHealthLoss)
		{
			if (target == null || m_componentMiner == null || !m_hasSword) return false;
			if (m_globalHitCooldown > 0f) return false; // frena Slash+Dash / Slash+Spin en el mismo instante
			float goldMult = m_isGold ? 1.25f : 1f; // ANTES 1.5: con Dash x2.0 se iba a 3.0x
			float raw = m_componentMiner.AttackPower * multiplier * goldMult * m_random.Float(0.8f, 1.2f);
			float damage = MathUtils.Min(raw, CappedDamageAmount(target, maxHealthLoss));
			if (target.ComponentHealth != null && target.ComponentHealth.Health > 0f)
			{
				target.ComponentHealth.Injure(damage, m_componentCreature, false, "SwordSlash");
			}
			m_globalHitCooldown = 0.25f;
			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
			return true;
		}

		private void PushTarget(ComponentCreature target, Vector3 dir, float force)
		{
			if (target == null || target.ComponentBody == null) return;
			Vector3 v = target.ComponentBody.Velocity;
			v.X += dir.X * force * 0.2f;
			v.Z += dir.Z * force * 0.2f;
			v.Y += 2f;
			target.ComponentBody.Velocity = v;
		}

		private ComponentCreature GetTarget()
		{
			if (m_componentChase != null) return m_componentChase.Target;
			return null;
		}

		private bool IsTargetInFront(ComponentCreature target)
		{
			if (target == null) return false;
			Vector3 toTarget = target.ComponentBody.Position - m_componentBody.Position;
			toTarget.Y = 0f;
			if (toTarget.LengthSquared() < 0.001f) return true;
			toTarget = Vector3.Normalize(toTarget);
			Vector3 fwd = m_componentBody.Matrix.Forward;
			fwd.Y = 0f;
			if (fwd.LengthSquared() < 0.001f) return false;
			fwd = Vector3.Normalize(fwd);
			float dot = toTarget.X * fwd.X + toTarget.Z * fwd.Z;
			return dot > 0.5f;
		}
	}
}
