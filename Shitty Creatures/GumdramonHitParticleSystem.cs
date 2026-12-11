using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Sin modelo 3D: lengua de rana / goma con particulas pegadas a la lengua.
	// No son particulas libres: cada una tiene un TongueT fijo y sigue a la lengua.
	public class GumdramonHitParticleSystem : ParticleSystem<GumdramonHitParticleSystem.Particle>
	{
		public enum GumdramonMove
		{
			None,
			RanGumBreak,
			JackedHammer,
			FireVortex
		}

		public GumdramonMove Move { get; set; }
		public Color Tint { get; set; }
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }

		private Random m_random = new Random();
		private float m_toGenerate;
		private Vector3 m_spawnCenter;
		private Vector3 m_hitDirection;
		private float m_baseSize;
		private float m_speed;

		// Lengua: 3 fases como lengua de rana.
		private bool m_isExtending;
		private Vector3 m_extendStart;
		private Vector3 m_extendEnd;
		private float m_tongueTime;
		private float m_outDuration = 0.07f;   // Sale rapidisimo
		private float m_holdDuration = 0.10f;  // Pegada, ahi pega el dano
		private float m_backDuration = 0.12f;  // Vuelve elastica
		private float m_totalDuration;
		private float m_currentLength; // 0 = recogida, 1 = totalmente estirada
		private float m_arcHeight;
		private Color m_tailColor;
		private int m_spawnedCount;

		public GumdramonHitParticleSystem(Vector3 center, GumdramonMove move, Vector3 hitDirection) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			Move = move;
			m_spawnCenter = center;
			m_hitDirection = hitDirection.LengthSquared() > 0.001f ? Vector3.Normalize(hitDirection) : Vector3.UnitX;
			BoundingBox = new BoundingBox(center - new Vector3(1f), center + new Vector3(1f));
			SetupMove(move, 12, 16);
			m_totalDuration = 0.35f;
		}

		// Lengua: (cola, golpe, dir, move)
		public GumdramonHitParticleSystem(Vector3 start, Vector3 targetPoint, Vector3 dir, GumdramonMove move) : base(48)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			Move = move;
			m_isExtending = true;
			m_extendStart = start;
			m_extendEnd = targetPoint;
			m_tongueTime = 0f;
			m_currentLength = 0f;
			m_totalDuration = m_outDuration + m_holdDuration + m_backDuration;
			// Cola gominola morada, la cabeza lleva el color del golpe.
			m_tailColor = new Color(170, 110, 255, 255);

			m_spawnCenter = start;
			m_hitDirection = dir.LengthSquared() > 0.001f ? Vector3.Normalize(dir) : Vector3.UnitX;
			BoundingBox = new BoundingBox(start - new Vector3(1f), start + new Vector3(1f));
			SetupMove(move, 18, 32);
		}

		private void SetupMove(GumdramonMove move, float normalCount, float extendCount)
		{
			switch (move)
			{
				case GumdramonMove.RanGumBreak:
					Tint = new Color(255, 200, 50, 255); // Cabeza dorada
					m_toGenerate = m_isExtending ? extendCount : normalCount;
					m_baseSize = 0.35f;
					m_speed = 2.5f;
					m_arcHeight = 0.15f; // Recto, como lengua
					break;
				case GumdramonMove.JackedHammer:
					Tint = new Color(255, 140, 0, 255); // Cabeza super-agrandada
					m_toGenerate = m_isExtending ? extendCount : 16;
					m_baseSize = 0.6f;
					m_speed = 3f;
					m_arcHeight = 1.2f; // Sube y baja, martillazo
					break;
				case GumdramonMove.FireVortex:
					Tint = new Color(255, 90, 0, 255); // Cabeza fuego
					m_toGenerate = m_isExtending ? extendCount : 16;
					m_baseSize = 0.5f;
					m_speed = 3.5f;
					m_arcHeight = 0.6f; // Arco de voltereta
					break;
				default:
					Tint = Color.White;
					m_toGenerate = 6;
					m_baseSize = 0.3f;
					m_speed = 2f;
					m_arcHeight = 0f;
					break;
			}
		}

		public override bool Simulate(float dt)
		{
			if (m_isExtending)
			{
				m_tongueTime += dt;
				// FASE 1 SALIDA: 0 -> 1 rapido.
				// FASE 2 PEGADO: queda en 1.
				// FASE 3 RETORNO: 1 -> 0 elastico, como goma.
				if (m_tongueTime < m_outDuration)
				{
					m_currentLength = m_tongueTime / m_outDuration;
				}
				else if (m_tongueTime < m_outDuration + m_holdDuration)
				{
					m_currentLength = 1f;
				}
				else if (m_tongueTime < m_totalDuration)
				{
					float backT = (m_tongueTime - m_outDuration - m_holdDuration) / m_backDuration;
					m_currentLength = 1f - backT;
				}
				else
				{
					m_currentLength = 0f;
				}
				m_spawnCenter = Vector3.Lerp(m_extendStart, m_extendEnd, m_currentLength);
				BoundingBox = new BoundingBox(m_spawnCenter - new Vector3(1f), m_spawnCenter + new Vector3(1f));
			}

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
						if (m_isExtending)
						{
							// PEGADA A LA LENGUA: no usa velocidad ni gravedad.
							// Su posicion es: cola + (TongueT * largo actual).
							// Cuando la lengua vuelve, la particula vuelve con ella.
							float t = particle.TongueT * m_currentLength;
							Vector3 pos = Vector3.Lerp(m_extendStart, m_extendEnd, t);
							// Arco: la mitad de la lengua sube mas (Jacked).
							pos.Y += MathF.Sin(particle.TongueT * 3.14159f) * m_arcHeight * m_currentLength;
							// Temblor elastico de goma, chiquito, solo en la lengua.
							pos.X += MathF.Sin(particle.Time * 25f + particle.TongueT * 6f) * 0.05f * particle.TongueT * m_currentLength;
							pos.Z += MathF.Cos(particle.Time * 22f + particle.TongueT * 6f) * 0.05f * particle.TongueT * m_currentLength;
							particle.Position = pos;
							// Cuando vuelve, se achica con la lengua.
							if (particle.IsHead)
							{
								particle.Size = new Vector2(m_baseSize * 1.6f * (0.4f + 0.6f * m_currentLength) + 0.05f);
							}
							else
							{
								particle.Size = new Vector2(m_baseSize * 0.55f * (0.3f + 0.7f * m_currentLength) + 0.05f);
							}
							particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
						}
						else
						{
							particle.Position += particle.Velocity * dt;
							particle.Velocity.Y -= 4f * dt;
							float f = 1f - particle.Time / particle.Duration;
							particle.Size = new Vector2(0.3f * f + 0.05f);
							particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
							particle.FlipX = m_random.Bool();
							particle.FlipY = m_random.Bool();
						}
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!Stopped && m_toGenerate >= 1f)
				{
					particle.IsActive = true;
					if (m_isExtending)
					{
						// Primeras 5 son cabeza del martillo (punta, TongueT = 1).
						// El resto se reparte por toda la lengua.
						if (m_spawnedCount < 5)
						{
							particle.TongueT = 1f;
							particle.IsHead = true;
							particle.Color = Tint;
							particle.Size = new Vector2(m_baseSize * 1.6f);
						}
						else
						{
							particle.TongueT = m_random.Float(0f, 0.95f);
							particle.IsHead = false;
							particle.Color = m_tailColor; // Cola morada gominola
							particle.Size = new Vector2(m_baseSize * 0.55f);
						}
						m_spawnedCount++;
						particle.Velocity = Vector3.Zero; // No se mueve sola, la mueve la lengua.
						particle.Position = m_extendStart;
						particle.Duration = m_totalDuration + 0.05f;
					}
					else
					{
						particle.Position = new Vector3(
								m_random.Float(BoundingBox.Min.X, BoundingBox.Max.X),
								m_random.Float(BoundingBox.Min.Y, BoundingBox.Max.Y),
								m_random.Float(BoundingBox.Min.Z, BoundingBox.Max.Z));
						particle.Velocity = m_random.Vector3(2f);
						particle.Velocity.Y += 1f;
						particle.Size = new Vector2(m_baseSize);
						particle.Duration = m_random.Float(0.25f, 0.5f);
					}
					particle.Time = 0f;
					particle.TextureSlot = 0;
					m_toGenerate -= 1f;
					flag = true;
				}
			}
			if (m_toGenerate < 1f)
			{
				Stopped = true;
			}
			return Stopped && !flag;
		}

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
			// 0 = base de la cola, 1 = punta / cabeza del martillo. Fijo toda la vida.
			public float TongueT;
			public bool IsHead;
		}
	}
}
