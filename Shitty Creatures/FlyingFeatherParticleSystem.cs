using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class FlyingFeatherParticleSystem : ParticleSystem<FlyingFeatherParticleSystem.Particle>
	{
		public FlyingFeatherParticleSystem() : base(40)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
		}

		public void EmitBurst(Vector3 position, Vector3 direction, int count, float speed, float size)
		{
			int emitted = 0;
			for (int i = 0; i < base.Particles.Length && emitted < count; i++)
			{
				Particle particle = base.Particles[i];
				if (particle.IsActive) continue;
				particle.IsActive = true;
				particle.Position = position;
				particle.Velocity = direction * speed +
					new Vector3(m_random.Float(-2f, 2f), m_random.Float(-1f, 2f), m_random.Float(-2f, 2f));
				// Dorado propio: 255, 185, 45 / 255, 225, 130
				particle.Color = m_random.Bool()
					? new Color(255, 185, 45)
					: new Color(255, 225, 130);
				particle.Size = new Vector2(size * m_random.Float(0.7f, 1.3f));
				particle.Time = 0f;
				particle.Duration = m_random.Float(0.45f, 0.9f);
				emitted++;
			}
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
				particle.Velocity.Y -= 6f * dt;
				particle.Velocity *= MathUtils.Max(1f - 1.5f * dt, 0f);
				particle.Position += particle.Velocity * dt;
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
		}
	}
}
