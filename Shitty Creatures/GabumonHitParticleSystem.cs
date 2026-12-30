using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class GabumonHitParticleSystem : ParticleSystem<GabumonHitParticleSystem.Particle>
	{
		public enum GabumonMove
		{
			None,
			PetitFire,
			HornAttack,
			BlueCyclone
		}

		public GabumonMove Move { get; set; }
		public Color Tint { get; set; }
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }

		private Random m_random = new Random();
		private float m_toGenerate;
		private Vector3 m_spawnCenter;
		private Vector3 m_hitDirection;
		private float m_baseSize;
		private float m_speed;

		// Solo proyectil viajero: centro se mueve. Recto, como Baby Flame, NO boomerang como Hawkmon.
		private bool m_isTraveling;
		private Vector3 m_travelDir;
		private float m_travelDistance;
		private float m_traveled;

		// 1. Rafaga / impacto.
		public GabumonHitParticleSystem(Vector3 center, GabumonMove move, Vector3 hitDirection) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			Move = move;
			m_spawnCenter = center;
			m_hitDirection = hitDirection.LengthSquared() > 0.001f ? Vector3.Normalize(hitDirection) : Vector3.UnitX;
			BoundingBox = new BoundingBox(center - new Vector3(1f), center + new Vector3(1f));
			SetupMove(move);
		}

		// 2. Proyectil que viaja: boca -> enemigo. Igual que FireBabyFlame.
		public GabumonHitParticleSystem(Vector3 start, Vector3 target, Vector3 dir, GabumonMove move) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			Move = move;
			m_spawnCenter = start;
			m_hitDirection = dir.LengthSquared() > 0.001f ? Vector3.Normalize(dir) : Vector3.UnitX;
			BoundingBox = new BoundingBox(start - new Vector3(0.5f), start + new Vector3(0.5f));
			SetupMove(move);

			m_isTraveling = true;
			m_travelDir = m_hitDirection;
			m_travelDistance = Vector3.Distance(start, target);
			m_traveled = 0f;
		}

		private void SetupMove(GabumonMove move)
		{
			switch (move)
			{
				case GabumonMove.PetitFire:
					// Llama azul, como de hielo. No naranja como Baby Flame.
					Tint = new Color(50, 120, 255, 255);
					m_toGenerate = 20;
					m_baseSize = 0.45f;
					m_speed = 3f;
					break;
				case GabumonMove.HornAttack:
					// Impacto de cuerno: amarillo-blanco + azul de la piel.
					Tint = new Color(255, 220, 100, 255);
					m_toGenerate = 10;
					m_baseSize = 0.3f;
					m_speed = 3.5f;
					break;
				case GabumonMove.BlueCyclone:
					// Gira escupiendo llama azul: mismo azul que Petit Fire, congela igual.
					Tint = new Color(50, 120, 255, 255);
					m_toGenerate = 22;
					m_baseSize = 0.45f;
					m_speed = 3.5f;
					break;
				default:
					Tint = Color.White;
					m_toGenerate = 6;
					m_baseSize = 0.3f;
					m_speed = 2f;
					break;
			}
		}

		public override bool Simulate(float dt)
		{
			bool flag = false;
			if (m_isTraveling)
			{
				m_traveled += 10f * dt;
				if (m_traveled >= m_travelDistance)
				{
					Stopped = true;
				}
			}
			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle particle = base.Particles[i];
				if (particle.IsActive)
				{
					flag = true;
					particle.Time += dt;
					if (particle.Time <= particle.Duration)
					{
						if (m_isTraveling)
						{
							particle.Position = m_spawnCenter + m_travelDir * m_traveled + particle.Offset;
						}
						else
						{
							particle.Position += particle.Velocity * dt;
							particle.Velocity.Y -= 4f * dt;
						}
						float f = 1f - particle.Time / particle.Duration;
						particle.Size = new Vector2(0.3f * f + 0.05f);
						particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
						particle.FlipX = m_random.Bool();
						particle.FlipY = m_random.Bool();
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!Stopped && m_toGenerate >= 1f)
				{
					particle.IsActive = true;
					if (m_isTraveling)
					{
						particle.Offset = m_random.Vector3(0.3f);
						particle.Position = m_spawnCenter + m_travelDir * m_traveled + particle.Offset;
						particle.Velocity = Vector3.Zero;
					}
					else
					{
						particle.Position = new Vector3(
								m_random.Float(BoundingBox.Min.X, BoundingBox.Max.X),
								m_random.Float(BoundingBox.Min.Y, BoundingBox.Max.Y),
								m_random.Float(BoundingBox.Min.Z, BoundingBox.Max.Z));
						particle.Velocity = m_random.Vector3(2f);
						particle.Velocity.Y += 1f;
						particle.Offset = Vector3.Zero;
					}
					// Color por particula: Petit = azul / celeste / blanco, Horn = amarillo / azul piel.
					if (Move == GabumonMove.PetitFire)
					{
						int pick = m_random.Int(0, 2);
						particle.Color = pick == 0 ? Tint : pick == 1 ? new Color(120, 200, 255, 255) : Color.White;
					}
					else if (Move == GabumonMove.HornAttack)
					{
						particle.Color = m_random.Bool() ? Tint : new Color(80, 140, 255, 255);
					}
					else
					{
						particle.Color = Tint;
					}
					particle.Size = new Vector2(m_baseSize);
					particle.Time = 0f;
					particle.Duration = m_random.Float(0.25f, 0.5f);
					particle.TextureSlot = 0;
					m_toGenerate -= 1f;
					flag = true;
				}
			}
			if (m_toGenerate < 1f && !m_isTraveling)
			{
				Stopped = true;
			}
			return Stopped && !flag;
		}

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
			public Vector3 Offset;
		}
	}

	// Congelamiento propio: para a la criatura sin tocar ComponentBody ni ComponentPathfinding.
	// Cada frame anula la velocidad horizontal y llama Stop() al pathfinding,
	// porque la IA vuelve a poner destino si solo se para una vez.
	public class DigimonFreezeParticleSystem : ParticleSystem<DigimonFreezeParticleSystem.Particle>
	{
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }

		private Random m_random = new Random();
		private ComponentCreature m_target;
		private ComponentPathfinding m_pathfinding;
		private float m_duration;
		private float m_toGenerate;

		public DigimonFreezeParticleSystem(ComponentCreature target, float duration) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			m_target = target;
			m_duration = duration;
			if (target != null)
			{
				m_pathfinding = target.Entity.FindComponent<ComponentPathfinding>();
				if (target.ComponentBody != null)
				{
					BoundingBox = target.ComponentBody.BoundingBox;
				}
			}
		}

		public override bool Simulate(float dt)
		{
			if (m_target == null || m_target.ComponentBody == null || m_target.ComponentHealth == null || m_target.ComponentHealth.Health <= 0f)
			{
				Stopped = true;
			}
			else if (!Stopped)
			{
				m_duration -= dt;
				if (m_duration <= 0f)
				{
					Stopped = true;
				}
				else
				{
					// Congelado: no camina ni lo empuja el knock, solo cae por gravedad.
					Vector3 velocity = m_target.ComponentBody.Velocity;
					m_target.ComponentBody.Velocity = new Vector3(0f, Math.Min(velocity.Y, 0f), 0f);
					if (m_pathfinding != null)
					{
						m_pathfinding.Stop();
					}
					BoundingBox = m_target.ComponentBody.BoundingBox;
					m_toGenerate += 16f * dt;
				}
			}

			bool flag = false;
			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle particle = base.Particles[i];
				if (particle.IsActive)
				{
					flag = true;
					particle.Time += dt;
					if (particle.Time <= particle.Duration)
					{
						particle.Position += particle.Velocity * dt;
						float f = 1f - particle.Time / particle.Duration;
						particle.Size = new Vector2(0.4f * f + 0.05f);
						particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
						particle.FlipX = m_random.Bool();
						particle.FlipY = m_random.Bool();
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!Stopped && m_toGenerate >= 1f && m_target != null && m_target.ComponentBody != null)
				{
					particle.IsActive = true;
					BoundingBox box = m_target.ComponentBody.BoundingBox;
					particle.Position = new Vector3(
						m_random.Float(box.Min.X, box.Max.X),
						m_random.Float(box.Min.Y, box.Max.Y),
						m_random.Float(box.Min.Z, box.Max.Z));
					particle.Velocity = new Vector3(m_random.Float(-0.2f, 0.2f), m_random.Float(-0.4f, 0.1f), m_random.Float(-0.2f, 0.2f));
					particle.Color = m_random.Bool() ? Color.White : new Color(120, 200, 255, 255);
					particle.Size = new Vector2(0.4f);
					particle.Time = 0f;
					particle.Duration = m_random.Float(0.4f, 0.8f);
					particle.TextureSlot = 0;
					m_toGenerate -= 1f;
					flag = true;
				}
			}
			return Stopped && !flag;
		}

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
		}
	}
}
