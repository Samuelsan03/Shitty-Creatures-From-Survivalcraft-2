using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Variante independiente de la familia Shapes para el Charger: ráfaga única de
	// impacto (estrellamiento contra muro, machacones, agarre, empujones de la
	// embestida). Usa el mismo atlas de partículas que ShapeshiftParticleSystem
	// (Textures/ShapeshiftParticle) y el mismo patrón de simulación.
	public class ChargerImpactParticleSystem : ParticleSystem<ChargerImpactParticleSystem.Particle>
	{
		public ChargerImpactParticleSystem() : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
		}

		// Ráfaga de un solo uso: activa hasta count partículas en slots libres.
		public void EmitBurst(Vector3 position, Vector3 direction, int count, float speed, Color color, float size)
		{
			int remaining = MathUtils.Clamp(count, 0, base.Particles.Length);
			for (int i = 0; i < base.Particles.Length && remaining > 0; i++)
			{
				if (base.Particles[i].IsActive)
				{
					continue;
				}
				remaining--;
				ChargerImpactParticleSystem.Particle particle = base.Particles[i];
				Vector3 dir = direction;
				if (dir.LengthSquared() < 0.0001f)
				{
					dir = Vector3.UnitY;
				}
				else
				{
					dir = Vector3.Normalize(dir);
				}
				// Proyección principal en la dirección pedida + dispersión esférica + sesgo al alza.
				Vector3 scatter = new Vector3(m_random.Float(-1f, 1f), m_random.Float(-1f, 1f), m_random.Float(-1f, 1f));
				particle.Velocity = dir * (speed * m_random.Float(0.45f, 1f)) + scatter * (speed * m_random.Float(0.2f, 0.6f)) + Vector3.UnitY * (speed * m_random.Float(0.1f, 0.35f));
				particle.Position = position;
				float shade = m_random.Float(0.8f, 1f);
				particle.Color = new Color((int)(color.R * shade), (int)(color.G * shade), (int)(color.B * shade));
				particle.Size = new Vector2(size * m_random.Float(0.7f, 1.3f));
				particle.Time = 0f;
				particle.Duration = m_random.Float(0.3f, 0.65f);
				particle.FlipX = m_random.Bool();
				particle.FlipY = m_random.Bool();
				particle.TextureSlot = 0;
				particle.IsActive = true;
			}
		}

		public override bool Simulate(float dt)
		{
			bool anyActive = false;
			for (int i = 0; i < base.Particles.Length; i++)
			{
				ChargerImpactParticleSystem.Particle particle = base.Particles[i];
				if (!particle.IsActive)
				{
					continue;
				}
				anyActive = true;
				particle.Time += dt;
				if (particle.Time > particle.Duration)
				{
					particle.IsActive = false;
					continue;
				}
				// El detrito cae y pierde empuje horizontal.
				particle.Velocity.Y -= 8f * dt;
				particle.Velocity.X *= 1f - MathUtils.Saturate(2.5f * dt);
				particle.Velocity.Z *= 1f - MathUtils.Saturate(2.5f * dt);
				particle.Position += particle.Velocity * dt;
				particle.FlipX = m_random.Bool();
				particle.FlipY = m_random.Bool();
				particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
			}
			// Ráfaga de un solo uso: el subsistema la retira cuando muere la última partícula.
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
