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
	// El tipo de criatura se detecta por el parametro RocketKnightType o por el nombre
	// del EntityTemplate (Sparkster / AxelGear), asi el mismo componente sirve para los 2.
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
			// Espada = machete recoloreado, sin modelo nuevo. Index del Block + tinte que usa su DrawBlock.
			public int SwordBlockIndex;
			public string SwordBlockName;
			public Color SwordColor;
		}

		// ===== DICCIONARIO CON EL TYPE DEL ENUM COMO KEY (como CreatureCategory) =====
		// Key = RocketKnight, Value = efecto de su espada. Nada de audios aqui.
		private static readonly Dictionary<RocketKnight, SwordEffect> SwordEffects = new Dictionary<RocketKnight, SwordEffect>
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
					SwordBlockName = "SparksterSwordBlock",
						SwordBlockIndex = SparksterSwordBlock.Index,
					SwordColor = new Color(120, 200, 255)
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
					SwordBlockName = "AxelGearSwordBlock",
						SwordBlockIndex = AxelGearSwordBlock.Index,
					SwordColor = new Color(190, 90, 255)
				}
			}
		};

		// ===== PUBLICAS =====
		public UpdateOrder UpdateOrder => UpdateOrder.Default;
		public override float ImportanceLevel => m_importanceLevel;
		public RocketKnight KnightType => m_knight;
		public string CurrentEffect => m_effect.EffectName;
		public int CurrentSwordBlockIndex => m_effect.SwordBlockIndex;
		public Color CurrentSwordColor => m_effect.SwordColor;
		public string CurrentSwordBlockName => m_effect.SwordBlockName;
		public bool HasSword => m_hasSword;
		public bool IsGoldArmor => m_isGold;
		public RocketMove CurrentMove => m_currentMove;
		public string CurrentState => m_stateMachine.CurrentState;
		public bool IsInSpecialMove => CurrentState == "Charging" || CurrentState == "Dashing" || CurrentState == "Spinning" || CurrentState == "Parrying" || CurrentState == "Teleporting";

		// ===== PARAMETROS CONFIGURABLES (desde XML, con defaults si no vienen) =====
		public RocketKnight ConfigKnightType = RocketKnight.Sparkster;
		public bool AutoDetectKnightType = true;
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
			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);

			// Parametros opcionales: si no estan en el XML, quedan los defaults de arriba.
			TryLoadFloat(valuesDictionary, "SwordSlashRange", ref SwordSlashRange);
			TryLoadFloat(valuesDictionary, "SpinRange", ref SpinRange);
			TryLoadFloat(valuesDictionary, "RocketDashDuration", ref RocketDashDuration);
			TryLoadFloat(valuesDictionary, "RocketDashCooldown", ref RocketDashCooldown);
			TryLoadFloat(valuesDictionary, "SwordProjectileCooldown", ref SwordProjectileCooldown);
			TryLoadFloat(valuesDictionary, "SwordSlashCooldown", ref SwordSlashCooldown);
			TryLoadFloat(valuesDictionary, "SpinCooldown", ref SpinCooldown);
			TryLoadFloat(valuesDictionary, "ParryCooldown", ref ParryCooldown);
			TryLoadFloat(valuesDictionary, "ParryWindow", ref ParryWindow);
			TryLoadFloat(valuesDictionary, "TeleportCooldown", ref TeleportCooldown);
			TryLoadFloat(valuesDictionary, "GoldArmorDuration", ref GoldArmorDuration);
			TryLoadInt(valuesDictionary, "DashesForGoldArmor", ref DashesForGoldArmor);
			TryLoadBool(valuesDictionary, "AutoDetectKnightType", ref AutoDetectKnightType);

			// Tipo: 1) parametro RocketKnightType si viene, 2) auto-detect por nombre del template.
			m_knight = ConfigKnightType;
			bool hasParam = TryLoadKnight(valuesDictionary, "RocketKnightType", ref m_knight);
			if (AutoDetectKnightType || !hasParam)
			{
				RocketKnight detected;
				if (TryDetectKnightFromTemplate(out detected))
				{
					// Si el XML ya dijo explicitamente el tipo, ese manda. Si no, usa el detectado.
					if (!hasParam)
					{
						m_knight = detected;
					}
				}
			}
			ConfigKnightType = m_knight;
			m_effect = SwordEffects[m_knight];

			SetupStateMachine();
		}

		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			valuesDictionary.SetValue<RocketKnight>("RocketKnightType", m_knight);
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

				// Axel: teletransporte con rayo cuando esta lejos o tocado
				if (m_knight == RocketKnight.AxelGear && m_teleportCooldown <= 0f && (dist > 8f || m_componentHealth.Health < 35f))
				{
					m_stateMachine.TransitionTo("Teleporting");
					return;
				}

				// Axel: parry frontal si el objetivo esta cerca y de frente
				if (m_knight == RocketKnight.AxelGear && m_parryCooldown <= 0f && dist <= 3.5f && IsTargetInFront(target))
				{
					m_stateMachine.TransitionTo("Parrying");
					return;
				}

				// Spin si esta pegado (en el juego es el ataque quieto cuando no hay direccion)
				if (dist <= SpinRange && m_spinCooldown <= 0f)
				{
					m_stateMachine.TransitionTo("Spinning");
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
				// Contraataque: si entra en rango de espada de frente durante la ventana, Dash-Slash
				if (dist <= SwordSlashRange && IsTargetInFront(target))
				{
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
				Vector3 behind = target.ComponentBody.Position - targetFwd * 2f;
				behind.Y = target.ComponentBody.Position.Y + 0.2f;
				m_componentBody.Position = behind;
				m_componentBody.Velocity = Vector3.Zero;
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
				return;
			}
			// Puerta de la espada: se revisa cada frame. Sin espada en inventario, nada.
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
				m_stateMachine.Update();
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

			// Quemadura de Axel (FireSlash)
			UpdateBurn(dt);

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
				}
				m_burnTick = 0.5f;
			}
			if (m_burnTimer <= 0f)
			{
				m_burnTarget = null;
			}
		}

		// ===== ESPADA EN INVENTARIO =====
		private int GetSwordBlockIndex()
		{
			if (string.IsNullOrEmpty(m_effect.SwordBlockName))
			{
				return -1;
			}
			return BlocksManager.GetBlockIndex(m_effect.SwordBlockName, false);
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

		// ===== DETECCION / LOAD HELPERS =====
		private bool TryDetectKnightFromTemplate(out RocketKnight knight)
		{
			knight = RocketKnight.Sparkster;
			try
			{
				string name = Entity.ValuesDictionary.DatabaseObject.Name;
				if (!string.IsNullOrEmpty(name))
				{
					if (name.IndexOf("Axel", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						knight = RocketKnight.AxelGear;
						return true;
					}
					if (name.IndexOf("Sparkster", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						knight = RocketKnight.Sparkster;
						return true;
					}
				}
			}
			catch
			{
			}
			return false;
		}

		// Igual que ComponentCreature con CreatureCategory: el Type del parametro
		// es el propio enum, no string. En el XML va Type="Game.ComponentRocketKnightBehavior+RocketKnight"
		// (+ porque es enum anidado dentro de la clase) y aqui se lee con GetValue<RocketKnight>.
		private bool TryLoadKnight(ValuesDictionary valuesDictionary, string key, ref RocketKnight value)
		{
			try
			{
				value = valuesDictionary.GetValue<RocketKnight>(key);
				return true;
			}
			catch
			{
			}
			return false;
		}

		private void TryLoadFloat(ValuesDictionary valuesDictionary, string key, ref float value)
		{
			try
			{
				value = valuesDictionary.GetValue<float>(key);
			}
			catch
			{
			}
		}

		private void TryLoadInt(ValuesDictionary valuesDictionary, string key, ref int value)
		{
			try
			{
				value = valuesDictionary.GetValue<int>(key);
			}
			catch
			{
			}
		}

		private void TryLoadBool(ValuesDictionary valuesDictionary, string key, ref bool value)
		{
			try
			{
				value = valuesDictionary.GetValue<bool>(key);
			}
			catch
			{
			}
		}
	}
}
