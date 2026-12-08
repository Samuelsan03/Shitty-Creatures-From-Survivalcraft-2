using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Particulas del acuatico - 100% INDEPENDIENTE del agua original.
	// Antes heredaba del splash original.
	//   -> heredaba TODO de WaterSplashParticleSystem: 60 particulas, velocidad,
	//      textura, Simulate, y hasta la cuota TryBeginInstantiation() del agua
	//      original. Si el juego cambiaba el splash original, cambiaba el tuyo.
	// Ahora: : ParticleSystem<Particle> directo, como hace el splash original,
	//   pero con su propio codigo, su propia cuota, su propio Simulate y su
	//   propia forma por habilidad. No usa ni hereda WaterSplashParticleSystem.
	// Es un efecto de un juego / mod, no agua real: no hace daño por si mismo,
	// el daño lo hace DoAquaticSpitImpact / DoAquaticWhirlpool en el behavior.
	//
	// Lo unico que comparte con el juego base es el nombre de la textura
	// "Textures/WaterSplashParticle" (es solo la imagen de la gota). Si queres
	// que ni eso comparta, copia esa textura a "Textures/AquaticWaterParticle"
	// en tu mod y cambia la linea de ContentManager.Get abajo.
	public class AquaticWaterParticleSystem : ParticleSystem<AquaticWaterParticleSystem.Particle>
	{
		public enum AquaticAbilityEffectType
		{
			Spit,       // Chorro / escupitajo: chorro dirigido, cian brillante
			Torpedo,    // Embestida: estela detras del cuerpo, azul marino intenso
			Whirlpool   // Remolino: disco que gira y sube, turquesa / aguamarina
		}

		public AquaticAbilityEffectType AbilityEffect { get; }

		// Cuota propia: el splash original tenia su contador estatico y el acuatico
		// lo gastaba. Ahora el acuatico tiene el suyo, no se pisan.
		public static int MaxInstantiationsInOneFrame = 100;
		private static int s_lastFrameIndex = -1;
		private static int s_instantiationsInFrame;

		public static bool TryBeginInstantiation()
		{
			if (s_lastFrameIndex != Time.FrameIndex)
			{
				s_lastFrameIndex = Time.FrameIndex;
				s_instantiationsInFrame = 0;
			}
			if (s_instantiationsInFrame >= MaxInstantiationsInOneFrame) return false;
			s_instantiationsInFrame++;
			return true;
		}

		public Random m_random = new Random();
		public SubsystemTerrain m_subsystemTerrain;
		public Vector3 m_position;
		public float m_time;
		private Vector3 m_direction; // Direccion del chorro / torpedo, si la hay. Whirlpool la ignora.

		public AquaticWaterParticleSystem(
			SubsystemTerrain terrain,
			Vector3 position,
			bool large,
			AquaticAbilityEffectType abilityEffect = AquaticAbilityEffectType.Spit)
			: this(terrain, position, large, abilityEffect, null)
		{
		}

		public AquaticWaterParticleSystem(
			SubsystemTerrain terrain,
			Vector3 position,
			bool large,
			AquaticAbilityEffectType abilityEffect,
			Vector3? direction)
			: base(GetParticleCount(abilityEffect))
		{
			AbilityEffect = abilityEffect;
			m_subsystemTerrain = terrain;
			m_position = position;
			m_direction = (direction != null && direction.Value.LengthSquared() > 0.0001f)
				? Vector3.Normalize(direction.Value)
				: Vector3.Zero;
			base.Texture = ContentManager.Get<Texture2D>("Textures/WaterSplashParticle");
			base.TextureSlotsCount = 4; // Slots 0..3, igual que el rango que usa Simulate abajo.

			// Luz ambiental propia (antes venia calculada en el base del splash).
			int cx = Terrain.ToCell(position.X);
			int cy = Terrain.ToCell(position.Y);
			int cz = Terrain.ToCell(position.Z);
			int light = 0;
			light = MathUtils.Max(light, terrain.Terrain.GetCellLight(cx + 1, cy, cz));
			light = MathUtils.Max(light, terrain.Terrain.GetCellLight(cx - 1, cy, cz));
			light = MathUtils.Max(light, terrain.Terrain.GetCellLight(cx, cy + 1, cz));
			light = MathUtils.Max(light, terrain.Terrain.GetCellLight(cx, cy - 1, cz));
			light = MathUtils.Max(light, terrain.Terrain.GetCellLight(cx, cy, cz + 1));
			light = MathUtils.Max(light, terrain.Terrain.GetCellLight(cx, cy, cz - 1));
			float lightIntensity = LightingManager.LightIntensityByLightValue[light];

			Color tint = GetAbilityTintColor(abilityEffect);
			float sizeMult = GetAbilitySizeMultiplier(abilityEffect) * (large ? 1.5f : 1f);
			float speedMult = large ? 1.5f : 1f;

			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle p = base.Particles[i];
				p.IsActive = true;
				p.Color = new Color(
					(byte)(tint.R * lightIntensity),
					(byte)(tint.G * lightIntensity),
					(byte)(tint.B * lightIntensity),
					byte.MaxValue);

				switch (abilityEffect)
				{
					case AquaticAbilityEffectType.Spit:
						// Chorro: nace en la boca, sale en cono estrecho hacia la direccion.
						// Sin direccion, cae al cono aleatorio viejo para no romper llamadas sin direccion.
						p.Position = position;
						p.Size = new Vector2(0.14f * sizeMult * m_random.Float(0.8f, 1.3f));
						p.TimeToLive = p.Duration = m_random.Float(0.4f, 1.1f);
						if (m_direction != Vector3.Zero)
						{
							Vector3 spread = new Vector3(m_random.Float(-0.12f, 0.12f), m_random.Float(-0.12f, 0.12f), m_random.Float(-0.12f, 0.12f));
							p.Velocity = (m_direction + spread) * m_random.Float(9f, 14f) * speedMult;
						}
						else
						{
							Vector3 v = 1.5f * m_random.Float(0f, 1f) * Vector3.Normalize(new Vector3(m_random.Float(-1f, 1f), 0f, m_random.Float(-1f, 1f)));
							p.Velocity = speedMult * (v + new Vector3(0f, m_random.Float(0f, 5f), 0f));
						}
						break;

					case AquaticAbilityEffectType.Torpedo:
						// Estela: nace alrededor del cuerpo y sale hacia atras de la embestida.
						p.Position = position + new Vector3(m_random.Float(-0.5f, 0.5f), m_random.Float(-0.3f, 0.4f), m_random.Float(-0.5f, 0.5f));
						p.Size = new Vector2(0.16f * sizeMult * m_random.Float(0.8f, 1.4f));
						p.TimeToLive = p.Duration = m_random.Float(0.6f, 1.5f);
						if (m_direction != Vector3.Zero)
							p.Velocity = -m_direction * m_random.Float(2f, 5f) * speedMult + new Vector3(m_random.Float(-1f, 1f), m_random.Float(0f, 2f), m_random.Float(-1f, 1f));
						else
							p.Velocity = new Vector3(m_random.Float(-2f, 2f), m_random.Float(0f, 3f), m_random.Float(-2f, 2f));
						break;

					case AquaticAbilityEffectType.Whirlpool:
					default:
						// Remolino: disco alrededor del centro. La velocidad tangencial se
						// refuerza cada frame en Simulate, aqui solo se siembra la posicion.
						float angle = m_random.Float(0f, 6.2831855f);
						float radius = m_random.Float(0.4f, 4f);
						p.Position = position + new Vector3(MathF.Cos(angle) * radius, m_random.Float(-0.4f, 0.2f), MathF.Sin(angle) * radius);
						p.Size = new Vector2(0.16f * sizeMult * m_random.Float(0.8f, 1.4f));
						p.TimeToLive = p.Duration = m_random.Float(1f, 2.5f);
						Vector2 radial = new Vector2(p.Position.X - position.X, p.Position.Z - position.Z);
						Vector2 tangent = (radial.LengthSquared() > 0.0001f)
							? Vector2.Normalize(new Vector2(-radial.Y, radial.X))
							: new Vector2(1f, 0f);
						p.Velocity = new Vector3(tangent.X * 2.5f, m_random.Float(0.5f, 1.5f), tangent.Y * 2.5f);
						break;
				}
			}
		}

		private static int GetParticleCount(AquaticAbilityEffectType effect)
		{
			switch (effect)
			{
				case AquaticAbilityEffectType.Whirlpool: return 90;
				case AquaticAbilityEffectType.Torpedo: return 42;
				case AquaticAbilityEffectType.Spit:
				default: return 48;
			}
		}

		public override bool Simulate(float dt)
		{
			dt = Math.Clamp(dt, 0f, 0.1f);
			m_time += dt;
			bool anyActive = false;
			bool isWhirlpool = (AbilityEffect == AquaticAbilityEffectType.Whirlpool);

			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle p = base.Particles[i];
				if (!p.IsActive) continue;
				anyActive = true;

				if (isWhirlpool)
				{
					// Remolino: giro + tiron hacia adentro + subida lenta.
					// Sin esto, el remolino seria solo un splash con tinte turquesa.
					Vector2 radial = new Vector2(p.Position.X - m_position.X, p.Position.Z - m_position.Z);
					float dist = radial.Length();
					if (dist > 0.001f)
					{
						Vector2 radialN = radial / dist;
						Vector2 tangent = new Vector2(-radialN.Y, radialN.X);
						// Mas rapido cerca del centro, como un remolino de verdad.
						float swirl = MathUtils.Lerp(6f, 2.5f, MathUtils.Clamp(dist / 4f, 0f, 1f));
						p.Velocity.X += tangent.X * swirl * dt;
						p.Velocity.Z += tangent.Y * swirl * dt;
						// Tiron hacia adentro, suave para que no colapse al centro de golpe.
						p.Velocity.X -= radialN.X * 1.2f * dt;
						p.Velocity.Z -= radialN.Y * 1.2f * dt;
					}
					p.Velocity.Y += 1.2f * dt;
					p.Velocity *= MathF.Pow(0.55f, dt);
				}
				else
				{
					// Spit / Torpedo: gravedad + arrastre, como un chorro que cae.
					float gravity = (AbilityEffect == AquaticAbilityEffectType.Spit) ? -8f : -6f;
					p.Velocity.Y += gravity * dt;
					p.Velocity *= MathF.Pow(0.1f, dt);
				}

				p.Position += p.Velocity * dt;
				p.Color *= MathUtils.Saturate(p.TimeToLive);
				p.TimeToLive -= dt;
				p.TextureSlot = (int)MathUtils.Clamp(3.99f * p.TimeToLive / MathUtils.Max(p.Duration, 0.001f), 0f, 3f);
				p.FlipX = (m_random.Sign() > 0);
				p.FlipY = (m_random.Sign() > 0);

				if (p.TimeToLive <= 0f || p.Size.X <= 0f)
				{
					p.IsActive = false;
					continue;
				}

				// Colision: el splash original tenia un bug aca, si el bloque era
				// colisionable dejaba particle.IsActive = true (nunca moria).
				// Aca: si pega contra un bloque solido, muere (salpicadura que se apaga).
				// Si cae en agua, flota en la superficie y se apaga mas rapido.
				int cellValue = m_subsystemTerrain.Terrain.GetCellValue(
					Terrain.ToCell(p.Position.X), Terrain.ToCell(p.Position.Y), Terrain.ToCell(p.Position.Z));
				int content = Terrain.ExtractContents(cellValue);
				if (content != 0)
				{
					Block block = BlocksManager.Blocks[content];
					if (block.IsCollidable_(cellValue))
					{
						p.IsActive = false;
					}
					else if (block is WaterBlock)
					{
						int level = FluidBlock.GetLevel(Terrain.ExtractData(cellValue));
						float levelHeight = ((WaterBlock)block).GetLevelHeight(level);
						if (p.Position.Y <= MathF.Floor(p.Position.Y) + levelHeight)
						{
							p.Velocity.Y = 0f;
							float distFromCenter = Vector2.Distance(new Vector2(p.Position.X, p.Position.Z), new Vector2(m_position.X, m_position.Z));
							p.Position.Y = MathF.Floor(p.Position.Y) + levelHeight + 0.02f * MathF.Sin(2f * distFromCenter + 10f * m_time);
							p.TimeToLive -= 1f * dt;
							p.Size -= new Vector2(0.04f * dt);
						}
					}
				}
			}
			return !anyActive;
		}

		public static Color GetAbilityTintColor(AquaticAbilityEffectType effectType)
		{
			switch (effectType)
			{
				case AquaticAbilityEffectType.Torpedo:
					return new Color(45, 130, 255, 255);
				case AquaticAbilityEffectType.Whirlpool:
					return new Color(25, 215, 210, 255);
				case AquaticAbilityEffectType.Spit:
				default:
					return new Color(110, 235, 255, 255);
			}
		}

		public static float GetAbilitySizeMultiplier(AquaticAbilityEffectType effectType)
		{
			switch (effectType)
			{
				case AquaticAbilityEffectType.Whirlpool:
					return 1.35f;
				case AquaticAbilityEffectType.Torpedo:
					return 1.2f;
				case AquaticAbilityEffectType.Spit:
				default:
					return 1.05f;
			}
		}

		public class Particle : Game.Particle
		{
			public Vector3 Velocity;
			public float TimeToLive;
			public float Duration;
		}
	}
}
