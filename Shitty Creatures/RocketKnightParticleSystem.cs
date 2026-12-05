using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Igual que ShapeshiftParticleSystem: ParticleSystem<Particle>, misma textura,
	// mismo Simulate (sube, anima TextureSlot, apaga al terminar).
	// Diferencia: en vez de generar solo en BoundingBox, el behavior pide Burst()
	// con centro, color, cantidad y velocidad. Asi cada movimiento tiene su detalle
	// como en los juegos: slash circular, proyectil en linea, estela de dash,
	// circulo de spin, chispas de parry, rayo de teletransporte, dorado y fuego.
	public class RocketKnightParticleSystem : ParticleSystem<RocketKnightParticleSystem.Particle>
	{
		public bool Stopped { get; set; }

		public Vector3 Position { get; set; }

		public RocketKnightParticleSystem() : base(120)
		{
			Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			TextureSlotsCount = 3;
		}

		// Burst directo: activa particulas inactivas en el momento. Sin cola.
		// center = donde nace, color = tinte, count = cuantas, size = tamano inicial,
		// duration = cuanto viven, speed = velocidad base, spread = radio donde nacen,
		// gravity = cae si > 0, sube si < 0, 0 si flota, velocityBias = direccion base (ej. -forward del dash).
		public void Burst(Vector3 center, Color color, int count, float size, float duration, float speed, float spread, float gravity, Vector3 velocityBias)
		{
			for (int n = 0; n < count; n++)
			{
				Particle particle = null;
				for (int i = 0; i < Particles.Length; i++)
				{
					if (!Particles[i].IsActive)
					{
						particle = Particles[i];
						break;
					}
				}
				if (particle == null)
				{
					return;
				}
				Vector3 offset = new Vector3(m_random.Float(-spread, spread), m_random.Float(-spread, spread), m_random.Float(-spread, spread));
				Vector3 dir = new Vector3(m_random.Float(-1f, 1f), m_random.Float(-1f, 1f), m_random.Float(-1f, 1f));
				if (dir.LengthSquared() > 0.001f)
				{
					dir = Vector3.Normalize(dir);
				}
				particle.IsActive = true;
				particle.Position = center + offset;
				particle.Velocity = dir * m_random.Float(0.3f, 1f) * speed + velocityBias;
				particle.Color = color;
				particle.Size = new Vector2(size);
				particle.InitialSize = size;
				particle.Time = 0f;
				particle.Duration = duration * m_random.Float(0.7f, 1.3f);
				particle.Gravity = gravity;
				particle.FlipX = m_random.Bool();
				particle.FlipY = m_random.Bool();
			}
		}

		public override bool Simulate(float dt)
		{
			bool flag = false;
			for (int i = 0; i < Particles.Length; i++)
			{
				Particle particle = Particles[i];
				if (particle.IsActive)
				{
					flag = true;
					particle.Time += dt;
					if (particle.Time <= particle.Duration)
					{
						particle.Velocity.Y -= particle.Gravity * dt;
						particle.Position += particle.Velocity * dt;
						particle.FlipX = m_random.Bool();
						particle.FlipY = m_random.Bool();
						particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
						float remain = 1f - particle.Time / particle.Duration;
						float s = particle.InitialSize * (0.4f + 0.6f * remain);
						if (s < 0.05f)
						{
							s = 0.05f;
						}
						particle.Size = new Vector2(s);
					}
					else
					{
						particle.IsActive = false;
					}
				}
			}
			return Stopped && !flag;
		}

		public Random m_random = new Random();

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
			public float Gravity;
			public float InitialSize;
		}
	}
}
