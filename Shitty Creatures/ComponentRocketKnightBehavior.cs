using System;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	/// <summary>
	///     Comportamiento Rocket Knight (Rocket Knight Adventures 1993, Sparkster 1994,
	///     Rocket Knight 2010) para Sparkster y Axel Gear.
	///     - Sparkster: corte, haz energetico, giro 360, rocket dash, ademas de
	///       Burst Vortex (refleja proyectiles), Rocket Drill (perfora), y puede
	///       alternar a un estado Gold Sparkster (mas dano, carga mas rapida).
	///     - Axel Gear: agresivo, con dash frecuente, doble haz, drill dive, slide kick,
	///       teletransporte con descarga electrica, barreras de rayos, misiles y
	///       patadas cohete.
	///     Regla de la saga: las tecnicas de caballero salen de la espada.
	///     Sin espada en el inventario del minero, solo melee normal.
	///     Cada tecnica se anuncia con particulas y sonido. Dano topado para evitar one-shot.
	/// </summary>
	public class ComponentRocketKnightBehavior : ComponentBehavior, IUpdateable
	{
		public enum RocketKnightType
		{
			Sparkster,
			AxelGear
		}
		public bool IsWave => m_waveWindup > 0f || m_waveRecoverTimer > 0f;
		public bool IsRecovering => m_isRecovering;
		public bool IsVortex => m_vortexTimer > 0f;
		public bool IsBarrier => m_barrierTimer > 0f;
		public bool IsMissile => m_missileTimer > 0f;
		public float DashProgress => m_isDashing && m_dashDuration > 0f ? MathUtils.Clamp(1f - m_dashTimer / m_dashDuration, 0f, 1f) : 0f;
		public float SpinProgress => m_isSpinning && m_spinDuration > 0f ? MathUtils.Clamp(1f - m_spinTimer / m_spinDuration, 0f, 1f) : 0f;
		public float SlideProgress => m_slideTimer > 0f ? MathUtils.Clamp(1f - m_slideTimer / 0.35f, 0f, 1f) : 0f;
		public float TeleportProgress => m_teleportTimer > 0f ? MathUtils.Clamp(1f - m_teleportTimer / 0.3f, 0f, 1f) : 0f;
		public float VortexProgress => m_vortexTimer > 0f ? MathUtils.Clamp(1f - m_vortexTimer / 0.4f, 0f, 1f) : 0f;
		public float BarrierProgress => m_barrierTimer > 0f ? MathUtils.Clamp(1f - m_barrierTimer / 0.5f, 0f, 1f) : 0f;
		public float MissileProgress => m_missileTimer > 0f ? MathUtils.Clamp(1f - m_missileTimer / 0.2f, 0f, 1f) : 0f;
		public float RecoverProgress => m_isRecovering ? MathUtils.Clamp(1f - m_recoverTimer / 0.6f, 0f, 1f) : 0f;
		// 0 a 0.4 = windup, 0.4 = sale el haz, 0.4 a 1 = follow-through del corte.
		public float WaveProgress => m_waveWindup > 0f
				? (0.25f - m_waveWindup) / 0.25f * 0.4f
				: (m_waveRecoverTimer > 0f ? 0.4f + (0.22f - m_waveRecoverTimer) / 0.22f * 0.6f : 0f);
		public RocketKnightType Type { get; private set; } = RocketKnightType.Sparkster;
		public UpdateOrder UpdateOrder => UpdateOrder.Default;
		public override float ImportanceLevel => 0f;

		public bool IsChargingRocket => m_isCharging;
		public bool IsRocketDashing => m_isDashing;
		public bool IsDrillDive => m_isDashing && m_isDrill;
		public bool IsSpinning => m_isSpinning;
		public bool IsSliding => m_slideTimer > 0f;
		public bool IsTeleporting => m_teleportTimer > 0f;
		public bool IsGoldSparkster => m_isGoldSparkster;
		public bool HasSword => m_hasSword;
		public float ChargeProgress => m_isCharging && m_chargeDuration > 0f ? 1f - m_chargeTimer / m_chargeDuration : 0f;
		private float m_goldSparksterTimer;
		private float m_goldSparksterCooldown;
		private const float GoldSparksterDuration = 8f;
		private const float GoldSparksterCooldownTime = 30f;
		private const float GoldSparksterHealthThreshold = 0.35f; // 35% de vida máxima
		private KnightSwordParticleSystem.SwordType ParticleSwordType
		{
			get
			{
				if (Type == RocketKnightType.AxelGear) return KnightSwordParticleSystem.SwordType.AxelGear;
				return m_isGoldSparkster
					? KnightSwordParticleSystem.SwordType.GoldSparkster
					: KnightSwordParticleSystem.SwordType.Sparkster;
			}
		}

		private SubsystemBodies m_subsystemBodies;
		private SubsystemParticles m_subsystemParticles;
		private SubsystemAudio m_subsystemAudio;
		private ComponentCreature m_componentCreature;
		private ComponentMiner m_componentMiner;
		private ComponentCreatureModel m_componentCreatureModel;
		private ComponentNewChaseBehavior m_chase;
		private ComponentPathfinding m_componentPathfinding;
		private Random m_random = new Random();
		private DynamicArray<ComponentBody> m_bodies = new DynamicArray<ComponentBody>();
		private KnightSwordParticleSystem m_chargeParticles;
		private KnightSwordParticleSystem m_goldAuraParticles;

		private float m_originalAttackPower;
		private float m_decisionTimer;
		private float m_waveCooldown;
		private float m_dashCooldown;
		private float m_spinCooldown;
		private float m_slideCooldown;
		private float m_hopCooldown;
		private float m_teleportCooldown;
		private float m_vortexCooldown;
		private float m_missileCooldown;
		private float m_barrierCooldown;

		private bool m_hasSword;
		private float m_swordCheckTimer;
		private const float SwordCheckInterval = 0.5f;

		private bool m_isCharging;
		private float m_chargeTimer;
		private float m_chargeDuration;
		private bool m_isDrill;

		private bool m_isDashing;
		private float m_dashTimer;
		private float m_dashDuration;
		private Vector3 m_dashDirection;
		private bool m_dashHitDone;

		private bool m_isSpinning;
		private float m_spinTimer;
		private float m_spinDuration;
		private bool m_spinHitDone;

		private bool m_isRecovering;
		private float m_recoverTimer;

		private float m_waveWindup;
		private Vector3 m_waveDirection = Vector3.UnitX;

		private float m_slideTimer;
		private Vector3 m_slideDirection;
		private float m_waveRecoverTimer;
		private bool m_slideHitDone;

		// Nuevas habilidades
		private bool m_isGoldSparkster; // Gold Sparkster: +dano, +velocidad de carga
		private float m_teleportTimer; // Axel: teletransporte
		private Vector3 m_teleportTarget;
		private bool m_teleportHitDone;
		private float m_vortexTimer; // Sparkster: Burst Vortex (refleja proyectiles)
		private bool m_vortexActive;
		private float m_missileTimer; // Axel: disparo de misiles
		private float m_barrierTimer; // Axel: barrera electrica
		private bool m_barrierActive;

		// Fracciones de vida final (ajustadas para Gold Sparkster)
		private float SlashFraction => Type == RocketKnightType.AxelGear ? 0.25f : (m_isGoldSparkster ? 0.30f : 0.22f);
		private float WaveFraction => m_isGoldSparkster ? 0.24f : 0.18f;
		private float DashFraction => m_isGoldSparkster ? 0.38f : 0.32f;
		private float DrillFraction => Type == RocketKnightType.AxelGear ? 0.38f : 0.38f;
		private float SpinFraction => Type == RocketKnightType.AxelGear ? 0.30f : (m_isGoldSparkster ? 0.34f : 0.28f);
		private float SlideFraction => 0.15f;
		private float TeleportFraction => 0.30f; // Dano del teletransporte de Axel
		private float VortexFraction => 0.20f; // Dano del Burst Vortex de Sparkster
		private float MissileFraction => 0.28f; // Dano del misil de Axel
		private float BarrierFraction => 0.22f; // Dano de la barrera de Axel

		public void Update(float dt)
		{
			if (m_componentCreature == null || m_componentCreature.ComponentHealth == null || m_componentCreature.ComponentHealth.Health <= 0f)
			{
				RestoreGravity();
				RestoreAttackPower();
				StopChargeParticles();
				StopGoldAuraParticles();
				return;
			}
			// Cooldowns
			if (m_waveCooldown > 0f) m_waveCooldown -= dt;
			if (m_dashCooldown > 0f) m_dashCooldown -= dt;
			if (m_spinCooldown > 0f) m_spinCooldown -= dt;
			if (m_slideCooldown > 0f) m_slideCooldown -= dt;
			if (m_hopCooldown > 0f) m_hopCooldown -= dt;
			if (m_teleportCooldown > 0f) m_teleportCooldown -= dt;
			if (m_vortexCooldown > 0f) m_vortexCooldown -= dt;
			if (m_missileCooldown > 0f) m_missileCooldown -= dt;
			if (m_barrierCooldown > 0f) m_barrierCooldown -= dt;
			// Gold Sparkster: cooldown + duracion corren en tiempo real, no se pausan
			// durante tecnicas activas (asi 8s son 8s reales, no 8s de no-dash).
			if (m_goldSparksterCooldown > 0f) m_goldSparksterCooldown -= dt;
			if (m_goldSparksterTimer > 0f)
			{
				m_goldSparksterTimer -= dt;
				if (m_goldSparksterTimer <= 0f) m_isGoldSparkster = false;
			}
			// Aura dorada: sigue al cuerpo tambien durante tecnicas, y se apaga
			// sola cuando el Gold se termina.
			UpdateGoldAura();

			ComponentCreature target = m_chase != null ? m_chase.Target : null;
			bool hasTarget = target != null && target.ComponentHealth != null && target.ComponentHealth.Health > 0f;

			// Puerta de la espada: corre siempre, tambien sin objetivo,
			// porque el modelo la usa para la pose idle/run.
			m_swordCheckTimer -= dt;
			if (m_swordCheckTimer <= 0f)
			{
				m_swordCheckTimer = SwordCheckInterval;
				m_hasSword = HasSwordInInventory();
			}

			// Bloquear melee del chase durante tecnicas activas
			if (m_isCharging) { m_componentMiner.AttackPower = 0f; UpdateCharge(dt, target); return; }
			if (m_isDashing) { m_componentMiner.AttackPower = 0f; UpdateDash(dt, target); return; }
			if (m_isSpinning) { m_componentMiner.AttackPower = 0f; UpdateSpin(dt, target); return; }
			if (m_isRecovering) { m_recoverTimer -= dt; if (m_recoverTimer <= 0f) m_isRecovering = false; return; }
			if (m_waveWindup > 0f) { m_componentMiner.AttackPower = 0f; UpdateWaveWindup(dt, target); return; }
			if (m_waveRecoverTimer > 0f) { m_waveRecoverTimer -= dt; m_componentMiner.AttackPower = 0f; return; }
			if (m_slideTimer > 0f) { m_componentMiner.AttackPower = 0f; UpdateSlide(dt, target); return; }
			if (m_teleportTimer > 0f) { m_componentMiner.AttackPower = 0f; UpdateTeleport(dt, target); return; }
			if (m_vortexTimer > 0f) { m_componentMiner.AttackPower = 0f; UpdateVortex(dt, target); return; }
			if (m_missileTimer > 0f) { m_componentMiner.AttackPower = 0f; UpdateMissile(dt, target); return; }
			if (m_barrierTimer > 0f) { m_componentMiner.AttackPower = 0f; UpdateBarrier(dt, target); return; }

			if (!hasTarget)
			{
				m_componentMiner.AttackPower = m_originalAttackPower;
				return;
			}

			if (!m_hasSword)
			{
				m_componentMiner.AttackPower = m_originalAttackPower;
				return;
			}

			m_componentMiner.AttackPower = CappedMinerAttackPower(SlashFraction, target);

			m_decisionTimer -= dt;
			if (m_decisionTimer <= 0f)
			{
				m_decisionTimer = 0.2f;
				TryStartRocketMove(target);
			}
			TryHop(target);
		}

		private void ActivateGoldSparkster()
		{
			if (Type != RocketKnightType.Sparkster) return;

			// Ya esta en Gold: NO refrescar. El estado tiene una ventana fija de 8s.
			// (Antes se refrescaba en cada golpe, por eso era abusable.)
			if (m_isGoldSparkster) return;

			// Cooldown largo entre activaciones.
			if (m_goldSparksterCooldown > 0f) return;

			// Solo se activa como ultimo aliento: Sparkster tiene que estar malherido.
			// Si el enemigo apenas lo toca, nunca entra en Gold.
			float health = m_componentCreature.ComponentHealth.Health;

			// Activar Gold Sparkster solamente cuando tenga poca vida.
			if (health > GoldSparksterHealthThreshold) return;

			// Activar.
			m_isGoldSparkster = true;
			m_goldSparksterTimer = GoldSparksterDuration;
			m_goldSparksterCooldown = GoldSparksterCooldownTime;

			// Anuncio: anillo dorado + sonido agudo (el "power up" de la saga).
			Vector3 center = m_componentCreature.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
			m_subsystemParticles.AddParticleSystem(
				KnightSwordParticleSystem.CreateSpinRing(KnightSwordParticleSystem.SwordType.GoldSparkster, center), false);
			m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, 0.2f, center, 6f, false);
			// Aura dorada pegada al cuerpo mientras dure el Gold.
			UpdateGoldAura();
		}

		private bool HasSwordInInventory()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			int swordIndex = Type == RocketKnightType.AxelGear ? AxelGearSwordBlock.Index : SparksterSwordBlock.Index;
			int slotsCount = inventory.SlotsCount;
			for (int i = 0; i < slotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (slotValue != 0 && Terrain.ExtractContents(slotValue) == swordIndex) return true;
			}
			return false;
		}

		private void TryStartRocketMove(ComponentCreature target)
		{
			m_hasSword = HasSwordInInventory();
			if (!m_hasSword) return;

			Vector3 pos = m_componentCreature.ComponentBody.Position;
			Vector3 targetPos = target.ComponentBody.Position;
			float dist = Vector3.Distance(pos, targetPos);
			float dy = targetPos.Y - pos.Y;

			// Prioridad de tecnicas (de corto a largo alcance)
			if (dist <= 2.5f && m_spinCooldown <= 0f) { StartSpin(); return; }
			if (dist >= 3f && dist <= 7f && m_waveCooldown <= 0f) { StartWaveWindup(); return; }
			if (dist >= 6f && dist <= 13f && m_dashCooldown <= 0f) { StartCharge(dy); return; }
			if (Type == RocketKnightType.AxelGear && dist >= 3f && dist <= 6f && m_slideCooldown <= 0f && m_random.Float(0f, 1f) < 0.35f)
			{
				StartSlide(target); return;
			}

			// Nuevas tecnicas: Axel Gear
			if (Type == RocketKnightType.AxelGear)
			{
				// Teletransporte (corto/medio alcance)
				if (dist >= 4f && dist <= 10f && m_teleportCooldown <= 0f && m_random.Float(0f, 1f) < 0.3f)
				{
					StartTeleport(target); return;
				}
				// Misiles (largo alcance)
				if (dist >= 8f && dist <= 15f && m_missileCooldown <= 0f)
				{
					StartMissile(target); return;
				}
				// Barrera electrica (defensiva)
				if (dist <= 4f && m_barrierCooldown <= 0f && m_random.Float(0f, 1f) < 0.2f)
				{
					StartBarrier(); return;
				}
			}

			// Nuevas tecnicas: Sparkster
			if (Type == RocketKnightType.Sparkster)
			{
				// Burst Vortex (refleja proyectiles, corto alcance)
				if (dist <= 3.5f && m_vortexCooldown <= 0f && m_random.Float(0f, 1f) < 0.25f)
				{
					StartVortex(); return;
				}
			}
		}

		private void TryHop(ComponentCreature target)
		{
			if (m_hopCooldown > 0f) return;
			m_hasSword = HasSwordInInventory();
			if (!m_hasSword) return;

			Vector3 pos = m_componentCreature.ComponentBody.Position;
			float dy = target.ComponentBody.Position.Y - pos.Y;
			if (!m_componentPathfinding.IsStuck && dy <= 1.5f) return;
			Vector3 dir = target.ComponentBody.Position - pos;
			dir.Y = 0f;
			if (dir.LengthSquared() < 0.0001f) dir = Vector3.UnitX;
			dir = Vector3.Normalize(dir);
			m_componentCreature.ComponentBody.ApplyImpulse(new Vector3(dir.X * 2.5f, 6f, dir.Z * 2.5f));
			m_hopCooldown = 2.5f;
		}

		// --- Tecnicas existentes (con ajustes para Gold Sparkster) ---

		private void StartCharge(float dy)
		{
			StopChargeParticles();
			m_isDrill = Type == RocketKnightType.AxelGear && dy < -2f;
			m_isCharging = true;
			// Gold Sparkster: carga mas rapida
			float baseDuration = m_isDrill ? 1f : 0.8f;
			m_chargeDuration = m_isGoldSparkster ? baseDuration * 0.7f : baseDuration;
			m_chargeTimer = m_chargeDuration;
			m_componentPathfinding.Stop();
			m_chargeParticles = KnightSwordParticleSystem.CreateCharge(ParticleSwordType, ChargeParticleAnchor());
			m_subsystemParticles.AddParticleSystem(m_chargeParticles, false);
		}

		private void UpdateCharge(float dt, ComponentCreature target)
		{
			m_chargeTimer -= dt;
			ComponentBody body = m_componentCreature.ComponentBody;
			body.Velocity *= MathUtils.Max(0f, 1f - 5f * dt);
			if (m_chargeParticles != null) m_chargeParticles.MoveTo(ChargeParticleAnchor());
			if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f)
			{ StopChargeParticles(); m_isCharging = false; return; }
			if (Vector3.Distance(body.Position, target.ComponentBody.Position) > 16f)
			{ StopChargeParticles(); m_isCharging = false; return; }
			if (m_chargeTimer > 0f) return;
			m_isCharging = false;
			StartDash(target);
		}

		private void StartDash(ComponentCreature target)
		{
			StopChargeParticles();
			Vector3 pos = m_componentCreature.ComponentBody.Position;
			Vector3 dir = target.ComponentBody.Position + new Vector3(0f, 0.5f, 0f) - pos;
			if (dir.LengthSquared() < 0.0001f) dir = Vector3.UnitX;
			m_dashDirection = Vector3.Normalize(dir);
			m_isDashing = true;
			// Gold Sparkster: dash mas rapido
			m_dashDuration = m_isGoldSparkster ? 0.35f : 0.45f;
			m_dashTimer = m_dashDuration;
			m_dashHitDone = false;
			m_componentCreature.ComponentBody.IsGravityEnabled = false;
			m_componentPathfinding.Stop();
			Vector3 beamStart = pos + new Vector3(0f, 0.8f, 0f);
			m_subsystemParticles.AddParticleSystem(KnightSwordParticleSystem.CreateBurstBeam(ParticleSwordType, beamStart, beamStart + m_dashDirection * 5f), false);
			m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, m_random.Float(-0.1f, 0.1f), pos, 5f, false);
		}

		private void UpdateDash(float dt, ComponentCreature target)
		{
			m_dashTimer -= dt;
			ComponentBody body = m_componentCreature.ComponentBody;
			body.Velocity = m_dashDirection * (m_isGoldSparkster ? 14f : 12f);
			if (!m_dashHitDone && target != null && target.ComponentHealth != null && target.ComponentHealth.Health > 0f &&
	Vector3.Distance(body.Position, target.ComponentBody.Position) <= 2.3f)
			{
				m_dashHitDone = true;
				DoAttackBody(target, m_isDrill ? DrillFraction : DashFraction);

				// Sparkster activa Gold Sparkster al conectar un Rocket Dash normal.
				if (Type == RocketKnightType.Sparkster && !m_isDrill)
					ActivateGoldSparkster();
			}
			if (m_dashTimer > 0f) return;
			m_isDashing = false;
			m_isDrill = false;
			body.IsGravityEnabled = true;
			body.Velocity *= 0.25f;
			m_isRecovering = true;
			m_recoverTimer = 0.6f;
			m_dashCooldown = Type == RocketKnightType.AxelGear ? 5f : (m_isGoldSparkster ? 5f : 6f);
		}

		private void StartSpin()
		{
			m_isSpinning = true;
			m_spinDuration = Type == RocketKnightType.AxelGear ? 0.7f : (m_isGoldSparkster ? 0.5f : 0.6f);
			m_spinTimer = m_spinDuration;
			m_spinHitDone = false;
			m_componentPathfinding.Stop();
			m_componentCreature.ComponentBody.Velocity *= 0.2f;
			m_subsystemParticles.AddParticleSystem(KnightSwordParticleSystem.CreateSpinRing(ParticleSwordType, m_componentCreature.ComponentBody.Position + new Vector3(0f, 0.7f, 0f)), false);
			m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, m_random.Float(-0.35f, -0.15f), m_componentCreature.ComponentBody.Position, 5f, false);
		}

		private void UpdateSpin(float dt, ComponentCreature target)
		{
			m_spinTimer -= dt;
			if (!m_spinHitDone && m_spinTimer <= m_spinDuration * 0.5f)
			{
				m_spinHitDone = true;
				DoSpinHit();
			}
			if (m_spinTimer > 0f) return;
			m_isSpinning = false;
			m_spinCooldown = 7f;
		}

		private void DoSpinHit()
		{
			Vector3 pos = m_componentCreature.ComponentBody.Position;
			m_bodies.Clear();
			m_subsystemBodies.FindBodiesInArea(new Vector2(pos.X - 2.5f, pos.Z - 2.5f), new Vector2(pos.X + 2.5f, pos.Z + 2.5f), m_bodies);
			for (int i = 0; i < m_bodies.Count; i++)
			{
				ComponentBody body = m_bodies.Array[i];
				if (body == null || body == m_componentCreature.ComponentBody) continue;
				ComponentCreature candidate = body.Entity.FindComponent<ComponentCreature>();
				if (candidate == null || candidate == m_componentCreature || candidate.ComponentHealth == null || candidate.ComponentHealth.Health <= 0f) continue;
				if (Vector3.Distance(pos, body.Position) > 2.5f) continue;
				if (m_chase == null || candidate != m_chase.Target) continue;
				DoAttackBody(candidate, SpinFraction);

				// Sparkster activa Gold Sparkster al conectar el Spin Attack.
				if (Type == RocketKnightType.Sparkster)
					ActivateGoldSparkster();
				Vector3 push = body.Position - pos;
				push.Y = MathUtils.Max(push.Y, 0.5f);
				if (push.LengthSquared() > 0.001f) push = Vector3.Normalize(push);
				else push = Vector3.UnitY;
				body.ApplyImpulse(push * 2f + new Vector3(0f, 1f, 0f));
			}
		}

		private void StartWaveWindup()
		{
			m_waveWindup = 0.25f;
			m_componentPathfinding.Stop();
		}

		private void UpdateWaveWindup(float dt, ComponentCreature target)
		{
			m_waveWindup -= dt;
			if (target != null && target.ComponentHealth != null && target.ComponentHealth.Health > 0f)
			{
				Vector3 dir = target.ComponentBody.Position - m_componentCreature.ComponentBody.Position;
				dir.Y = 0f;
				if (dir.LengthSquared() > 0.0001f) m_waveDirection = Vector3.Normalize(dir);
			}
			if (m_waveWindup > 0f) return;
			FireWave();
			m_waveCooldown = Type == RocketKnightType.AxelGear ? 3.5f : (m_isGoldSparkster ? 2f : 2.5f);
		}

		private void FireWave()
		{
			Vector3 start = m_componentCreature.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
			int count = Type == RocketKnightType.AxelGear ? 2 : 1;
			Vector3 side = new Vector3(-m_waveDirection.Z, 0f, m_waveDirection.X);
			for (int i = 0; i < count; i++)
			{
				Vector3 dir = m_waveDirection;
				if (count == 2) dir = Vector3.Normalize(m_waveDirection + side * (i == 0 ? -0.15f : 0.15f));
				m_subsystemParticles.AddParticleSystem(KnightSwordParticleSystem.CreateBurstBeam(ParticleSwordType, start, start + dir * 8f), false);
				DamageCorridor(start, dir, 8f, 0.9f, WaveFraction);
			}
			m_subsystemAudio.PlaySound("Audio/Swoosh", 1f,
	m_random.Float(-0.05f, 0.15f),
	m_componentCreature.ComponentBody.Position, 6f, false);

			// Follow-through del corte: el haz ya salio, el brazo termina el arco.
			m_waveRecoverTimer = 0.22f;
		}

		private void DamageCorridor(Vector3 start, Vector3 direction, float range, float width, float fraction)
		{
			Vector3 end = start + direction * range;
			m_bodies.Clear();
			m_subsystemBodies.FindBodiesInArea(new Vector2(start.X, start.Z), new Vector2(end.X, end.Z), m_bodies);
			for (int i = 0; i < m_bodies.Count; i++)
			{
				ComponentBody targetBody = m_bodies.Array[i];
				if (targetBody == null || targetBody == m_componentCreature.ComponentBody) continue;
				ComponentCreature candidate = targetBody.Entity.FindComponent<ComponentCreature>();
				if (candidate == null || candidate == m_componentCreature || candidate.ComponentHealth == null || candidate.ComponentHealth.Health <= 0f) continue;
				if (m_chase == null || candidate != m_chase.Target) continue;
				Vector3 toTarget = targetBody.BoundingBox.Center() - start;
				float along = Vector3.Dot(toTarget, direction);
				if (along < -0.5f || along > range + 0.75f) continue;
				float lateral = (toTarget - along * direction).Length();
				if (lateral > width + 0.55f) continue;
				float clamped = MathUtils.Min(MathUtils.Max(along, 0f), range);
				Vector3 hitPoint = start + clamped * direction;
				float power = CappedPowerForAttackBody(fraction, candidate) * m_random.Float(0.9f, 1f);
				ComponentMiner.AttackBody(targetBody, m_componentCreature, hitPoint, direction, power, true);
			}
		}

		private void StartSlide(ComponentCreature target)
		{
			Vector3 dir = target.ComponentBody.Position - m_componentCreature.ComponentBody.Position;
			dir.Y = 0f;
			if (dir.LengthSquared() < 0.0001f) dir = Vector3.UnitX;
			m_slideDirection = Vector3.Normalize(dir);
			m_slideTimer = 0.35f;
			m_slideHitDone = false;
			m_componentPathfinding.Stop();
		}

		private void UpdateSlide(float dt, ComponentCreature target)
		{
			m_slideTimer -= dt;
			ComponentBody body = m_componentCreature.ComponentBody;
			body.Velocity = new Vector3(m_slideDirection.X * 9f, body.Velocity.Y, m_slideDirection.Z * 9f);
			if (!m_slideHitDone && target != null && target.ComponentHealth != null && target.ComponentHealth.Health > 0f &&
				Vector3.Distance(body.Position, target.ComponentBody.Position) <= 2.1f)
			{
				m_slideHitDone = true;
				DoAttackBody(target, SlideFraction);
			}
			if (m_slideTimer > 0f) return;
			m_slideCooldown = 5f;
			body.Velocity *= 0.3f;
		}

		// --- NUEVAS TECNICAS ---

		// Axel Gear: Teletransporte con descarga electrica
		private void StartTeleport(ComponentCreature target)
		{
			m_teleportTimer = 0.3f;
			m_teleportHitDone = false;
			m_componentPathfinding.Stop();

			// Colapso en el origen (Axel se "deshace" en chispas rojas).
			Vector3 origin = m_componentCreature.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
			m_subsystemParticles.AddParticleSystem(
				KnightSwordParticleSystem.CreateTeleportIn(ParticleSwordType, origin), false);
			m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, m_random.Float(-0.3f, -0.1f), origin, 5f, false);

			Vector3 targetPos = target.ComponentBody.Position;
			Vector3 dirToTarget = targetPos - m_componentCreature.ComponentBody.Position;
			dirToTarget.Y = 0f;
			if (dirToTarget.LengthSquared() < 0.0001f) dirToTarget = Vector3.UnitX;
			dirToTarget = Vector3.Normalize(dirToTarget);
			Vector3 side = new Vector3(-dirToTarget.Z, 0f, dirToTarget.X);
			m_teleportTarget = targetPos - dirToTarget * 2.5f + side * (m_random.Bool() ? 2f : -2f);
			m_teleportTarget.Y = targetPos.Y;
		}

		private void UpdateTeleport(float dt, ComponentCreature target)
		{
			m_teleportTimer -= dt;

			// Axel permanece desaparecido durante la primera parte
			// de la animacion. Reaparece en el punto de corte (p = 0.4).
			if (!m_teleportHitDone && m_teleportTimer <= 0.18f)
			{
				m_componentCreature.ComponentBody.Position = m_teleportTarget;
				m_teleportHitDone = true;

				// Estallido en el destino (Axel reaparece).
				Vector3 dest = m_teleportTarget + new Vector3(0f, 0.8f, 0f);
				m_subsystemParticles.AddParticleSystem(
					KnightSwordParticleSystem.CreateTeleportOut(ParticleSwordType, dest), false);

				if (target != null && target.ComponentHealth != null &&
					target.ComponentHealth.Health > 0f &&
					Vector3.Distance(m_teleportTarget, target.ComponentBody.Position) <= 3f)
				{
					DoAttackBody(target, TeleportFraction);
				}
			}

			if (m_teleportTimer > 0f) return;
			m_teleportCooldown = 6f;
		}

		// Sparkster: Burst Vortex (vortice que refleja proyectiles)
		private void StartVortex()
		{
			m_vortexTimer = 0.4f;
			m_vortexActive = true;
			m_componentPathfinding.Stop();
			Vector3 center = m_componentCreature.ComponentBody.Position + new Vector3(0f, 0.7f, 0f);
			m_subsystemParticles.AddParticleSystem(
				KnightSwordParticleSystem.CreateVortex(ParticleSwordType, center), false);
			m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, m_random.Float(-0.2f, 0f), center, 5f, false);
		}

		private void UpdateVortex(float dt, ComponentCreature target)
		{
			m_vortexTimer -= dt;
			if (m_vortexActive)
			{
				// Dano en area y posible reflejo (simulado con dano extra a proyectiles)
				Vector3 pos = m_componentCreature.ComponentBody.Position;
				m_bodies.Clear();
				m_subsystemBodies.FindBodiesInArea(new Vector2(pos.X - 3f, pos.Z - 3f), new Vector2(pos.X + 3f, pos.Z + 3f), m_bodies);
				for (int i = 0; i < m_bodies.Count; i++)
				{
					ComponentBody body = m_bodies.Array[i];
					if (body == null || body == m_componentCreature.ComponentBody) continue;
					ComponentCreature candidate = body.Entity.FindComponent<ComponentCreature>();
					if (candidate == null || candidate == m_componentCreature || candidate.ComponentHealth == null || candidate.ComponentHealth.Health <= 0f) continue;
					if (Vector3.Distance(pos, body.Position) > 3f) continue;
					if (m_chase == null || candidate != m_chase.Target) continue;
					DoAttackBody(candidate, VortexFraction);
				}
				m_vortexActive = false;
			}
			if (m_vortexTimer > 0f) return;
			m_vortexCooldown = 5f;
		}

		// Axel Gear: Misiles desde la armadura
		private void StartMissile(ComponentCreature target)
		{
			m_missileTimer = 0.2f;
			Vector3 start = m_componentCreature.ComponentBody.Position + new Vector3(0f, 1.0f, 0f);
			Vector3 dir = target.ComponentBody.Position + new Vector3(0f, 0.5f, 0f) - start;
			if (dir.LengthSquared() < 0.0001f) dir = Vector3.UnitX;
			dir = Vector3.Normalize(dir);
			Vector3 end = start + dir * 10f;

			m_subsystemParticles.AddParticleSystem(
				KnightSwordParticleSystem.CreateMissile(ParticleSwordType, start, end), false);
			m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, m_random.Float(-0.1f, 0.1f), start, 6f, false);

			DamageCorridor(start, dir, 10f, 0.8f, MissileFraction);
		}

		private void UpdateMissile(float dt, ComponentCreature target)
		{
			m_missileTimer -= dt;
			if (m_missileTimer > 0f) return;
			m_missileCooldown = 4f;
		}

		// Axel Gear: Barrera electrica
		private void StartBarrier()
		{
			m_barrierTimer = 0.5f;
			m_barrierActive = true;
			m_componentPathfinding.Stop();
			Vector3 center = m_componentCreature.ComponentBody.Position;
			m_subsystemParticles.AddParticleSystem(
				KnightSwordParticleSystem.CreateBarrier(ParticleSwordType, center, 2f), false);
			m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, m_random.Float(-0.25f, -0.05f),
				center + new Vector3(0f, 0.7f, 0f), 5f, false);
		}

		private void UpdateBarrier(float dt, ComponentCreature target)
		{
			m_barrierTimer -= dt;
			if (m_barrierActive)
			{
				// Dano en area (barrera electrica)
				Vector3 pos = m_componentCreature.ComponentBody.Position;
				m_bodies.Clear();
				m_subsystemBodies.FindBodiesInArea(new Vector2(pos.X - 2f, pos.Z - 2f), new Vector2(pos.X + 2f, pos.Z + 2f), m_bodies);
				for (int i = 0; i < m_bodies.Count; i++)
				{
					ComponentBody body = m_bodies.Array[i];
					if (body == null || body == m_componentCreature.ComponentBody) continue;
					ComponentCreature candidate = body.Entity.FindComponent<ComponentCreature>();
					if (candidate == null || candidate == m_componentCreature || candidate.ComponentHealth == null || candidate.ComponentHealth.Health <= 0f) continue;
					if (Vector3.Distance(pos, body.Position) > 2f) continue;
					if (m_chase == null || candidate != m_chase.Target) continue;
					DoAttackBody(candidate, BarrierFraction);
				}
				m_barrierActive = false;
			}
			if (m_barrierTimer > 0f) return;
			m_barrierCooldown = 7f;
		}

		// --- Utilidades de dano ---

		private void DoAttackBody(ComponentCreature target, float fraction)
		{
			if (target == null || target.ComponentBody == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f) return;
			Vector3 from = m_componentCreature.ComponentBody.Position;
			Vector3 to = target.ComponentBody.Position;
			Vector3 dir = to - from;
			if (dir.LengthSquared() < 0.0001f) dir = Vector3.UnitX;
			dir = Vector3.Normalize(dir);
			Vector3 hitPoint = to + new Vector3(0f, 0.5f, 0f);
			float power = CappedPowerForAttackBody(fraction, target) * m_random.Float(0.9f, 1f);
			ComponentMiner.AttackBody(target.ComponentBody, m_componentCreature, hitPoint, dir, power, true);
		}

		private float CappedMinerAttackPower(float fraction, ComponentCreature target)
		{
			float resilience = target.ComponentHealth.AttackResilience;
			if (resilience <= 0f) resilience = 1f;
			float strength = m_componentMiner.StrengthFactor;
			if (strength <= 0.01f) strength = 1f;
			float meleePower = EffectiveMeleePower();
			return fraction * resilience / (meleePower * 1.2f * strength);
		}

		private float CappedPowerForAttackBody(float fraction, ComponentCreature target)
		{
			float resilience = target.ComponentHealth.AttackResilience;
			if (resilience <= 0f) resilience = 1f;
			float strength = m_componentMiner.StrengthFactor;
			if (strength <= 0.01f) strength = 1f;
			return fraction * resilience / strength;
		}

		private float EffectiveMeleePower()
		{
			int value = m_componentMiner.ActiveBlockValue;
			if (KnightSwordBlock.IsKnightSword(value)) return 6.5f;
			if (value == 0) return 6.5f;
			Block block = BlocksManager.Blocks[Terrain.ExtractContents(value)];
			float power = block.GetMeleePower(value);
			return power > 0f ? power : 1f;
		}

		private Vector3 ChargeParticleAnchor()
		{
			return m_componentCreature.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
		}

		private void StopChargeParticles()
		{
			if (m_chargeParticles != null) { m_chargeParticles.Stop(); m_chargeParticles = null; }
		}

		private Vector3 GoldAuraAnchor()
		{
			return m_componentCreature.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
		}

		private void UpdateGoldAura()
		{
			if (!m_isGoldSparkster)
			{
				StopGoldAuraParticles();
				return;
			}
			if (m_goldAuraParticles == null)
			{
				m_goldAuraParticles = KnightSwordParticleSystem.CreateGoldAura(GoldAuraAnchor());
				m_subsystemParticles.AddParticleSystem(m_goldAuraParticles, false);
			}
			m_goldAuraParticles.MoveTo(GoldAuraAnchor());
		}

		private void StopGoldAuraParticles()
		{
			if (m_goldAuraParticles != null) { m_goldAuraParticles.Stop(); m_goldAuraParticles = null; }
		}

		private void RestoreGravity()
		{
			if (m_componentCreature != null && m_componentCreature.ComponentBody != null)
				m_componentCreature.ComponentBody.IsGravityEnabled = true;
		}

		private void RestoreAttackPower()
		{
			if (m_componentMiner != null) m_componentMiner.AttackPower = m_originalAttackPower;
		}

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			base.Load(valuesDictionary, idToEntityMap);
			m_subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_componentMiner = Entity.FindComponent<ComponentMiner>(true);
			m_componentCreatureModel = Entity.FindComponent<ComponentCreatureModel>(true);
			m_chase = Entity.FindComponent<ComponentNewChaseBehavior>(true);
			m_componentPathfinding = Entity.FindComponent<ComponentPathfinding>(true);
			Type = valuesDictionary.GetValue<RocketKnightType>("Type", RocketKnightType.Sparkster);
			m_originalAttackPower = m_componentMiner.AttackPower;
		}

		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap) { }

		public override void Dispose()
		{
			StopChargeParticles();
			StopGoldAuraParticles();
			RestoreAttackPower();
			RestoreGravity();
			base.Dispose();
		}
	}
}
