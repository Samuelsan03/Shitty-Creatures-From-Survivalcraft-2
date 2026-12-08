using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class ChameleonTongueParticleSystem : ParticleSystem<ChameleonTongueParticleSystem.Particle>
	{
		public Vector3 StartPosition { get; set; }
		public Vector3 TipPosition { get; set; }
		public Color TongueColor { get; set; } = new Color(215, 75, 110);
		public bool IsActiveBeam { get; set; }
		public bool Stopped { get; set; }

		public ChameleonTongueParticleSystem() : base(48)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/Gui/chameleon tongue particles");
			base.TextureSlotsCount = 3;
		}

		public void SetTongueSpan(Vector3 start, Vector3 tip, bool active, Color? color = null)
		{
			StartPosition = start;
			TipPosition = tip;
			IsActiveBeam = active;
			if (color.HasValue)
				TongueColor = color.Value;
		}

		public override bool Simulate(float dt)
		{
			dt = Math.Clamp(dt, 0f, 0.1f);
			bool anyActive = false;

			if (!Stopped && IsActiveBeam)
			{
				Vector3 span = TipPosition - StartPosition;
				float length = span.Length();
				int desiredSegments = MathUtils.Clamp((int)(length * 8f) + 2, 2, base.Particles.Length);

				for (int i = 0; i < desiredSegments; i++)
				{
					float t = (desiredSegments > 1) ? ((float)i / (desiredSegments - 1)) : 0f;
					Particle p = base.Particles[i];
					p.IsActive = true;
					p.Position = Vector3.Lerp(StartPosition, TipPosition, t);
					p.Color = TongueColor;
					// Punta ligeramente más gruesa y carnosa; base más fina
					float size = MathUtils.Lerp(0.11f, 0.18f, t);
					p.Size = new Vector2(size);
					p.TextureSlot = (i == desiredSegments - 1) ? 2 : (i % 3); // CORREGIDO: antes 4, fuera de rango con TextureSlotsCount = 3
					p.FlipX = false;
					p.FlipY = false;
					anyActive = true;
				}

				for (int i = desiredSegments; i < base.Particles.Length; i++)
				{
					base.Particles[i].IsActive = false;
				}

				return false;
			}

			// Al retraer o detener: apaga las partículas restantes limpiamente
			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle p = base.Particles[i];
				if (p.IsActive)
				{
					p.Size *= MathF.Pow(0.05f, dt);
					if (p.Size.X < 0.015f)
						p.IsActive = false;
					else
						anyActive = true;
				}
			}

			return (Stopped || !IsActiveBeam) && !anyActive;
		}

		public class Particle : Game.Particle
		{
		}
	}
}
