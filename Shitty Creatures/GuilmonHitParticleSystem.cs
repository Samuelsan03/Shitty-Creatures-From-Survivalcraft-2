using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Particula independiente: no hereda de Shapeshift ni de otro sistema del mod.
	public class GuilmonHitParticleSystem : ParticleSystem<GuilmonHitParticleSystem.Particle>
	{
		public enum GuilmonMove
		{
			None,
			PyroSphere,
			RockBreaker,
			WildScratch
		}

		public GuilmonMove Move { get; set; }
		public Color Tint { get; set; }
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }

		private Random m_random = new Random();
		private float m_toGenerate;
		private Vector3 m_spawnCenter;
		private Vector3 m_hitDirection;
		private float m_baseSize;
		private float m_speed;

		// Viaje de Pyro Sphere: boca -> target.
		private bool m_isTraveling;
		private Vector3 m_travelStart;
		private Vector3 m_travelEnd;
		private float m_travelTime;
		private float m_travelDuration;

		public GuilmonHitParticleSystem(Vector3 center, GuilmonMove move, Vector3 hitDirection) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			Move = move;
			m_spawnCenter = center;
			m_hitDirection = hitDirection.LengthSquared() > 0.001f ? Vector3.Normalize(hitDirection) : Vector3.UnitX;
			BoundingBox = new BoundingBox(center - new Vector3(1f), center + new Vector3(1f));

			switch (move)
			{
				case GuilmonMove.PyroSphere:
					Tint = new Color(255, 80, 0, 255);
					m_toGenerate = 14;
					m_baseSize = 0.45f;
					m_speed = 3f;
					break;
				case GuilmonMove.RockBreaker:
					Tint = new Color(200, 180, 150, 255);
					m_toGenerate = 12;
					m_baseSize = 0.35f;
					m_speed = 2.5f;
					break;
				case GuilmonMove.WildScratch:
					Tint = new Color(255, 50, 50, 255);
					m_toGenerate = 12;
					m_baseSize = 0.3f;
					m_speed = 2.5f;
					break;
				default:
					Tint = Color.White;
					m_toGenerate = 6;
					m_baseSize = 0.3f;
					m_speed = 2f;
					break;
			}
		}

		// Overload viajero, igual que BabyFlame / RockDamashii: (boca, target, dir)
		public GuilmonHitParticleSystem(Vector3 start, Vector3 targetPoint, Vector3 dir) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			Move = GuilmonMove.PyroSphere;
			Tint = new Color(255, 80, 0, 255);
			m_toGenerate = 16;
			m_baseSize = 0.45f;
			m_speed = 3f;

			m_isTraveling = true;
			m_travelStart = start;
			m_travelEnd = targetPoint;
			m_travelTime = 0f;
			float dist = Vector3.Distance(start, targetPoint);
			m_travelDuration = Math.Max(0.1f, dist / 10f);
			m_spawnCenter = start;
			m_hitDirection = dir.LengthSquared() > 0.001f ? Vector3.Normalize(dir) : Vector3.UnitX;
			BoundingBox = new BoundingBox(start - new Vector3(1f), start + new Vector3(1f));
		}

		public override bool Simulate(float dt)
		{
			if (m_isTraveling)
			{
				m_travelTime += dt;
				float p = MathUtils.Saturate(m_travelTime / m_travelDuration);
				m_spawnCenter = Vector3.Lerp(m_travelStart, m_travelEnd, p);
				BoundingBox = new BoundingBox(m_spawnCenter - new Vector3(1f), m_spawnCenter + new Vector3(1f));
				if (p >= 1f)
				{
					Stopped = true;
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
						particle.Velocity.Y -= 4f * dt;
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
					particle.Position = new Vector3(
							m_random.Float(BoundingBox.Min.X, BoundingBox.Max.X),
							m_random.Float(BoundingBox.Min.Y, BoundingBox.Max.Y),
							m_random.Float(BoundingBox.Min.Z, BoundingBox.Max.Z));
					particle.Velocity = m_random.Vector3(2f);
					particle.Velocity.Y += 1f;
					particle.Color = Tint;
					particle.Size = new Vector2(0.3f);
					particle.Time = 0f;
					particle.Duration = m_random.Float(0.25f, 0.5f);
					particle.TextureSlot = 0;
					m_toGenerate -= 1f;
					flag = true;
				}
			}
			if (m_toGenerate < 1f)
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
		}
	}
}
