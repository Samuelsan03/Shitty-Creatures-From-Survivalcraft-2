using System;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	/// <summary>
	///     Comportamiento Rocket Knight (Rocket Knight Adventures 1993, Sparkster 1994,
	///     Rocket Knight 2010) para Sparkster y Axel Gear, fiel a la saga:
	///     - Sparkster: corte con espada, haz energetico unico a medio alcance (RKA 1993),
	///       giro de 360 en cuerpo a cuerpo (Sparkster 1994) y rocket dash equilibrado,
	///       con cadencias moderadas de heroe.
	///     - Axel Gear: agresivo, como en sus peleas de jefe - dash mas frecuente, doble
	///       haz en abanico, drill dive contra objetivos que estan abajo (Rocket Knight
	///       2010) y slide kick a media distancia.
	///     Regla de la saga: las tecnicas de caballero salen de la espada. Aqui SOLO ataca
	///     con habilidades mientras SU espada este en el inventario de la entidad
	///     (cualquier slot, re-chequeado cada SwordCheckInterval). Sin espada queda
	///     reducido al melee normal del 【entity-chase¦canonical_name=Chase】.
	///     Cada tecnica se anuncia con particulas y sonido (KnightSwordParticleSystem),
	///     como en los juegos: ningun golpe sale invisible. Y nunca one-shot: todos los
	///     ataques quedan topados a una fraccion de la vida final, despues de
	///     AttackResilience; con el mas fuerte (drill de Axel) hacen falta 3 golpes.
	/// </summary>
	public class ComponentRocketKnightBehavior : ComponentBehavior, IUpdateable
	{
		public enum RocketKnightType
		{
			Sparkster,
			AxelGear
		}

		public RocketKnightType Type { get; private set; } = RocketKnightType.Sparkster;
		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		// Capa, no compite con el 【entity-chase¦canonical_name=Chase】. El 【entity-chase¦canonical_name=Chase】 sigue decidiendo importancia.
		public override float ImportanceLevel => 0f;

		public bool IsChargingRocket => m_isCharging;
		public bool IsRocketDashing => m_isDashing;
		public bool IsDrillDive => m_isDashing && m_isDrill;
		public bool IsSpinning => m_isSpinning;
		public bool IsSliding => m_slideTimer > 0f;

		// Puerta de habilidades: true solo mientras SU espada este en algun slot de los
		// inventarios de la entidad. Sin espada no arranca ningun rocket move.
		public bool HasSword => m_hasSword;

		public float ChargeProgress => m_isCharging && m_chargeDuration > 0f ? 1f - m_chargeTimer / m_chargeDuration : 0f;

		// Variante de particulas del caballero: energia azul para Sparkster, roja para Axel Gear.
		private KnightSwordParticleSystem.SwordType ParticleSwordType => Type == RocketKnightType.AxelGear ? KnightSwordParticleSystem.SwordType.AxelGear : KnightSwordParticleSystem.SwordType.Sparkster;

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

		private float m_originalAttackPower;
		private float m_decisionTimer;
		private float m_waveCooldown;
		private float m_dashCooldown;
		private float m_spinCooldown;
		private float m_slideCooldown;
		private float m_hopCooldown;

		// Espada en inventario: se re-chequea cada SwordCheckInterval segundos para
		// reaccionar en vivo si la espada aparece o desaparece (al morir la criatura
		// suelta el inventario entero, ver ComponentHealth.Die -> IInventory.DropAllItems).
		private bool m_hasSword;
		private float m_swordCheckTimer;
		private const float SwordCheckInterval = 0.5f;

		private bool m_isCharging;
		private float m_chargeTimer;
		private float m_chargeDuration;
		private bool m_isDrill;

		private bool m_isDashing;
		private float m_dashTimer;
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
		private bool m_slideHitDone;

		// Fracciones de vida final, despues de dividir por AttackResilience.
		// Nunca one-shot: con el ataque mas fuerte (drill de Axel, 0.38) hacen falta
		// minimo 3 golpes; dash y spin 4, el corte 4-5, el haz 6 y la slide 7.
		// Como los jefes de la saga: matan por pasadas, nunca de un toque.
		private float SlashFraction => Type == RocketKnightType.AxelGear ? 0.25f : 0.22f;
		private float WaveFraction => 0.18f;
		private float DashFraction => 0.32f;
		private float DrillFraction => 0.38f;
		private float SpinFraction => Type == RocketKnightType.AxelGear ? 0.30f : 0.28f;
		private float SlideFraction => 0.15f;

		public void Update(float dt)
		{
			if (m_componentCreature == null || m_componentCreature.ComponentHealth == null || m_componentCreature.ComponentHealth.Health <= 0f)
			{
				RestoreGravity();
				RestoreAttackPower();
				StopChargeParticles();
				return;
			}
			if (m_waveCooldown > 0f) m_waveCooldown -= dt;
			if (m_dashCooldown > 0f) m_dashCooldown -= dt;
			if (m_spinCooldown > 0f) m_spinCooldown -= dt;
			if (m_slideCooldown > 0f) m_slideCooldown -= dt;
			if (m_hopCooldown > 0f) m_hopCooldown -= dt;

			// Target SIEMPRE del 【entity-chase¦canonical_name=Chase】. Aqui no hay FindTarget propio.
			ComponentCreature target = m_chase != null ? m_chase.Target : null;
			bool hasTarget = target != null && target.ComponentHealth != null && target.ComponentHealth.Health > 0f;

			// Movimiento rocket activo: bloquea el melee del 【entity-chase¦canonical_name=Chase】 con AttackPower = 0
			// y el dano lo hace el propio movimiento con AttackBody. Sin doble dano.
			// Las tecnicas ya arrancadas se terminan de ejecutar (en los juegos el ataque
			// se compromete al soltarlo); la puerta de la espada solo corta las NUEVAS.
			if (m_isCharging) { m_componentMiner.AttackPower = 0f; UpdateCharge(dt, target); return; }
			if (m_isDashing) { m_componentMiner.AttackPower = 0f; UpdateDash(dt, target); return; }
			if (m_isSpinning) { m_componentMiner.AttackPower = 0f; UpdateSpin(dt, target); return; }
			if (m_isRecovering)
			{
				m_recoverTimer -= dt;
				if (m_recoverTimer <= 0f) m_isRecovering = false;
				return;
			}
			if (m_waveWindup > 0f) { m_componentMiner.AttackPower = 0f; UpdateWaveWindup(dt, target); return; }
			if (m_slideTimer > 0f) { m_componentMiner.AttackPower = 0f; UpdateSlide(dt, target); return; }

			// Sin target: NO hacer Stop() ni tocar Pathfinding.
			// Asi el 【entity-chase¦canonical_name=Chase】 puede seguir en LookingForTarget / RandomMoving y no se congela.
			if (!hasTarget)
			{
				m_componentMiner.AttackPower = m_originalAttackPower;
				return;
			}

			// PUERTA DE LA ESPADA (regla de la saga): el caballero solo pelea con sus
			// tecnicas mientras SU espada este en el inventario. Sparkster cuenta solo
			// con la espada de Sparkster y Axel Gear solo con la suya. Sin espada: mob
			// normal, solo el melee del 【entity-chase¦canonical_name=Chase】 con su
			// poder original, sin dash, giro, haz, drill, slide ni hop.
			m_swordCheckTimer -= dt;
			if (m_swordCheckTimer <= 0f)
			{
				m_swordCheckTimer = SwordCheckInterval;
				m_hasSword = HasSwordInInventory();
			}
			if (!m_hasSword)
			{
				m_componentMiner.AttackPower = m_originalAttackPower;
				return;
			}

			// Con espada y target: arregla el melee del 【entity-chase¦canonical_name=Chase】 para este frame.
			// Con esto el Hit del 【entity-chase¦canonical_name=Chase】 ya sale con poder de espada y topado,
			// tenga o no tenga espada en la mano.
			m_componentMiner.AttackPower = CappedMinerAttackPower(SlashFraction, target);

			m_decisionTimer -= dt;
			if (m_decisionTimer <= 0f)
			{
				m_decisionTimer = 0.2f;
				TryStartRocketMove(target);
			}
			TryHop(target);
		}

		// SU espada en el inventario principal del minero (ComponentMiner.Inventory es el
		// mismo contenedor que alimenta ActiveBlockValue y que recibe el drop al morir).
		// Antes se hacia Entity.FindComponents<IInventory>() y eso podia dar falsos positivos
		// con otros contenedores de la entidad.
		private bool HasSwordInInventory()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			int swordIndex = Type == RocketKnightType.AxelGear ? AxelGearSwordBlock.Index : SparksterSwordBlock.Index;
			int slotsCount = inventory.SlotsCount;
			for (int i = 0; i < slotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (slotValue != 0 && Terrain.ExtractContents(slotValue) == swordIndex)
				{
					return true;
				}
			}
			return false;
		}

		// Eleccion de tecnica por distancia, siguiendo los patrones de la saga:
		// cuerpo a cuerpo = giro 360 (Sparkster 1994), media distancia = haz energetico
		// (RKA 1993), larga = rocket dash con carga previa (toda la saga), y Axel Gear
		// ademas puede barrer con slide kick a media distancia.
		private void TryStartRocketMove(ComponentCreature target)
		{
			// Re-chequeo fresco antes de arrancar: si la espada desaparecio entre dos
			// chequeos del timer, aqui se corta de inmediato y no salen particulas de
			// un caballero desarmado.
			m_hasSword = HasSwordInInventory();
			if (!m_hasSword) return;

			Vector3 pos = m_componentCreature.ComponentBody.Position;
			Vector3 targetPos = target.ComponentBody.Position;
			float dist = Vector3.Distance(pos, targetPos);
			float dy = targetPos.Y - pos.Y;

			if (dist <= 2.5f && m_spinCooldown <= 0f) { StartSpin(); return; }
			if (dist >= 3f && dist <= 7f && m_waveCooldown <= 0f) { StartWaveWindup(); return; }
			if (dist >= 6f && dist <= 13f && m_dashCooldown <= 0f) { StartCharge(dy); return; }
			if (Type == RocketKnightType.AxelGear && dist >= 3f && dist <= 6f && m_slideCooldown <= 0f && m_random.Float(0f, 1f) < 0.35f)
			{
				StartSlide(target);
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

		private void StartCharge(float dy)
		{
			StopChargeParticles();
			// Taladro solo Axel, solo si esta arriba y el objetivo abajo.
			m_isDrill = Type == RocketKnightType.AxelGear && dy < -2f;
			m_isCharging = true;
			m_chargeDuration = m_isDrill ? 1f : 0.8f;
			m_chargeTimer = m_chargeDuration;
			m_componentPathfinding.Stop();
			// Carga visible del jetpack (Rocket Knight 2010): la energia converge
			// mientras carga, para que el dash se anuncie como en los juegos.
			m_chargeParticles = KnightSwordParticleSystem.CreateCharge(ParticleSwordType, ChargeParticleAnchor());
			m_subsystemParticles.AddParticleSystem(m_chargeParticles, false);
		}

		private void UpdateCharge(float dt, ComponentCreature target)
		{
			m_chargeTimer -= dt;
			ComponentBody body = m_componentCreature.ComponentBody;
			body.Velocity *= MathUtils.Max(0f, 1f - 5f * dt);
			if (m_chargeParticles != null) m_chargeParticles.MoveTo(ChargeParticleAnchor());
			if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f) { StopChargeParticles(); m_isCharging = false; return; }
			if (Vector3.Distance(body.Position, target.ComponentBody.Position) > 16f) { StopChargeParticles(); m_isCharging = false; return; }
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
			m_dashTimer = 0.45f;
			m_dashHitDone = false;
			m_componentCreature.ComponentBody.IsGravityEnabled = false;
			m_componentPathfinding.Stop();
			// Estela energetica del burst: la marca del rocket dash en toda la saga.
			Vector3 beamStart = pos + new Vector3(0f, 0.8f, 0f);
			m_subsystemParticles.AddParticleSystem(KnightSwordParticleSystem.CreateBurstBeam(ParticleSwordType, beamStart, beamStart + m_dashDirection * 5f), false);
			m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, m_random.Float(-0.1f, 0.1f), pos, 5f, false);
			m_componentCreatureModel.AttackOrder = true;
		}

		private void UpdateDash(float dt, ComponentCreature target)
		{
			m_dashTimer -= dt;
			ComponentBody body = m_componentCreature.ComponentBody;
			body.Velocity = m_dashDirection * 12f;
			if (!m_dashHitDone && target != null && target.ComponentHealth != null && target.ComponentHealth.Health > 0f &&
				Vector3.Distance(body.Position, target.ComponentBody.Position) <= 2.3f)
			{
				m_dashHitDone = true;
				DoAttackBody(target, m_isDrill ? DrillFraction : DashFraction);
			}
			if (m_dashTimer > 0f) return;
			m_isDashing = false;
			m_isDrill = false;
			body.IsGravityEnabled = true;
			body.Velocity *= 0.25f;
			m_isRecovering = true;
			m_recoverTimer = 0.6f;
			m_dashCooldown = Type == RocketKnightType.AxelGear ? 5f : 6f;
		}

		private void StartSpin()
		{
			m_isSpinning = true;
			m_spinDuration = Type == RocketKnightType.AxelGear ? 0.7f : 0.6f;
			m_spinTimer = m_spinDuration;
			m_spinHitDone = false;
			m_componentPathfinding.Stop();
			m_componentCreature.ComponentBody.Velocity *= 0.2f;
			// Anillo de cortes 360 (Sparkster 1994), con la energia del caballero.
			m_subsystemParticles.AddParticleSystem(KnightSwordParticleSystem.CreateSpinRing(ParticleSwordType, m_componentCreature.ComponentBody.Position + new Vector3(0f, 0.7f, 0f)), false);
			m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, m_random.Float(-0.35f, -0.15f), m_componentCreature.ComponentBody.Position, 5f, false);
			m_componentCreatureModel.AttackOrder = true;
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
				// Solo pega a quien el chase esta persiguiendo. No inventa enemigos.
				if (m_chase == null || candidate != m_chase.Target) continue;
				DoAttackBody(candidate, SpinFraction);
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
			m_waveCooldown = Type == RocketKnightType.AxelGear ? 3.5f : 2.5f;
		}

		private void FireWave()
		{
			// La onda la dispara el propio behavior con AttackBody, igual que
			// DamageCorridor en SubsystemKnightSwords. No hay pending para un
			// subsystem que solo maneja jugadores.
			Vector3 start = m_componentCreature.ComponentBody.Position + new Vector3(0f, 0.8f, 0f);
			int count = Type == RocketKnightType.AxelGear ? 2 : 1;
			Vector3 side = new Vector3(-m_waveDirection.Z, 0f, m_waveDirection.X);
			for (int i = 0; i < count; i++)
			{
				Vector3 dir = m_waveDirection;
				if (count == 2) dir = Vector3.Normalize(m_waveDirection + side * (i == 0 ? -0.15f : 0.15f));
				// Proyectil energetico visible (RKA 1993): el haz SIEMPRE se ve,
				// nunca hay dano invisible.
				m_subsystemParticles.AddParticleSystem(KnightSwordParticleSystem.CreateBurstBeam(ParticleSwordType, start, start + dir * 8f), false);
				DamageCorridor(start, dir, 8f, 0.9f, WaveFraction);
			}
			m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, m_random.Float(-0.05f, 0.15f), m_componentCreature.ComponentBody.Position, 6f, false);
			m_componentCreatureModel.AttackOrder = true;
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

		// Dano directo con la overload correcta, sin pasar por ActiveBlockValue.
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

		// Para el Hit del chase: convierte la fraccion deseada en el AttackPower
		// que DoMeleeHit necesita, teniendo en cuenta su random maximo 1.2.
		private float CappedMinerAttackPower(float fraction, ComponentCreature target)
		{
			float resilience = target.ComponentHealth.AttackResilience;
			if (resilience <= 0f) resilience = 1f;
			float strength = m_componentMiner.StrengthFactor;
			if (strength <= 0.01f) strength = 1f;
			float meleePower = EffectiveMeleePower();
			return fraction * resilience / (meleePower * 1.2f * strength);
		}

		// Para AttackBody directo: AttackBody no multiplica por MeleePower,
		// MeleeAttackment divide por AttackResilience por dentro.
		private float CappedPowerForAttackBody(float fraction, ComponentCreature target)
		{
			float resilience = target.ComponentHealth.AttackResilience;
			if (resilience <= 0f) resilience = 1f;
			float strength = m_componentMiner.StrengthFactor;
			if (strength <= 0.01f) strength = 1f;
			return fraction * resilience / strength;
		}

		// Mano vacia = espada innata 6.5, igual que KnightSwordBlock.GetMeleePower().
		// Espada de caballero en mano = 6.5. Otra cosa en mano = su propio poder.
		// Solo se llega aqui con la espada en el inventario: la puerta de Update lo garantiza.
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
			if (m_chargeParticles != null)
			{
				m_chargeParticles.Stop();
				m_chargeParticles = null;
			}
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
			RestoreAttackPower();
			RestoreGravity();
			base.Dispose();
		}
	}
}
