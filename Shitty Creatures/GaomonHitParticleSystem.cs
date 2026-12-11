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

		public GaomonHitParticleSystem(Vector3 center, GaomonMove move, Vector3 hitDirection) : base(48)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			Move = move;
			m_spawnCenter = center;
			m_hitDirection = hitDirection.LengthSquared() > 0.001f ? Vector3.Normalize(hitDirection) : Vector3.UnitX;

			// Tornado necesita caja mas grande, si no lo cortan por culling.
			if (move == GaomonMove.DoubleBackhand)
			{
				BoundingBox = new BoundingBox(center - new Vector3(1.5f, 0.2f, 1.5f), center + new Vector3(1.5f, 2.5f, 1.5f));
			}
			else
			{
				BoundingBox = new BoundingBox(center - new Vector3(1f), center + new Vector3(1f));
			}

			switch (move)
			{
				case GaomonMove.GaoRush:
					Tint = new Color(120, 200, 255, 255);
					m_toGenerate = 10;
					m_baseSize = 0.3f;
					m_speed = 3.5f;
					break;
				case GaomonMove.DoubleBackhand:
					// Tornado: mas particulas, todas giran igual.
					Tint = new Color(180, 220, 255, 255);
					m_toGenerate = 30;
					m_baseSize = 0.4f;
					m_speed = 4f;
					break;
				case GaomonMove.RollingUpper:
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
						if (Move == GaomonMove.DoubleBackhand)
						{
							// ORBITA, no lineal: angulo crece siempre para el mismo lado,
							// altura sube, radio crece con la altura = cono de tornado.
							particle.Angle += particle.AngularSpeed * dt;
							particle.Height += particle.RiseSpeed * dt;
							float r = 0.25f + particle.Height * 0.45f;
							particle.Position = m_spawnCenter + new Vector3(
								MathF.Cos(particle.Angle) * r,
								particle.Height,
								MathF.Sin(particle.Angle) * r);
							// No gravedad aca, si no se cae el tornado.
							float f = 1f - particle.Time / particle.Duration;
							particle.Size = new Vector2(0.3f * f + 0.05f);
							particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
							particle.FlipX = m_random.Bool();
							particle.FlipY = m_random.Bool();
						}
						else
						{
							particle.Position += particle.Velocity * dt;
							particle.Velocity.Y -= 4f * dt;
							float f = 1f - particle.Time / particle.Duration;
							particle.Size = new Vector2(0.3f * f + 0.05f);
							particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
							particle.FlipX = m_random.Bool();
							particle.FlipY = m_random.Bool();
						}
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!Stopped && m_toGenerate >= 1f)
				{
					particle.IsActive = true;
					if (Move == GaomonMove.DoubleBackhand)
					{
						// Nace ABAJO, en anillo, no en cubo al azar.
						particle.Angle = m_random.Float(0f, 6.2831855f);
						particle.Height = m_random.Float(0f, 0.3f);
						particle.AngularSpeed = m_random.Float(9f, 14f); // SIEMPRE positivo, todas para el mismo lado.
						particle.RiseSpeed = m_random.Float(1.2f, 2.2f);
						float r = 0.25f + particle.Height * 0.45f;
						particle.Position = m_spawnCenter + new Vector3(
							MathF.Cos(particle.Angle) * r,
							particle.Height,
							MathF.Sin(particle.Angle) * r);
						// Mezcla blanco / azul claro para que se vea viento, no un bloque azul.
						particle.Color = m_random.Bool() ? Color.White : Tint;
						particle.Velocity = Vector3.Zero;
						particle.Duration = m_random.Float(0.5f, 0.8f);
					}
					else
					{
						particle.Position = new Vector3(
								m_random.Float(BoundingBox.Min.X, BoundingBox.Max.X),
								m_random.Float(BoundingBox.Min.Y, BoundingBox.Max.Y),
								m_random.Float(BoundingBox.Min.Z, BoundingBox.Max.Z));
						particle.Velocity = m_random.Vector3(2f);
						particle.Velocity.Y += 1f;
						particle.Color = Tint;
						particle.Duration = m_random.Float(0.25f, 0.5f);
					}
					particle.Size = new Vector2(m_baseSize);
					particle.Time = 0f;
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
			// Solo tornado:
			public float Angle;
			public float Height;
			public float AngularSpeed;
			public float RiseSpeed;
		}
	}
}
