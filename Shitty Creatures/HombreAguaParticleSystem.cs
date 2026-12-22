using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Particulas del Hombre Agua, clase independiente en su propio C#.
	// El enum Mode va DENTRO de la clase.
	public class HombreAguaParticleSystem : ParticleSystem<HombreAguaParticleSystem.Particle>
	{
		public enum Mode
		{
			Aura,
			Chorro,
			Oleada,
			Salpicadura,
			Vapor
		}

		public bool IsStopped { get; set; }
		public Vector3 Position { get; set; }
		public Vector3 Direction { get; set; }
		public BoundingBox BoundingBox { get; set; }
		public float Intensidad { get; set; }

		// duracion 0 = la de cada modo. Aura y Chorro no paran solos:
		// los para el comportamiento con IsStopped.
		public HombreAguaParticleSystem(Mode modo, Vector3 position, Vector3 direction, float intensidad, float duracion) : base(90)
		{
			this.m_modo = modo;
			this.Position = position;
			this.Direction = direction;
			this.Intensidad = MathUtils.Min(MathUtils.Max(intensidad, 0.1f), 1f);
			this.BoundingBox = new BoundingBox(position, position);

			if (modo == Mode.Vapor)
			{
				base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
				base.TextureSlotsCount = 3;
			}
			else
			{
				base.Texture = ContentManager.Get<Texture2D>("Textures/WaterSplashParticle");
				base.TextureSlotsCount = 2;
			}

			if (modo == Mode.Oleada || modo == Mode.Salpicadura)
			{
				// Rafaga: salen todas de una vez y el sistema se apaga solo.
				int cantidad = (modo == Mode.Salpicadura) ? (int)(15f + 35f * this.Intensidad) : (int)(45f + 40f * this.Intensidad);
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
			else if (modo == Mode.Vapor)
			{
				this.m_duracion = 2f;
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
				case Mode.Chorro:
					rate = 55f;
					break;
				case Mode.Vapor:
					rate = 25f * this.Intensidad;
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
					gravedad = -1.5f;
					break;
				case Mode.Chorro:
					gravedad = -7f;
					break;
				case Mode.Oleada:
				case Mode.Salpicadura:
					gravedad = -10f;
					break;
				case Mode.Vapor:
					gravedad = 0.8f;
					break;
			}
			float drag = (this.m_modo == Mode.Oleada || this.m_modo == Mode.Salpicadura || this.m_modo == Mode.Vapor) ? MathF.Pow(0.4f, dt) : MathF.Pow(0.7f, dt);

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
						if (this.m_modo == Mode.Vapor)
						{
							particle.TextureSlot = (int)MathUtils.Min(9.9f * vida, 8f);
						}
						else
						{
							particle.TextureSlot = (int)(3.99f * (1f - vida));
						}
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
					particle.Velocity = new Vector3(this.m_random.Float(-0.3f, 0.3f), this.m_random.Float(-1.4f, -0.6f), this.m_random.Float(-0.3f, 0.3f));
					particle.ColorBase = new Color(90, 180, 255, 170);
					particle.Size = new Vector2(0.16f);
					particle.Duration = this.m_random.Float(0.6f, 1.1f);
					break;
				case Mode.Chorro:
					particle.Position += new Vector3(this.m_random.Float(-0.12f, 0.12f), this.m_random.Float(-0.12f, 0.12f), this.m_random.Float(-0.12f, 0.12f));
					particle.Velocity = new Vector3(this.m_random.Float(-0.5f, 0.5f), this.m_random.Float(-0.5f, 0.5f), this.m_random.Float(-0.5f, 0.5f));
					particle.ColorBase = new Color(110, 200, 255, 220);
					particle.Size = new Vector2(0.22f);
					particle.Duration = this.m_random.Float(0.3f, 0.5f);
					break;
				case Mode.Salpicadura:
					particle.Velocity = new Vector3(this.m_random.Float(-2f, 2f), this.m_random.Float(2f, 5f), this.m_random.Float(-2f, 2f)) * (0.5f + 0.5f * this.Intensidad);
					particle.ColorBase = new Color(150, 220, 255, 220);
					particle.Size = new Vector2(0.18f);
					particle.Duration = this.m_random.Float(0.5f, 1.1f);
					break;
				case Mode.Oleada:
					{
						Vector3 direccion = (this.Direction.LengthSquared() > 0.01f) ? Vector3.Normalize(this.Direction) : new Vector3(1f, 0f, 0f);
						Vector3 perpendicular = new Vector3(-direccion.Z, 0f, direccion.X);
						particle.Position += perpendicular * this.m_random.Float(-0.8f, 0.8f) + new Vector3(0f, this.m_random.Float(-0.6f, 0.6f), 0f);
						particle.Velocity = direccion * this.m_random.Float(5f, 8f) + perpendicular * this.m_random.Float(-2.5f, 2.5f) + new Vector3(0f, this.m_random.Float(1f, 3f), 0f);
						particle.ColorBase = new Color(120, 205, 255, 230);
						particle.Size = new Vector2(0.3f);
						particle.Duration = this.m_random.Float(0.5f, 0.9f);
						break;
					}
				case Mode.Vapor:
					particle.Position += new Vector3(this.m_random.Float(-1.5f, 1.5f), this.m_random.Float(-0.5f, 0.5f), this.m_random.Float(-1.5f, 1.5f)) * this.Intensidad;
					particle.Velocity = new Vector3(this.m_random.Float(-0.5f, 0.5f), this.m_random.Float(1f, 2.2f), this.m_random.Float(-0.5f, 0.5f));
					particle.ColorBase = new Color(220, 225, 230, 120);
					particle.Size = new Vector2(0.55f);
					particle.Duration = this.m_random.Float(1f, 2f);
					break;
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
