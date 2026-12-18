using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	/// <summary>
	///     Rocket Knight sword particle effects, styled after the source games:
	///     - SlashArc:     the crescent of energy that flies off every slash (RKA 1993)
	///     - SpinRing:     the 360-degree flurry of slashes (Sparkster 1994 ground spin)
	///     - Charge:       converging energy while the sword charges (Rocket Knight 2010)
	///     - BurstBeam:    the piercing energy bolt of the Burst Shot (Rocket Knight 2010)
	///     - DeflectSpark: sparks when an attack is blocked while slashing (RKA duels / RK 2010)
	///     Reuses the vanilla "Textures/ShapeshiftParticle" atlas (3x3 slots), tinted per knight.
	///     Both enums (SwordType / EffectKind) are nested INSIDE this class: no independent enums.
	/// </summary>
	public class KnightSwordParticleSystem : ParticleSystem<KnightSwordParticleSystem.Particle>
	{
		/// <summary>The two knight variants; drives the particle palette (nested on purpose).</summary>
		public enum SwordType
		{
			Sparkster,
			AxelGear,
			GoldSparkster   // <-- nuevo
		}

		/// <summary>The visual effect variants (nested on purpose, not an independent enum).</summary>
		public enum EffectKind
		{
			SlashArc,
			SpinRing,
			Charge,
			BurstBeam,
			DeflectSpark,
			TeleportIn,     // <-- nuevo: colapso hacia el origen
			TeleportOut,    // <-- nuevo: estallido en el destino
			Vortex,         // <-- nuevo: espiral de energia
			Barrier,        // <-- nuevo: perimetro electrico
			Missile,        // <-- nuevo: nucleo + estela
			GoldAura        // <-- nuevo: aura dorada continua de Gold Sparkster
		}

		public bool Stopped { get; set; }

		public Vector3 Position { get; set; }

		public BoundingBox BoundingBox { get; set; }

		public SwordType KnightType { get; set; }

		public EffectKind Kind { get; set; }

		public KnightSwordParticleSystem() : base(96)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
		}

		// ------------------------------------------------------------------ factories

		/// <summary>Crescent energy arc that flies forward off a slash (RKA 1993).</summary>
		public static KnightSwordParticleSystem CreateSlashArc(SwordType type, Vector3 position, Vector3 forward)
		{
			KnightSwordParticleSystem system = new KnightSwordParticleSystem();
			system.KnightType = type;
			system.Kind = EffectKind.SlashArc;
			system.Position = position;
			system.BoundingBox = new BoundingBox(position - new Vector3(1.5f, 1.5f, 1.5f), position + new Vector3(1.5f, 1.5f, 1.5f));
			system.Stopped = true;
			system.SpawnArc(forward);
			return system;
		}

		/// <summary>Ring of slashes around the player (Sparkster 1994 ground spin).</summary>
		public static KnightSwordParticleSystem CreateSpinRing(SwordType type, Vector3 center)
		{
			KnightSwordParticleSystem system = new KnightSwordParticleSystem();
			system.KnightType = type;
			system.Kind = EffectKind.SpinRing;
			system.Position = center;
			system.BoundingBox = new BoundingBox(center - new Vector3(2.5f, 1f, 2.5f), center + new Vector3(2.5f, 1f, 2.5f));
			system.Stopped = true;
			system.SpawnRing();
			return system;
		}

		/// <summary>Continuous converging energy while charging (call Stop() when done).</summary>
		public static KnightSwordParticleSystem CreateCharge(SwordType type, Vector3 bladeTip)
		{
			KnightSwordParticleSystem system = new KnightSwordParticleSystem();
			system.KnightType = type;
			system.Kind = EffectKind.Charge;
			system.Position = bladeTip;
			system.BoundingBox = new BoundingBox(bladeTip - new Vector3(1f, 1f, 1f), bladeTip + new Vector3(1f, 1f, 1f));
			system.Stopped = false;
			return system;
		}

		/// <summary>
		/// Aura dorada continua de Gold Sparkster: llamas subiendo pegadas al cuerpo.
		/// Position es el centro del cuerpo (pies + 0.8). Mover con MoveTo cada frame
		/// y llamar Stop() cuando se termina el Gold.
		/// </summary>
		public static KnightSwordParticleSystem CreateGoldAura(Vector3 center)
		{
			KnightSwordParticleSystem system = new KnightSwordParticleSystem();
			system.KnightType = SwordType.GoldSparkster;
			system.Kind = EffectKind.GoldAura;
			system.Position = center;
			system.BoundingBox = new BoundingBox(center - new Vector3(0.9f, 1.2f, 0.9f), center + new Vector3(0.9f, 1.2f, 0.9f));
			// Llama, no chispa: la textura de fuego teñida con la paleta dorada.
			system.Texture = ContentManager.Get<Texture2D>("Textures/FireParticle");
			system.TextureSlotsCount = 3;
			system.Stopped = false;
			return system;
		}

		/// <summary>Piercing energy bolt along a line (Rocket Knight 2010 Burst Shot).</summary>
		public static KnightSwordParticleSystem CreateBurstBeam(SwordType type, Vector3 start, Vector3 end)
		{
			KnightSwordParticleSystem system = new KnightSwordParticleSystem();
			system.KnightType = type;
			system.Kind = EffectKind.BurstBeam;
			system.Position = start;
			Vector3 min = new Vector3(MathUtils.Min(start.X, end.X), MathUtils.Min(start.Y, end.Y), MathUtils.Min(start.Z, end.Z)) - new Vector3(0.5f);
			Vector3 max = new Vector3(MathUtils.Max(start.X, end.X), MathUtils.Max(start.Y, end.Y), MathUtils.Max(start.Z, end.Z)) + new Vector3(0.5f);
			system.BoundingBox = new BoundingBox(min, max);
			system.Stopped = true;
			system.SpawnBeam(start, end);
			return system;
		}

		/// <summary>Small sparks when an attack is blocked mid-slash (parry feedback).</summary>
		public static KnightSwordParticleSystem CreateDeflectSpark(SwordType type, Vector3 position)
		{
			KnightSwordParticleSystem system = new KnightSwordParticleSystem();
			system.KnightType = type;
			system.Kind = EffectKind.DeflectSpark;
			system.Position = position;
			system.BoundingBox = new BoundingBox(position - new Vector3(0.5f, 0.5f, 0.5f), position + new Vector3(0.5f, 0.5f, 0.5f));
			system.Stopped = true;
			system.SpawnSparks();
			return system;
		}

		/// <summary>Keeps the charge / gold aura emission anchored to the moving body.</summary>
		public void MoveTo(Vector3 position)
		{
			if (this.Kind == EffectKind.Charge)
			{
				this.Position = position;
				this.BoundingBox = new BoundingBox(position - new Vector3(1f, 1f, 1f), position + new Vector3(1f, 1f, 1f));
			}
			else if (this.Kind == EffectKind.GoldAura)
			{
				this.Position = position;
				this.BoundingBox = new BoundingBox(position - new Vector3(0.9f, 1.2f, 0.9f), position + new Vector3(0.9f, 1.2f, 0.9f));
			}
		}

		public void Stop()
		{
			this.Stopped = true;
		}

		// ------------------------------------------------------------------ simulation

		public override bool Simulate(float dt)
		{
			bool anyActive = false;
			if (this.Kind == EffectKind.Charge)
			{
				this.m_generationSpeed = MathUtils.Min(this.m_generationSpeed + 25f * dt, 50f);
				this.m_toGenerate += this.m_generationSpeed * dt;
			}
			else if (this.Kind == EffectKind.GoldAura)
			{
				// Aura constante, sin rampa: se tiene que leer desde el primer frame.
				this.m_toGenerate += 40f * dt;
			}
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
						float progress = particle.Time / particle.Duration;
						particle.Size = particle.BaseSize * (1f - 0.65f * progress);
						particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
						if (this.m_random.Bool(0.3f))
						{
							particle.FlipX = this.m_random.Bool();
							particle.FlipY = this.m_random.Bool();
						}
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!this.Stopped && this.m_toGenerate >= 1f
					&& (this.Kind == EffectKind.Charge || this.Kind == EffectKind.GoldAura))
				{
					this.m_toGenerate -= 1f;
					if (this.Kind == EffectKind.GoldAura)
					{
						this.SpawnGoldAuraParticle(particle);
					}
					else
					{
						this.SpawnChargeParticle(particle);
					}
				}
			}
			this.m_toGenerate %= 1f;
			return this.Stopped && !anyActive;
		}

		// ------------------------------------------------------------------ palettes

		public Color MainColor
		{
			get
			{
				if (this.KnightType == SwordType.AxelGear) return new Color((byte)235, (byte)85, (byte)60);
				if (this.KnightType == SwordType.GoldSparkster) return new Color((byte)255, (byte)200, (byte)50);
				return new Color((byte)85, (byte)165, (byte)255);
			}
		}

		public Color HighlightColor
		{
			get
			{
				if (this.KnightType == SwordType.AxelGear) return new Color((byte)255, (byte)205, (byte)160);
				if (this.KnightType == SwordType.GoldSparkster) return new Color((byte)255, (byte)250, (byte)180);
				return new Color((byte)205, (byte)232, (byte)255);
			}
		}

		/// <summary>Colapso hacia un punto: se dispara en el ORIGEN antes de teletransportar.</summary>
		public static KnightSwordParticleSystem CreateTeleportIn(SwordType type, Vector3 center)
		{
			KnightSwordParticleSystem system = new KnightSwordParticleSystem();
			system.KnightType = type;
			system.Kind = EffectKind.TeleportIn;
			system.Position = center;
			system.BoundingBox = new BoundingBox(center - new Vector3(2.5f, 2.5f, 2.5f), center + new Vector3(2.5f, 2.5f, 2.5f));
			system.Stopped = true;
			system.SpawnTeleportIn();
			return system;
		}

		/// <summary>Estallido desde un punto: se dispara en el DESTINO al aparecer.</summary>
		public static KnightSwordParticleSystem CreateTeleportOut(SwordType type, Vector3 center)
		{
			KnightSwordParticleSystem system = new KnightSwordParticleSystem();
			system.KnightType = type;
			system.Kind = EffectKind.TeleportOut;
			system.Position = center;
			system.BoundingBox = new BoundingBox(center - new Vector3(2.5f, 2.5f, 2.5f), center + new Vector3(2.5f, 2.5f, 2.5f));
			system.Stopped = true;
			system.SpawnTeleportOut();
			return system;
		}

		/// <summary>Espiral de energia: el Burst Vortex de Sparkster.</summary>
		public static KnightSwordParticleSystem CreateVortex(SwordType type, Vector3 center)
		{
			KnightSwordParticleSystem system = new KnightSwordParticleSystem();
			system.KnightType = type;
			system.Kind = EffectKind.Vortex;
			system.Position = center;
			system.BoundingBox = new BoundingBox(center - new Vector3(3f, 1.5f, 3f), center + new Vector3(3f, 1.5f, 3f));
			system.Stopped = true;
			system.SpawnVortex();
			return system;
		}

		/// <summary>Perimetro electrico: la barrera de rayos de Axel.</summary>
		public static KnightSwordParticleSystem CreateBarrier(SwordType type, Vector3 center, float radius)
		{
			KnightSwordParticleSystem system = new KnightSwordParticleSystem();
			system.KnightType = type;
			system.Kind = EffectKind.Barrier;
			system.Position = center;
			float r = radius + 0.5f;
			system.BoundingBox = new BoundingBox(center - new Vector3(r, 2f, r), center + new Vector3(r, 2f, r));
			system.Stopped = true;
			system.SpawnBarrier(radius);
			return system;
		}

		/// <summary>Misil: nucleo brillante al frente + estela a lo largo de la trayectoria.</summary>
		public static KnightSwordParticleSystem CreateMissile(SwordType type, Vector3 start, Vector3 end)
		{
			KnightSwordParticleSystem system = new KnightSwordParticleSystem();
			system.KnightType = type;
			system.Kind = EffectKind.Missile;
			system.Position = start;
			Vector3 min = new Vector3(MathUtils.Min(start.X, end.X), MathUtils.Min(start.Y, end.Y), MathUtils.Min(start.Z, end.Z)) - new Vector3(0.5f);
			Vector3 max = new Vector3(MathUtils.Max(start.X, end.X), MathUtils.Max(start.Y, end.Y), MathUtils.Max(start.Z, end.Z)) + new Vector3(0.5f);
			system.BoundingBox = new BoundingBox(min, max);
			system.Stopped = true;
			system.SpawnMissile(start, end);
			return system;
		}

		private void SpawnTeleportIn()
		{
			// Particulas alrededor que convergen rapido al centro: el caballero "colapsa".
			for (int i = 0; i < 24; i++)
			{
				Particle particle = this.NextParticle();
				if (particle == null) return;
				Vector3 dir = new Vector3(this.m_random.Float(-1f, 1f), this.m_random.Float(-1f, 1f), this.m_random.Float(-1f, 1f));
				if (dir.LengthSquared() < 0.01f) dir = Vector3.UnitX;
				else dir = Vector3.Normalize(dir);
				float radius = this.m_random.Float(1.4f, 2.2f);
				particle.Position = this.Position + dir * radius;
				particle.Velocity = -dir * this.m_random.Float(7f, 10f);   // rapido hacia dentro
				particle.Color = ((i & 1) == 0) ? this.MainColor : this.HighlightColor;
				particle.BaseSize = new Vector2(this.m_random.Float(0.18f, 0.32f));
				particle.Size = particle.BaseSize;
				particle.Duration = this.m_random.Float(0.2f, 0.32f);
				particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
				particle.FlipX = this.m_random.Bool();
				particle.FlipY = this.m_random.Bool();
			}
		}

		private void SpawnTeleportOut()
		{
			// Estallido radial al aparecer.
			for (int i = 0; i < 28; i++)
			{
				Particle particle = this.NextParticle();
				if (particle == null) return;
				Vector3 dir = new Vector3(this.m_random.Float(-1f, 1f), this.m_random.Float(-1f, 1f), this.m_random.Float(-1f, 1f));
				if (dir.LengthSquared() < 0.01f) dir = Vector3.UnitX;
				else dir = Vector3.Normalize(dir);
				particle.Position = this.Position + dir * this.m_random.Float(0f, 0.3f);
				particle.Velocity = dir * this.m_random.Float(6f, 9f);     // rapido hacia fuera
				particle.Color = ((i & 1) == 0) ? this.HighlightColor : this.MainColor;
				particle.BaseSize = new Vector2(this.m_random.Float(0.22f, 0.4f));
				particle.Size = particle.BaseSize;
				particle.Duration = this.m_random.Float(0.25f, 0.4f);
				particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
				particle.FlipX = this.m_random.Bool();
				particle.FlipY = this.m_random.Bool();
			}
		}

		private void SpawnVortex()
		{
			// Espiral: velocidad tangencial + deriva radial leve.
			for (int i = 0; i < 36; i++)
			{
				Particle particle = this.NextParticle();
				if (particle == null) return;
				float angle = this.m_random.Float(0f, 6.2831853f);
				float radius = this.m_random.Float(0.4f, 2.4f);
				float height = this.m_random.Float(-0.2f, 1.0f);
				Vector3 outward = new Vector3((float)Math.Cos(angle), 0f, (float)Math.Sin(angle));
				Vector3 tangent = new Vector3(-outward.Z, 0f, outward.X);
				particle.Position = this.Position + outward * radius + Vector3.UnitY * height;
				particle.Velocity = tangent * this.m_random.Float(5f, 7f) + outward * this.m_random.Float(0.5f, 1.5f);
				particle.Color = ((i % 3) == 0) ? this.HighlightColor : this.MainColor;
				particle.BaseSize = new Vector2(this.m_random.Float(0.2f, 0.36f));
				particle.Size = particle.BaseSize;
				particle.Duration = this.m_random.Float(0.4f, 0.65f);
				particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
				particle.FlipX = this.m_random.Bool();
				particle.FlipY = this.m_random.Bool();
			}
		}

		private void SpawnBarrier(float radius)
		{
			// Chispas electricas a lo largo del perimetro, con jitter vertical.
			for (int i = 0; i < 48; i++)
			{
				Particle particle = this.NextParticle();
				if (particle == null) return;
				float angle = this.m_random.Float(0f, 6.2831853f);
				float height = this.m_random.Float(0f, 1.6f);
				Vector3 outward = new Vector3((float)Math.Cos(angle), 0f, (float)Math.Sin(angle));
				particle.Position = this.Position + outward * (radius + this.m_random.Float(-0.1f, 0.15f)) + Vector3.UnitY * height;
				particle.Velocity = new Vector3(this.m_random.Float(-1.5f, 1.5f), this.m_random.Float(0.5f, 2f), this.m_random.Float(-1.5f, 1.5f));
				particle.Color = ((i & 1) == 0) ? this.HighlightColor : this.MainColor;
				particle.BaseSize = new Vector2(this.m_random.Float(0.14f, 0.28f));
				particle.Size = particle.BaseSize;
				particle.Duration = this.m_random.Float(0.3f, 0.5f);
				particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
				particle.FlipX = this.m_random.Bool();
				particle.FlipY = this.m_random.Bool();
			}
		}

		private void SpawnMissile(Vector3 start, Vector3 end)
		{
			Vector3 delta = end - start;
			float length = delta.Length();
			if (length < 0.01f) return;
			Vector3 direction = delta * (1f / length);

			// Nucleo brillante en la punta.
			for (int i = 0; i < 4; i++)
			{
				Particle particle = this.NextParticle();
				if (particle == null) return;
				particle.Position = end - direction * (i * 0.35f)
					+ new Vector3(this.m_random.Float(-0.08f, 0.08f), this.m_random.Float(-0.08f, 0.08f), this.m_random.Float(-0.08f, 0.08f));
				particle.Velocity = direction * this.m_random.Float(10f, 14f);
				particle.Color = Color.White;
				particle.BaseSize = new Vector2(this.m_random.Float(0.4f, 0.55f));
				particle.Size = particle.BaseSize;
				particle.Duration = this.m_random.Float(0.12f, 0.22f);
				particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
				particle.FlipX = this.m_random.Bool();
				particle.FlipY = this.m_random.Bool();
			}

			// Estela a lo largo del recorrido.
			int trailCount = 12 + (int)MathUtils.Min(36f, length / 0.4f);
			for (int i = 0; i < trailCount; i++)
			{
				Particle particle = this.NextParticle();
				if (particle == null) return;
				float t = (float)i / (float)trailCount;
				particle.Position = Vector3.Lerp(start, end, t)
					+ new Vector3(this.m_random.Float(-0.12f, 0.12f), this.m_random.Float(-0.12f, 0.12f), this.m_random.Float(-0.12f, 0.12f));
				particle.Velocity = direction * this.m_random.Float(4f, 7f);
				particle.Color = ((i % 3) == 0) ? this.HighlightColor : this.MainColor;
				particle.BaseSize = new Vector2(this.m_random.Float(0.2f, 0.38f));
				particle.Size = particle.BaseSize;
				particle.Duration = this.m_random.Float(0.15f, 0.3f);
				particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
				particle.FlipX = this.m_random.Bool();
				particle.FlipY = this.m_random.Bool();
			}
		}

		// ------------------------------------------------------------------ spawning

		private Particle NextParticle()
		{
			for (int i = 0; i < base.Particles.Length; i++)
			{
				if (!base.Particles[i].IsActive)
				{
					Particle particle = base.Particles[i];
					particle.IsActive = true;
					particle.Time = 0f;
					return particle;
				}
			}
			return null;
		}

		private void SpawnArc(Vector3 forward)
		{
			Vector3 perpendicular = new Vector3(-forward.Z, 0f, forward.X);
			if (perpendicular.LengthSquared() < 0.01f)
			{
				perpendicular = Vector3.UnitX;
			}
			else
			{
				perpendicular = Vector3.Normalize(perpendicular);
			}
			for (int i = 0; i < 16; i++)
			{
				Particle particle = this.NextParticle();
				if (particle == null)
				{
					return;
				}
				float sweep = -0.75f + 1.5f * ((float)i / 15f);
				Vector3 direction = Vector3.Normalize(forward + perpendicular * (0.9f * (float)Math.Sin(sweep)));
				particle.Position = this.Position + direction * this.m_random.Float(0.4f, 0.85f) + Vector3.UnitY * this.m_random.Float(-0.05f, 0.2f);
				particle.Velocity = direction * this.m_random.Float(2.6f, 3.6f) + forward * 1.4f;
				particle.Color = ((i & 1) == 0) ? this.MainColor : this.HighlightColor;
				particle.BaseSize = new Vector2(this.m_random.Float(0.22f, 0.36f));
				particle.Size = particle.BaseSize;
				particle.Duration = this.m_random.Float(0.22f, 0.36f);
				particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
				particle.FlipX = this.m_random.Bool();
				particle.FlipY = this.m_random.Bool();
			}
		}

		private void SpawnRing()
		{
			for (int i = 0; i < 24; i++)
			{
				Particle particle = this.NextParticle();
				if (particle == null)
				{
					return;
				}
				float angle = 0.2617994f * i + this.m_random.Float(-0.08f, 0.08f);
				Vector3 outward = new Vector3((float)Math.Cos(angle), 0f, (float)Math.Sin(angle));
				particle.Position = this.Position + outward * this.m_random.Float(0.9f, 1.3f) + Vector3.UnitY * this.m_random.Float(-0.15f, 0.3f);
				particle.Velocity = outward * this.m_random.Float(3.4f, 4.4f) + new Vector3(-(float)Math.Sin(angle), 0f, (float)Math.Cos(angle)) * 1.6f;
				particle.Color = ((i % 3) == 0) ? this.HighlightColor : this.MainColor;
				particle.BaseSize = new Vector2(this.m_random.Float(0.24f, 0.4f));
				particle.Size = particle.BaseSize;
				particle.Duration = this.m_random.Float(0.3f, 0.5f);
				particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
				particle.FlipX = this.m_random.Bool();
				particle.FlipY = this.m_random.Bool();
			}
		}

		private void SpawnChargeParticle(Particle particle)
		{
			particle.IsActive = true;
			particle.Time = 0f;
			Vector3 offset = new Vector3(this.m_random.Float(-1f, 1f), this.m_random.Float(-1f, 1f), this.m_random.Float(-1f, 1f));
			if (offset.LengthSquared() < 0.01f)
			{
				offset = Vector3.UnitX;
			}
			else
			{
				offset = Vector3.Normalize(offset) * this.m_random.Float(0.35f, 0.75f);
			}
			particle.Position = this.Position + offset;
			particle.Velocity = -offset * this.m_random.Float(3.5f, 5.5f);
			particle.Color = this.m_random.Bool(0.65f) ? this.MainColor : this.HighlightColor;
			particle.BaseSize = new Vector2(this.m_random.Float(0.12f, 0.24f));
			particle.Size = particle.BaseSize;
			particle.Duration = this.m_random.Float(0.2f, 0.35f);
			particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
			particle.FlipX = this.m_random.Bool();
			particle.FlipY = this.m_random.Bool();
		}

		private void SpawnGoldAuraParticle(Particle particle)
		{
			particle.IsActive = true;
			particle.Time = 0f;
			// Nace pegada a la silueta, en cualquier altura del cuerpo, y sube
			// girando un poco alrededor. Las particulas ya emitidas quedan en el
			// mundo: en el dash eso se lee como estela dorada.
			float angle = this.m_random.Float(0f, 6.2831855f);
			Vector3 outward = new Vector3((float)Math.Cos(angle), 0f, (float)Math.Sin(angle));
			Vector3 tangent = new Vector3(-(float)Math.Sin(angle), 0f, (float)Math.Cos(angle));
			float radius = this.m_random.Float(0.34f, 0.52f);
			particle.Position = this.Position + outward * radius
				+ Vector3.UnitY * this.m_random.Float(-0.8f, 0.65f);
			particle.Velocity = outward * this.m_random.Float(0.2f, 0.55f)
				+ tangent * this.m_random.Float(0.35f, 0.75f)
				+ Vector3.UnitY * this.m_random.Float(1.2f, 2f);
			particle.Color = this.m_random.Bool(0.55f) ? this.MainColor
				: (this.m_random.Bool(0.75f) ? this.HighlightColor : Color.White);
			// Llama alargada vertical, no bolita.
			particle.BaseSize = new Vector2(this.m_random.Float(0.28f, 0.44f), this.m_random.Float(0.4f, 0.62f));
			particle.Size = particle.BaseSize;
			particle.Duration = this.m_random.Float(0.45f, 0.8f);
			particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
			particle.FlipX = this.m_random.Bool();
			particle.FlipY = this.m_random.Bool();
		}

		private void SpawnBeam(Vector3 start, Vector3 end)
		{
			Vector3 delta = end - start;
			float length = delta.Length();
			if (length < 0.01f)
			{
				return;
			}
			Vector3 direction = delta * (1f / length);
			int count = 6 + (int)MathUtils.Min(64f, length / 0.45f);
			for (int i = 0; i < count; i++)
			{
				Particle particle = this.NextParticle();
				if (particle == null)
				{
					return;
				}
				float distanceAlong = length * ((float)i / (float)(count - 1));
				particle.Position = start + direction * distanceAlong + new Vector3(this.m_random.Float(-0.07f, 0.07f), this.m_random.Float(-0.07f, 0.07f), this.m_random.Float(-0.07f, 0.07f));
				particle.Velocity = direction * this.m_random.Float(6.5f, 9f);
				particle.Color = ((i % 3) == 0) ? this.HighlightColor : this.MainColor;
				particle.BaseSize = new Vector2(this.m_random.Float(0.3f, 0.46f));
				particle.Size = particle.BaseSize;
				particle.Duration = this.m_random.Float(0.15f, 0.3f);
				particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
				particle.FlipX = this.m_random.Bool();
				particle.FlipY = this.m_random.Bool();
			}
		}

		private void SpawnSparks()
		{
			for (int i = 0; i < 10; i++)
			{
				Particle particle = this.NextParticle();
				if (particle == null)
				{
					return;
				}
				Vector3 direction = new Vector3(this.m_random.Float(-1f, 1f), this.m_random.Float(-1f, 1f), this.m_random.Float(-1f, 1f));
				if (direction.LengthSquared() < 0.01f)
				{
					direction = Vector3.UnitX;
				}
				else
				{
					direction = Vector3.Normalize(direction);
				}
				particle.Position = this.Position;
				particle.Velocity = direction * this.m_random.Float(2.2f, 3.6f);
				particle.Color = ((i & 1) == 0) ? Color.White : this.HighlightColor;
				particle.BaseSize = new Vector2(this.m_random.Float(0.1f, 0.2f));
				particle.Size = particle.BaseSize;
				particle.Duration = this.m_random.Float(0.12f, 0.25f);
				particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
				particle.FlipX = this.m_random.Bool();
				particle.FlipY = this.m_random.Bool();
			}
		}

		public Random m_random = new Random();

		public float m_generationSpeed;

		public float m_toGenerate;

		public class Particle : Game.Particle
		{
			public float Time;

			public float Duration;

			public Vector3 Velocity;

			public Vector2 BaseSize;
		}
	}
}
