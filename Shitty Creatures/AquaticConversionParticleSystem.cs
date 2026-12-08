using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Mezcla shapes + agua, 100% INDEPENDIENTE.
	// No hereda ni usa Shapeshift ni WaterSplash: solo : ParticleSystem<Particle> directo.
	// Si el juego cambia el splash original o el shapeshift original, esto no cambia.
	// Es un efecto de un juego / mod, no agua real: no hace dano, solo visual de conversion.
	//
	// Que toma de cada lado:
	// - Shapes: generacion continua dentro del BoundingBox del cuerpo, sube (Velocity.Y > 0),
	//   generationSpeed que acelera de 0 a 35, Stopped para apagar sin cortar de golpe,
	//   FlipX/FlipY aleatorio cada frame.
	// - Agua: textura de gota (Textures/WaterSplashParticle), gravedad ligera + arrastre,
	//   choque con bloque solido = muere, si cae en agua flota en la superficie y se apaga,
	//   TextureSlot por vida restante, tinte multiplicado por la luz del bloque.
	// - Color nuevo: ya no blanco. Degradado propio azul profundo -> turquesa brillante
	//   por particula, asi la conversion se ve de agua y no como el shapeshift morado/blanco.
	public class AquaticConversionParticleSystem : ParticleSystem<AquaticConversionParticleSystem.Particle>
	{
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }

		public AquaticConversionParticleSystem(SubsystemTerrain terrain, BoundingBox boundingBox) : base(48)
		{
			m_subsystemTerrain = terrain;
			BoundingBox = boundingBox;
			// Textura de agua, no la de shapes.
			base.Texture = ContentManager.Get<Texture2D>("Textures/WaterSplashParticle");
			base.TextureSlotsCount = 4;
		}

		public override bool Simulate(float dt)
		{
			dt = Math.Clamp(dt, 0f, 0.1f);
			m_time += dt;
			bool anyActive = false;

			// Generacion continua estilo shapes: acelera hasta 35/s.
			m_generationSpeed = MathUtils.Min(m_generationSpeed + 15f * dt, 35f);
			m_toGenerate += m_generationSpeed * dt;

			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle p = base.Particles[i];
				if (p.IsActive)
				{
					anyActive = true;
					p.Time += dt;
					p.TimeToLive -= dt;
					if (p.Time > p.Duration || p.TimeToLive <= 0f)
					{
						p.IsActive = false;
						continue;
					}

					// Fisica mezclada: sube como shapes, pero con gravedad ligera + arrastre de agua.
					// Sin gravedad se quedaria subiendo para siempre, con -10f caeria como splash.
					// -2.5f la deja subir, frenar arriba y caer despacio, como burbuja / salpicadura.
					p.Velocity.Y += -2.5f * dt;
					p.Velocity *= MathF.Pow(0.6f, dt);

					// Tambaleo lateral, para que no suba en linea recta perfecta.
					p.Position.X += MathF.Sin(p.Time * 5f + p.Seed) * 0.2f * dt;
					p.Position.Z += MathF.Cos(p.Time * 4f + p.Seed) * 0.2f * dt;
					p.Position += p.Velocity * dt;

					// Fade manteniendo el tinte: BaseColor se guarda al nacer, cada frame
					// Color = BaseColor * fade. Si hicieramos Color *= fade se oscureceria
					// en cada frame y perderia el azul / turquesa en 2 frames.
					float fade = MathUtils.Saturate(p.TimeToLive / MathUtils.Max(p.Duration, 0.001f));
					p.Color = p.BaseColor * fade;
					p.TextureSlot = (int)MathUtils.Clamp(3.99f * p.TimeToLive / MathUtils.Max(p.Duration, 0.001f), 0f, 3f);
					p.FlipX = (m_random.Sign() > 0);
					p.FlipY = (m_random.Sign() > 0);

					// Colision estilo agua.
					if (m_subsystemTerrain != null)
					{
						int cellValue = m_subsystemTerrain.Terrain.GetCellValue(
							Terrain.ToCell(p.Position.X), Terrain.ToCell(p.Position.Y), Terrain.ToCell(p.Position.Z));
						int content = Terrain.ExtractContents(cellValue);
						if (content != 0)
						{
							Block block = BlocksManager.Blocks[content];
							if (block.IsCollidable_(cellValue))
							{
								// Solido: muere. El splash original tenia bug y la dejaba viva.
								p.IsActive = false;
							}
							else if (block is WaterBlock)
							{
								int level = FluidBlock.GetLevel(Terrain.ExtractData(cellValue));
								float levelHeight = ((WaterBlock)block).GetLevelHeight(level);
								if (p.Position.Y <= MathF.Floor(p.Position.Y) + levelHeight)
								{
									p.Velocity.Y = 0f;
									float dist = Vector2.Distance(
										new Vector2(p.Position.X, p.Position.Z),
										new Vector2(BoundingBox.Center().X, BoundingBox.Center().Z));
									p.Position.Y = MathF.Floor(p.Position.Y) + levelHeight
										+ 0.02f * MathF.Sin(2f * dist + 10f * m_time);
									p.TimeToLive -= 1f * dt;
									p.Size -= new Vector2(0.04f * dt);
									if (p.Size.X <= 0f) p.IsActive = false;
								}
							}
						}
					}
				}
				else if (!Stopped)
				{
					while (m_toGenerate >= 1f)
					{
						p.IsActive = true;
						// Nace en cualquier punto del cuerpo, como shapes.
						p.Position = new Vector3(
							m_random.Float(BoundingBox.Min.X, BoundingBox.Max.X),
							m_random.Float(BoundingBox.Min.Y, BoundingBox.Max.Y),
							m_random.Float(BoundingBox.Min.Z, BoundingBox.Max.Z));
						// Velocidad mezclada: XZ de salpicadura + Y hacia arriba de shapes.
						p.Velocity = new Vector3(
							m_random.Float(-0.9f, 0.9f),
							m_random.Float(0.6f, 2f),
							m_random.Float(-0.9f, 0.9f));
						// Color nuevo por particula, no blanco.
						p.BaseColor = GetConversionColor(p.Position);
						p.Color = p.BaseColor;
						// Tamano mezclado: shapes 0.4 / agua 0.14 -> 0.28.
						p.Size = new Vector2(0.28f * m_random.Float(0.8f, 1.3f));
						p.Time = 0f;
						// Duracion mezclada: shapes 0.75-1.5 / agua 0.5-2.5 -> 0.9-1.8.
						p.Duration = m_random.Float(0.9f, 1.8f);
						p.TimeToLive = p.Duration;
						p.Seed = m_random.Float(0f, 6.2831855f);
						m_toGenerate -= 1f;
					}
				}
				else
				{
					m_toGenerate = 0f;
				}
			}
			m_toGenerate = MathUtils.Remainder(m_toGenerate, 1f);
			return Stopped && !anyActive;
		}

		private Color GetConversionColor(Vector3 spawnPosition)
		{
			// Degradado propio: azul profundo -> turquesa brillante.
			// Cada particula cae en un punto distinto del degradado.
			Color tint = Color.Lerp(
				new Color(10, 110, 170, 255),
				new Color(120, 240, 225, 255),
				m_random.Float(0f, 1f));

			// Luz ambiental como el agua: en oscuridad se apaga, pero sin volverse blanco.
			float lightIntensity = 1f;
			if (m_subsystemTerrain != null)
			{
				int cx = Terrain.ToCell(spawnPosition.X);
				int cy = Terrain.ToCell(spawnPosition.Y);
				int cz = Terrain.ToCell(spawnPosition.Z);
				int light = 0;
				light = MathUtils.Max(light, m_subsystemTerrain.Terrain.GetCellLight(cx + 1, cy, cz));
				light = MathUtils.Max(light, m_subsystemTerrain.Terrain.GetCellLight(cx - 1, cy, cz));
				light = MathUtils.Max(light, m_subsystemTerrain.Terrain.GetCellLight(cx, cy + 1, cz));
				light = MathUtils.Max(light, m_subsystemTerrain.Terrain.GetCellLight(cx, cy - 1, cz));
				light = MathUtils.Max(light, m_subsystemTerrain.Terrain.GetCellLight(cx, cy, cz + 1));
				light = MathUtils.Max(light, m_subsystemTerrain.Terrain.GetCellLight(cx, cy, cz - 1));
				lightIntensity = LightingManager.LightIntensityByLightValue[light];
			}
			return new Color(
				(byte)(tint.R * lightIntensity),
				(byte)(tint.G * lightIntensity),
				(byte)(tint.B * lightIntensity),
				byte.MaxValue);
		}

		public Random m_random = new Random();
		public SubsystemTerrain m_subsystemTerrain;
		public float m_time;
		public float m_generationSpeed;
		public float m_toGenerate;

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public float TimeToLive;
			public Vector3 Velocity;
			public Color BaseColor;
			public float Seed;
		}
	}
}
