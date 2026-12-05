using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	// ComponentRocketKnightBehavior - UN SOLO C# para AxelGear y Sparkster.
	//
	// Investigado en internet (Rocket Knight Adventures / Sparkster: Rocket Knight Adventures 2):
	// - Sparkster: zarigueya con armadura azul, espada que dispara proyectiles de energia
	//   circulares de corto alcance + jetpack. Mantener ataque carga el jetpack y al soltar
	//   hace Rocket Dash en 8 direcciones, rebota en paredes, o Spin Attack quieto si no
	//   hay direccion. Con las 7 Keys to the Seal consigue la armadura dorada legendaria.
	// - Axel Gear: rival, armadura roja, espada larga de hoja fina / espada ancha de filo
	//   de fuego color morado claro, con 3 gemas rojas en la guarda + gema azul en el pomo,
	//   8 puntas y un cable al jetpack que le permite disparar fuego por la espada.
	//   Tiene las mismas bases que Sparkster pero mas agresivo: bloquea ataques frontales
	//   y contraataca con Dash-Slash, se mantiene en el aire, patadas con dash, thrust
	//   giratorio, y teletransporte con rayo / barrera electrica.
	//
	// No se usa canon de personajes, solo como se SIENTEN las habilidades en los juegos.
	// El tipo se lee como el propio enum RocketKnight (no string), como CreatureCategory en ComponentCreature.
	// La espada es un MacheteBlock recoloreado (SparksterSwordBlock / AxelGearSwordBlock), mismo modelo Models/Machete.
	// Solo basta el enum KnightType. El mismo componente sirve para los 2.
	public class ComponentRocketKnightBehavior : ComponentBehavior, IUpdateable
	{
		// ===== ENUM DENTRO DE LA CLASE (no afuera, no enum independiente) =====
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

		// ===== EFECTO DE ESPADA (solo efectos, no audios) =====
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
			// Espada = machete recoloreado, sin modelo nuevo. Index directo del Block.
			public int SwordBlockIndex;
			public Color SwordColor;
			// Colores de particulas (mismo diccionario, sin database): slash/proyectil usa SwordColor,
			// carga del jetpack usa ChargeColor, teletransporte usa TeleportColor.
			public Color ChargeColor;
			public Color TeleportColor;
			// Jetpack simulado: velocidad de vuelo de crucero. No es ropa, ya viene en la skin.
			public float JetpackFlySpeed;
		}

		// ===== DICCIONARIO CON EL TYPE DEL ENUM COMO KEY (como CreatureCategory) =====
		// Key = RocketKnight, Value = efecto de su espada. Nada de audios aqui.
		private static Dictionary<RocketKnight, SwordEffect> SwordEffects;

		// Agregar este método:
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
				SwordBlockIndex = SparksterSwordBlock.Index,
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
				SwordBlockIndex = AxelGearSwordBlock.Index,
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
		// SOLO BASTA EL ENUM. Este campo es el tipo.
		// En el XML: <Parameter Name="KnightType" Type="Game.ComponentRocketKnightBehavior+RocketKnight" Value="AxelGear" />
		// Si no pones nada, queda Sparkster.
		public string CurrentEffect => m_effect.EffectName;
		public int CurrentSwordBlockIndex => m_effect.SwordBlockIndex;
		public Color CurrentSwordColor => m_effect.SwordColor;
		public string CurrentSwordBlockName => m_knight == RocketKnight.AxelGear ? "AxelGearSwordBlock" : "SparksterSwordBlock";
		public bool HasSword => m_hasSword;
		public bool IsGoldArmor => m_isGold;
		public RocketMove CurrentMove => m_currentMove;
		public string CurrentState => m_stateMachine.CurrentState;
		public bool IsInSpecialMove => CurrentState == "Charging" || CurrentState == "Dashing" || CurrentState == "Spinning" || CurrentState == "Parrying" || CurrentState == "Teleporting";

		// ===== PARAMETROS EN C# =====
		// El UNICO que elige el personaje es el enum de arriba. Lo demas son defaults en codigo.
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
		private SubsystemAudio m_subsystemAudio;
		private ComponentCreature m_componentCreature;
		private ComponentBody m_componentBody;
		private ComponentMiner m_componentMiner;
		private ComponentHealth m_componentHealth;
		private ComponentNewChaseBehavior m_componentChase;
		private ComponentPathfinding m_componentPathfinding;
		private SubsystemParticles m_subsystemParticles;
		private RocketKnightParticleSystem m_particleSystem;
		// Jetpack simulado: FlySpeed de crucero + altura de hover que guarda al despegar.
		private float m_jetpackFlySpeed;
		// FlySpeed que tenia antes de forzar el jetpack. Sin espada se restaura para que WalkAround camine normal.
		private float m_originalFlySpeed;
		private bool m_hasOriginalFlySpeed;

		// ===== PRIVADOS - ESTADO =====
		private RocketKnight m_knight = RocketKnight.Sparkster;
		private SwordEffect m_effect;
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

		// Quemadura de Axel (FireSlash)
		private ComponentCreature m_burnTarget;
		private float m_burnTimer;
		private float m_burnTick;

		// Armadura dorada de Sparkster (Keys to the Seal / Legendary Armor)
		private int m_successfulDashes;
		private bool m_isGold;
		private bool m_hasSword;
		private float m_goldTimer;
		// Fix bugs: no gastar cooldown si Miner.Hit fue bloqueado, no dejar que la quemadura robe HitInterval
		private double m_lastMinerHitTime = -100.0;
		private bool m_spinHitDone;

		// ===== LOAD =====
		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_componentBody = Entity.FindComponent<ComponentBody>(true);
			m_componentMiner = Entity.FindComponent<ComponentMiner>(true);
			m_componentHealth = Entity.FindComponent<ComponentHealth>(true);
			m_componentChase = Entity.FindComponent<ComponentNewChaseBehavior>();
			m_componentPathfinding = Entity.FindComponent<ComponentPathfinding>();
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			if (m_subsystemParticles != null)
			{
				m_particleSystem = new RocketKnightParticleSystem();
				m_subsystemParticles.AddParticleSystem(m_particleSystem, false);
			}

			// BUG FIX 1 (crítico — causa el NullReferenceException del log):
			// SwordEffects tiene que existir ANTES de indexarlo. Antes esta línea
			// corría después de m_effect = SwordEffects[m_knight], y SwordEffects
			// era null (ya no lo inicializa el inicializador estático), así que
			// el indexer tiraba NullReferenceException y abortaba la creación
			// de la entidad AxelGear / Sparkster.
			if (SwordEffects == null)
			{
				SwordEffects = BuildSwordEffects();
			}

			// BUG FIX 2: el parámetro en el XDB se llama "RocketKnightType",
			// no "KnightType". Antes se leía "KnightType" → nunca encontraba
			// el valor → siempre caía en el default Sparkster. Con esto,
			// Value="AxelGear" del MemberComponentTemplate sí se aplica.
			KnightType = valuesDictionary.GetValue<RocketKnight>("RocketKnightType", KnightType);
			m_knight = KnightType;
			m_effect = SwordEffects[m_knight];

			// BUG FIX 3: leer los parámetros de combate desde el XML.
			// El XDB de AxelGear declara overrides propios (RocketDashCooldown=2.2,
			// SwordSlashCooldown=0.5, SwordProjectileCooldown=0.9, SpinCooldown=3.5,
			// SwordSlashRange=2.6) que ANTES se ignoraban porque Load() nunca los
			// leía → Axel se comportaba con los defaults de Sparkster.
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

			// Jetpack simulado: no es ropa, ya viene en la skin.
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

		// Sin Save de tipo: el tipo vive en el campo KnightType (enum).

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

				// Axel: teletransporte con rayo cuando esta lejos o tocado
				if (m_knight == RocketKnight.AxelGear && m_teleportCooldown <= 0f && (dist > 8f || m_componentHealth.Health < 35f))
				{
					m_stateMachine.TransitionTo("Teleporting");
					return;
				}

				// Spin si esta pegado (en el juego es el ataque quieto cuando no hay direccion)
				// Va ANTES del parry: si ya esta pegado, pega, no se queda esperando a bloquear.
				if (dist <= SpinRange && m_spinCooldown <= 0f)
				{
					m_stateMachine.TransitionTo("Spinning");
					return;
				}

				// Axel: parry frontal SOLO en melee real, cuando el golpe ya viene.
				// BUG FIX: antes era dist <= 3.5f, asi que bastaba estar cerca y de frente para entrar
				// en parry aunque el objetivo no atacara. En Parrying se queda quieto (StopMovement + hover)
				// esperando a que el objetivo entre a 2.2m. Si el objetivo no se acerca, parry falla,
				// Recovering, Combat, y otra vez parry. Bucle de quieto. Sparkster no tiene parry,
				// por eso a la misma distancia el si disparaba y seguia volando.
				// Ahora: solo si esta en rango de espada + un poco (2.5m) y de frente. A 2.5-3.5m
				// cae abajo a Dash/Slash/Projectile como Sparkster y sigue moviendose.
				if (m_knight == RocketKnight.AxelGear && m_parryCooldown <= 0f && dist <= SwordSlashRange + 0.3f && IsTargetInFront(target))
				{
					m_stateMachine.TransitionTo("Parrying");
					return;
				}

				// Rocket Dash: cargar si esta a media distancia y el dash esta listo
				if (dist >= 4f && dist <= 14f && m_dashCooldown <= 0f)
				{
					m_stateMachine.TransitionTo("Charging");
					return;
				}

				// Espada: slash cerca, proyectil a media distancia
				if (dist <= SwordSlashRange)
				{
					TrySwordSlash(target);
				}
				else if (dist <= m_effect.ProjectileRange)
				{
					TrySwordProjectile(target);
				}
			}, null);

			m_stateMachine.AddState("Charging", () =>
			{
				m_currentMove = RocketMove.Charge;
				m_importanceLevel = 250f;
				IsActive = true;
				float charge = m_effect.ChargeTime;
				if (m_isGold)
				{
					charge *= 0.5f;
				}
				m_chargeTimer = charge;
				// Quieto mientras carga, como en el juego (mantener ataque)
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

				// Burst hacia el objetivo (8 direcciones en el juego, aqui hacia el objetivo + un poco arriba)
				Vector3 dir = target.ComponentBody.Position - m_componentBody.Position;
				dir.Y = 0f;
				if (dir.LengthSquared() > 0.001f)
				{
					dir = Vector3.Normalize(dir);
				}
				else
				{
					dir = m_componentBody.Matrix.Forward;
					dir.Y = 0f;
					dir = Vector3.Normalize(dir);
				}
				float speed = m_effect.DashSpeed * (m_isGold ? 1.3f : 1f);
				// Dash con jetpack: FlyOrder + FlySpeed = DashSpeed.
				// Antes solo ponia Velocity y Locomotion al siguiente frame re-activaba gravedad y lo frenaba.
				// Con FlyOrder, Locomotion apaga gravedad (IsGravityEnabled = false) y mantiene el vuelo.
				if (m_componentCreature != null && m_componentCreature.ComponentLocomotion != null)
				{
					m_componentCreature.ComponentLocomotion.FlySpeed = speed;
					m_componentCreature.ComponentLocomotion.FlyOrder = dir;
				}
				m_componentBody.Velocity = new Vector3(dir.X * speed, 2f, dir.Z * speed);

				float dist = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
				if (dist <= 2.2f)
				{
					// Dash-Slash: golpe con el cuerpo / espada al impactar
					float mult = m_isCounterDash ? 2f : 1.8f;
					HitWithMultiplier(target, mult);
					PushTarget(target, dir, m_isCounterDash ? 18f : 12f);
					m_successfulDashes++;
					TryActivateGoldArmor();
					m_dashTimer = 0f;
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
			},
			() =>
			{
				ComponentCreature target = GetTarget();
				if (target == null || m_componentHealth.Health <= 0f)
				{
					m_stateMachine.TransitionTo("Idle");
					return;
				}
				// Golpe una sola vez al entrar, el timer es solo la animacion / ventana
				if (m_spinTimer >= 0.39f)
				{
					HitWithMultiplier(target, m_effect.SpinDamageMultiplier);
					SpawnSpinEffect();
					// Axel: thrust giratorio empuja hacia adelante. Sparkster: spin quieto.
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
				// BUG FIX: si el objetivo se alejo (> 3.5m), no esperar toda la ventana quieto.
				// Abortar a Recovering para que Combat vuelva a Dash/Projectile y siga moviendose.
				// Antes se quedaba los 0.45s en hover aunque el objetivo ya no estuviera cerca.
				if (dist > 3.5f)
				{
					m_parryCooldown = 2f;
					m_stateMachine.TransitionTo("Recovering");
					return;
				}
				// Contraataque: si entra en rango de espada de frente durante la ventana, Dash-Slash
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
					// Parry fallido: cooldown corto para no spamear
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
				// Teletransporte con rayo detras del objetivo
				Vector3 targetFwd = target.ComponentBody.Matrix.Forward;
				targetFwd.Y = 0f;
				if (targetFwd.LengthSquared() > 0.001f)
				{
					targetFwd = Vector3.Normalize(targetFwd);
				}
				SpawnTeleportEffect(m_componentBody.Position);
				Vector3 behind = target.ComponentBody.Position - targetFwd * 2f;
				behind.Y = target.ComponentBody.Position.Y + 0.2f;
				m_componentBody.Position = behind;
				m_componentBody.Velocity = Vector3.Zero;
				SpawnTeleportEffect(behind);
				m_teleportCooldown = TeleportCooldown;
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
					{
						m_stateMachine.TransitionTo("Idle");
					}
					else
					{
						m_stateMachine.TransitionTo("Combat");
					}
				}
			}, null);

			m_stateMachine.TransitionTo("Idle");
		}

		// ===== UPDATE =====
		public virtual void Update(float dt)
		{
			m_dt = dt;
			if (m_componentCreature == null || m_componentHealth == null)
			{
				return;
			}
			if (m_componentHealth.Health <= 0f)
			{
				m_importanceLevel = 0f;
				IsActive = false;
				if (m_particleSystem != null)
				{
					m_particleSystem.Stopped = true;
				}
				// Muerto: apagar jetpack para que el cuerpo caiga.
				ReleaseJetpack();
				return;
			}
			// Puerta de la espada: se revisa cada frame. Sin espada, Rocket es totalmente pasivo.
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
				// BUG FIX: antes aqui se llamaba a UpdateJetpackFlight(), que ponia FlyOrder = hover
				// en el sitio cada frame. Locomotion prioriza FlyOrder sobre WalkOrder, asi que
				// WalkAround / otras actividades ponian su WalkOrder pero nunca se movia: quedaba
				// flotando quieto. Ahora: soltar Locomotion por completo, no poner FlyOrder,
				// restaurar FlySpeed original, y NO correr la state machine de combate.
				// Asi el BehaviorSelector activa WalkAround / Chase / etc. y ellos caminan normal.
				ReleaseJetpack();
				return;
			}

			// Cooldowns
			if (m_slashCooldown > 0f) m_slashCooldown -= dt;
			if (m_projectileCooldown > 0f) m_projectileCooldown -= dt;
			if (m_dashCooldown > 0f) m_dashCooldown -= dt;
			if (m_spinCooldown > 0f) m_spinCooldown -= dt;
			if (m_parryCooldown > 0f) m_parryCooldown -= dt;
			if (m_teleportCooldown > 0f) m_teleportCooldown -= dt;

			// Armadura dorada de Sparkster
			if (m_isGold)
			{
				m_goldTimer -= dt;
				if (m_goldTimer <= 0f)
				{
					m_isGold = false;
				}
			}
			if (m_isGold)
			{
				SpawnGoldAmbientEffect();
			}

			// Quemadura de Axel (FireSlash)
			UpdateBurn(dt);

			// Jetpack: solo cuando esta luchando. Puerta por OBJETIVO, no por IsActive.
			// BUG FIX Sparkster congelado sin pelear: antes se llamaba a UpdateJetpackFlight() siempre,
			// y sin objetivo ponia FlyOrder = hover (0, dy, 0) en el sitio. Locomotion prioriza FlyOrder
			// sobre WalkOrder, asi que WalkAround nunca caminaba: quedaba flotando congelado.
			// Ahora: si hay objetivo (GetTarget() != null) o esta en un movimiento especial
			// (Charging/Dashing/Spinning/Parrying/Teleporting/Recovering), vuela con todos los efectos
			// igual que el original. Si no hay objetivo y esta en Idle, suelta el jetpack y deja que
			// WalkAround / otras actividades caminen. IsActive NO se usa: lo pelean Idle y Selector.
			// La state machine igual corre siempre para que Idle pase a Combat cuando aparezca objetivo.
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
			if (target == null || m_slashCooldown > 0f)
			{
				return false;
			}
			if (!TryHitWithMultiplier(target, m_effect.SlashDamageMultiplier))
			{
				// Miner.Hit bloqueado por HitInterval / pending: no gastar el cooldown, reintentar al siguiente frame.
				return false;
			}
			m_currentMove = RocketMove.Slash;
			m_slashCooldown = m_knight == RocketKnight.AxelGear ? SwordSlashCooldown + 0.15f : SwordSlashCooldown;
			SpawnSlashEffect(target);
			return true;
		}

		private bool TrySwordProjectile(ComponentCreature target)
		{
			if (target == null || m_projectileCooldown > 0f)
			{
				return false;
			}
			if (!TryHitWithMultiplier(target, m_effect.ProjectileDamageMultiplier))
			{
				return false;
			}
			m_currentMove = RocketMove.Projectile;
			// Proyectil de espada: en Survivalcraft no hay proyectil fisico de criatura,
			// se siente como hitscan con rango corto + efecto. Sparkster = energia circular,
			// Axel = fuego por el cable del jetpack.
			if (m_effect.BurnDuration > 0f)
			{
				m_burnTarget = target;
				m_burnTimer = m_effect.BurnDuration;
				m_burnTick = 0f;
			}
			m_projectileCooldown = SwordProjectileCooldown;
			SpawnProjectileEffect(target);
			return true;
		}

		private void TryActivateGoldArmor()
		{
			if (m_knight != RocketKnight.Sparkster)
			{
				return;
			}
			if (m_isGold)
			{
				return;
			}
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
					// Quemadura con Injure directo, no con Miner.Hit: si no, cada tick de quemadura consumia HitInterval y bloqueaba el slash / proyectil / dash siguiente.
					float burnDamage = (m_componentMiner != null ? m_componentMiner.AttackPower : 10f) * 0.25f * (m_isGold ? 1.5f : 1f);
					m_burnTarget.ComponentHealth.Injure(burnDamage, m_componentCreature, false, "FireSlash");
					SpawnBurnEffect(m_burnTarget);
				}
				m_burnTick = 0.5f;
			}
			if (m_burnTimer <= 0f)
			{
				m_burnTarget = null;
			}
		}

		// ===== JETPACK SIMULADO (vuelan como en los juegos, sin ropa) =====
		// En la skin ya tienen el jetpack, asi que no se pone ropa de jetpack.
		// Se simula con Locomotion.FlyOrder: si FlySpeed > 0 y FlyOrder != null,
		// Locomotion apaga gravedad y vuela. Si FlyOrder es null, cae y camina.
		// Por eso antes a veces no volaban: FlySpeed era 0 y Chase/Pilot al estar cerca
		// dejaban de volar y se ponian a caminar para pegar.
		// Ahora Rocket pone FlyOrder cada frame: siempre en el aire, incluso pegado,
		// como en los juegos (hover y slash desde el aire, no desde el suelo).
		// Soltar el jetpack: FlyOrder = null + FlySpeed original. Sin esto, Locomotion sigue volando
		// aunque Rocket ya no quiera, y bloquea a WalkAround.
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
			if (m_componentCreature == null || m_componentCreature.ComponentLocomotion == null || m_componentBody == null)
			{
				return;
			}
			// Sin espada, nunca volar. Con espada este if nunca entra, no cambia nada del original.
			if (!m_hasSword)
			{
				ReleaseJetpack();
				return;
			}
			var locomotion = m_componentCreature.ComponentLocomotion;
			string state = m_stateMachine.CurrentState;
			// Dashing ya puso su FlyOrder + FlySpeed = DashSpeed, no lo pises.
			if (state == "Dashing")
			{
				return;
			}
			// Resto de estados: crucero con jetpack.
			locomotion.FlySpeed = m_jetpackFlySpeed;
			ComponentCreature target = GetTarget();
			Vector3 pos = m_componentBody.Position;
			// Sin objetivo y en Idle: NO hover. Soltar y dejar caminar a WalkAround.
			// BUG FIX: antes aqui ponia FlyOrder = hover (0, dy, 0) y congelaba a Sparkster/Axel
			// sin pelear. El hover solo tiene sentido luchando (con objetivo) o en movimiento especial.
			// Si esta en movimiento especial sin objetivo (ej. termina un Dash), igual suelta: ese
			// movimiento ya termino y no hay a quien perseguir.
			if (target == null || target.ComponentBody == null)
			{
				ReleaseJetpack();
				return;
			}
			// Con objetivo: volar a la altura del objetivo + 1.6 (pecho + un poco arriba), como en los juegos.
			Vector3 targetPos = target.ComponentBody.Position;
			float desiredY = targetPos.Y + 1.6f;
			Vector3 toTarget = new Vector3(targetPos.X - pos.X, 0f, targetPos.Z - pos.Z);
			float distXZ = toTarget.Length();
			float dy2 = desiredY - pos.Y;
			Vector3 fly;
			if (distXZ > SwordSlashRange + 0.5f)
			{
				// Lejos: vuela hacia el objetivo (horizontal + correccion de altura).
				Vector3 horiz = toTarget / MathUtils.Max(distXZ, 0.001f);
				fly = new Vector3(horiz.X, Math.Clamp(dy2, -0.5f, 0.8f), horiz.Z);
			}
			else
			{
				// Pegado: no avanza, solo mantiene altura y orbita un poco. Asi pega desde el aire, no camina.
				fly = new Vector3(0f, Math.Clamp(dy2, -0.5f, 0.8f), 0f);
			}
			// Teleporting / Parrying / Charging / Spinning: hover en el sitio, no persigue.
			if (state == "Teleporting" || state == "Parrying" || state == "Charging" || state == "Spinning")
			{
				fly = new Vector3(0f, Math.Clamp(dy2, -0.5f, 0.8f), 0f);
			}
			locomotion.FlyOrder = fly;
			// Chispas de jetpack mientras vuela (mas fuerte si va subiendo o avanzando).
			SpawnJetpackHoverEffect();
		}

		// Chispas de jetpack debajo del cuerpo, cada frame que vuela.
		private void SpawnJetpackHoverEffect()
		{
			Vector3 back = BodyCenter() - BodyForward() * 0.3f + new Vector3(0f, -0.5f, 0f);
			Burst(back, m_effect.ChargeColor, 1, 0.2f, 0.25f, 1f, 0.15f, 0f, new Vector3(0f, -1f, 0f));
		}

		// ===== EFECTOS / PARTICULAS (como Shapeshifter, pero por movimiento) =====
		// El sistema se crea en Load con AddParticleSystem, igual que ShapeshiftParticleSystem.
		// Misma textura Textures/ShapeshiftParticle, el color es lo que da el detalle:
		// Sparkster = energia azul (120,200,255), Axel = fuego morado (190,90,255) + naranja.
		private Vector3 BodyCenter()
		{
			if (m_componentBody == null)
			{
				return Vector3.Zero;
			}
			return m_componentBody.Position + new Vector3(0f, 0.8f, 0f);
		}

		private Vector3 BodyForward()
		{
			if (m_componentBody == null)
			{
				return new Vector3(0f, 0f, 1f);
			}
			Vector3 fwd = m_componentBody.Matrix.Forward;
			fwd.Y = 0f;
			if (fwd.LengthSquared() < 0.001f)
			{
				return new Vector3(0f, 0f, 1f);
			}
			return Vector3.Normalize(fwd);
		}

		private void Burst(Vector3 center, Color color, int count, float size, float duration, float speed, float spread, float gravity, Vector3 bias)
		{
			if (m_particleSystem != null && !m_particleSystem.Stopped)
			{
				m_particleSystem.Burst(center, color, count, size, duration, speed, spread, gravity, bias);
			}
		}

		// Slash: arco circular frente al cuerpo, color de la espada. Axel suma fuego naranja.
		private void SpawnSlashEffect(ComponentCreature target)
		{
			Vector3 center = BodyCenter() + BodyForward() * 1f;
			Burst(center, m_effect.SwordColor, 10, 0.35f, 0.25f, 4f, 0.6f, 0f, BodyForward() * 2f);
			if (m_knight == RocketKnight.AxelGear)
			{
				Burst(center, new Color(255, 120, 20), 6, 0.3f, 0.3f, 3f, 0.5f, -1f, BodyForward() * 1f);
			}
		}

		// Proyectil: linea de particulas del cuerpo al objetivo. En los juegos es un circulo de energia que viaja.
		private void SpawnProjectileEffect(ComponentCreature target)
		{
			if (target == null)
			{
				return;
			}
			Vector3 from = BodyCenter();
			Vector3 to = target.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
			Vector3 dir = to - from;
			if (dir.LengthSquared() < 0.001f)
			{
				return;
			}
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

		// Carga: llama de jetpack detras del cuerpo, cada frame mientras carga. Como mantener ataque en el juego.
		private void SpawnChargeEffect()
		{
			Vector3 back = BodyCenter() - BodyForward() * 0.7f + new Vector3(0f, -0.3f, 0f);
			Burst(back, m_effect.ChargeColor, 2, 0.25f, 0.3f, 2f, 0.2f, 0f, -BodyForward() * 3f + new Vector3(0f, -0.5f, 0f));
			Burst(back, m_effect.SwordColor, 1, 0.2f, 0.2f, 1f, 0.15f, 0f, -BodyForward() * 2f);
		}

		// Dash: estela detras mientras vuela, color de la espada.
		private void SpawnDashTrailEffect()
		{
			Vector3 center = BodyCenter() - BodyForward() * 0.5f;
			Burst(center, m_effect.SwordColor, 3, 0.3f, 0.35f, 1f, 0.25f, 0f, -BodyForward() * 2f);
			if (m_isGold)
			{
				Burst(center, new Color(255, 215, 0), 2, 0.25f, 0.3f, 1f, 0.2f, 0f, -BodyForward() * 1f);
			}
		}

		// Spin: circulo alrededor del cuerpo. Sparkster quieto, Axel con thrust.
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

		// Parry: chispas blancas/amarillas al bloquear y contraatacar.
		private void SpawnParryEffect()
		{
			Vector3 center = BodyCenter() + BodyForward() * 1f;
			Burst(center, new Color(255, 255, 200), 8, 0.25f, 0.3f, 5f, 0.2f, 3f, BodyForward() * 2f);
			Burst(center, new Color(255, 215, 0), 4, 0.2f, 0.25f, 3f, 0.15f, 3f, BodyForward() * 1f);
		}

		// Teletransporte: rayo en salida y en llegada, morado claro para Axel.
		private void SpawnTeleportEffect(Vector3 pos)
		{
			Vector3 center = pos + new Vector3(0f, 0.8f, 0f);
			Burst(center, m_effect.TeleportColor, 12, 0.4f, 0.5f, 3f, 0.5f, 0f, new Vector3(0f, 1f, 0f));
			Burst(center, new Color(255, 255, 255), 4, 0.25f, 0.3f, 2f, 0.3f, 0f, new Vector3(0f, -1f, 0f));
		}

		// Dorado: explosion dorada al activarse (Keys to the Seal / Legendary Armor).
		private void SpawnGoldBurstEffect()
		{
			Burst(BodyCenter(), new Color(255, 215, 0), 20, 0.35f, 0.6f, 4f, 0.6f, -0.5f, Vector3.Zero);
			Burst(BodyCenter(), new Color(255, 255, 200), 8, 0.25f, 0.4f, 2f, 0.4f, 0f, Vector3.Zero);
		}

		// Dorado ambiental: 1 chispa por frame mientras dura, para que se vea que esta dorado.
		private void SpawnGoldAmbientEffect()
		{
			Burst(BodyCenter(), new Color(255, 215, 0), 1, 0.25f, 0.5f, 1f, 0.5f, -0.5f, new Vector3(0f, 1f, 0f));
		}

		// Quemadura: fuego naranja en el objetivo en cada tick.
		private void SpawnBurnEffect(ComponentCreature target)
		{
			if (target == null)
			{
				return;
			}
			Vector3 center = target.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
			Burst(center, new Color(255, 120, 20), 3, 0.3f, 0.4f, 1f, 0.3f, -1f, new Vector3(0f, 1.5f, 0f));
			Burst(center, new Color(255, 60, 0), 2, 0.25f, 0.35f, 1f, 0.25f, -1f, new Vector3(0f, 1f, 0f));
		}

		// ===== ESPADA EN INVENTARIO =====
		private int GetSwordBlockIndex()
		{
			// El Index ya viene directo en el enum (SparksterSwordBlock.Index / AxelGearSwordBlock.Index).
			return m_effect.SwordBlockIndex;
		}

		public bool HasSwordInInventory()
		{
			if (m_componentMiner == null || m_componentMiner.Inventory == null)
			{
				return false;
			}
			int swordIndex = GetSwordBlockIndex();
			if (swordIndex < 0)
			{
				swordIndex = m_effect.SwordBlockIndex;
			}
			if (swordIndex < 0)
			{
				return false;
			}
			IInventory inventory = m_componentMiner.Inventory;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (inventory.GetSlotCount(i) <= 0)
				{
					continue;
				}
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == swordIndex)
				{
					return true;
				}
			}
			return false;
		}

		// ===== FIX HELPERS =====
		private void StopMovement()
		{
			if (m_componentPathfinding != null)
			{
				m_componentPathfinding.Stop();
			}
			if (m_componentCreature != null && m_componentCreature.ComponentLocomotion != null)
			{
				m_componentCreature.ComponentLocomotion.WalkOrder = null;
			}
		}

		private bool CanMinerHit()
		{
			if (m_componentMiner == null || m_subsystemTime == null)
			{
				return false;
			}
			// SOLO Rocket: ya no usamos Miner.Hit, asi que no miramos su HitInterval (ese lo usa Chase).
			// Solo anti-spam para no pegar 2 veces en el mismo frame.
			if (m_subsystemTime.GameTime - m_lastMinerHitTime < 0.1)
			{
				return false;
			}
			return true;
		}

		private bool TryHitWithMultiplier(ComponentCreature target, float multiplier)
		{
			if (target == null || m_componentMiner == null || !m_hasSword)
			{
				return false;
			}
			if (!CanMinerHit())
			{
				return false;
			}
			EnsureSwordActive();
			HitWithMultiplier(target, multiplier);
			m_lastMinerHitTime = m_subsystemTime.GameTime;
			return true;
		}

		private void EnsureSwordActive()
		{
			if (m_componentMiner == null || m_componentMiner.Inventory == null)
			{
				return;
			}
			int swordIndex = GetSwordBlockIndex();
			if (swordIndex < 0)
			{
				swordIndex = m_effect.SwordBlockIndex;
			}
			if (swordIndex < 0)
			{
				return;
			}
			IInventory inventory = m_componentMiner.Inventory;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (inventory.GetSlotCount(i) <= 0)
				{
					continue;
				}
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == swordIndex)
				{
					if (inventory.ActiveSlotIndex != i)
					{
						inventory.ActiveSlotIndex = i;
					}
					return;
				}
			}
		}

		// ===== DANO / HELPERS =====
		private void HitWithMultiplier(ComponentCreature target, float multiplier)
		{
			if (target == null || m_componentMiner == null || !m_hasSword)
			{
				return;
			}
			// SOLO Rocket: daño directo con Injure, NO con Miner.Hit.
			// Con el Chase normal sin tocar, los dos usaban el mismo Miner.Hit y se bloqueaban por HitInterval.
			// Asi Rocket pega siempre, y Chase sigue pegando aparte con su Miner.Hit (con la espada activa gracias a EnsureSwordActive).
			float goldMult = m_isGold ? 1.5f : 1f;
			float damage = m_componentMiner.AttackPower * multiplier * goldMult * m_random.Float(0.8f, 1.2f);
			if (target.ComponentHealth != null && target.ComponentHealth.Health > 0f)
			{
				target.ComponentHealth.Injure(damage, m_componentCreature, false, "SwordSlash");
			}
			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}

		private void PushTarget(ComponentCreature target, Vector3 dir, float force)
		{
			if (target == null || target.ComponentBody == null)
			{
				return;
			}
			Vector3 v = target.ComponentBody.Velocity;
			v.X += dir.X * force * 0.2f;
			v.Z += dir.Z * force * 0.2f;
			v.Y += 2f;
			target.ComponentBody.Velocity = v;
		}

		private ComponentCreature GetTarget()
		{
			if (m_componentChase != null)
			{
				return m_componentChase.Target;
			}
			return null;
		}

		private bool IsTargetInFront(ComponentCreature target)
		{
			if (target == null)
			{
				return false;
			}
			Vector3 toTarget = target.ComponentBody.Position - m_componentBody.Position;
			toTarget.Y = 0f;
			if (toTarget.LengthSquared() < 0.001f)
			{
				return true;
			}
			toTarget = Vector3.Normalize(toTarget);
			Vector3 fwd = m_componentBody.Matrix.Forward;
			fwd.Y = 0f;
			if (fwd.LengthSquared() < 0.001f)
			{
				return false;
			}
			fwd = Vector3.Normalize(fwd);
			float dot = toTarget.X * fwd.X + toTarget.Z * fwd.Z;
			return dot > 0.5f;
		}

		// Sin deteccion por nombre de template.

		// Igual que ComponentCreature con CreatureCategory: el Type del parametro
		// es el propio enum, no string. En el XML va Type="Game.ComponentRocketKnightBehavior+RocketKnight"
		// (+ porque es enum anidado dentro de la clase).
		// Sin TryLoad: solo el enum y los defaults en C#.
	}
}
