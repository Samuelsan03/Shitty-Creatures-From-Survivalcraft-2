using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class AgumonHitParticleSystem : ParticleSystem<AgumonHitParticleSystem.Particle>
	{
		public enum AgumonMove
		{
			None,
			BabyFlame,
			SharpClaw,
			ClawUppercut
		}

		public AgumonMove Move { get; set; }
		public Color Tint { get; set; }
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }

		private Random m_random = new Random();
		private float m_toGenerate;
		private Vector3 m_spawnCenter;
		private Vector3 m_hitDirection;
		private float m_baseSize;
		private float m_speed;

		private bool m_isTraveling;
		private Vector3 m_travelTarget;
		private Vector3 m_travelVelocity;
		private float m_travelled;
		private float m_travelTotal;

		// Constructor viejo: impacto instantáneo en un punto.
		public AgumonHitParticleSystem(Vector3 center, AgumonMove move, Vector3 hitDirection) : base(32)
		{
			if (move == AgumonMove.BabyFlame)
			{
				base.Texture = ContentManager.Get<Texture2D>("Textures/FireParticle");
			}
			else
			{
				base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			}
			base.TextureSlotsCount = 3;

			Move = move;
			m_spawnCenter = center;
			m_hitDirection = hitDirection.LengthSquared() > 0.001f ? Vector3.Normalize(hitDirection) : Vector3.UnitX;
			BoundingBox = new BoundingBox(center - new Vector3(1f), center + new Vector3(1f));

			switch (move)
			{
				case AgumonMove.BabyFlame:
					Tint = new Color(255, 140, 0, 255);
					m_toGenerate = 16;
					m_baseSize = 0.45f;
					m_speed = 3f;
					break;
				case AgumonMove.SharpClaw:
					Tint = new Color(255, 220, 100, 255);
					m_toGenerate = 12;
					m_baseSize = 0.3f;
					m_speed = 2f;
					break;
				case AgumonMove.ClawUppercut:
					Tint = new Color(255, 180, 50, 255);
					m_toGenerate = 10;
					m_baseSize = 0.4f;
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

		// Constructor de viaje: Baby Flame como proyectil de particle, de start a target.
		public AgumonHitParticleSystem(Vector3 start, Vector3 target, Vector3 hitDirection) : base(48)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/FireParticle");
			base.TextureSlotsCount = 3;

			Move = AgumonMove.BabyFlame;
			m_isTraveling = true;
			m_spawnCenter = start;
			m_travelTarget = target;
			m_hitDirection = hitDirection.LengthSquared() > 0.001f ? Vector3.Normalize(hitDirection) : Vector3.UnitX;
			BoundingBox = new BoundingBox(start - new Vector3(1f), start + new Vector3(1f));

			Tint = new Color(255, 140, 0, 255);
			m_baseSize = 0.45f;
			m_speed = 1f;
			m_toGenerate = 0f;

			Vector3 dir = target - start;
			m_travelTotal = dir.Length();
			if (m_travelTotal > 0.001f)
			{
				m_travelVelocity = Vector3.Normalize(dir) * 10f;
			}
			else
			{
				m_travelVelocity = Vector3.Zero;
			}
			m_travelled = 0f;
		}

		public override bool Simulate(float dt)
		{
			if (m_isTraveling && !Stopped)
			{
				m_spawnCenter += m_travelVelocity * dt;
				m_travelled += m_travelVelocity.Length() * dt;
				BoundingBox = new BoundingBox(m_spawnCenter - new Vector3(1f), m_spawnCenter + new Vector3(1f));

				if (m_travelled >= m_travelTotal || Vector3.Distance(m_spawnCenter, m_travelTarget) <= 0.35f)
				{
					Stopped = true;
					m_toGenerate = 0f;
				}
				else
				{
					m_toGenerate += 70f * dt;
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
						particle.Size = new Vector2(m_baseSize * f + 0.05f);
						particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!Stopped && m_toGenerate >= 1f)
				{
					particle.IsActive = true;
					particle.Position = m_spawnCenter + m_random.Vector3(0.15f);
					particle.Velocity = m_hitDirection * m_speed + m_random.Vector3(0.8f);
					particle.Velocity.Y += 0.5f;
					particle.Color = Tint;
					particle.Size = new Vector2(m_baseSize);
					particle.Time = 0f;
					particle.Duration = m_random.Float(0.25f, 0.5f);
					particle.TextureSlot = 0;
					particle.FlipX = m_random.Bool();
					particle.FlipY = m_random.Bool();
					m_toGenerate -= 1f;
					flag = true;
				}
			}
			if (!m_isTraveling && m_toGenerate < 1f)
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
