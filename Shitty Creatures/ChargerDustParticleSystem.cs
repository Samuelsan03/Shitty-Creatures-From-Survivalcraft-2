using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Variante independiente de la familia Shapes para el Charger: estela continua
	// de polvo levantada por la embestida. Genera partículas dentro de BoundingBox
	// (los pies del Charger, actualizado cada fotograma por el comportamiento) y las
	// deja derivar hacia Direction mientras no se marque Stopped. Mismo atlas que
	// ShapeshiftParticleSystem (Textures/ShapeshiftParticle).
	public class ChargerDustParticleSystem : ParticleSystem<ChargerDustParticleSystem.Particle>
	{
		public bool Stopped { get; set; }

		public Vector3 Direction { get; set; }

		public BoundingBox BoundingBox { get; set; }

		public ChargerDustParticleSystem() : base(40)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
		}

		public override bool Simulate(float dt)
		{
			bool flag = false;
			if (!Stopped)
			{
				this.m_generationSpeed = MathUtils.Min(this.m_generationSpeed + 18f * dt, 30f);
				this.m_toGenerate += this.m_generationSpeed * dt;
			}
			bool boxValid = BoundingBox.Max.X >= BoundingBox.Min.X && BoundingBox.Max.Y >= BoundingBox.Min.Y && BoundingBox.Max.Z >= BoundingBox.Min.Z;
			for (int i = 0; i < base.Particles.Length; i++)
			{
				ChargerDustParticleSystem.Particle particle = base.Particles[i];
				if (particle.IsActive)
				{
					flag = true;
					particle.Time += dt;
					if (particle.Time <= particle.Duration)
					{
						particle.Position += particle.Velocity * dt;
						particle.FlipX = this.m_random.Bool();
						particle.FlipY = this.m_random.Bool();
						particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!Stopped && boxValid)
				{
					while (this.m_toGenerate >= 1f)
					{
						particle.IsActive = true;
						particle.Position.X = this.m_random.Float(BoundingBox.Min.X, BoundingBox.Max.X);
						particle.Position.Y = this.m_random.Float(BoundingBox.Min.Y, BoundingBox.Max.Y);
						particle.Position.Z = this.m_random.Float(BoundingBox.Min.Z, BoundingBox.Max.Z);
						// Polvo: deriva hacia atrás de la embestida + remolino al alza.
						particle.Velocity = Direction * this.m_random.Float(1f, 2.2f) + new Vector3(this.m_random.Float(-0.3f, 0.3f), this.m_random.Float(0.5f, 1.5f), this.m_random.Float(-0.3f, 0.3f));
						// Paleta de polvo terroso del Charger.
						float tone = this.m_random.Float(0f, 1f);
						if (tone < 0.34f)
						{
							particle.Color = new Color(120, 105, 90);
						}
						else if (tone < 0.67f)
						{
							particle.Color = new Color(135, 120, 100);
						}
						else
						{
							particle.Color = new Color(105, 92, 78);
						}
						particle.Size = new Vector2(this.m_random.Float(0.3f, 0.55f));
						particle.Time = 0f;
						particle.Duration = this.m_random.Float(0.5f, 1.1f);
						this.m_toGenerate -= 1f;
					}
				}
				else
				{
					this.m_toGenerate = 0f;
				}
			}
			this.m_toGenerate = MathUtils.Remainder(this.m_toGenerate, 1f);
			// El subsistema lo retira solo cuando está parado y se apaga el último grano.
			return Stopped && !flag;
		}

		public Random m_random = new Random();

		public float m_generationSpeed;

		public float m_toGenerate;

		public class Particle : Game.Particle
		{
			public float Time;

			public float Duration;

			public Vector3 Velocity;
		}
	}
}
