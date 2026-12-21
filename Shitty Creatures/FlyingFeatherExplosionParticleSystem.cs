using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Estallido PROPIO de la pluma del jefe volador.
	// No hereda ni usa el sistema de explosion original:
	// ni su textura de fuego, ni su fuerza por celda, ni su duracion.
	// Identidad visual: nucleo blanco-dorado + fragmentos dorados
	// de la pluma + anillo ambar que se abre por el suelo.
	public class FlyingFeatherExplosionParticleSystem : ParticleSystem<FlyingFeatherExplosionParticleSystem.Particle>
	{
		public FlyingFeatherExplosionParticleSystem() : base(90)
		{
			// Misma familia de textura que el picado, la pluma y el chillido.
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
		}

		public void EmitBurst(Vector3 center, float radius)
		{
			float scale = MathUtils.Clamp(radius, 0.1f, 4f);
			float speedFactor = 0.6f + 0.4f * scale;
			int count = base.Particles.Length;
			int coreCount = 14;
			int shardCount = 48;
			int ringCount = count - coreCount - shardCount;
			for (int i = 0; i < count; i++)
			{
				Particle particle = base.Particles[i];
				particle.IsActive = true;
				particle.Time = 0f;
				if (i < coreCount)
				{
					// Nucleo: destello corto que crece y se apaga.
					particle.Position = center + RandomDirection(-1f) * m_random.Float(0f, 0.15f * scale);
					particle.Velocity = RandomDirection(-0.2f) * m_random.Float(0.5f, 1.8f) + new Vector3(0f, 0.8f, 0f);
					particle.Color = new Color(255, 244, 200);
					particle.Size = new Vector2(m_random.Float(0.5f, 0.8f) * (0.7f + 0.3f * scale));
					particle.Duration = m_random.Float(0.28f, 0.45f);
					particle.Gravity = 0f;
					particle.Drag = 3f;
					particle.Grow = 1.6f;
				}
				else if (i < coreCount + shardCount)
				{
					// Fragmentos: los dorados propios de la pluma, salen y caen.
					particle.Position = center;
					particle.Velocity = RandomDirection(-0.35f) * m_random.Float(4f, 9f) * speedFactor;
					particle.Color = m_random.Bool()
						? new Color(255, 185, 45)
						: new Color(255, 225, 130);
					particle.Size = new Vector2(m_random.Float(0.2f, 0.38f));
					particle.Duration = m_random.Float(0.45f, 0.85f);
					particle.Gravity = 7f;
					particle.Drag = 1.2f;
					particle.Grow = -0.15f;
				}
				else
				{
					// Anillo ambar: marca el radio del estallido por el suelo.
					int ringIndex = i - coreCount - shardCount;
					float angle = (float)ringIndex / ringCount * MathUtils.PI * 2f;
					Vector3 outward = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
					particle.Position = center + outward * 0.25f * scale + new Vector3(0f, 0.1f, 0f);
					particle.Velocity = outward * (2.5f + 2f * scale) + new Vector3(0f, 0.5f, 0f);
					particle.Color = (ringIndex % 2 == 0)
						? new Color(255, 150, 35)
						: new Color(255, 185, 45);
					particle.Size = new Vector2(0.28f);
					particle.Duration = 0.5f;
					particle.Gravity = -1f;
					particle.Drag = 0.6f;
					particle.Grow = 0.9f;
				}
			}
		}

		private Vector3 RandomDirection(float minY)
		{
			Vector3 direction = new Vector3(
				m_random.Float(-1f, 1f),
				m_random.Float(minY, 1f),
				m_random.Float(-1f, 1f));
			if (direction.LengthSquared() < 0.001f) return Vector3.UnitY;
			return Vector3.Normalize(direction);
		}

		public override bool Simulate(float dt)
		{
			bool anyActive = false;
			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle particle = base.Particles[i];
				if (!particle.IsActive) continue;
				anyActive = true;
				particle.Time += dt;
				if (particle.Time > particle.Duration) { particle.IsActive = false; continue; }
				particle.Velocity.Y -= particle.Gravity * dt;
				particle.Velocity *= MathUtils.Max(1f - particle.Drag * dt, 0f);
				particle.Position += particle.Velocity * dt;
				float size = MathUtils.Max(particle.Size.X + particle.Grow * dt, 0.05f);
				particle.Size = new Vector2(size);
				particle.FlipX = m_random.Bool();
				particle.FlipY = m_random.Bool();
				particle.TextureSlot = (int)MathUtils.Min(9.9f * particle.Time / particle.Duration, 8f);
			}
			return !anyActive;
		}

		public Random m_random = new Random();

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
			public float Gravity;
			public float Drag;
			public float Grow;
		}
	}
}
