using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	// MEJORAS v2 (NPC):
	// 1) Spin en area: antes solo pegaba al target del Chase, aunque hubiera 3 enemigos pegados.
	//    Ahora pega a todos los que esten dentro de SpinRange (igual que el spin del jugador).
	// 2) Teleport seguro: antes aparecia detras del enemigo aunque fuera dentro de un bloque/colina
	//    y quedaba atascado. Ahora busca celda libre (detras + arriba + lados) y si no hay, cancela
	//    con cooldown corto y vuelve a Combat en vez de quedarse atascado en la pared.
	// 3) Proyectil y slash con linea de vision: antes pegaba a traves de paredes. Ahora si hay
	//    un bloque solido entre el caballero y el objetivo, no dispara / no pega y se acerca con jetpack.
	// 4) Combo dorado con ventana de 5s: antes 3 dashes en toda la vida daban dorado. Ahora si
	//    pasan 5s sin pegar un dash, SuccessfulDashes vuelve a 0 (igual que en el jugador).
	// 5) Spin empuja: cada enemigo golpeado por el spin recibe PushTarget, no solo dano.
	// 6b) FIX ONE-SHOT V3: ver RocketKnightBalance en SubsystemRocketKnightSword.cs. Tope viejo res*30% borraba
	//     la resiliencia y hacia al jefe tan blando como un cerdo. Ahora tope en % de vida escalado por res
	//     (cerdo 10% slash, jefe res 60 -> 3.5%) + puerta por objetivo 0.6s compartida con el jugador.
	// 6) Jetpack intacto para NPC: el NPC SI vuela con jetpack (FlyOrder/FlySpeed). Esto NO se aplica
	//    al jugador: en SubsystemRocketKnightSword el jugador NUNCA vuela.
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
		private bool m_wasHasSword = true;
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

		// DANO BASE: 7 = machete diamante vanilla (MeleePower 7). Raw vanilla = 7 * mult / res.
		// HitWithMultiplier lo convierte a % de vida y lo recorta con RocketKnightBalance.
		// Si usaramos AttackPower del template (10-20) x MeleePower 7, el vanilla ya era 70-140.
		private const float BaseDamage = 7f;

		// ===== PRIVADOS - SUBSYSTEMS / COMPONENTS =====
		private SubsystemTime m_subsystemTime;
		private ComponentCreature m_componentCreature;
		private ComponentBody m_componentBody;
		private ComponentMiner m_componentMiner;
		private ComponentHealth m_componentHealth;
		private ComponentNewChaseBehavior m_componentChase;
		private ComponentPathfinding m_componentPathfinding;
		private SubsystemParticles m_subsystemParticles;
		private SubsystemTerrain m_subsystemTerrain;
		private SubsystemCreatureSpawn m_subsystemCreatureSpawn;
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
		private float m_dashComboTimer;
		private const float DashComboWindow = 5f;
		private bool m_isGold;
		private bool m_hasSword;
		private float m_goldTimer;
		private double m_lastMinerHitTime = -100.0;
		private bool m_spinHitDone;
		private float m_globalHitCooldown;
		private float m_baseAttackPower = 1f;
		// BUG FIX (sin espada no pegaba): se guardaba AttackPower pero NO HitInterval.
		// Load() ponia HitInterval = 1000000 y Update() sin espada solo restauraba AttackPower,
		// asi que Miner.Hit() siempre hacia return por intervalo y nunca llegaba a DoMeleeHit().
		// Se guarda m_basicHitInterval (campo real), NO la propiedad HitInterval,
		// porque la propiedad es m_basicHitInterval / AttackSpeed: guardar/restaurar por
		// la propiedad la deformaria cada vez que AttackSpeed != 1.
		private double m_baseHitInterval = 0.66;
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
			m_componentPathfinding = Entity.FindComponent<ComponentPathfinding>();
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemCreatureSpawn = Project.FindSubsystem<SubsystemCreatureSpawn>(true);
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

			// ANTI ONE-SHOT V2 (la causa real del one-shot):
			// El ChaseBehavior del caballero ataca con ComponentMiner.Hit() vanilla, que NO pasa por
			// HitWithMultiplier ni por ningun tope: hace MeleePower(7) * AttackPower(template) / Resiliencia.
			// Con AttackPower 10 del template = 70 / 12 = 583% de vida, un solo golpe, antes de que nuestro dano con tope siquiera se aplique.
			// Al poner AttackPower = 0, ese Hit vanilla hace 0. El unico dano que queda es el nuestro, con tope 10%/14%/16% escalado por res + puerta 0.6s por objetivo.
			// Se restauran AttackPower + HitInterval en Update() si pierde la espada, para que pueda pegar normal con otra arma.
			if (m_componentMiner != null)
			{
				// Guardar AMBOS valores originales ANTES de anularlos.
				m_baseAttackPower = m_componentMiner.AttackPower;
				// Si una partida vieja se guardo con espada, Miner.Save() ya persistio AttackPower = 0.
				// Sin este fallback, al recargar m_baseAttackPower naceria en 0 y sin espada seguiria pegando 0.
				if (m_baseAttackPower <= 0f) m_baseAttackPower = 1f;
				// V4 - FIX 65500 (MachineGunInfected): AttackPower NO es vida, es dano que HACES.
				// Vanilla = MeleePower * AttackPower / res. Con 65500, un solo machetazo vanilla = 7*65500/12 = 38208 = one-shot
				// contra CUALQUIER cosa, aunque su AttackResilience sea alta. El tanqueo es AttackResilience, no AttackPower.
				// Si tu jefe tiene attack=65500 y lo dejas asi, va a one-shotear con CUALQUIER arma, no solo con espada.
				// Para un Rocket Knight el base sano es 1-10. Si venia >20, se clampa a 10 al restaurar sin espada.
				// Y con espada en mano, Update() ya lo fuerza a 0 cada frame, asi que el vanilla hace 0.
				if (m_baseAttackPower > 20f) m_baseAttackPower = 10f;
				m_baseHitInterval = m_componentMiner.m_basicHitInterval;
				if (m_baseHitInterval <= 0.0 || m_baseHitInterval > 10.0) m_baseHitInterval = 0.66;
				m_componentMiner.AttackPower = 0f;
				// HitInterval gigante: aunque algo llame a Hit(), Miner.Hit() retorna antes por intervalo y no llega a DoMeleeHit().
				m_componentMiner.m_basicHitInterval = 1000000.0;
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

		// BUG FIX (persistencia): Miner.Save() guarda AttackPower. Si se guardaba con espada,
		// quedaba AttackPower = 0 en el archivo y al recargar sin espada seguia pegando 0.
		// Antes de guardar, se devuelven los valores originales al Miner.
		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			if (m_componentMiner != null)
			{
				m_componentMiner.AttackPower = m_baseAttackPower;
				m_componentMiner.m_basicHitInterval = m_baseHitInterval;
			}
			base.Save(valuesDictionary, entityToIdMap);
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
				m_currentMove = RocketMove.Dash;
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
					float mult = m_isCounterDash ? 1.45f : 1.3f; // ANTES 2.0 / 1.8: con dorado era 3.0x = one-shot. Tope ahora 16% parry / 14% dash, escalado por res + puerta 0.6s por objetivo.
					if (IsTargetInFront(target) && HitWithMultiplier(target, mult, m_isCounterDash ? 0.16f : 0.14f))
					{
						PushTarget(target, dir, m_isCounterDash ? 18f : 12f);
						m_successfulDashes++;
						m_dashComboTimer = DashComboWindow; // MEJORA: reinicia ventana de combo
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
				// MEJORA: spin en area. Antes solo pegaba al target del Chase aunque hubiera
				// 3 enemigos pegados. Ahora pega a todos dentro de SpinRange (igual que el jugador).
				// El flag m_spinHitDone sigue garantizando UN solo spin por activacion (no multi-golpe a alto FPS).
				if (!m_spinHitDone)
				{
					// Si el global cooldown frena el primer golpe, reintenta cada frame mientras dure el spin.
					if (m_globalHitCooldown > 0f) return;
					bool hitAny = false;
					foreach (ComponentCreature t in FindCreaturesAround(SpinRange))
					{
						if (t == null || t.ComponentHealth == null || t.ComponentHealth.Health <= 0f) continue;
						// MEJORA: HitWithMultiplier pone GlobalHitCooldown 0.25s por golpe. Si no lo
						// reseteamos entre enemigos, el spin en area solo pegaria al primero.
						// Lo reseteamos antes de cada golpe y al final queda en 0.25s (1 spin = 1 cooldown).
						m_globalHitCooldown = 0f;
						if (!HitWithMultiplier(t, m_effect.SpinDamageMultiplier, 0.12f)) continue;
						hitAny = true;
						// MEJORA: spin empuja a cada enemigo golpeado.
						Vector3 away = t.ComponentBody.Position - m_componentBody.Position;
						away.Y = 0f;
						if (away.LengthSquared() > 0.001f) away = Vector3.Normalize(away);
						PushTarget(t, away, 10f);
					}
					if (!hitAny) return; // nadie golpeado (cooldown / sin enemigos en rango): reintentar siguiente frame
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
				// MEJORA: teleport seguro. Antes aparecia detras aunque fuera dentro de un bloque
				// y quedaba atascado. Ahora busca celda libre antes de moverlo.
				Vector3 safe;
				if (!TryGetSafeTeleportPosition(target, out safe))
				{
					m_teleportCooldown = 2f; // no gastar 12s por un teleport imposible
					m_stateMachine.TransitionTo("Recovering");
					return;
				}
				SpawnTeleportEffect(m_componentBody.Position);
				m_componentBody.Position = safe;
				m_componentBody.Velocity = Vector3.Zero;
				SpawnTeleportEffect(safe);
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
				ReleaseJetpack();
				return;
			}

			m_hasSword = HasSwordInInventory();
			if (!m_hasSword)
			{
				// Restaurar el Miner para que Chase/Idle puedan atacar con otra arma.
				if (m_componentMiner != null)
				{
					m_componentMiner.AttackPower = m_baseAttackPower;
					m_componentMiner.m_basicHitInterval = m_baseHitInterval;
				}

				if (m_wasHasSword)
				{
					// FIX: limpieza ÚNICA al perder la espada.
					// Evita dejar pathfinding, WalkOrder, velocidad del dash
					// o FlyOrder antiguos bloqueando otros behaviors.
					if (m_componentPathfinding != null)
						m_componentPathfinding.Stop();

					if (m_componentCreature != null &&
						m_componentCreature.ComponentLocomotion != null)
					{
						m_componentCreature.ComponentLocomotion.WalkOrder = null;
					}

					if (m_componentBody != null)
					{
						Vector3 v = m_componentBody.Velocity;
						m_componentBody.Velocity = new Vector3(0f, v.Y, 0f);
					}

					ReleaseJetpack();
					m_wasHasSword = false;
				}

				m_importanceLevel = 0f;
				IsActive = false;
				m_isGold = false;
				m_burnTarget = null;
				m_burnTimer = 0f;

				if (m_stateMachine.CurrentState != "Idle")
				{
					m_stateMachine.TransitionTo("Idle");
				}

				// No llamar ReleaseJetpack() cada frame:
				// podría borrar el FlyOrder de otro behavior.
				return;
			}

			m_wasHasSword = true;

			// Con espada: re-forzar cada frame. Si algo (otro behavior, un buff) restaura AttackPower,
			// el Hit vanilla volveria a one-shotear. Con 0, el ChaseBehavior pega 0 y solo queda nuestro dano con tope.
			if (m_componentMiner != null)
			{
				m_componentMiner.AttackPower = 0f;
				m_componentMiner.m_basicHitInterval = 1000000.0;
			}

			if (m_slashCooldown > 0f) m_slashCooldown -= dt;
			if (m_projectileCooldown > 0f) m_projectileCooldown -= dt;
			if (m_dashCooldown > 0f) m_dashCooldown -= dt;
			if (m_spinCooldown > 0f) m_spinCooldown -= dt;
			if (m_parryCooldown > 0f) m_parryCooldown -= dt;
			if (m_teleportCooldown > 0f) m_teleportCooldown -= dt;
			if (m_globalHitCooldown > 0f) m_globalHitCooldown -= dt;
			// MEJORA: combo dorado con ventana. Si no pegas otro dash en 5s, el combo se pierde.
			if (m_dashComboTimer > 0f)
			{
				m_dashComboTimer -= dt;
				if (m_dashComboTimer <= 0f) m_successfulDashes = 0;
			}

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
		}

		// ===== MOVES =====
		private bool TrySwordSlash(ComponentCreature target)
		{
			if (target == null || m_slashCooldown > 0f) return false;
			// MEJORA: no pegar a traves de paredes. Si hay bloque entre caballero y objetivo, no pega.
			if (target.ComponentBody != null && !HasLineOfSight(BodyCenter(), target.ComponentBody.Position + new Vector3(0f, 0.8f, 0f))) return false;
			if (!TryHitWithMultiplier(target, m_effect.SlashDamageMultiplier)) return false;
			m_currentMove = RocketMove.Slash;
			m_slashCooldown = m_knight == RocketKnight.AxelGear ? SwordSlashCooldown + 0.15f : SwordSlashCooldown;
			m_projectileCooldown = MathUtils.Max(m_projectileCooldown, 0.3f); // ANTES: Slash y Proyectil podian entrar casi juntos
			SpawnSlashEffect(target);
			return true;
		}

		private bool TrySwordProjectile(ComponentCreature target)
		{
			if (target == null || m_projectileCooldown > 0f) return false;
			// MEJORA: no disparar a traves de paredes. Si no hay vision, volver a Combat para acercarse con jetpack.
			if (target.ComponentBody != null && !HasLineOfSight(BodyCenter(), target.ComponentBody.Position + new Vector3(0f, 0.8f, 0f))) return false;
			if (!TryHitWithMultiplier(target, m_effect.ProjectileDamageMultiplier)) return false;
			m_currentMove = RocketMove.Projectile;
			if (m_effect.BurnDuration > 0f)
			{
				// FIX: no refrescar a 2s enteros en cada proyectil (burn infinito). Solo extender 0.5s si ya quema al mismo.
				if (m_burnTarget == target && m_burnTimer > 0f) m_burnTimer = MathUtils.Min(m_burnTimer + 0.5f, m_effect.BurnDuration);
				else { m_burnTarget = target; m_burnTimer = m_effect.BurnDuration; }
				m_burnTick = 0f;
			}
			m_projectileCooldown = SwordProjectileCooldown;
			m_slashCooldown = MathUtils.Max(m_slashCooldown, 0.3f);
			SpawnProjectileEffect(target);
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
					float burnLoss = SubsystemRocketKnightSword.RocketKnightBalance.HealthLossCap(0.012f, m_burnTarget); // FIX: 1.2% por tick (antes 5% = 20% total). 4 ticks = 4.8% cerdo, 1.7% jefe res 60.
					SubsystemRocketKnightSword.RocketKnightBalance.ApplyLoss(m_burnTarget, m_componentCreature, burnLoss, "FireSlash");
					SpawnBurnEffect(m_burnTarget);
				}
				m_burnTick = 0.5f;
			}
			if (m_burnTimer <= 0f) m_burnTarget = null;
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
			return TryHitWithMultiplier(target, multiplier, 0.10f);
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
		// Compat: antes era res * tope (eso borraba la resiliencia). Ahora es perdida% * res.
		// V5: CappedDamageAmount ahora devuelve perdida DIRECTA (sin *res) porque usa RocketKnightBalance.DamageForLoss V5.
		private float CappedDamageAmount(ComponentCreature target, float baseCap)
		{
			return SubsystemRocketKnightSword.RocketKnightBalance.DamageForLoss(target, SubsystemRocketKnightSword.RocketKnightBalance.HealthLossCap(baseCap, target));
		}

		private bool HitWithMultiplier(ComponentCreature target, float multiplier)
		{
			return HitWithMultiplier(target, multiplier, 0.10f);
		}

		private bool HitWithMultiplier(ComponentCreature target, float multiplier, float maxHealthLoss)
		{
			if (target == null || m_componentMiner == null || !m_hasSword) return false;
			if (target.ComponentHealth == null || target.ComponentHealth.Health <= 0f) return false;
			if (m_globalHitCooldown > 0f) return false; // frena Slash+Dash / Slash+Spin en el mismo instante
														// Puerta POR OBJETIVO (compartida con el jugador): si el jefe ya recibio un golpe de espada hace <0.6s, no apilar.
			if (m_subsystemTime != null && !SubsystemRocketKnightSword.RocketKnightBalance.TryClaimHit(target, m_subsystemTime.GameTime)) return false;
			float goldMult = m_isGold ? 1.25f : 1f;
			float raw = BaseDamage * multiplier * goldMult * m_componentMiner.StrengthFactor * m_random.Float(0.8f, 1.2f);
			float res = target.ComponentHealth.AttackResilience;
			float resForRaw = res <= 0.01f ? 12f : res;
			float cap = SubsystemRocketKnightSword.RocketKnightBalance.HealthLossCap(maxHealthLoss, target);
			float loss = MathUtils.Min(raw / resForRaw, cap);
			if (loss <= 0f) return false;
			SubsystemRocketKnightSword.RocketKnightBalance.ApplyLoss(target, m_componentCreature, loss, "SwordSlash");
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

		// MEJORA: helpers para spin en area / teleport seguro / linea de vision.
		private List<ComponentCreature> FindCreaturesAround(float range)
		{
			List<ComponentCreature> list = new List<ComponentCreature>();
			if (m_subsystemCreatureSpawn == null || m_componentBody == null) return list;
			foreach (ComponentCreature c in m_subsystemCreatureSpawn.Creatures)
			{
				if (c == null || c == m_componentCreature) continue;
				if (c.ComponentBody == null || c.ComponentHealth == null) continue;
				if (c.ComponentHealth.Health <= 0f) continue;
				if (Vector3.Distance(m_componentBody.Position, c.ComponentBody.Position) <= range) list.Add(c);
			}
			return list;
		}

		private bool TryGetSafeTeleportPosition(ComponentCreature target, out Vector3 safe)
		{
			safe = Vector3.Zero;
			if (target == null || target.ComponentBody == null || m_componentBody == null) return false;
			Vector3 targetFwd = target.ComponentBody.Matrix.Forward;
			targetFwd.Y = 0f;
			if (targetFwd.LengthSquared() > 0.001f) targetFwd = Vector3.Normalize(targetFwd);
			Vector3 behind = target.ComponentBody.Position - targetFwd * 2f;
			behind.Y = target.ComponentBody.Position.Y + 0.2f;
			Vector3[] candidates = new Vector3[]
			{
				behind,
				behind + new Vector3(0f, 1f, 0f),
				behind + new Vector3(0f, 2f, 0f),
				behind + new Vector3(1f, 0f, 0f),
				behind + new Vector3(-1f, 0f, 0f),
				behind + new Vector3(0f, 0f, 1f),
				behind + new Vector3(0f, 0f, -1f)
			};
			foreach (Vector3 c in candidates)
			{
				if (IsCellFreeForCreature(c)) { safe = c; return true; }
			}
			return false;
		}

		private bool IsCellFreeForCreature(Vector3 pos)
		{
			if (m_subsystemTerrain == null || m_subsystemTerrain.Terrain == null) return true;
			int x = (int)MathF.Floor(pos.X);
			int y = (int)MathF.Floor(pos.Y);
			int z = (int)MathF.Floor(pos.Z);
			if (m_subsystemTerrain.Terrain.GetCellContents(x, y, z) != 0) return false;
			if (m_subsystemTerrain.Terrain.GetCellContents(x, y + 1, z) != 0) return false;
			return true;
		}

		private bool HasLineOfSight(Vector3 from, Vector3 to)
		{
			if (m_subsystemTerrain == null || m_subsystemTerrain.Terrain == null) return true;
			Vector3 dir = to - from;
			float dist = dir.Length();
			if (dist < 0.01f) return true;
			dir = dir / dist;
			for (float d = 0.5f; d < dist - 0.5f; d += 0.5f)
			{
				Vector3 p = from + dir * d;
				int x = (int)MathF.Floor(p.X);
				int y = (int)MathF.Floor(p.Y);
				int z = (int)MathF.Floor(p.Z);
				if (m_subsystemTerrain.Terrain.GetCellContents(x, y, z) != 0) return false;
			}
			return true;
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
