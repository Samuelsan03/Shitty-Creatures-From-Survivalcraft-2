using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class GaomonHitParticleSystem : ParticleSystem<GaomonHitParticleSystem.Particle>
	{
		public enum GaomonMove
		{
			None,
			GaoRush,
			DoubleBackhand,
			RollingUpper
		}

		public GaomonMove Move { get; set; }
		public Color Tint { get; set; }
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }

		private Random m_random = new Random();
		private float m_toGenerate;
		private Vector3 m_spawnCenter;
		private Vector3 m_hitDirection;
		private float m_baseSize;
		private float m_speed;

		public GaomonHitParticleSystem(Vector3 center, GaomonMove move, Vector3 hitDirection) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			Move = move;
			m_spawnCenter = center;
			m_hitDirection = hitDirection.LengthSquared() > 0.001f ? Vector3.Normalize(hitDirection) : Vector3.UnitX;
			BoundingBox = new BoundingBox(center - new Vector3(1f), center + new Vector3(1f));

			switch (move)
			{
				case GaomonMove.GaoRush:
					// Lluvia de puños rapida: azul claro, chiquito, rapido.
					Tint = new Color(120, 200, 255, 255);
					m_toGenerate = 10;
					m_baseSize = 0.3f;
					m_speed = 3.5f;
					break;
				case GaomonMove.DoubleBackhand:
					// Tornado: blanco-azul, girando.
					Tint = new Color(180, 220, 255, 255);
					m_toGenerate = 18;
					m_baseSize = 0.45f;
					m_speed = 4f;
					break;
				case GaomonMove.RollingUpper:
					// Uppercut: dorado, impacto fuerte.
					Tint = new Color(255, 200, 50, 255);
					m_toGenerate = 16;
					m_baseSize = 0.5f;
					m_speed = 3f;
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
					if (Move == GaomonMove.DoubleBackhand)
					{
						// Tornado: velocidad tangencial, no hacia adelante.
						Vector3 side = Vector3.Cross(m_hitDirection, Vector3.UnitY);
						if (side.LengthSquared() < 0.001f) side = Vector3.UnitX;
						side = Vector3.Normalize(side);
						float dirSign = m_random.Bool() ? 1f : -1f;
						particle.Velocity = side * dirSign * m_speed + new Vector3(0f, 1.5f, 0f);
					}
					else
					{
						particle.Velocity = m_random.Vector3(2f);
						particle.Velocity.Y += 1f;
					}
					particle.Color = Tint;
					particle.Size = new Vector2(m_baseSize);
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
