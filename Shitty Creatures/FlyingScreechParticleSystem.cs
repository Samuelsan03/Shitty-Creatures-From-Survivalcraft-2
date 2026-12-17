using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class FlyingScreechParticleSystem : ParticleSystem<FlyingScreechParticleSystem.Particle>
	{
		public FlyingScreechParticleSystem() : base(80)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
		}

		public void EmitRing(Vector3 center, float radius)
		{
			int count = base.Particles.Length;
			for (int i = 0; i < count; i++)
			{
				Particle particle = base.Particles[i];
				float angle = (float)i / count * MathUtils.PI * 2f;
				Vector3 outward = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
				particle.IsActive = true;
				particle.Position = center + outward * radius * 0.2f + new Vector3(0f, 0.2f, 0f);
				particle.Velocity = outward * radius * 2.2f + new Vector3(0f, 0.8f, 0f);
				// Violeta / magenta propio: 175, 70, 255 / 255, 85, 200
				particle.Color = (i % 2 == 0)
					? new Color(175, 70, 255)
					: new Color(255, 85, 200);
				particle.Size = new Vector2(0.3f);
				particle.Time = 0f;
				particle.Duration = 0.6f;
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
				particle.Position += particle.Velocity * dt;
				particle.Velocity *= MathUtils.Max(1f - 0.6f * dt, 0f);
				particle.Size += new Vector2(0.8f * dt);
				particle.FlipX = m_random.Bool();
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
