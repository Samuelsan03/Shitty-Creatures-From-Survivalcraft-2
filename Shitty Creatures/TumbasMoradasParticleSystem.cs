using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class TumbasMoradasParticleSystem : ParticleSystem<TumbasMoradasParticleSystem.Particle>
	{
		public enum Mode
		{
			Aura,
			Fireball,
			Rock,
			Explosion,
			PurpleBurn
		}
		public SubsystemParticles ParticlesSubsystem;
		public ComponentCreature BurnTarget;
		public float m_burnTickTimer = 0.5f;
		public Mode ParticleMode { get; set; }
		public bool Stopped { get; set; }
		public Vector3 Position { get; set; }
		public BoundingBox BoundingBox { get; set; }

		public ComponentBody FollowBody;
		public float Duration = 1f;

		public Vector3 Velocity;
		public float Gravity;
		public float Damping = 1f;
		public ComponentCreature Owner;
		public float Damage;
		public float AreaRadius;
		public string Cause = LanguageControl.Get("TumbasMoradasDeaths", 12);
		public bool IsIncendiary;
		public SubsystemBodies Bodies;
		public SubsystemTerrain TerrainSubsystem;

		public Random m_random = new Random();
		public float m_toGenerate;
		public float m_elapsed;
		public bool m_hit;

		public TumbasMoradasParticleSystem(Mode mode) : base(80)
		{
			ParticleMode = mode;
			Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			TextureSlotsCount = 3;
		}

		public override bool Simulate(float dt)
		{
			if (!Stopped)
			{
				m_elapsed += dt;
				if (m_elapsed >= Duration)
				{
					Stopped = true;
				}
			}
			if (ParticleMode == Mode.Aura || ParticleMode == Mode.PurpleBurn)
			{
				if (FollowBody != null)
				{
					BoundingBox = FollowBody.BoundingBox;
					Position = FollowBody.Position;
				}
			}
			else if (ParticleMode != Mode.Explosion && !Stopped && !m_hit)
			{
				UpdateProjectile(dt);
			}
			if (ParticleMode == Mode.PurpleBurn && !Stopped)
			{
				if (FollowBody != null && FollowBody.ImmersionFactor > 0.5f && FollowBody.ImmersionFluidBlock is WaterBlock)
				{
					Stopped = true;
				}
				else if (BurnTarget != null && BurnTarget.ComponentHealth.Health > 0f)
				{
					m_burnTickTimer -= dt;
					if (m_burnTickTimer <= 0f)
					{
						m_burnTickTimer = 0.5f;
						BurnTarget.ComponentHealth.Injure(0.008f, Owner, false, Cause);
					}
				}
				else
				{
					Stopped = true;
				}
			}
			float rate = ParticleMode == Mode.Aura ? 30f : ParticleMode == Mode.Fireball ? 60f : ParticleMode == Mode.Explosion ? 180f : ParticleMode == Mode.PurpleBurn ? 50f : 40f;
			if (!Stopped)
			{
				m_toGenerate = MathUtils.Min(m_toGenerate + rate * dt, 10f);
			}
			else
			{
				m_toGenerate = 0f;
			}
			bool anyActive = false;
			for (int i = 0; i < Particles.Length; i++)
			{
				Particle particle = Particles[i];
				if (particle.IsActive)
				{
					anyActive = true;
					particle.Time += dt;
					if (particle.Time <= particle.Duration)
					{
						if (ParticleMode == Mode.Explosion)
						{
							particle.Velocity.Y -= 7f * dt;
							particle.Velocity *= MathF.Pow(0.35f, dt);
						}
						particle.Position += particle.Velocity * dt;
						particle.FlipX = m_random.Bool();
						particle.FlipY = m_random.Bool();
						particle.TextureSlot = (int)MathUtils.Min(9.9f * particle.Time / particle.Duration, 8f);
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!Stopped && m_toGenerate >= 1f)
				{
					m_toGenerate -= 1f;
					anyActive = true;
					GenerateParticle(particle);
				}
			}
			return Stopped && !anyActive;
		}

		public void GenerateParticle(Particle particle)
		{
			particle.IsActive = true;
			particle.Time = 0f;
			if (ParticleMode == Mode.Aura || ParticleMode == Mode.PurpleBurn)
			{
				Vector3 min = BoundingBox.Min;
				Vector3 max = BoundingBox.Max;
				if (max.X <= min.X || max.Y <= min.Y || max.Z <= min.Z)
				{
					min = Position + new Vector3(-0.4f, 0f, -0.4f);
					max = Position + new Vector3(0.4f, 1.8f, 0.4f);
				}
				particle.Position = new Vector3(
					m_random.Float(min.X, max.X),
					m_random.Float(min.Y, max.Y),
					m_random.Float(min.Z, max.Z));
				particle.Velocity = new Vector3(0f, m_random.Float(0.5f, 1.5f), 0f);
				particle.Color = ParticleMode == Mode.PurpleBurn && m_random.Bool(0.5f) ? new Color(210, 130, 255, 255) : new Color(150, 70, 255, 255);
				particle.Size = new Vector2(ParticleMode == Mode.PurpleBurn ? 0.45f : 0.4f);
				particle.Duration = m_random.Float(0.75f, 1.5f);
			}
			else if (ParticleMode == Mode.Fireball)
			{
				particle.Position = Position + m_random.Vector3(0.15f);
				particle.Velocity = m_random.Vector3(0.5f) + Vector3.UnitY * 0.5f;
				particle.Color = m_random.Bool(0.5f) ? new Color(210, 130, 255, 255) : new Color(150, 60, 255, 255);
				particle.Size = new Vector2(0.45f);
				particle.Duration = m_random.Float(0.3f, 0.6f);
			}
			else if (ParticleMode == Mode.Explosion)
			{
				particle.Position = Position + m_random.Vector3(0.3f);
				particle.Velocity = m_random.Vector3(3.5f) + Vector3.UnitY * 2.5f;
				particle.Color = m_random.Bool(0.5f) ? new Color(170, 80, 255, 255) : new Color(110, 40, 200, 255);
				particle.Size = new Vector2(m_random.Float(0.7f, 1.1f));
				particle.Duration = m_random.Float(0.6f, 1.2f);
			}
			else
			{
				particle.Position = Position + m_random.Vector3(0.2f);
				particle.Velocity = m_random.Vector3(0.3f);
				particle.Color = new Color(130, 110, 160, 255);
				particle.Size = new Vector2(0.7f);
				particle.Duration = m_random.Float(0.4f, 0.8f);
			}
		}

		public void UpdateProjectile(float dt)
		{
			Vector3 next = Position + Velocity * dt;
			BodyRaycastResult? bodyResult = null;
			TerrainRaycastResult? terrainResult = null;
			if (Bodies != null)
			{
				bodyResult = Bodies.Raycast(Position, next, 0.2f, delegate (ComponentBody body, float distance)
				{
					return !IsIgnored(body);
				});
			}
			if (TerrainSubsystem != null)
			{
				terrainResult = TerrainSubsystem.Raycast(Position, next, false, true, (int value, float _) => BlocksManager.Blocks[Terrain.ExtractContents(value)].IsCollidable_(value));
			}
			if (bodyResult != null && (terrainResult == null || bodyResult.Value.Distance < terrainResult.Value.Distance))
			{
				Position = bodyResult.Value.HitPoint();
				HitBody(bodyResult.Value.ComponentBody);
				return;
			}
			if (terrainResult != null)
			{
				Vector3 direction = Velocity.LengthSquared() > 0.001f ? Vector3.Normalize(Velocity) : Vector3.UnitZ;
				Position = Position + direction * terrainResult.Value.Distance;
				HitTerrain();
				return;
			}
			Velocity.Y = Velocity.Y - Gravity * dt;
			Velocity *= MathF.Pow(Damping, dt);
			Position = next;
		}

		public void HitBody(ComponentBody body)
		{
			m_hit = true;
			Stopped = true;
			if (AreaRadius > 0f)
			{
				DamageArea(Position);
			}
			else if (Damage > 0f && body != null)
			{
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature != null && creature.ComponentHealth.Health > 0f && !IsFaction(creature))
				{
					creature.ComponentHealth.Injure(Damage, Owner, false, Cause);
				}
			}
			if (IsIncendiary && body != null)
			{
				SpawnPurpleBurn(body);
			}
		}

		public void SpawnPurpleBurn(ComponentBody body)
		{
			if (ParticlesSubsystem == null)
			{
				return;
			}
			ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
			if (creature == null || creature.ComponentHealth.Health <= 0f || IsFaction(creature))
			{
				return;
			}
			TumbasMoradasParticleSystem system = new TumbasMoradasParticleSystem(Mode.PurpleBurn);
			system.FollowBody = body;
			system.BurnTarget = creature;
			system.Owner = Owner;
			system.Position = body.Position;
			system.BoundingBox = body.BoundingBox;
			system.Duration = 3f;
			system.Cause = LanguageControl.Get("TumbasMoradasDeaths", 2);
			ParticlesSubsystem.AddParticleSystem(system, false);
		}

		public void HitTerrain()
		{
			m_hit = true;
			Stopped = true;
			if (AreaRadius > 0f)
			{
				DamageArea(Position);
			}
		}

		public bool IsIgnored(ComponentBody body)
		{
			if (body == null)
			{
				return true;
			}
			if (Owner != null && body == Owner.ComponentBody)
			{
				return true;
			}
			ComponentHerdBehavior herd = body.Entity.FindComponent<ComponentHerdBehavior>();
			return herd != null && herd.HerdName == "TumbasMoradas";
		}

		public bool IsFaction(ComponentCreature creature)
		{
			if (creature == null)
			{
				return false;
			}
			ComponentHerdBehavior herd = creature.Entity.FindComponent<ComponentHerdBehavior>();
			return herd != null && herd.HerdName == "TumbasMoradas";
		}

		public void DamageArea(Vector3 center)
		{
			if (Bodies == null || Damage <= 0f)
			{
				return;
			}
			DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
			Bodies.FindBodiesAroundPoint(new Vector2(center.X, center.Z), AreaRadius, bodies);
			for (int i = 0; i < bodies.Count; i++)
			{
				ComponentBody body = bodies.Array[i];
				if (Owner != null && body == Owner.ComponentBody)
				{
					continue;
				}
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature == null || creature.ComponentHealth.Health <= 0f || IsFaction(creature))
				{
					continue;
				}
				if (Vector3.Distance(body.Position, center) > AreaRadius + 1f)
				{
					continue;
				}
				creature.ComponentHealth.Injure(Damage, Owner, false, Cause);
				Vector3 direction = body.Position - center;
				direction.Y = 0f;
				if (direction.LengthSquared() > 0.01f)
				{
					direction = Vector3.Normalize(direction);
					body.ApplyImpulse(direction * 4f + Vector3.UnitY * 2f);
				}
			}
		}

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
		}
	}
}
