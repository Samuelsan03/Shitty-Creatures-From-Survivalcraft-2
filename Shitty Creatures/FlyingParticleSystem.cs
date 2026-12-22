using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Particulas PROPIAS del jefe volador, unificadas en una sola clase.
	// El enum vive dentro de la clase: cada instancia es un efecto.
	// No hereda ni usa los sistemas originales de explosion o fuego.
	public class FlyingParticleSystem : ParticleSystem<FlyingParticleSystem.Particle>
	{
		public enum Effect
		{
			Dive,
			Feather,
			FeatherExplosion,
			Screech
		}

		public Effect CurrentEffect { get; private set; }

		// Solo los usa el picado, que emite continuo mientras dura.
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }
		public Vector3 Direction { get; set; }

		public FlyingParticleSystem(Effect effect) : base(GetCapacity(effect))
		{
			CurrentEffect = effect;
			// Misma textura que Shapeshift para no inventar un asset.
			// Si tienes tu textura de viento, cambia solo esta linea.
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
		}

		private static int GetCapacity(Effect effect)
		{
			switch (effect)
			{
				case Effect.Dive: return 60;
				case Effect.Feather: return 40;
				case Effect.FeatherExplosion: return 90;
				case Effect.Screech: return 80;
				default: return 40;
			}
		}

		// ---------- Pluma: rafaga dorada ----------
		public void EmitFeatherBurst(Vector3 position, Vector3 direction, int count, float speed, float size)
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

		// ---------- Explosion de la pluma: nucleo + fragmentos + anillo ----------
		public void EmitExplosion(Vector3 center, float radius)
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

		// ---------- Chillido: anillo violeta / magenta ----------
		public void EmitScreechRing(Vector3 center, float radius)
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
			switch (CurrentEffect)
			{
				case Effect.Dive: return SimulateDive(dt);
				case Effect.Feather: return SimulateFeather(dt);
				case Effect.FeatherExplosion: return SimulateExplosion(dt);
				case Effect.Screech: return SimulateScreech(dt);
				default: return true;
			}
		}

		// Picado: emision continua en la caja del cuerpo hasta Stopped.
		private bool SimulateDive(float dt)
		{
			bool anyActive = false;
			m_generationSpeed = MathUtils.Min(m_generationSpeed + 25f * dt, 60f);
			m_toGenerate += m_generationSpeed * dt;
			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle particle = base.Particles[i];
				if (particle.IsActive)
				{
					anyActive = true;
					particle.Time += dt;
					if (particle.Time <= particle.Duration)
					{
						particle.Position += particle.Velocity * dt;
						particle.FlipX = m_random.Bool();
						particle.FlipY = m_random.Bool();
						particle.TextureSlot = (int)MathUtils.Min(9.9f * particle.Time / particle.Duration, 8f);
					}
					else particle.IsActive = false;
				}
				else if (!Stopped)
				{
					while (m_toGenerate >= 1f)
					{
						particle.IsActive = true;
						particle.Position.X = m_random.Float(BoundingBox.Min.X, BoundingBox.Max.X);
						particle.Position.Y = m_random.Float(BoundingBox.Min.Y, BoundingBox.Max.Y);
						particle.Position.Z = m_random.Float(BoundingBox.Min.Z, BoundingBox.Max.Z);
						// Estela hacia atras del picado, con dispersion lateral.
						particle.Velocity = -Direction * m_random.Float(2f, 5f) +
							new Vector3(m_random.Float(-1f, 1f), m_random.Float(-0.5f, 0.5f), m_random.Float(-1f, 1f));
						float pick = m_random.Float(0f, 1f);
						particle.Color = pick < 0.5f
							? new Color(25, 170, 255)
							: new Color(0, 235, 205);
						particle.Size = new Vector2(m_random.Float(0.25f, 0.45f));
						particle.Time = 0f;
						particle.Duration = m_random.Float(0.35f, 0.7f);
						m_toGenerate -= 1f;
					}
				}
				else m_toGenerate = 0f;
			}
			m_toGenerate = MathUtils.Remainder(m_toGenerate, 1f);
			return Stopped && !anyActive;
		}

		private bool SimulateFeather(float dt)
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

		private bool SimulateExplosion(float dt)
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

		private bool SimulateScreech(float dt)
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
		public float m_generationSpeed;
		public float m_toGenerate;

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
			// Solo los usa la explosion, por particula.
			public float Gravity;
			public float Drag;
			public float Grow;
		}
	}
}
