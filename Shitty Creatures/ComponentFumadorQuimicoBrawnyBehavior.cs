using System;
using System.Collections.Generic;
using Engine;
using Engine.Graphics;
using Engine.Media;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	// Comportamiento independiente del FumadorQuimicoBrawny.
	// No modifica Chase ni ningun original: lee el objetivo del Chase que tenga
	// la criatura y suma mecanicas propias encima. ImportanceLevel 0 para no
	// robarle el control al Chase/Herd.
	//
	// Recurso unico: PRESION quimica (0..1).
	// - Sube en combate y un poco al recibir dano.
	// - Slam cuesta 0.35, bola de alquitran cuesta 0.25, ventilacion consume todo.
	// - Si llega a 1, ventilacion FORZADA donde este (se telegrafia con fuga
	//   de particulas cada vez mas intensa y silbido cada vez mas agudo).
	// - Tras ventilar queda Exhausto: sin habilidades y lento unos segundos.
	// - Al morir, sobrepresion proporcional a la presion que traia: matarlo
	//   exhausto es seguro, matarlo a presion maxima de cerca es un error.
	//
	// Todo el dano es fraccion de vida (0.09 = 9%), no depende de AttackPower.
	// Slam y bola pasan por ComponentMiner.AttackBody (respetan resiliencia/armadura).
	// Corrosion, charco, ventilacion y sobrepresion van por Injure con causa
	// localizada propia, como el magma/caida del ComponentHealth original.
	public class ComponentFumadorQuimicoBrawnyBehavior : ComponentBehavior, IUpdateable, IDrawable
	{
		public ComponentPlayer m_chemicalOverlayPlayer;
		public float m_chemicalOverlayDuration;
		public float m_chemicalOverlayFactor;
		public PrimitivesRenderer2D m_primitivesRenderer2D = new PrimitivesRenderer2D();
		public static int[] m_drawOrders = new int[]
		{
	1102
		};
		public enum State
		{
			Normal,
			SlamWindup,
			SlamAirborne,
			SlamRecover,
			Venting,
			Exhausted
		}

		public enum Ability
		{
			None,
			Slam,
			TarBall,
			Vent
		}

		// Costes y rangos de presion
		public const float SlamPressureCost = 0.35f;
		public const float TarPressureCost = 0.25f;
		public const float VentMinPressure = 0.55f;
		public const float Gravity = 10f;

		// Ajustables desde el template (todos opcionales, hay default)
		public float m_pressureGainRate = 0.08f;
		public float m_slamDamage = 0.09f;
		public float m_tarDamage = 0.07f;
		public float m_ventDamagePerTick = 0.018f;
		public float m_corrosionDamagePerSecond = 0.008f;
		public float m_poolDamagePerSecond = 0.012f;
		public float m_slamCooldownTime = 7f;
		public float m_tarCooldownTime = 5f;
		public float m_ventCooldownTime = 9f;

		public override float ImportanceLevel
		{
			get { return 0f; }
		}

		public UpdateOrder UpdateOrder
		{
			get { return UpdateOrder.Default; }
		}

		public int[] DrawOrders
		{
			get { return ComponentFumadorQuimicoBrawnyBehavior.m_drawOrders; }
		}

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			this.m_subsystemTime = base.Project.FindSubsystem<SubsystemTime>(true);
			this.m_subsystemBodies = base.Project.FindSubsystem<SubsystemBodies>(true);
			this.m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
			this.m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
			this.m_subsystemAudio = base.Project.FindSubsystem<SubsystemAudio>(true);

			this.m_componentCreature = base.Entity.FindComponent<ComponentCreature>(true);
			this.m_componentChaseBehavior = base.Entity.FindComponent<ComponentChaseBehavior>(false);
			this.m_componentZombieChaseBehavior = base.Entity.FindComponent<ComponentZombieChaseBehavior>(false);
			this.m_componentNewChaseBehavior = base.Entity.FindComponent<ComponentNewChaseBehavior>(false);

			ComponentHerdBehavior herd = base.Entity.FindComponent<ComponentHerdBehavior>(false);
			this.m_herdName = (herd != null) ? herd.HerdName : null;

			this.m_pressureGainRate = valuesDictionary.GetValue<float>("PressureGainRate", this.m_pressureGainRate);
			this.m_slamDamage = valuesDictionary.GetValue<float>("SlamDamage", this.m_slamDamage);
			this.m_tarDamage = valuesDictionary.GetValue<float>("TarDamage", this.m_tarDamage);
			this.m_ventDamagePerTick = valuesDictionary.GetValue<float>("VentDamagePerTick", this.m_ventDamagePerTick);
			this.m_corrosionDamagePerSecond = valuesDictionary.GetValue<float>("CorrosionDamagePerSecond", this.m_corrosionDamagePerSecond);
			this.m_poolDamagePerSecond = valuesDictionary.GetValue<float>("PoolDamagePerSecond", this.m_poolDamagePerSecond);
			this.m_slamCooldownTime = valuesDictionary.GetValue<float>("SlamCooldown", this.m_slamCooldownTime);
			this.m_tarCooldownTime = valuesDictionary.GetValue<float>("TarCooldown", this.m_tarCooldownTime);
			this.m_ventCooldownTime = valuesDictionary.GetValue<float>("VentCooldown", this.m_ventCooldownTime);

			this.m_pressure = 0.4f;
			this.m_state = State.Normal;

			ComponentHealth componentHealth = this.m_componentCreature.ComponentHealth;
			componentHealth.Injured = (Action<Injury>)Delegate.Combine(componentHealth.Injured, new Action<Injury>(delegate (Injury injury)
			{
				if (this.m_dead)
				{
					return;
				}
				if (this.m_componentCreature.ComponentHealth.Health <= 0f)
				{
					this.DieOverpressure();
				}
				else
				{
					// Pegarle lo presuriza: focus fire lo hace ventilar antes.
					this.m_pressure = MathUtils.Min(1f, this.m_pressure + injury.Amount * 0.3f);
				}
			}));

			ComponentSpawn componentSpawn = base.Entity.FindComponent<ComponentSpawn>(false);
			if (componentSpawn != null)
			{
				componentSpawn.Despawned += delegate (ComponentSpawn spawn)
				{
					this.CleanupAllParticles();
				};
			}

			this.IsActive = true;
		}

		public void CleanupAllParticles()
		{
			if (this.m_leakParticles != null)
			{
				this.m_leakParticles.Stopped = true;
				this.m_leakParticles.Intensity = 0f;
				this.m_leakParticles = null;
			}
			if (this.m_ventParticles != null)
			{
				this.m_ventParticles.Stopped = true;
				this.m_ventParticles.Intensity = 0f;
				this.m_ventParticles = null;
			}
			for (int i = 0; i < this.m_tarBalls.Count; i++)
			{
				if (this.m_tarBalls[i].Particles != null)
				{
					this.m_tarBalls[i].Particles.Stopped = true;
					this.m_tarBalls[i].Particles.Intensity = 0f;
				}
			}
			this.m_tarBalls.Clear();

			for (int i = 0; i < this.m_pools.Count; i++)
			{
				if (this.m_pools[i].Particles != null)
				{
					this.m_pools[i].Particles.Stopped = true;
					this.m_pools[i].Particles.Intensity = 0f;
				}
			}
			this.m_pools.Clear();

			foreach (Corrosion corrosion in this.m_corrosions.Values)
			{
				if (corrosion.Particles != null)
				{
					corrosion.Particles.Stopped = true;
					corrosion.Particles.Intensity = 0f;
				}
			}
			this.m_corrosions.Clear();
			this.m_corrosionKeys.Clear();
		}

		public void Update(float dt)
		{
			this.UpdateChemicalOverlay(dt);
			if (this.m_dead)
			{
				this.UpdateTarBalls(dt);
				this.UpdatePools(dt);
				this.UpdateCorrosions(dt);
				return;
			}
			if (this.m_componentCreature.ComponentHealth.Health <= 0f)
			{
				this.DieOverpressure();
				return;
			}

			this.m_slamCooldown -= dt;
			this.m_tarCooldown -= dt;
			this.m_ventCooldown -= dt;
			this.m_decisionTimer -= dt;
			this.m_hissTimer -= dt;
			if (this.m_handTimer > 0f)
			{
				this.m_handTimer -= dt;
				if (this.m_handTimer <= 0f)
				{
					this.ResetHands();
				}
			}

			ComponentCreature target = this.GetCurrentTarget();
			float targetDistance = (target != null)
					? Vector3.Distance(this.m_componentCreature.ComponentBody.Position, target.ComponentBody.Position)
					: float.MaxValue;

			// Presion
			if (this.m_state != State.Venting && this.m_state != State.Exhausted)
			{
				if (target != null && targetDistance < 26f)
				{
					this.m_pressure += this.m_pressureGainRate * dt;
				}
				else if (target == null)
				{
					this.m_pressure -= 0.025f * dt;
				}
				this.m_pressure = MathUtils.Max(0f, MathUtils.Min(1f, this.m_pressure));
			}

			this.UpdateLeakParticles();
			if (this.m_pressure > 0.65f && this.m_hissTimer <= 0f && this.m_state != State.Venting)
			{
				this.m_hissTimer = 1.4f;
				this.m_subsystemAudio.PlayRandomSound("Audio/Sizzles", 0.35f + 0.5f * this.m_pressure, -0.1f + 0.3f * this.m_pressure, this.m_componentCreature.ComponentBody.Position, 3f, true);
			}

			switch (this.m_state)
			{
				case State.Normal:
					if (this.m_decisionTimer <= 0f)
					{
						this.m_decisionTimer = 0.25f;
						this.Decide(target, targetDistance);
					}
					break;
				case State.SlamWindup:
					this.CapHorizontalSpeed(0f);
					this.LookAtTarget(target);
					this.m_stateTimer -= dt;
					if (this.m_stateTimer <= 0f)
					{
						this.LeapSlam(target);
					}
					break;
				case State.SlamAirborne:
					this.m_stateTimer += dt;
					ComponentBody body = this.m_componentCreature.ComponentBody;
					body.Velocity = new Vector3(this.m_slamVelocity.X, body.Velocity.Y, this.m_slamVelocity.Z);
					bool grounded = body.StandingOnValue != null || body.StandingOnBody != null;
					if (this.m_stateTimer > 0.3f && grounded && body.Velocity.Y <= 0.5f)
					{
						this.LandSlam();
					}
					else if (this.m_stateTimer > 2.5f)
					{
						this.m_state = State.SlamRecover;
						this.m_stateTimer = 0.9f;
					}
					break;
				case State.SlamRecover:
					this.CapHorizontalSpeed(0f);
					this.m_stateTimer -= dt;
					if (this.m_stateTimer <= 0f)
					{
						this.m_state = State.Normal;
					}
					break;
				case State.Venting:
					this.UpdateVent(dt, target);
					break;
				case State.Exhausted:
					this.CapHorizontalSpeed(1.7f);
					this.m_stateTimer -= dt;
					if (this.m_stateTimer <= 0f)
					{
						this.m_state = State.Normal;
					}
					break;
			}

			this.UpdateTarBalls(dt);
			this.UpdatePools(dt);
			this.UpdateCorrosions(dt);
		}

		// ---------- Decision por bandas de distancia ----------
		// Cerca: melee del Chase + ventilacion. Media (4.5-9.5): slam.
		// Lejos (6-20): bola de alquitran. Presion al maximo: ventila si o si.
		public void Decide(ComponentCreature target, float targetDistance)
		{
			if (this.m_pressure >= 1f)
			{
				this.StartVent();
				return;
			}
			if (target == null)
			{
				return;
			}

			Ability ability = Ability.None;
			if (this.m_pressure >= VentMinPressure && this.m_ventCooldown <= 0f)
			{
				int nearCount = this.CountEnemiesNear(3.2f);
				if (nearCount >= 2 || (targetDistance <= 2.3f && this.m_pressure >= 0.75f))
				{
					ability = Ability.Vent;
				}
			}
			if (ability == Ability.None && this.m_pressure >= SlamPressureCost && this.m_slamCooldown <= 0f
					&& targetDistance >= 4.5f && targetDistance <= 9.5f
					&& MathF.Abs(target.ComponentBody.Position.Y - this.m_componentCreature.ComponentBody.Position.Y) < 2.5f
					&& this.IsGrounded() && this.HasLineOfSight(target))
			{
				ability = Ability.Slam;
			}
			if (ability == Ability.None && this.m_pressure >= TarPressureCost && this.m_tarCooldown <= 0f
					&& targetDistance >= 6f && targetDistance <= 20f && this.HasLineOfSight(target))
			{
				ability = Ability.TarBall;
			}

			switch (ability)
			{
				case Ability.Vent:
					this.StartVent();
					break;
				case Ability.Slam:
					this.StartSlam(target);
					break;
				case Ability.TarBall:
					this.ThrowTarBall(target);
					break;
			}
		}

		// ---------- Ventilacion ----------
		public void StartVent()
		{
			this.m_state = State.Venting;
			this.m_stateTimer = 1.6f;
			this.m_ventTickTimer = 0.25f;
			this.m_ventPressure = this.m_pressure;
			this.m_pressure = 0f;
			this.m_ventCooldown = this.m_ventCooldownTime;
			this.m_ventParticles = this.SpawnParticles(FumadorQuimicoBrawnyParticleSystem.Kind.Vent, this.Center(), 1f, 1.6f);
			this.SetHands(1.6f);
			this.m_subsystemAudio.PlaySound("Audio/SizzleLong", 1f, 0.1f, this.m_componentCreature.ComponentBody.Position, 4f, true);
		}

		public void UpdateVent(float dt, ComponentCreature target)
		{
			this.CapHorizontalSpeed(0f);
			this.LookAtTarget(target);
			if (this.m_ventParticles != null)
			{
				this.m_ventParticles.Position = this.Center();
			}
			this.m_stateTimer -= dt;
			this.m_ventTickTimer -= dt;
			if (this.m_ventTickTimer <= 0f && this.m_stateTimer > 0f)
			{
				this.m_ventTickTimer = 0.4f;
				float progress = 1f - this.m_stateTimer / 1.6f;
				float radius = MathUtils.Lerp(1.6f, 4.2f, progress);
				float damage = this.m_ventDamagePerTick * (0.6f + 0.7f * this.m_ventPressure);
				this.FindVictims(this.Center(), radius, this.m_victims);
				for (int i = 0; i < this.m_victims.Count; i++)
				{
					ComponentCreature victim = this.m_victims[i];
					victim.ComponentHealth.Injure(damage, this.m_componentCreature, false,
		string.Format(LanguageControl.Get("ComponentFumadorQuimicoBrawnyBehavior", 3), this.m_componentCreature.DisplayName));
					this.ApplyCorrosion(victim, 4f);
					this.Push(victim, this.Center(), 2.4f, 1.2f);
				}
				this.m_subsystemAudio.PlayRandomSound("Audio/Sizzles", 0.7f, 0.1f, this.m_componentCreature.ComponentBody.Position, 3f, true);
			}
			if (this.m_stateTimer <= 0f)
			{
				if (this.m_ventParticles != null)
				{
					this.m_ventParticles.Stopped = true;
					this.m_ventParticles.Intensity = 0f;
					this.m_ventParticles = null;
				}
				this.m_state = State.Exhausted;
				this.m_stateTimer = 3.5f;
				this.m_subsystemAudio.PlayRandomSound("Audio/Sizzles", 0.4f, -0.4f, this.m_componentCreature.ComponentBody.Position, 3f, true);
			}
		}

		// ---------- Slam quimico ----------
		public void StartSlam(ComponentCreature target)
		{
			this.m_state = State.SlamWindup;
			this.m_stateTimer = 0.45f;
			this.m_slamTargetPosition = target.ComponentBody.Position;
			this.m_pressure -= SlamPressureCost;
			this.m_slamCooldown = this.m_slamCooldownTime;
			this.SetHands(0.45f);
			this.SpawnParticles(FumadorQuimicoBrawnyParticleSystem.Kind.SlamBurst, this.m_componentCreature.ComponentBody.Position + new Vector3(0f, 0.2f, 0f), 0.8f, 0f);
			this.m_subsystemAudio.PlayRandomSound("Audio/Sizzles", 0.6f, -0.25f, this.m_componentCreature.ComponentBody.Position, 3f, true);
		}

		public void LeapSlam(ComponentCreature target)
		{
			Vector3 aim = this.m_slamTargetPosition;
			if (target != null)
			{
				// Solo anticipa con la velocidad, no persigue la posicion
				// actual: moverse de lado en el windup si esquiva el centro.
				aim += target.ComponentBody.Velocity * 0.35f;
			}
			Vector3 position = this.m_componentCreature.ComponentBody.Position;
			Vector3 delta = aim - position;
			float horizontalDistance = MathF.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
			float flightTime = MathUtils.Max(0.45f, MathUtils.Min(0.95f, horizontalDistance / 9f));
			this.m_slamVelocity = new Vector3(delta.X / flightTime, delta.Y / flightTime + 0.5f * Gravity * flightTime, delta.Z / flightTime);
			this.m_componentCreature.ComponentBody.Velocity = this.m_slamVelocity;
			this.m_componentCreature.ComponentCreatureModel.AttackOrder = true;
			this.m_state = State.SlamAirborne;
			this.m_stateTimer = 0f;
		}

		public void LandSlam()
		{
			Vector3 center = this.m_componentCreature.ComponentBody.Position;
			float radius = 3.6f;
			this.FindVictims(center, radius, this.m_victims);
			for (int i = 0; i < this.m_victims.Count; i++)
			{
				ComponentCreature victim = this.m_victims[i];
				float distance = Vector3.Distance(center, victim.ComponentBody.BoundingBox.Center());
				float falloff = MathUtils.Lerp(1f, 0.4f, MathUtils.Min(1f, distance / radius));
				float power = this.m_slamDamage * falloff * victim.ComponentHealth.AttackResilience;
				ComponentMiner.AttackBody(victim.ComponentBody, this.m_componentCreature, victim.ComponentBody.BoundingBox.Center(), this.PushDirection(victim, center), power, true);
				this.ApplyCorrosion(victim, 5f);
				this.Push(victim, center, 6f * falloff, 2.5f * falloff);
			}
			this.SpawnPool(center, 2.2f, 6f);
			this.SpawnParticles(FumadorQuimicoBrawnyParticleSystem.Kind.SlamBurst, center + new Vector3(0f, 0.3f, 0f), 1.6f, 0f);
			this.SpawnParticles(FumadorQuimicoBrawnyParticleSystem.Kind.TarSplash, center + new Vector3(0f, 0.3f, 0f), 1.2f, 0f);
			this.m_componentCreature.ComponentBody.ApplyShaking(1.5f);
			this.m_subsystemAudio.PlaySound("Audio/Crushed", 1.2f, -0.3f, center, 1f, false);
			this.m_subsystemAudio.PlayRandomSound("Audio/Splashes", 0.8f, -0.1f, center, 6f, true);
			this.m_state = State.SlamRecover;
			this.m_stateTimer = 0.9f;
		}

		// ---------- Bola de alquitran (simulada aqui, sin proyectil original) ----------
		public void ThrowTarBall(ComponentCreature target)
		{
			this.m_pressure -= TarPressureCost;
			this.m_tarCooldown = this.m_tarCooldownTime;
			Vector3 start = this.m_componentCreature.ComponentCreatureModel.EyePosition
					+ this.m_componentCreature.ComponentBody.Matrix.Forward * 0.7f;
			Vector3 aim = target.ComponentBody.BoundingBox.Center() + target.ComponentBody.Velocity * 0.5f;
			float distance = Vector3.Distance(start, aim);
			float flightTime = MathUtils.Max(0.5f, MathUtils.Min(1.4f, distance / 14f));
			Vector3 delta = aim - start;
			TarBall ball = new TarBall();
			ball.Position = start;
			ball.Velocity = new Vector3(delta.X / flightTime, delta.Y / flightTime + 0.5f * Gravity * flightTime, delta.Z / flightTime);
			ball.TimeLeft = 4f;
			ball.Particles = this.SpawnParticles(FumadorQuimicoBrawnyParticleSystem.Kind.TarTrail, start, 0.3f, 0f);
			this.m_tarBalls.Add(ball);
			this.SetHands(0.4f);
			this.m_componentCreature.ComponentCreatureModel.AttackOrder = true;
			this.m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, -0.2f, start, 3f, false);
		}

		public void UpdateTarBalls(float dt)
		{
			for (int i = this.m_tarBalls.Count - 1; i >= 0; i--)
			{
				TarBall ball = this.m_tarBalls[i];
				ball.TimeLeft -= dt;
				ball.Velocity = new Vector3(ball.Velocity.X, ball.Velocity.Y - Gravity * dt, ball.Velocity.Z);
				Vector3 next = ball.Position + ball.Velocity * dt;

				TerrainRaycastResult? terrainHit = this.m_subsystemTerrain.Raycast(ball.Position, next, false, true, delegate (int value, float dist)
				{
					int contents = Terrain.ExtractContents(value);
					return contents != 0 && BlocksManager.Blocks[contents].IsCollidable_(value);
				});
				BodyRaycastResult? bodyHit = this.m_subsystemBodies.Raycast(ball.Position, next, 0.3f, delegate (ComponentBody body, float dist)
				{
					return body != this.m_componentCreature.ComponentBody;
				});

				bool impacted = false;
				Vector3 impact = next;
				ComponentCreature directVictim = null;
				if (bodyHit != null && (terrainHit == null || bodyHit.Value.Distance <= terrainHit.Value.Distance))
				{
					impacted = true;
					impact = bodyHit.Value.HitPoint();
					directVictim = bodyHit.Value.ComponentBody.Entity.FindComponent<ComponentCreature>();
				}
				else if (terrainHit != null)
				{
					impacted = true;
					Vector3 direction = next - ball.Position;
					float length = direction.Length();
					impact = (length > 0f) ? ball.Position + direction / length * terrainHit.Value.Distance : next;
				}

				if (impacted || ball.TimeLeft <= 0f)
				{
					if (impacted)
					{
						if (directVictim != null && !this.IsAlly(directVictim) && directVictim.ComponentHealth.Health > 0f)
						{
							float power = this.m_tarDamage * directVictim.ComponentHealth.AttackResilience;
							ComponentMiner.AttackBody(directVictim.ComponentBody, this.m_componentCreature, impact, Vector3.Normalize(ball.Velocity), power, false);
							this.ApplyCorrosion(directVictim, 6f);
						}
						this.SpawnPool(this.GroundBelow(impact), 2.4f, 7f);
						this.SpawnParticles(FumadorQuimicoBrawnyParticleSystem.Kind.TarSplash, impact, 1f, 0f);
						this.m_subsystemAudio.PlayRandomSound("Audio/Splashes", 0.9f, -0.1f, impact, 6f, true);
					}
					if (ball.Particles != null)
					{
						ball.Particles.Stopped = true;
					}
					this.m_tarBalls.RemoveAt(i);
				}
				else
				{
					ball.Position = next;
					if (ball.Particles != null)
					{
						ball.Particles.Position = next;
					}
				}
			}
		}

		// ---------- Charcos de alquitran ----------
		public void SpawnPool(Vector3 position, float radius, float duration)
		{
			if (this.m_pools.Count >= 3)
			{
				Pool oldest = this.m_pools[0];
				if (oldest.Particles != null)
				{
					oldest.Particles.Stopped = true;
				}
				this.m_pools.RemoveAt(0);
			}
			Pool pool = new Pool();
			pool.Position = position;
			pool.Radius = radius;
			pool.TimeLeft = duration;
			pool.TickTimer = 0.5f;
			pool.Particles = this.SpawnParticles(FumadorQuimicoBrawnyParticleSystem.Kind.PoolBubble, position, radius, duration);
			this.m_pools.Add(pool);
		}

		public void UpdatePools(float dt)
		{
			for (int i = this.m_pools.Count - 1; i >= 0; i--)
			{
				Pool pool = this.m_pools[i];
				pool.TimeLeft -= dt;
				if (pool.TimeLeft <= 0f)
				{
					if (pool.Particles != null)
					{
						pool.Particles.Stopped = true;
					}
					this.m_pools.RemoveAt(i);
					continue;
				}
				pool.TickTimer -= dt;
				bool tick = pool.TickTimer <= 0f;
				if (tick)
				{
					pool.TickTimer = 0.5f;
				}
				this.FindVictims(pool.Position, pool.Radius, this.m_victims);
				for (int j = 0; j < this.m_victims.Count; j++)
				{
					ComponentCreature victim = this.m_victims[j];
					float dy = victim.ComponentBody.Position.Y - pool.Position.Y;
					if (dy < -0.5f || dy > 1.6f)
					{
						continue;
					}
					// Alquitran pegajoso: frena mientras estes dentro.
					Vector3 velocity = victim.ComponentBody.Velocity;
					victim.ComponentBody.ApplyImpulse(new Vector3(-velocity.X, 0f, -velocity.Z) * (1f * dt));
					if (tick)
					{
						victim.ComponentHealth.Injure(this.m_poolDamagePerSecond * 0.5f, this.m_componentCreature, false,
		string.Format(LanguageControl.Get("ComponentFumadorQuimicoBrawnyBehavior", 2), this.m_componentCreature.DisplayName));
						this.ApplyCorrosion(victim, 2.5f);
					}
				}
			}
		}

		// ---------- Corrosion (DoT + freno) ----------
		public void ApplyCorrosion(ComponentCreature victim, float duration)
		{
			if (victim == null || this.IsAlly(victim) || victim.ComponentHealth.Health <= 0f)
			{
				return;
			}

			// Overlay químico para jugadores.
			ComponentPlayer player = victim as ComponentPlayer;
			if (player != null)
			{
				this.m_chemicalOverlayPlayer = player;
				this.m_chemicalOverlayDuration = MathF.Max(
						this.m_chemicalOverlayDuration,
						1.4f
				);
			}

			Corrosion corrosion;
			if (this.m_corrosions.TryGetValue(victim, out corrosion))
			{
				corrosion.TimeLeft = MathUtils.Max(corrosion.TimeLeft, duration);
			}
			else
			{
				corrosion = new Corrosion();
				corrosion.TimeLeft = duration;
				corrosion.TickTimer = 0.5f;
				corrosion.Particles = this.SpawnParticles(
					FumadorQuimicoBrawnyParticleSystem.Kind.CorrosionDrip,
					victim.ComponentBody.BoundingBox.Center(),
					0.5f,
					0f
				);
				corrosion.Particles.BoundingBox = victim.ComponentBody.BoundingBox;
				this.m_corrosions.Add(victim, corrosion);
			}
		}

		public void UpdateCorrosions(float dt)
		{
			this.m_corrosionKeys.Clear();
			foreach (ComponentCreature victim in this.m_corrosions.Keys)
			{
				this.m_corrosionKeys.Add(victim);
			}
			for (int i = 0; i < this.m_corrosionKeys.Count; i++)
			{
				ComponentCreature victim = this.m_corrosionKeys[i];
				Corrosion corrosion = this.m_corrosions[victim];
				corrosion.TimeLeft -= dt;
				if (corrosion.TimeLeft <= 0f || victim.ComponentHealth.Health <= 0f || !victim.Entity.IsAddedToProject)
				{
					if (corrosion.Particles != null)
					{
						corrosion.Particles.Stopped = true;
					}
					this.m_corrosions.Remove(victim);
					continue;
				}
				Vector3 velocity = victim.ComponentBody.Velocity;
				victim.ComponentBody.ApplyImpulse(new Vector3(-velocity.X, 0f, -velocity.Z) * (0.8f * dt));
				corrosion.TickTimer -= dt;
				if (corrosion.TickTimer <= 0f)
				{
					corrosion.TickTimer = 0.5f;
					victim.ComponentHealth.Injure(this.m_corrosionDamagePerSecond * 0.5f, this.m_componentCreature, false,
		string.Format(LanguageControl.Get("ComponentFumadorQuimicoBrawnyBehavior", 1), this.m_componentCreature.DisplayName));
				}
				if (corrosion.Particles != null)
				{
					corrosion.Particles.Position = victim.ComponentBody.BoundingBox.Center();
					corrosion.Particles.BoundingBox = victim.ComponentBody.BoundingBox;
				}
			}
		}

		// ---------- Muerte: sobrepresion ----------
		public void DieOverpressure()
		{
			if (this.m_dead)
			{
				return;
			}

			this.m_dead = true;

			this.StopLeakParticles();

			if (this.m_ventParticles != null)
			{
				this.m_ventParticles.Stopped = true;
				this.m_ventParticles.Intensity = 0f;
				this.m_ventParticles = null;
			}

			Vector3 center = this.Center();
			float radius = 2.2f + 2.6f * this.m_pressure;
			float damage = 0.015f + 0.12f * this.m_pressure;
			this.FindVictims(center, radius, this.m_victims);
			for (int i = 0; i < this.m_victims.Count; i++)
			{
				ComponentCreature victim = this.m_victims[i];
				float distance = Vector3.Distance(center, victim.ComponentBody.BoundingBox.Center());
				float falloff = MathUtils.Lerp(1f, 0.35f, MathUtils.Min(1f, distance / radius));
				victim.ComponentHealth.Injure(damage * falloff, this.m_componentCreature, false,
		string.Format(LanguageControl.Get("ComponentFumadorQuimicoBrawnyBehavior", 4), this.m_componentCreature.DisplayName));
				this.ApplyCorrosion(victim, 5f);
				this.Push(victim, center, (4f + 5f * this.m_pressure) * falloff, 3f * falloff);
			}
			this.SpawnPool(this.m_componentCreature.ComponentBody.Position, 2.6f, 8f);
			this.SpawnParticles(FumadorQuimicoBrawnyParticleSystem.Kind.Overpressure, center, radius, 0f);
			this.m_subsystemAudio.PlayRandomSound("Audio/Splashes", 1f, -0.2f, center, 6f, true);
			this.m_subsystemAudio.PlaySound("Audio/SizzleLong", 1f, -0.2f, center, 4f, true);
			this.m_pressure = 0f;
		}

		// ---------- Utilidades ----------
		public ComponentCreature GetCurrentTarget()
		{
			ComponentCreature target = null;
			if (this.m_componentNewChaseBehavior != null && this.m_componentNewChaseBehavior.Target != null)
			{
				target = this.m_componentNewChaseBehavior.Target;
			}
			else if (this.m_componentZombieChaseBehavior != null && this.m_componentZombieChaseBehavior.Target != null)
			{
				target = this.m_componentZombieChaseBehavior.Target;
			}
			else if (this.m_componentChaseBehavior != null && this.m_componentChaseBehavior.Target != null)
			{
				target = this.m_componentChaseBehavior.Target;
			}
			if (target == null || target.ComponentHealth.Health <= 0f || !target.Entity.IsAddedToProject || this.IsAlly(target))
			{
				return null;
			}
			return target;
		}

		public bool IsAlly(ComponentCreature creature)
		{
			if (creature == null || creature == this.m_componentCreature)
			{
				return true;
			}
			if (creature.Entity.FindComponent<ComponentFumadorQuimicoBrawnyBehavior>(false) != null)
			{
				return true;
			}
			if (!string.IsNullOrEmpty(this.m_herdName))
			{
				ComponentHerdBehavior herd = creature.Entity.FindComponent<ComponentHerdBehavior>(false);
				if (herd != null && herd.HerdName == this.m_herdName)
				{
					return true;
				}
			}
			return false;
		}

		public void FindVictims(Vector3 center, float radius, List<ComponentCreature> result)
		{
			result.Clear();
			this.m_bodies.Clear();
			this.m_subsystemBodies.FindBodiesAroundPoint(new Vector2(center.X, center.Z), radius + 1f, this.m_bodies);
			for (int i = 0; i < this.m_bodies.Count; i++)
			{
				ComponentBody body = this.m_bodies.Array[i];
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature == null || this.IsAlly(creature) || creature.ComponentHealth.Health <= 0f || !creature.Entity.IsAddedToProject)
				{
					continue;
				}
				if (result.Contains(creature))
				{
					continue;
				}
				if (Vector3.Distance(center, body.BoundingBox.Center()) <= radius + 0.4f)
				{
					result.Add(creature);
				}
			}
		}

		public int CountEnemiesNear(float radius)
		{
			this.FindVictims(this.Center(), radius, this.m_victims);
			return this.m_victims.Count;
		}

		public bool HasLineOfSight(ComponentCreature target)
		{
			Vector3 start = this.m_componentCreature.ComponentCreatureModel.EyePosition;
			Vector3 end = target.ComponentBody.BoundingBox.Center();
			float distance = Vector3.Distance(start, end);
			TerrainRaycastResult? hit = this.m_subsystemTerrain.Raycast(start, end, false, true, delegate (int value, float dist)
			{
				int contents = Terrain.ExtractContents(value);
				return contents != 0 && BlocksManager.Blocks[contents].IsCollidable_(value);
			});
			return hit == null || hit.Value.Distance >= distance - 0.6f;
		}

		public Vector3 GroundBelow(Vector3 position)
		{
			Vector3 end = position + new Vector3(0f, -5f, 0f);
			TerrainRaycastResult? hit = this.m_subsystemTerrain.Raycast(position, end, false, true, delegate (int value, float dist)
			{
				int contents = Terrain.ExtractContents(value);
				return contents != 0 && BlocksManager.Blocks[contents].IsCollidable_(value);
			});
			if (hit != null)
			{
				return new Vector3(position.X, position.Y - hit.Value.Distance + 0.05f, position.Z);
			}
			return position;
		}

		public bool IsGrounded()
		{
			ComponentBody body = this.m_componentCreature.ComponentBody;
			return body.StandingOnValue != null || body.StandingOnBody != null;
		}

		public Vector3 Center()
		{
			return this.m_componentCreature.ComponentBody.BoundingBox.Center();
		}

		public Vector3 PushDirection(ComponentCreature victim, Vector3 from)
		{
			Vector3 delta = victim.ComponentBody.BoundingBox.Center() - from;
			delta = new Vector3(delta.X, 0f, delta.Z);
			if (delta.LengthSquared() < 0.01f)
			{
				return this.m_componentCreature.ComponentBody.Matrix.Forward;
			}
			return Vector3.Normalize(delta);
		}

		public void Push(ComponentCreature victim, Vector3 from, float horizontal, float vertical)
		{
			victim.ComponentBody.ApplyImpulse(this.PushDirection(victim, from) * horizontal + new Vector3(0f, vertical, 0f));
		}

		public void CapHorizontalSpeed(float maxSpeed)
		{
			ComponentBody body = this.m_componentCreature.ComponentBody;
			Vector3 velocity = body.Velocity;
			float horizontal = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
			if (horizontal > maxSpeed)
			{
				float scale = (horizontal > 0f) ? maxSpeed / horizontal : 0f;
				body.Velocity = new Vector3(velocity.X * scale, velocity.Y, velocity.Z * scale);
			}
		}

		public void LookAtTarget(ComponentCreature target)
		{
			if (target != null)
			{
				this.m_componentCreature.ComponentCreatureModel.LookAtOrder = new Vector3?(target.ComponentCreatureModel.EyePosition);
			}
		}

		public FumadorQuimicoBrawnyParticleSystem SpawnParticles(FumadorQuimicoBrawnyParticleSystem.Kind kind, Vector3 position, float radius, float duration)
		{
			FumadorQuimicoBrawnyParticleSystem particles = new FumadorQuimicoBrawnyParticleSystem(kind, position, radius, duration);
			this.m_subsystemParticles.AddParticleSystem(particles, false);
			return particles;
		}

		public void UpdateLeakParticles()
		{
			float intensity = (this.m_state == State.Exhausted) ? 0.05f : this.m_pressure;
			if (intensity > 0.01f)
			{
				if (this.m_leakParticles == null)
				{
					this.m_leakParticles = this.SpawnParticles(FumadorQuimicoBrawnyParticleSystem.Kind.Leak, this.Center(), 1f, 0f);
				}
				this.m_leakParticles.Position = this.Center();
				this.m_leakParticles.BoundingBox = this.m_componentCreature.ComponentBody.BoundingBox;
				this.m_leakParticles.Intensity = intensity;
			}
			else
			{
				this.StopLeakParticles();
			}
		}

		public void StopLeakParticles()
		{
			if (this.m_leakParticles != null)
			{
				this.m_leakParticles.Stopped = true;
				this.m_leakParticles.Intensity = 0f;
				this.m_leakParticles = null;
			}
		}

		public void SetHands(float duration)
		{
			ComponentHumanModel humanModel = this.m_componentCreature.ComponentCreatureModel as ComponentHumanModel;
			if (humanModel != null)
			{
				humanModel.m_handAngles2 = new Vector2(4f, -5f);
				humanModel.m_handAngles1 = new Vector2(4f, 3f);
				this.m_handTimer = duration;
			}
		}

		public void ResetHands()
		{
			ComponentHumanModel humanModel = this.m_componentCreature.ComponentCreatureModel as ComponentHumanModel;
			if (humanModel != null)
			{
				humanModel.m_handAngles2 = Vector2.Zero;
				humanModel.m_handAngles1 = Vector2.Zero;
			}
		}

		// ---------- Overlay quimico propio, sin tocar el original ----------
		// Misma logica que el blackout por calor del VitalStats: una duracion que
		// baja sola y un factor que la persigue suavizado. Solo cambia el color.
		public void UpdateChemicalOverlay(float dt)
		{
			// Como el blackout del Vital: la duracion solo se refresca mientras
			// el efecto sigue activo. Al morir la criatura, al quitarse la
			// corrosion o al morir el jugador, deja de refrescarse y el factor
			// baja solo, desvaneciendo la pantalla y el mensaje.
			bool active = this.m_chemicalOverlayPlayer != null
					&& !this.m_dead
					&& this.m_chemicalOverlayPlayer.Entity.IsAddedToProject
					&& this.m_chemicalOverlayPlayer.ComponentHealth.Health > 0f
					&& this.m_corrosions.ContainsKey(this.m_chemicalOverlayPlayer);
			if (active)
			{
				this.m_chemicalOverlayDuration = MathF.Max(this.m_chemicalOverlayDuration, 1.4f);
			}
			this.m_chemicalOverlayDuration -= dt;
			float target = MathUtils.Saturate(0.5f * this.m_chemicalOverlayDuration);
			this.m_chemicalOverlayFactor = MathUtils.Saturate(this.m_chemicalOverlayFactor + 2f * dt * (target - this.m_chemicalOverlayFactor));
			if (this.m_chemicalOverlayFactor > 0.01f && this.m_chemicalOverlayPlayer != null && this.m_chemicalOverlayPlayer.ComponentScreenOverlays != null)
			{
				this.m_chemicalOverlayPlayer.ComponentScreenOverlays.FloatingMessage = string.Format(LanguageControl.Get("ComponentFumadorQuimicoBrawnyBehavior", 5), this.m_componentCreature.DisplayName);
				this.m_chemicalOverlayPlayer.ComponentScreenOverlays.FloatingMessageFactor = MathUtils.Saturate(10f * (this.m_chemicalOverlayFactor - 0.6f));
			}
			if (this.m_chemicalOverlayDuration <= 0f && this.m_chemicalOverlayFactor <= 0.01f)
			{
				this.m_chemicalOverlayFactor = 0f;
				this.m_chemicalOverlayPlayer = null;
			}
		}

		public void Draw(Camera camera, int drawOrder)
		{
			if (this.m_chemicalOverlayPlayer == null || this.m_chemicalOverlayPlayer.PlayerData == null)
			{
				return;
			}
			if (this.m_chemicalOverlayPlayer.GameWidget != camera.GameWidget)
			{
				return;
			}
			if (this.m_chemicalOverlayFactor > 0.01f)
			{
				this.DrawChemicalOverlay(camera);
			}
		}

		public void DrawChemicalOverlay(Camera camera)
		{
			// Verde quimico oscuro en vez del negro del blackout.
			Color color = new Color(38, 96, 28);
			float innerFactor = MathUtils.Saturate(2f * (this.m_chemicalOverlayFactor - 0.5f));
			float outerFactor = this.m_chemicalOverlayFactor;
			Vector2 viewportSize = camera.ViewportSize;
			Vector2 vector = new Vector2(0f, 0f);
			Vector2 vector2 = new Vector2(viewportSize.X, 0f);
			Vector2 vector3 = new Vector2(viewportSize.X, viewportSize.Y);
			Vector2 vector4 = new Vector2(0f, viewportSize.Y);
			Vector2 p = new Vector2(viewportSize.X / 2f, viewportSize.Y / 2f);
			Color color2 = color * outerFactor;
			Color color3 = color * innerFactor;
			FlatBatch2D flatBatch2D = this.m_primitivesRenderer2D.FlatBatch(0, DepthStencilState.None, null, BlendState.AlphaBlend);
			int count = flatBatch2D.TriangleVertices.Count;
			flatBatch2D.QueueTriangle(vector, vector2, p, 0f, color2, color2, color3);
			flatBatch2D.QueueTriangle(vector2, vector3, p, 0f, color2, color2, color3);
			flatBatch2D.QueueTriangle(vector3, vector4, p, 0f, color2, color2, color3);
			flatBatch2D.QueueTriangle(vector4, vector, p, 0f, color2, color2, color3);
			flatBatch2D.TransformTriangles(camera.ViewportMatrix, count, -1);
			flatBatch2D.Flush(true);
		}

		public class TarBall
		{
			public Vector3 Position;
			public Vector3 Velocity;
			public float TimeLeft;
			public FumadorQuimicoBrawnyParticleSystem Particles;
		}

		public class Pool
		{
			public Vector3 Position;
			public float Radius;
			public float TimeLeft;
			public float TickTimer;
			public FumadorQuimicoBrawnyParticleSystem Particles;
		}

		public class Corrosion
		{
			public float TimeLeft;
			public float TickTimer;
			public FumadorQuimicoBrawnyParticleSystem Particles;
		}

		public SubsystemTime m_subsystemTime;
		public SubsystemBodies m_subsystemBodies;
		public SubsystemTerrain m_subsystemTerrain;
		public SubsystemParticles m_subsystemParticles;
		public SubsystemAudio m_subsystemAudio;
		public ComponentCreature m_componentCreature;
		public ComponentChaseBehavior m_componentChaseBehavior;
		public ComponentZombieChaseBehavior m_componentZombieChaseBehavior;
		public ComponentNewChaseBehavior m_componentNewChaseBehavior;
		public string m_herdName;

		public State m_state;
		public float m_pressure;
		public float m_stateTimer;
		public float m_decisionTimer;
		public float m_hissTimer;
		public float m_handTimer;
		public float m_slamCooldown;
		public float m_tarCooldown;
		public float m_ventCooldown;
		public float m_ventTickTimer;
		public float m_ventPressure;
		public Vector3 m_slamTargetPosition;
		public Vector3 m_slamVelocity;
		public bool m_dead;

		public FumadorQuimicoBrawnyParticleSystem m_leakParticles;
		public FumadorQuimicoBrawnyParticleSystem m_ventParticles;
		public List<TarBall> m_tarBalls = new List<TarBall>();
		public List<Pool> m_pools = new List<Pool>();
		public Dictionary<ComponentCreature, Corrosion> m_corrosions = new Dictionary<ComponentCreature, Corrosion>();
		public List<ComponentCreature> m_corrosionKeys = new List<ComponentCreature>();
		public List<ComponentCreature> m_victims = new List<ComponentCreature>();
		public DynamicArray<ComponentBody> m_bodies = new DynamicArray<ComponentBody>();
		public Random m_random = new Random();
	}
}
