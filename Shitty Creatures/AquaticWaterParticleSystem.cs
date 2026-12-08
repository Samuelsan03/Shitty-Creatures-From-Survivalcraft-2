using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class AquaticWaterParticleSystem : WaterSplashParticleSystem
	{
		public enum AquaticAbilityEffectType
		{
			Spit,       // Chorro / escupitajo: cian brillante / agua espumosa
			Torpedo,    // Embestida: azul marino intenso
			Whirlpool   // Remolino: turquesa profundo / aguamarina eléctrico
		}

		public AquaticAbilityEffectType AbilityEffect { get; }

		public AquaticWaterParticleSystem(
			SubsystemTerrain terrain,
			Vector3 position,
			bool large,
			AquaticAbilityEffectType abilityEffect = AquaticAbilityEffectType.Spit)
			: base(terrain, position, large)
		{
			AbilityEffect = abilityEffect;

			Color tintColor = GetAbilityTintColor(abilityEffect);
			float sizeMultiplier = GetAbilitySizeMultiplier(abilityEffect);

			for (int i = 0; i < Particles.Length; i++)
			{
				Particle particle = Particles[i];
				if (!particle.IsActive) continue;

				// Conserva la iluminación ambiental calculada en WaterSplashParticleSystem
				// y la tiñe con el color correspondiente a la habilidad.
				Color baseLitColor = particle.Color;
				byte r = (byte)((baseLitColor.R * tintColor.R) / 255);
				byte g = (byte)((baseLitColor.G * tintColor.G) / 255);
				byte b = (byte)((baseLitColor.B * tintColor.B) / 255);
				particle.Color = new Color(r, g, b, byte.MaxValue);

				particle.Size *= sizeMultiplier;

				if (abilityEffect == AquaticAbilityEffectType.Whirlpool)
				{
					// Ligero remolino tangencial en el plano XZ para reforzar el efecto de remolino
					Vector2 radial = new Vector2(particle.Position.X - position.X, particle.Position.Z - position.Z);
					if (radial.LengthSquared() > 0.0001f)
					{
						Vector2 tangent = Vector2.Normalize(new Vector2(-radial.Y, radial.X));
						particle.Velocity.X += tangent.X * 1.4f;
						particle.Velocity.Z += tangent.Y * 1.4f;
					}
				}
			}
		}

		public static Color GetAbilityTintColor(AquaticAbilityEffectType effectType)
		{
			switch (effectType)
			{
				case AquaticAbilityEffectType.Torpedo:
					return new Color(45, 130, 255, 255);   // Azul intenso de embestida
				case AquaticAbilityEffectType.Whirlpool:
					return new Color(25, 215, 210, 255);  // Turquesa / aguamarina de remolino
				case AquaticAbilityEffectType.Spit:
				default:
					return new Color(110, 235, 255, 255); // Cian claro / agua a presión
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
	}
}
