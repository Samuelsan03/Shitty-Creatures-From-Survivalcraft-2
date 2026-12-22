using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Particulas del Hombre Lava, clase independiente en su propio C#.
	// El enum Mode va DENTRO de la clase.
	public class HombreLavaParticleSystem : ParticleSystem<HombreLavaParticleSystem.Particle>
	{
		public enum Mode
		{
			Aura,
			BolaMagma,
			Brasas,
			Erupcion
		}

		public bool IsStopped { get; set; }
		public Vector3 Position { get; set; }
		public Vector3 Direction { get; set; }
		public BoundingBox BoundingBox { get; set; }
		public float Intensidad { get; set; }

		// duracion 0 = la de cada modo. Aura y BolaMagma no paran solos:
		// los para el comportamiento con IsStopped.
		public HombreLavaParticleSystem(Mode modo, Vector3 position, Vector3 direction, float intensidad, float duracion) : base(90)
		{
			this.m_modo = modo;
			this.Position = position;
			this.Direction = direction;
			this.Intensidad = MathUtils.Min(MathUtils.Max(intensidad, 0.1f), 1f);
			this.BoundingBox = new BoundingBox(position, position);

			base.Texture = ContentManager.Get<Texture2D>("Textures/FireParticle");
			base.TextureSlotsCount = 3;

			if (modo == Mode.Erupcion)
			{
				// Rafaga: salen todas de una vez y el sistema se apaga solo.
				int cantidad = (int)(45f + 40f * this.Intensidad);
				for (int i = 0; i < cantidad && i < base.Particles.Length; i++)
				{
					this.SpawnParticle(base.Particles[i]);
				}
				this.IsStopped = true;
				this.m_duracion = 0f;
			}
			else if (duracion > 0f)
			{
				this.m_duracion = duracion;
			}
			else if (modo == Mode.Brasas)
			{
				this.m_duracion = 4f;
			}
			else
			{
				this.m_duracion = 0f;
			}
		}

		public override bool Simulate(float dt)
		{
			this.m_edad += dt;
			if (this.m_duracion > 0f && this.m_edad >= this.m_duracion)
			{
				this.IsStopped = true;
			}

			float rate = 0f;
			switch (this.m_modo)
			{
				case Mode.Aura:
					rate = 8f + 30f * this.Intensidad;
					break;
				case Mode.BolaMagma:
					rate = 45f;
					break;
				case Mode.Brasas:
					rate = 16f * this.Intensidad + 4f;
					break;
			}
			if (!this.IsStopped)
			{
				this.m_toGenerate += rate * dt;
			}

			float gravedad = 0f;
			switch (this.m_modo)
			{
				case Mode.Aura:
					gravedad = 0.5f;
					break;
				case Mode.BolaMagma:
					gravedad = -3f;
					break;
				case Mode.Brasas:
					gravedad = -1f;
					break;
				case Mode.Erupcion:
					gravedad = -9f;
					break;
			}
			float drag = (this.m_modo == Mode.Erupcion) ? MathF.Pow(0.4f, dt) : MathF.Pow(0.7f, dt);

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
						particle.Velocity.Y += gravedad * dt;
						particle.Velocity *= drag;
						particle.Position += particle.Velocity * dt;
						particle.FlipX = this.m_random.Bool();
						particle.FlipY = this.m_random.Bool();
						float vida = particle.Time / particle.Duration;
						particle.TextureSlot = (int)MathUtils.Min(9.9f * vida, 8f);
						particle.Color = new Color(particle.ColorBase.R, particle.ColorBase.G, particle.ColorBase.B, (int)((float)particle.ColorBase.A * MathUtils.Saturate(1f - vida)));
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!this.IsStopped && this.m_toGenerate >= 1f)
				{
					this.SpawnParticle(particle);
					this.m_toGenerate -= 1f;
				}
			}
			this.m_toGenerate = MathUtils.Remainder(this.m_toGenerate, 1f);
			return this.IsStopped && !flag;
		}

		private void SpawnParticle(Particle particle)
		{
			particle.IsActive = true;
			particle.Time = 0f;
			particle.Position = this.Position;
			particle.Velocity = Vector3.Zero;

			switch (this.m_modo)
			{
				case Mode.Aura:
					particle.Position = new Vector3(
						this.m_random.Float(this.BoundingBox.Min.X, this.BoundingBox.Max.X),
						this.m_random.Float(this.BoundingBox.Min.Y, this.BoundingBox.Max.Y),
						this.m_random.Float(this.BoundingBox.Min.Z, this.BoundingBox.Max.Z));
					particle.Velocity = new Vector3(this.m_random.Float(-0.3f, 0.3f), this.m_random.Float(0.8f, 1.8f), this.m_random.Float(-0.3f, 0.3f));
					particle.ColorBase = new Color(255, 120, 30, 190);
					particle.Size = new Vector2(0.18f);
					particle.Duration = this.m_random.Float(0.6f, 1.1f);
					break;
				case Mode.BolaMagma:
					particle.Position += new Vector3(this.m_random.Float(-0.15f, 0.15f), this.m_random.Float(-0.15f, 0.15f), this.m_random.Float(-0.15f, 0.15f));
					particle.Velocity = new Vector3(this.m_random.Float(-0.6f, 0.6f), this.m_random.Float(-0.6f, 0.6f), this.m_random.Float(-0.6f, 0.6f));
					particle.ColorBase = new Color(255, 110, 25, 230);
					particle.Size = new Vector2(0.3f);
					particle.Duration = this.m_random.Float(0.35f, 0.6f);
					break;
				case Mode.Brasas:
					particle.Position += new Vector3(this.m_random.Float(-1.8f, 1.8f), this.m_random.Float(0f, 0.3f), this.m_random.Float(-1.8f, 1.8f)) * this.Intensidad;
					particle.Velocity = new Vector3(this.m_random.Float(-0.3f, 0.3f), this.m_random.Float(0.7f, 1.6f), this.m_random.Float(-0.3f, 0.3f));
					particle.ColorBase = new Color(255, 90, 20, 210);
					particle.Size = new Vector2(0.22f);
					particle.Duration = this.m_random.Float(0.7f, 1.4f);
					break;
				case Mode.Erupcion:
					{
						Vector3 salida = new Vector3(this.m_random.Float(-1f, 1f), 0f, this.m_random.Float(-1f, 1f));
						salida = (salida.LengthSquared() > 0.01f) ? Vector3.Normalize(salida) : new Vector3(1f, 0f, 0f);
						particle.Velocity = salida * this.m_random.Float(2f, 6f) * (0.5f + 0.5f * this.Intensidad) + new Vector3(0f, this.m_random.Float(3f, 7f), 0f);
						particle.ColorBase = new Color(255, 125, 30, 230);
						particle.Size = new Vector2(0.34f);
						particle.Duration = this.m_random.Float(0.6f, 1.2f);
						break;
					}
			}

			particle.Color = particle.ColorBase;
			particle.TextureSlot = 0;
			particle.FlipX = this.m_random.Bool();
			particle.FlipY = this.m_random.Bool();
		}

		public Random m_random = new Random();
		public Mode m_modo;
		public float m_toGenerate;
		public float m_edad;
		public float m_duracion;

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
			public Color ColorBase;
		}
	}
}
