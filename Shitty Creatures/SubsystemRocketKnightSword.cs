using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	// Subsystem para usar las espadas EN MANO del jugador, como en Rocket Knight Adventures.
	//
	// CANON (resumen de lo buscado):
	// - Sparkster: zarigüeya caballero con armadura azul, espada que dispara tiros de energia / fuego,
	//   golpe directo + proyectil de corto alcance, carga del jetpack para spin y dash en 8 direcciones.
	//   Con la espada sagrada completa (6 piezas) pasa a armadura dorada: mas fuerte y carga mas rapido.
	// - Axel Gear: rival, espada larga de filo fino en RKA (3 gemas rojas en la guarda + azul en el pomo),
	//   en Rocket Knight 2010 espada ancha de filo de fuego morado claro, con cables al jetpack que le
	//   permiten disparar fuego desde la espada. Dispara proyectiles, bloquea de frente y contraataca
	//   con dash-slash. Su espada es una de las 7 "Keys to the Seals": espada magica que da gran poder,
	//   lanza electricidad y permite teletransportarse.
	//
	// Por eso SI se pueden dar al jugador: las dos ya son armas de jugador en canon, no solo de NPC.
	// El NPC (ComponentRocketKnightBehavior) y el jugador comparten los mismos numeros de abajo.
	// Si cambias un numero aqui, cambialo tambien ahi para que no queden desbalanceados.
	//
	// JUGADOR NUNCA VUELA. Solo las 2 zarigueyas (NPC) vuelan con jetpack.
	// Este subsystem NO toca FlySpeed / FlyOrder / WalkOrder del jugador: ComponentPlayer
	// los reescribe cada frame desde el input (ver ComponentPlayer.cs). El dash del jugador
	// es solo un impulso horizontal en suelo: se conserva la velocidad Y que ya tenia
	// (gravedad / caida) y nunca se le pone Y = 2. Si el jugador esta en creativo y vuela,
	// es por su propio vuelo de creativo, no por la espada.
	//
	// CONTROLES (movil + PC, sin teclas nuevas):
	// - Tap / Usar (clic): Slash + proyectil. Si no hay enemigo cerca, sale el proyectil visual.
	// - Mantener Apuntar: cargar (0.9s Sparkster / 0.7s Axel, mitad si dorado). Al soltar: Dash en suelo
	//   hacia donde miras. No depende del valor exacto del enum AimState: cualquier llamada a OnAim
	//   = "sigue apuntando", y Update detecta cuando lo suelta por timeout.
	// - Doble tap rapido (< 0.35s): Spin en area.
	// - Axel, enemigo lejos (> 8m): Tap = Teleport detras del enemigo (Key to the Seals).
	// - Axel, enemigo cerca y de frente (<= 2.2m): Tap = ParryCounter -> dash con x1.45 de dano, 1 vez cada 6s (ANTES x2 sin cooldown: cada tap cerca era Parry).
	// - Sparkster, 3 dashes exitosos: Armadura dorada 12s (dano x1.25, carga a mitad de tiempo). ANTES x1.5.
	// - Axel: todo golpe con proyectil / slash aplica quemadura 2s (DoT).
	//
	// NOTA SC2: OnUse devuelve true = "yo hice el dano / efecto". Asi el motor no duplica el golpe
	// con el DefaultMeleePower del CSV. El melee del CSV sigue valiendo cuando pegas directo sin pasar
	// por el subsystem (por ejemplo, al picar una criatura).
	public class SubsystemRocketKnightSword : SubsystemBlockBehavior, IUpdateable
	{
		public static string fName = "SubsystemRocketKnightSword";
		public enum PlayerSword
		{
			Sparkster,
			AxelGear
		}

		// Misma tabla que ComponentRocketKnightBehavior.SwordEffect. Mantener en sync.
		public struct PlayerSwordEffect
		{
			public string EffectName;
			public float ProjectileRange;
			public float ProjectileDamageMultiplier;
			public float BurnDuration;
			public float DashSpeed;
			public float ChargeTime;
			public float SlashDamageMultiplier;
			public float SpinDamageMultiplier;
			public Type SwordBlockType;
			public Color SwordColor;
			public Color ChargeColor;
			public Color TeleportColor;
			public float JetpackFlySpeed; // SOLO NPC. El jugador nunca lo usa, se deja por paridad con ComponentRocketKnightBehavior.
		}

		private static Dictionary<PlayerSword, PlayerSwordEffect> BuildEffects()
		{
			return new Dictionary<PlayerSword, PlayerSwordEffect>
						{
								{
										PlayerSword.Sparkster,
										new PlayerSwordEffect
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
										PlayerSword.AxelGear,
										new PlayerSwordEffect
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

		// ===== PARAMETROS JUGADOR (iguales al NPC) =====
		public float SwordSlashRange = 2.2f;
		public float SpinRange = 2f;
		public float RocketDashDuration = 0.35f;
		public float RocketDashCooldown = 3f;
		public float SwordProjectileCooldown = 1.1f;
		public float SwordSlashCooldown = 0.65f;
		public float SpinCooldown = 4f;
		public float ParryWindow = 0.45f;
		public float ParryCooldown = 6f; // ANTES no existia en jugador: cada tap cerca era Parry
		public float TeleportCooldown = 12f;
		public float GoldArmorDuration = 12f;
		public int DashesForGoldArmor = 3;
		public float DoubleTapTime = 0.35f;

		// ANTI ONE-SHOT V2: dano base fijo, igual que en el NPC. 7 = machete diamante con AttackPower 1.
		// NO usar s.Miner.AttackPower: en el jugador suele ser 1, pero si un buff/armadura lo sube, el raw se disparaba y el tope era lo unico que lo salvaba. Con base fija el dano es predecible.
		private const float BaseDamage = 7f;
		public float AimReleaseTimeout = 0.12f;

		// ===== ESTADO POR JUGADOR (el subsystem es global, cada miner tiene su propio estado) =====
		private class PlayerState
		{
			public ComponentMiner Miner;
			public ComponentCreature Creature;
			public ComponentBody Body;
			public float SlashCooldown;
			public float ProjectileCooldown;
			public float DashCooldown;
			public float SpinCooldown;
			public float TeleportCooldown;
			public float ParryCooldown;
			public float GlobalHitCooldown; // 0.25s entre golpes: frena Slash+Dash / Slash+Spin en el mismo instante
			public double LastUseTime = -100.0;
			public bool IsCharging;
			public float ChargeTimer;
			public bool ChargeReady;
			public double LastAimTime = -100.0;
			public Vector3 AimDirection = Vector3.UnitZ;
			public int SuccessfulDashes;
			public bool IsGold;
			public float GoldTimer;
			public ComponentCreature BurnTarget;
			public float BurnTimer;
			public float BurnTick;
		}

		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		public override int[] HandledBlocks => m_handledBlocks;

		private Dictionary<PlayerSword, PlayerSwordEffect> m_effects;
		private int[] m_handledBlocks = Array.Empty<int>();
		private int m_sparksterIndex = -1;
		private int m_axelIndex = -1;
		private SubsystemTime m_subsystemTime;
		private SubsystemParticles m_subsystemParticles;
		private SubsystemCreatureSpawn m_subsystemCreatureSpawn;
		private RocketKnightParticleSystem m_particleSystem;
		private Dictionary<ComponentMiner, PlayerState> m_states = new Dictionary<ComponentMiner, PlayerState>();
		private Random m_random = new Random();

		public override void Load(ValuesDictionary valuesDictionary)
		{
			base.Load(valuesDictionary);
			m_subsystemTime = base.Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
			m_subsystemCreatureSpawn = base.Project.FindSubsystem<SubsystemCreatureSpawn>(true);
			if (m_effects == null) m_effects = BuildEffects();

			// Resolver indices UNA vez, igual que el behavior del NPC.
			// BlocksManager.AllocateBlock ya escribio SparksterSwordBlock.Index / AxelGearSwordBlock.Index.
			m_sparksterIndex = BlocksManager.GetBlockIndex(typeof(SparksterSwordBlock), false);
			m_axelIndex = BlocksManager.GetBlockIndex(typeof(AxelGearSwordBlock), false);
			List<int> handled = new List<int>();
			if (m_sparksterIndex >= 0) handled.Add(m_sparksterIndex);
			if (m_axelIndex >= 0) handled.Add(m_axelIndex);
			m_handledBlocks = handled.ToArray();

			if (m_subsystemParticles != null)
			{
				m_particleSystem = new RocketKnightParticleSystem();
				m_subsystemParticles.AddParticleSystem(m_particleSystem, false);
			}
		}

		public virtual void Update(float dt)
		{
			if (m_subsystemTime == null) return;
			double now = m_subsystemTime.GameTime;
			List<ComponentMiner> toRemove = null;
			foreach (KeyValuePair<ComponentMiner, PlayerState> pair in m_states)
			{
				PlayerState s = pair.Value;
				if (s.Miner == null || s.Miner.Entity == null || s.Creature == null) continue;

				if (s.SlashCooldown > 0f) s.SlashCooldown -= dt;
				if (s.ProjectileCooldown > 0f) s.ProjectileCooldown -= dt;
				if (s.DashCooldown > 0f) s.DashCooldown -= dt;
				if (s.SpinCooldown > 0f) s.SpinCooldown -= dt;
				if (s.TeleportCooldown > 0f) s.TeleportCooldown -= dt;
				if (s.ParryCooldown > 0f) s.ParryCooldown -= dt;
				if (s.GlobalHitCooldown > 0f) s.GlobalHitCooldown -= dt;

				// Dorado: dura 12s, luego se apaga.
				if (s.IsGold)
				{
					s.GoldTimer -= dt;
					if (s.GoldTimer <= 0f)
					{
						s.IsGold = false;
						if (s != null && s.Miner != null && s.Miner.ComponentPlayer != null && s.Miner.ComponentPlayer.ComponentGui != null) s.Miner.ComponentPlayer.ComponentGui.DisplaySmallMessage(LanguageControl.Get(fName, 0), new Color(180, 180, 180), false, true);
					}
					else SpawnGoldAmbient(s);
				}

				// Quemadura de Axel: tick cada 0.5s.
				UpdateBurn(s, dt);

				// Carga por apuntar: si dejo de llamar OnAim, solto el boton.
				if (s.IsCharging)
				{
					if (now - s.LastAimTime > AimReleaseTimeout)
					{
						bool ready = s.ChargeReady;
						Vector3 dir = s.AimDirection;
						s.IsCharging = false;
						s.ChargeReady = false;
						if (ready) DoDash(s, dir);
					}
					else
					{
						s.ChargeTimer -= dt;
						SpawnCharge(s);
						if (s.ChargeTimer <= 0f && !s.ChargeReady)
						{
							s.ChargeReady = true;
							if (s != null && s.Miner != null && s.Miner.ComponentPlayer != null && s.Miner.ComponentPlayer.ComponentGui != null) s.Miner.ComponentPlayer.ComponentGui.DisplaySmallMessage(LanguageControl.Get(fName, 1), new Color(255, 215, 0), false, true);
							SpawnBurst(s, Center(s), s.Creature != null ? new Color(255, 215, 0) : new Color(255, 255, 255), 10);
						}
					}
				}
			}
			if (toRemove != null)
			{
				foreach (ComponentMiner m in toRemove) m_states.Remove(m);
			}
		}

		// ===== ON USE = TAP =====
		public override bool OnUse(Ray3 ray, ComponentMiner componentMiner)
		{
			PlayerSword? kind = GetSwordInHand(componentMiner);
			if (kind == null) return false;
			PlayerState s = GetState(componentMiner);
			if (s == null) return false;
			PlayerSwordEffect effect = m_effects[kind.Value];
			double now = m_subsystemTime != null ? m_subsystemTime.GameTime : 0.0;

			// Doble tap = Spin. Se chequea ANTES del slash para que no pegue dos veces.
			if (now - s.LastUseTime < DoubleTapTime && s.SpinCooldown <= 0f)
			{
				s.LastUseTime = -100.0;
				DoSpin(s, effect);
				return true;
			}
			s.LastUseTime = now;

			// Buscar objetivo en la mira.
			ComponentCreature target = FindTargetAlongRay(ray, effect.ProjectileRange, s.Creature);

			// Axel, lejos: Teleport (Key to the Seals) en vez de proyectil.
			if (kind.Value == PlayerSword.AxelGear && target != null && s.TeleportCooldown <= 0f)
			{
				float dist = Vector3.Distance(s.Body.Position, target.ComponentBody.Position);
				if (dist > 8f)
				{
					DoTeleport(s, effect, target);
					return true;
				}
			}

			// Axel, cerca y de frente: ParryCounter en vez de slash normal.
			// ANTES: SIEMPRE era Parry x2, nunca salia el slash normal. Ahora solo 1 vez cada 6s.
			if (kind.Value == PlayerSword.AxelGear && target != null && s.ParryCooldown <= 0f)
			{
				float dist = Vector3.Distance(s.Body.Position, target.ComponentBody.Position);
				if (dist <= SwordSlashRange && IsInFront(s, target))
				{
					DoParryCounter(s, effect, target);
					return true;
				}
			}

			// Tap mientras te mueves rapido y dash listo: Dash directo (sin cargar).
			// Asi en movil tambien puedes dashear sin tener que mantener apuntar.
			// Solo horizontal: si usaramos Velocity.Length() completo, caer / saltar tambien dispararia el dash.
			if (s.DashCooldown <= 0f && s.Body != null && new Vector2(s.Body.Velocity.X, s.Body.Velocity.Z).Length() > 3f && FindNearest(s, 2.5f) != null) // ANTES: correr ya convertia CADA tap en Dash x1.8
			{
				Vector3 dir = ray.Direction;
				dir.Y = 0f;
				if (dir.LengthSquared() > 0.001f) dir = Vector3.Normalize(dir);
				DoDash(s, dir);
				return true;
			}

			// Default: Slash + proyectil de energia / fuego.
			DoSlashProjectile(s, effect, ray, target);
			return true;
		}

		// ===== ON AIM = MANTENER APUNTAR PARA CARGAR =====
		// No usamos el valor de AimState para no depender de como se llame en tu build.
		// Cada llamada = "sigue apuntando". Update suelta el dash cuando dejan de llegar llamadas.
		public override bool OnAim(Ray3 aim, ComponentMiner componentMiner, AimState state)
		{
			PlayerSword? kind = GetSwordInHand(componentMiner);
			if (kind == null) return false;
			PlayerState s = GetState(componentMiner);
			if (s == null) return false;
			PlayerSwordEffect effect = m_effects[kind.Value];
			if (m_subsystemTime == null) return false;

			if (!s.IsCharging)
			{
				s.IsCharging = true;
				float charge = effect.ChargeTime;
				if (s.IsGold) charge *= 0.5f;
				s.ChargeTimer = charge;
				s.ChargeReady = false;
			}
			s.LastAimTime = m_subsystemTime.GameTime;
			Vector3 dir = aim.Direction;
			dir.Y = 0f;
			if (dir.LengthSquared() > 0.001f) s.AimDirection = Vector3.Normalize(dir);
			return true;
		}

		// ===== MOVES =====
		private void DoSlashProjectile(PlayerState s, PlayerSwordEffect effect, Ray3 ray, ComponentCreature target)
		{
			if (s.ProjectileCooldown > 0f || s.SlashCooldown > 0f) return; // ANTES && : a los 0.65s ya dejaba pegar aunque el proyectil seguia en cooldown
			if (s.GlobalHitCooldown > 0f) return;
			s.ProjectileCooldown = SwordProjectileCooldown;
			s.SlashCooldown = SwordSlashCooldown;

			Vector3 origin = Center(s);
			Vector3 dir = ray.Direction;
			if (dir.LengthSquared() > 0.001f) dir = Vector3.Normalize(dir);

			// Visual del proyectil: linea de particulas hacia donde miras.
			if (m_particleSystem != null)
			{
				for (int i = 1; i <= 6; i++)
				{
					Vector3 p = origin + dir * (i * 1.2f);
					m_particleSystem.Burst(p, effect.SwordColor, 2, 0.3f, 0.35f, 1f, 0.2f, 0f, dir * 2f);
				}
			}

			if (target != null)
			{
				if (!Damage(s, target, effect.ProjectileDamageMultiplier, "SwordProjectile", 0.30f)) return;
				s.GlobalHitCooldown = 0.25f;
				SpawnSlash(s, effect, target);
				if (effect.BurnDuration > 0f)
				{
					s.BurnTarget = target;
					s.BurnTimer = effect.BurnDuration;
					s.BurnTick = 0f;
				}
			}
		}

		private void DoDash(PlayerState s, Vector3 dir)
		{
			if (s.DashCooldown > 0f) return;
			if (s.GlobalHitCooldown > 0f) return;
			PlayerSword? kind = GetSwordInHand(s.Miner);
			if (kind == null) return;
			PlayerSwordEffect effect = m_effects[kind.Value];

			s.DashCooldown = RocketDashCooldown;
			float speed = effect.DashSpeed * (s.IsGold ? 1.3f : 1f);
			// Dash en suelo: aplanar la direccion, nunca subir.
			dir.Y = 0f;
			if (dir.LengthSquared() > 0.001f) dir = Vector3.Normalize(dir);
			else
			{
				dir = s.Body.Matrix.Forward;
				dir.Y = 0f;
				if (dir.LengthSquared() > 0.001f) dir = Vector3.Normalize(dir);
			}

			// NUNCA tocar FlySpeed / FlyOrder / WalkOrder del jugador.
			// Solo impulso horizontal. Se conserva la Y actual para no volar ni flotar:
			// si estaba en suelo, Y ~ 0 y sigue en suelo; si estaba cayendo, sigue cayendo.
			float vy = s.Body.Velocity.Y;
			s.Body.Velocity = new Vector3(dir.X * speed, vy, dir.Z * speed);
			SpawnDashTrail(s, effect, dir);
			if (s != null && s.Miner != null && s.Miner.ComponentPlayer != null && s.Miner.ComponentPlayer.ComponentGui != null) s.Miner.ComponentPlayer.ComponentGui.DisplaySmallMessage(LanguageControl.Get(fName, 2) + (kind == PlayerSword.AxelGear ? "Axel Gear" : "Sparkster"), effect.SwordColor, false, true);

			// Si al dashear quedas pegado al enemigo, pegas 1.3x y cuenta para dorado. ANTES 1.8x + dorado 1.5x = 2.7x.
			ComponentCreature target = FindNearest(s, 2.5f);
			if (target != null)
			{
				if (Damage(s, target, 1.3f, "SwordDash", 0.38f))
				{
					PushTarget(target, dir, 12f);
					s.SuccessfulDashes++;
					TryActivateGold(s);
					s.SlashCooldown = MathUtils.Max(s.SlashCooldown, 0.45f);
					s.ProjectileCooldown = MathUtils.Max(s.ProjectileCooldown, 0.45f);
					s.GlobalHitCooldown = 0.25f;
				}
			}
		}

		private void DoSpin(PlayerState s, PlayerSwordEffect effect)
		{
			if (s.GlobalHitCooldown > 0f) return; // si el slash del doble-tap acaba de pegar, el spin espera al siguiente tap, no se suma en el mismo instante
			s.SpinCooldown = SpinCooldown;
			SpawnSpin(s, effect);
			if (s != null && s.Miner != null && s.Miner.ComponentPlayer != null && s.Miner.ComponentPlayer.ComponentGui != null) s.Miner.ComponentPlayer.ComponentGui.DisplaySmallMessage(LanguageControl.Get(fName, 3) + (GetSwordInHand(s.Miner) == PlayerSword.AxelGear ? "Axel Gear" : "Sparkster"), effect.SwordColor, false, true);
			List<ComponentCreature> hits = FindAllAround(s, SpinRange);
			bool hitAny = false;
			foreach (ComponentCreature t in hits)
			{
				if (Damage(s, t, effect.SpinDamageMultiplier, "SwordSpin", 0.30f)) hitAny = true;
			}
			if (hitAny)
			{
				s.SlashCooldown = MathUtils.Max(s.SlashCooldown, 0.45f);
				s.ProjectileCooldown = MathUtils.Max(s.ProjectileCooldown, 0.45f);
				s.GlobalHitCooldown = 0.25f;
			}
			if (hitAny && s.Miner != null)
			{
				// Spin no cuenta para dorado, solo el dash. Asi no se farmea dorado girando en sitio.
			}
		}

		private void DoParryCounter(PlayerState s, PlayerSwordEffect effect, ComponentCreature target)
		{
			// Parry de Axel simplificado para jugador: bloqueas de frente y contraatacas con dash x1.45. ANTES x2 sin cooldown.
			if (s.GlobalHitCooldown > 0f) return;
			SpawnParry(s, effect);
			if (s != null && s.Miner != null && s.Miner.ComponentPlayer != null && s.Miner.ComponentPlayer.ComponentGui != null) s.Miner.ComponentPlayer.ComponentGui.DisplaySmallMessage(LanguageControl.Get(fName, 4), new Color(255, 255, 200), false, true);
			Vector3 dir = target.ComponentBody.Position - s.Body.Position;
			dir.Y = 0f;
			if (dir.LengthSquared() > 0.001f) dir = Vector3.Normalize(dir);
			s.DashCooldown = RocketDashCooldown;
			if (!Damage(s, target, 1.45f, "SwordParry", 0.38f)) return;
			s.ParryCooldown = ParryCooldown; // 6s: el siguiente tap cerca ya es slash normal
			s.SlashCooldown = MathUtils.Max(s.SlashCooldown, 0.5f);
			s.ProjectileCooldown = MathUtils.Max(s.ProjectileCooldown, 0.5f);
			s.GlobalHitCooldown = 0.25f;
			PushTarget(target, dir, 18f);
			s.SuccessfulDashes++;
			TryActivateGold(s);
		}

		private void DoTeleport(PlayerState s, PlayerSwordEffect effect, ComponentCreature target)
		{
			s.TeleportCooldown = TeleportCooldown;
			SpawnTeleport(s, effect, s.Body.Position);
			Vector3 fwd = target.ComponentBody.Matrix.Forward;
			fwd.Y = 0f;
			if (fwd.LengthSquared() > 0.001f) fwd = Vector3.Normalize(fwd);
			Vector3 behind = target.ComponentBody.Position - fwd * 2f;
			// Mantener la Y DEL JUGADOR, no la del objetivo: si el enemigo esta en colina / volando,
			// el jugador no debe aparecer flotando. La gravedad lo baja si hace falta.
			behind.Y = s.Body.Position.Y;
			float oldVy = s.Body.Velocity.Y;
			s.Body.Position = behind;
			// Frenar solo el impulso horizontal, conservar la caida / gravedad.
			s.Body.Velocity = new Vector3(0f, oldVy, 0f);
			SpawnTeleport(s, effect, behind);
			if (s != null && s.Miner != null && s.Miner.ComponentPlayer != null && s.Miner.ComponentPlayer.ComponentGui != null) s.Miner.ComponentPlayer.ComponentGui.DisplaySmallMessage(LanguageControl.Get(fName, 5), effect.TeleportColor, false, true);
			s.SlashCooldown = MathUtils.Max(s.SlashCooldown, 0.3f); // sin slash instantaneo al aparecer
			s.ProjectileCooldown = MathUtils.Max(s.ProjectileCooldown, 0.3f);
			s.GlobalHitCooldown = MathUtils.Max(s.GlobalHitCooldown, 0.25f);
			// Al aparecer detras, el siguiente tap pega de frente, no hace falta pegar aqui.
		}

		private void TryActivateGold(PlayerState s)
		{
			PlayerSword? kind = GetSwordInHand(s.Miner);
			if (kind != PlayerSword.Sparkster) return;
			if (s.IsGold) return;
			if (s.SuccessfulDashes >= DashesForGoldArmor)
			{
				s.IsGold = true;
				s.GoldTimer = GoldArmorDuration;
				s.SuccessfulDashes = 0;
				SpawnBurst(s, Center(s), new Color(255, 215, 0), 16);
				if (s != null && s.Miner != null && s.Miner.ComponentPlayer != null && s.Miner.ComponentPlayer.ComponentGui != null) s.Miner.ComponentPlayer.ComponentGui.DisplaySmallMessage(LanguageControl.Get(fName, 6), new Color(255, 215, 0), false, true);
			}
		}

		private void UpdateBurn(PlayerState s, float dt)
		{
			if (s.BurnTarget == null) return;
			if (s.BurnTimer <= 0f || s.BurnTarget.ComponentHealth == null || s.BurnTarget.ComponentHealth.Health <= 0f)
			{
				s.BurnTarget = null;
				s.BurnTimer = 0f;
				return;
			}
			s.BurnTimer -= dt;
			s.BurnTick += dt;
			if (s.BurnTick >= 0.5f)
			{
				s.BurnTick = 0f;
				ComponentCreature t = s.BurnTarget;
				if (t.ComponentHealth != null && t.ComponentHealth.Health > 0f)
				{
					t.ComponentHealth.Injure(CappedDamageAmount(t, 0.05f), s.Creature, false, "FireSlashBurn"); // ANTES 1.5 plano: contra bichos de resiliencia 6 los mataba solo el burn
				}
				if (m_particleSystem != null && t.ComponentBody != null)
				{
					Vector3 c = t.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
					m_particleSystem.Burst(c, new Color(255, 120, 20), 3, 0.3f, 0.4f, 1f, 0.3f, -1f, new Vector3(0f, 1.5f, 0f));
				}
			}
		}

		// ===== MENSAJES GUI (jugador, SIN LANG por ahora) - SOLO SMALL, NO LARGE =====
		// Textos en espanol directo, sin LanguageControl.Get. Cuando se haga el lang, cambiar solo los strings de aqui.
		// Solo movimientos especiales llevan mensaje. El slash normal NO, porque pegaria cada 0.65s y spamearia.
		// Sin metodos de Gui: el DisplaySmallMessage va directo en cada sitio.
		// Gui = s.Miner.ComponentPlayer.ComponentGui. Si no es jugador, no muestra nada.
		// Si no es jugador (miner.ComponentPlayer == null), no muestra nada.
		// ===== TARGETING =====
		// CORREGIDO: antes usaba otro nombre de subsystem que no existe en este build.
		// La lista real es SubsystemCreatureSpawn.Creatures
		// (Dictionary<ComponentCreature,bool>.KeyCollection, ver SubsystemCreatureSpawn.cs).
		// Cambia solo estos 3 metodos si cambia. El resto no toca criaturas directamente.
		private ComponentCreature FindTargetAlongRay(Ray3 ray, float range, ComponentCreature self)
		{
			if (m_subsystemCreatureSpawn == null) return null;
			ComponentCreature best = null;
			float bestT = float.MaxValue;
			foreach (ComponentCreature c in m_subsystemCreatureSpawn.Creatures)
			{
				if (c == null || c == self) continue;
				if (c.ComponentBody == null || c.ComponentHealth == null) continue;
				if (c.ComponentHealth.Health <= 0f) continue;
				Vector3 to = c.ComponentBody.Position - ray.Position;
				float t = Vector3.Dot(to, ray.Direction);
				if (t < 0f || t > range) continue;
				Vector3 closest = ray.Position + ray.Direction * t;
				float perp = Vector3.Distance(c.ComponentBody.Position, closest);
				if (perp > 1.2f) continue;
				if (t < bestT) { bestT = t; best = c; }
			}
			return best;
		}

		private ComponentCreature FindNearest(PlayerState s, float range)
		{
			if (m_subsystemCreatureSpawn == null || s.Body == null) return null;
			ComponentCreature best = null;
			float bestD = float.MaxValue;
			foreach (ComponentCreature c in m_subsystemCreatureSpawn.Creatures)
			{
				if (c == null || c == s.Creature) continue;
				if (c.ComponentBody == null || c.ComponentHealth == null) continue;
				if (c.ComponentHealth.Health <= 0f) continue;
				float d = Vector3.Distance(s.Body.Position, c.ComponentBody.Position);
				if (d <= range && d < bestD) { bestD = d; best = c; }
			}
			return best;
		}

		private List<ComponentCreature> FindAllAround(PlayerState s, float range)
		{
			List<ComponentCreature> list = new List<ComponentCreature>();
			if (m_subsystemCreatureSpawn == null || s.Body == null) return list;
			foreach (ComponentCreature c in m_subsystemCreatureSpawn.Creatures)
			{
				if (c == null || c == s.Creature) continue;
				if (c.ComponentBody == null || c.ComponentHealth == null) continue;
				if (c.ComponentHealth.Health <= 0f) continue;
				if (Vector3.Distance(s.Body.Position, c.ComponentBody.Position) <= range) list.Add(c);
			}
			return list;
		}

		// ===== HELPERS =====
		private PlayerState GetState(ComponentMiner miner)
		{
			if (miner == null || miner.Entity == null) return null;
			PlayerState s;
			if (!m_states.TryGetValue(miner, out s))
			{
				ComponentCreature creature = miner.Entity.FindComponent<ComponentCreature>(true);
				ComponentBody body = miner.Entity.FindComponent<ComponentBody>(true);
				if (creature == null || body == null) return null;
				s = new PlayerState { Miner = miner, Creature = creature, Body = body };
				m_states[miner] = s;
			}
			else
			{
				// Refrescar por si el jugador reaparecio.
				if (s.Creature == null) s.Creature = miner.Entity.FindComponent<ComponentCreature>(true);
				if (s.Body == null) s.Body = miner.Entity.FindComponent<ComponentBody>(true);
			}
			return s;
		}

		// "En mano" = slot activo. No basta con tenerla en el inventario.
		private PlayerSword? GetSwordInHand(ComponentMiner miner)
		{
			if (miner == null || miner.Inventory == null) return null;
			if (miner.Inventory.ActiveSlotIndex < 0) return null;
			int value = miner.Inventory.GetSlotValue(miner.Inventory.ActiveSlotIndex);
			int contents = Terrain.ExtractContents(value);
			if (contents == m_sparksterIndex) return PlayerSword.Sparkster;
			if (contents == m_axelIndex) return PlayerSword.AxelGear;
			return null;
		}

		// Tope anti one-shot: Injure(dano) quita dano / AttackResilience de vida (0-1).
		// dano <= maxHealthLoss * AttackResilience. Ej: resiliencia 12, tope 0.30 -> max 3.6 = 30% de vida.
		private float CappedDamageAmount(ComponentCreature target, float maxHealthLoss)
		{
			if (target == null || target.ComponentHealth == null) return 0f;
			float res = target.ComponentHealth.AttackResilience;
			if (res <= 0.01f) res = 12f;
			return res * maxHealthLoss;
		}

		private bool Damage(PlayerState s, ComponentCreature target, float multiplier, string cause)
		{
			return Damage(s, target, multiplier, cause, 0.30f);
		}

		private bool Damage(PlayerState s, ComponentCreature target, float multiplier, string cause, float maxHealthLoss)
		{
			if (target == null || s.Miner == null) return false;
			float goldMult = s.IsGold ? 1.25f : 1f; // ANTES 1.5: con Parry x2 se iba a 3.0x
													// ANTES: s.Miner.AttackPower. Ahora base fija 7. StrengthFactor si se respeta, el Min() con el tope lo frena igual.
			float raw = BaseDamage * multiplier * goldMult * s.Miner.StrengthFactor * m_random.Float(0.8f, 1.2f);
			float damage = MathUtils.Min(raw, CappedDamageAmount(target, maxHealthLoss));
			if (target.ComponentHealth != null && target.ComponentHealth.Health > 0f)
			{
				target.ComponentHealth.Injure(damage, s.Creature, false, cause);
			}
			if (s.Creature != null && s.Creature.ComponentCreatureSounds != null)
			{
				s.Creature.ComponentCreatureSounds.PlayAttackSound();
			}
			return true;
		}

		// Empujon SOLO al enemigo golpeado. Nunca se llama con el jugador como target.
		private void PushTarget(ComponentCreature target, Vector3 dir, float force)
		{
			if (target == null || target.ComponentBody == null) return;
			Vector3 v = target.ComponentBody.Velocity;
			v.X += dir.X * force * 0.2f;
			v.Z += dir.Z * force * 0.2f;
			v.Y += 2f;
			target.ComponentBody.Velocity = v;
		}

		private bool IsInFront(PlayerState s, ComponentCreature target)
		{
			if (target == null || s.Body == null) return false;
			Vector3 to = target.ComponentBody.Position - s.Body.Position;
			to.Y = 0f;
			if (to.LengthSquared() < 0.001f) return true;
			to = Vector3.Normalize(to);
			Vector3 fwd = s.Body.Matrix.Forward;
			fwd.Y = 0f;
			if (fwd.LengthSquared() < 0.001f) return false;
			fwd = Vector3.Normalize(fwd);
			return (to.X * fwd.X + to.Z * fwd.Z) > 0.5f;
		}

		private Vector3 Center(PlayerState s)
		{
			if (s.Body == null) return Vector3.Zero;
			return s.Body.Position + new Vector3(0f, 1f, 0f);
		}

		private void SpawnBurst(PlayerState s, Vector3 center, Color color, int count)
		{
			if (m_particleSystem == null) return;
			m_particleSystem.Burst(center, color, count, 0.3f, 0.4f, 2f, 0.4f, 0f, Vector3.Zero);
		}

		private void SpawnCharge(PlayerState s)
		{
			if (m_particleSystem == null) return;
			PlayerSword? kind = GetSwordInHand(s.Miner);
			if (kind == null) return;
			Color c = m_effects[kind.Value].ChargeColor;
			m_particleSystem.Burst(Center(s), c, 1, 0.25f, 0.5f, 1f, 0.5f, -0.5f, new Vector3(0f, 1f, 0f));
		}

		private void SpawnGoldAmbient(PlayerState s)
		{
			if (m_particleSystem == null) return;
			m_particleSystem.Burst(Center(s), new Color(255, 215, 0), 1, 0.25f, 0.5f, 1f, 0.5f, -0.5f, new Vector3(0f, 1f, 0f));
		}

		private void SpawnDashTrail(PlayerState s, PlayerSwordEffect effect, Vector3 dir)
		{
			if (m_particleSystem == null) return;
			m_particleSystem.Burst(Center(s), effect.SwordColor, 8, 0.3f, 0.4f, 2f, 0.4f, 0f, -dir * 2f);
		}

		private void SpawnSlash(PlayerState s, PlayerSwordEffect effect, ComponentCreature target)
		{
			if (m_particleSystem == null || target == null || target.ComponentBody == null) return;
			Vector3 c = target.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
			m_particleSystem.Burst(c, effect.SwordColor, 6, 0.3f, 0.35f, 2f, 0.4f, 0f, Vector3.Zero);
		}

		private void SpawnSpin(PlayerState s, PlayerSwordEffect effect)
		{
			if (m_particleSystem == null) return;
			m_particleSystem.Burst(Center(s), effect.SwordColor, 12, 0.35f, 0.4f, 3f, 1f, 0f, Vector3.Zero);
		}

		private void SpawnParry(PlayerState s, PlayerSwordEffect effect)
		{
			if (m_particleSystem == null) return;
			m_particleSystem.Burst(Center(s), new Color(255, 255, 200), 8, 0.25f, 0.4f, 2f, 0.4f, 0f, Vector3.Zero);
		}

		private void SpawnTeleport(PlayerState s, PlayerSwordEffect effect, Vector3 pos)
		{
			if (m_particleSystem == null) return;
			m_particleSystem.Burst(pos + new Vector3(0f, 1f, 0f), effect.TeleportColor, 10, 0.35f, 0.5f, 2f, 0.6f, -0.5f, new Vector3(0f, 2f, 0f));
		}
	}
}
