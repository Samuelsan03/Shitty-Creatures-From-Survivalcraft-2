using System;
using Engine;
using Engine.Graphics;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentMinecraftHumanModel : ComponentHumanModel, IUpdateable
	{
		// Rocket Knight: el behavior dice el estado, aca se convierte en pose.
		// Pitch del cuerpo NEGATIVO = inclinarse ADELANTE (la mano con X positivo
		// va adelante y el modelo mira hacia -Z; la muerte usa +1.57 y cae atras).
		private ComponentRocketKnightBehavior m_rocketKnightBehavior;
		private float m_rkBodyPitch;
		private float m_rkBodyPitchTarget;
		private float m_rkBodyRoll;
		private float m_rkBodyYawOffset;
		private float m_rkBodyYOffset;
		private float m_rkBodyYOffsetTarget;
		private bool m_rkWasPosing;
		private ComponentDigimonBehavior m_digimonBehavior;

		// Factores de suavizado - valores ajustados para más fluidez
		private float m_smoothFactor = 0.2f; // Aumentado para más suavidad
		private float m_animationResponsiveness = 6f; // Reducido para transiciones más graduales

		// Factores específicos para apuntar
		private float m_aimSmoothFactor = 0.3f; // Aumentado para transiciones más suaves
		private float m_aimTransitionSpeed = 5f; // Reducido para cambios más graduales

		// Variables para tracking del estado anterior para interpolación
		private Vector2 m_targetHeadAngles;
		private Vector2 m_targetHandAngles1;
		private Vector2 m_targetHandAngles2;
		private Vector2 m_targetLegAngles1;
		private Vector2 m_targetLegAngles2;

		// Variables para suavizado de movimiento
		private float m_smoothedMovementPhase;
		private float m_smoothedBob;

		// Variables para suavizado de apuntar
		private float m_smoothedAimHandAngle;
		private float m_aimIntensity;
		private bool m_wasAiming;

		// Tiempo para animaciones independientes
		private float m_animationTime;

		// Infinite: si esta entidad es Infinite y esta en duelo, el BossCombat dice la pose.
		private ComponentInfiniteBossCombat m_infiniteCombat;

		public override void Update(float dt)
		{
			// Primero, actualizar el tiempo de animación
			m_animationTime += dt;

			// Llamar al Update base con dt normal (no modificado)
			base.Update(dt);

			// Después de que base.Update haya calculado todo, aplicar suavizado
			float smoothSpeed = MathUtils.Min(m_animationResponsiveness * dt, 0.85f); // Reducido de 0.9 a 0.85
			float aimSmoothSpeed = MathUtils.Min(m_aimTransitionSpeed * dt, 0.9f); // Reducido de 0.95 a 0.9

			// Suavizar la fase de movimiento con más interpolación
			m_smoothedMovementPhase = MathUtils.Lerp(m_smoothedMovementPhase, base.MovementAnimationPhase, smoothSpeed * 1.8f);

			// Suavizar el bob - con menos fuerza
			m_smoothedBob = MathUtils.Lerp(m_smoothedBob, base.Bob, smoothSpeed * 1.5f);

			// Suavizar el ángulo de apuntar con una curva más gradual
			float targetAimAngle = base.m_aimHandAngle;
			m_smoothedAimHandAngle = MathUtils.Lerp(m_smoothedAimHandAngle, targetAimAngle, aimSmoothSpeed * 0.9f);

			// Calcular intensidad de apuntar con transición más suave
			bool isAiming = Math.Abs(targetAimAngle) > 0.001f;
			float targetAimIntensity = isAiming ? 1f : 0f;
			m_aimIntensity = MathUtils.Lerp(m_aimIntensity, targetAimIntensity, aimSmoothSpeed * 0.7f);

			m_wasAiming = isAiming;

			// Actualizar los ángulos base con suavizado más fuerte
			float limbSmoothSpeed = smoothSpeed * 1.3f; // Factor adicional para extremidades
			this.m_headAngles = Vector2.Lerp(this.m_headAngles, m_targetHeadAngles, limbSmoothSpeed);
			this.m_handAngles1 = Vector2.Lerp(this.m_handAngles1, m_targetHandAngles1, limbSmoothSpeed);
			this.m_handAngles2 = Vector2.Lerp(this.m_handAngles2, m_targetHandAngles2, limbSmoothSpeed);
			this.m_legAngles1 = Vector2.Lerp(this.m_legAngles1, m_targetLegAngles1, limbSmoothSpeed);
			this.m_legAngles2 = Vector2.Lerp(this.m_legAngles2, m_targetLegAngles2, limbSmoothSpeed);
		}

		public override void Animate()
		{
			// Usar el hook de mods
			bool flag = false;
			bool skip = false;
			ModsManager.HookAction("OnModelAnimate", delegate (ModLoader loader)
			{
				loader.OnModelAnimate(this, out skip);
				flag |= skip;
				return false;
			});

			if (flag)
			{
				base.Animate();
				return;
			}

			// Llamar al Animate base primero
			base.Animate();

			// Verificar que tenemos huesos
			if (this.m_bodyBone == null || this.m_headBone == null ||
				this.m_hand1Bone == null || this.m_hand2Bone == null ||
				this.m_leg1Bone == null || this.m_leg2Bone == null)
			{
				return;
			}

			Vector3 position = this.m_componentCreature.ComponentBody.Position;
			Vector3 vector = this.m_componentCreature.ComponentBody.Rotation.ToYawPitchRoll();

			if (this.OnAnimate != null && this.OnAnimate())
			{
				return;
			}

			if (this.m_lieDownFactorModel == 0f)
			{
				ComponentMount componentMount = (this.m_componentRider != null) ? this.m_componentRider.Mount : null;

				// Usar fase de movimiento suavizada con función más suave
				float num = MathF.Sin(6.2831855f * m_smoothedMovementPhase) * 0.8f +
						   MathF.Sin(12.566371f * m_smoothedMovementPhase) * 0.2f; // Ondas adicionales para fluidez

				// Usar bob suavizado - VALORES REDUCIDOS
				position.Y += m_smoothedBob * 0.9f; // Reducido un 10%
				vector.X += this.m_headingOffset;

				float num2 = (float)MathUtils.Remainder(0.75 * this.m_subsystemGameInfo.TotalElapsedGameTime + (double)(this.GetHashCode() & 65535), 10000.0);

				// Calcular ángulos objetivo con menos ruido
				float noiseScale = 0.12f; // Reducido de 0.15

				float targetHeadX = MathUtils.Clamp(
					MathUtils.Lerp(-noiseScale, noiseScale, SimplexNoise.Noise(1.02f * num2 - 100f)) +
					this.m_componentCreature.ComponentLocomotion.LookAngles.X +
					0.7f * this.m_componentCreature.ComponentLocomotion.LastTurnOrder.X + // Reducido de 0.8
					this.m_headingOffset,
					-MathUtils.DegToRad(75f), MathUtils.DegToRad(75f)); // Límites reducidos

				float targetHeadY = MathUtils.Clamp(
					MathUtils.Lerp(-noiseScale, noiseScale, SimplexNoise.Noise(0.96f * num2 - 200f)) +
					this.m_componentCreature.ComponentLocomotion.LookAngles.Y,
					-MathUtils.DegToRad(40f), MathUtils.DegToRad(40f)); // Límites reducidos

				m_targetHeadAngles = new Vector2(targetHeadX, targetHeadY);

				// Calcular ángulos de extremidades - VALORES AJUSTADOS
				float num3 = 0f;
				float y2 = 0f;
				float x2 = 0f;
				float y3 = 0f;
				float num4 = 0f;
				float num5 = 0f;
				float num6 = 0f;
				float num7 = 0f;

				if (componentMount != null)
				{
					if (componentMount.Entity.ValuesDictionary.DatabaseObject.Name == "Boat")
					{
						position.Y -= 0.18f; // Reducido
						vector.X += 3.1415927f;
						num4 = 0.35f; // Reducido
						num6 = 0.35f; // Reducido
						num5 = 0.18f; // Reducido
						num7 = -0.18f; // Reducido
						num3 = 1.0f; // Reducido
						x2 = 1.0f; // Reducido
						y2 = 0.18f; // Reducido
						y3 = -0.18f; // Reducido
					}
					else
					{
						num4 = 0.45f; // Reducido
						num6 = 0.45f; // Reducido
						num5 = 0.12f; // Reducido
						num7 = -0.12f; // Reducido
						y2 = 0.5f; // Reducido
						y3 = -0.5f; // Reducido
					}
				}
				else if (this.m_componentCreature.ComponentLocomotion.IsCreativeFlyEnabled)
				{
					float num8 = (this.m_componentCreature.ComponentLocomotion.LastWalkOrder != null) ?
						MathUtils.Min(0.025f * this.m_componentCreature.ComponentBody.Velocity.XZ.LengthSquared(), 0.4f) : 0f; // Reducido
					num3 = -0.08f - num8; // Reducido
					x2 = num3;
					y2 = MathUtils.Lerp(0f, 0.2f, SimplexNoise.Noise(1.07f * num2 + 400f)); // Reducido
					y3 = 0f - MathUtils.Lerp(0f, 0.2f, SimplexNoise.Noise(0.93f * num2 + 500f)); // Reducido
				}
				else if (m_smoothedMovementPhase != 0f)
				{
					// Animación de caminar suavizada con amplitud REDUCIDA
					num4 = -0.35f * num; // Reducido de 0.45
					num6 = 0.35f * num;  // Reducido de 0.45
					num3 = this.m_walkLegsAngle * num * 0.6f; // Reducido de 0.8
					x2 = 0f - num3;
				}

				// Efecto de minería
				float num9 = 0f;
				if (this.m_componentMiner != null)
				{
					float num10 = MathF.Sin(MathF.Sqrt(this.m_componentMiner.PokingPhase) * 3.1415927f);
					num9 = ((this.m_componentMiner.ActiveBlockValue == 0) ? (0.9f * num10) : (0.25f + 0.9f * num10)); // Reducido
				}

				// Efecto de puñetazo - REDUCIDO
				float num11 = (this.m_punchPhase != 0f) ?
					((0f - MathUtils.DegToRad(75f)) * MathF.Sin(6.2831855f * MathUtils.Sigmoid(this.m_punchPhase, 3f))) : 0f; // Reducido
				float num12 = ((this.m_punchCounter & 1) == 0) ? num11 : 0f;
				float num13 = ((this.m_punchCounter & 1) != 0) ? num11 : 0f;

				// Efecto de remar
				float num14 = 0f;
				float num15 = 0f;
				float num16 = 0f;
				float num17 = 0f;
				if (this.m_rowLeft || this.m_rowRight)
				{
					float num18 = 0.5f * (float)Math.Sin(6.91150426864624 * this.m_subsystemTime.GameTime); // Reducido
					float num19 = 0.18f + 0.18f * (float)Math.Cos(6.91150426864624 * (this.m_subsystemTime.GameTime + 0.5)); // Reducido
					if (this.m_rowLeft)
					{
						num14 = num18;
						num15 = num19;
					}
					if (this.m_rowRight)
					{
						num16 = num18;
						num17 = 0f - num19;
					}
				}

				// Efecto de apuntar - REDUCIDO
				float num20 = 0f;
				float num21 = 0f;
				float num22 = 0f;
				float num23 = 0f;

				// Usar intensidad suavizada para transiciones graduales
				if (m_aimIntensity > 0.001f)
				{
					// Aplicar curva de entrada/salida más suave
					float easeInOut = m_aimIntensity * m_aimIntensity * (3f - 2f * m_aimIntensity);

					num20 = 1.3f * easeInOut; // Reducido
					num21 = -0.6f * easeInOut; // Reducido

					// Suavizar también el ángulo de apuntar
					num22 = m_smoothedAimHandAngle * easeInOut;
					num23 = 0f;
				}

				float num24 = (float)((!this.m_componentCreature.ComponentLocomotion.IsCreativeFlyEnabled) ? 1 : 3); // Reducido

				// Calcular ángulos finales con ruido reducido
				float handNoiseScale = 0.06f; // Reducido
				num4 += MathUtils.Lerp(-handNoiseScale, handNoiseScale, SimplexNoise.Noise(num2)) + num12 + num14 + num20;
				num5 += MathUtils.Lerp(0f, num24 * 0.1f, SimplexNoise.Noise(1.1f * num2 + 100f)) + num15 + num21; // Reducido
				num6 += num9 + MathUtils.Lerp(-handNoiseScale, handNoiseScale, SimplexNoise.Noise(0.9f * num2 + 200f)) + num13 + num16 + num22;
				num7 += 0f - MathUtils.Lerp(0f, num24 * 0.1f, SimplexNoise.Noise(1.05f * num2 + 300f)) + num17 + num23; // Reducido

				// Establecer ángulos objetivo para interpolación
				m_targetHandAngles1 = new Vector2(num4, num5);
				m_targetHandAngles2 = new Vector2(num6, num7);
				m_targetLegAngles1 = new Vector2(num3, y2);
				m_targetLegAngles2 = new Vector2(x2, y3);

				// INFINITE: si hay pose activa, reemplaza manos/piernas/cabeza por la pose de la habilidad.
				// Rocket Knight: reset cada frame. Si no hay tecnica, el cuerpo queda
				// normal y la caminata no hereda pitch/yaw/roll de la tecnica anterior.
				m_rkBodyPitchTarget = 0f;
				m_rkBodyRoll = 0f;
				m_rkBodyYawOffset = 0f;
				m_rkBodyYOffsetTarget = 0f;
				ApplyInfinitePose();
				ApplyVeemonPose();
				ApplyAgumonPose();
				ApplyShoutmonPose();
				ApplyGuilmonPose();
				ApplyGumdramonPose();
				ApplyBetelGammamonPose();
				ApplyGaomonPose();
				ApplyImpmonPose();
				ApplyHawkmonPose();
				ApplyGabumonPose();
				ApplyRocketKnightPose();

				float rkBodySmooth = MathUtils.Min(18f * this.m_subsystemTime.GameTimeDelta, 1f);
				m_rkBodyPitch = MathUtils.Lerp(m_rkBodyPitch, m_rkBodyPitchTarget, rkBodySmooth);
				m_rkBodyYOffset = MathUtils.Lerp(m_rkBodyYOffset, m_rkBodyYOffsetTarget, rkBodySmooth);

				// Aplicar factor de agacharse de forma más gradual
				float crouchFactor = this.m_componentCreature.ComponentBody.CrouchFactor;
				if (crouchFactor > 0.95f)
				{
					m_targetLegAngles1 *= 0.45f; // Reducido
					m_targetLegAngles2 *= 0.45f; // Reducido
				}
				else if (crouchFactor > 0.5f)
				{
					float crouchScale = MathUtils.Lerp(1f, 0.45f, (crouchFactor - 0.5f) / 0.45f); // Reducido
					m_targetLegAngles1 *= crouchScale;
					m_targetLegAngles2 *= crouchScale;
				}

				float f = MathUtils.Sigmoid(this.m_componentCreature.ComponentBody.CrouchFactor, 3f);
				Vector3 position2 = new Vector3(position.X, position.Y - MathUtils.Lerp(0f, 0.6f, f) + m_rkBodyYOffset, position.Z);
				Vector3 position3 = new Vector3(0f, MathUtils.Lerp(0f, 6f, f), MathUtils.Lerp(0f, 25f, f)); // Reducido
				Vector3 scale = new Vector3(1f, 1f, MathUtils.Lerp(1f, 0.55f, f)); // Reducido

				// Aplicar transformaciones usando los ángulos actuales (ya interpolados en Update)
				this.SetBoneTransform(this.m_bodyBone.Index,
					new Matrix?(Matrix.CreateFromYawPitchRoll(vector.X + m_rkBodyYawOffset, m_rkBodyPitch, m_rkBodyRoll) * Matrix.CreateTranslation(position2)));

				this.SetBoneTransform(this.m_headBone.Index,
					new Matrix?(Matrix.CreateRotationX(this.m_headAngles.Y) *
					Matrix.CreateRotationZ(0f - this.m_headAngles.X)));

				this.SetBoneTransform(this.m_hand1Bone.Index,
					new Matrix?(Matrix.CreateRotationY(this.m_handAngles1.Y) *
					Matrix.CreateRotationX(this.m_handAngles1.X)));

				this.SetBoneTransform(this.m_hand2Bone.Index,
					new Matrix?(Matrix.CreateRotationY(this.m_handAngles2.Y) *
					Matrix.CreateRotationX(this.m_handAngles2.X)));

				this.SetBoneTransform(this.m_leg1Bone.Index,
					new Matrix?(Matrix.CreateRotationY(this.m_legAngles1.Y) *
					Matrix.CreateRotationX(this.m_legAngles1.X) *
					Matrix.CreateTranslation(position3) *
					Matrix.CreateScale(scale)));

				this.SetBoneTransform(this.m_leg2Bone.Index,
					new Matrix?(Matrix.CreateRotationY(this.m_legAngles2.Y) *
					Matrix.CreateRotationX(this.m_legAngles2.X) *
					Matrix.CreateTranslation(position3) *
					Matrix.CreateScale(scale)));

				return;
			}

			// Mantener código original para estado acostado
			float num25 = MathUtils.Max(base.DeathPhase, this.m_lieDownFactorModel);
			float num26 = 1f - num25;
			Vector3 position4 = position + num25 * 0.5f * this.m_componentCreature.ComponentBody.BoxSize.Y *
				Vector3.Normalize(this.m_componentCreature.ComponentBody.Matrix.Forward * new Vector3(1f, 0f, 1f)) +
				num25 * Vector3.UnitY * this.m_componentCreature.ComponentBody.BoxSize.Z * 0.1f;

			this.SetBoneTransform(this.m_bodyBone.Index,
				new Matrix?(Matrix.CreateFromYawPitchRoll(vector.X, 1.5707964f * num25, 0f) *
				Matrix.CreateTranslation(position4)));

			this.SetBoneTransform(this.m_headBone.Index, new Matrix?(Matrix.Identity));
			this.SetBoneTransform(this.m_hand1Bone.Index,
				new Matrix?(Matrix.CreateRotationY(this.m_handAngles1.Y * num26) *
				Matrix.CreateRotationX(this.m_handAngles1.X * num26)));

			this.SetBoneTransform(this.m_hand2Bone.Index,
				new Matrix?(Matrix.CreateRotationY(this.m_handAngles2.Y * num26) *
				Matrix.CreateRotationX(this.m_handAngles2.X * num26)));

			this.SetBoneTransform(this.m_leg1Bone.Index,
				new Matrix?(Matrix.CreateRotationY(this.m_legAngles1.Y * num26) *
				Matrix.CreateRotationX(this.m_legAngles1.X * num26)));

			this.SetBoneTransform(this.m_leg2Bone.Index,
				new Matrix?(Matrix.CreateRotationY(this.m_legAngles2.Y * num26) *
				Matrix.CreateRotationX(this.m_legAngles2.X * num26)));
		}

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			// Primero cargar la configuración base
			base.Load(valuesDictionary, idToEntityMap);
			try { m_infiniteCombat = Entity.FindComponent<ComponentInfiniteBossCombat>(); } catch { m_infiniteCombat = null; }
			try { m_digimonBehavior = Entity.FindComponent<ComponentDigimonBehavior>(); } catch { m_digimonBehavior = null; }
			try { m_rocketKnightBehavior = Entity.FindComponent<ComponentRocketKnightBehavior>(); } catch { m_rocketKnightBehavior = null; }

			// Cargar parámetros de suavizado desde XML
			if (valuesDictionary.ContainsKey("SmoothFactor"))
				m_smoothFactor = valuesDictionary.GetValue<float>("SmoothFactor");

			if (valuesDictionary.ContainsKey("AnimationResponsiveness"))
				m_animationResponsiveness = valuesDictionary.GetValue<float>("AnimationResponsiveness");

			if (valuesDictionary.ContainsKey("AimSmoothFactor"))
				m_aimSmoothFactor = valuesDictionary.GetValue<float>("AimSmoothFactor");

			if (valuesDictionary.ContainsKey("AimTransitionSpeed"))
				m_aimTransitionSpeed = valuesDictionary.GetValue<float>("AimTransitionSpeed");

			if (valuesDictionary.ContainsKey("WalkBobHeight"))
				this.m_walkBobHeight = valuesDictionary.GetValue<float>("WalkBobHeight");

			// Inicializar variables de suavizado
			m_targetHeadAngles = Vector2.Zero;
			m_targetHandAngles1 = Vector2.Zero;
			m_targetHandAngles2 = Vector2.Zero;
			m_targetLegAngles1 = Vector2.Zero;
			m_targetLegAngles2 = Vector2.Zero;
			m_smoothedAimHandAngle = 0f;
			m_aimIntensity = 0f;
			m_wasAiming = false;

			m_smoothedMovementPhase = 0f;
			m_smoothedBob = 0f;
			m_animationTime = 0f;
		}

		// ===== INFINITE: poses por habilidad (Sonic Forces) =====
		// Angulos en radianes, mismo sistema que el resto del modelo:
		// Hand X = adelante/atras, Hand Y = a los lados. POSITIVO en X = mano hacia ADELANTE.
		// PRUEBA (no es opinion): en este mismo archivo el poke del miner hace
		//   num6 (mano 2, X) += num9, con num9 de +0.25 a +1.15, y el poke va ADELANTE.
		// Y el apuntar hace num4 (mano 1, X) += +1.3 y tambien va ADELANTE.
		// El punch hace -75deg (atras, windup) y luego +90deg (adelante, golpe).
		// El comentario viejo que decia "negativo = adelante" estaba al reves, y por eso
		// TODAS las poses de Infinite salian con las manos atras en vez de adelante.
		// REGLA: en el momento que pega, la mano tiene que estar ADELANTE (positivo).
		// La carga / windup es lo unico que va ATRAS (negativo), y siempre ANTES del golpe, nunca EN el golpe.
		// Solo se invierte la X de las MANOS. La Y (a los lados), las piernas y la cabeza se dejan como estaban.
		private void ApplyInfinitePose()
		{
			if (m_infiniteCombat == null || !m_infiniteCombat.IsPosing) return;
			// MODO ALIADO: LevitateIdle NO pisa al vanilla.
			// Idle = parado normal, persiguiendo = caminar + punch del Chase (piernas y manos del vanilla).
			// Solo las poses de casteo (Cubos/Lanza/Muro/Fantasmas/Tajo/Rift/Overdrive) pisan.
			// Sin este guard, si la pose quedaba en LevitateIdle, las piernas se quedaban en (0,0) y nunca se veia caminar.
			if (m_infiniteCombat.IsAllyMode && m_infiniteCombat.CurrentPose == ComponentInfiniteBossCombat.InfinitePose.LevitateIdle) return;
			ComponentInfiniteBossCombat.InfinitePose pose = m_infiniteCombat.CurrentPose;
			if (pose == ComponentInfiniteBossCombat.InfinitePose.None) return;
			float p = m_infiniteCombat.PoseProgress;
			float shake = MathF.Sin(m_animationTime * 42f) * 0.08f;
			switch (pose)
			{
				case ComponentInfiniteBossCombat.InfinitePose.LevitateIdle:
					m_targetHandAngles1 = new Vector2(0.3f, 0.4f);
					m_targetHandAngles2 = new Vector2(0.3f, -0.4f);
					m_targetLegAngles1 = new Vector2(0f, 0.1f);
					m_targetLegAngles2 = new Vector2(0f, -0.1f);
					m_targetHeadAngles = new Vector2(0f, 0f);
					break;
				case ComponentInfiniteBossCombat.InfinitePose.CastCubes:
					// Mano 2 = la que dispara: adelante (+1.25), como el poke del miner (+1.15 max).
					// Mano 1 = la que no dispara: en reposo apenas adelante (+0.1).
					m_targetHandAngles1 = new Vector2(0.1f, 0.2f);
					m_targetHandAngles2 = new Vector2(1.25f, -0.15f);
					m_targetLegAngles1 = new Vector2(0f, 0.1f);
					m_targetLegAngles2 = new Vector2(0f, -0.1f);
					m_targetHeadAngles = new Vector2(-0.1f, 0f);
					break;
				case ComponentInfiniteBossCombat.InfinitePose.CastSpear:
					// Windup atras (-0.6) -> empuje adelante (+1.55). La lanza sale a los 0.6s de la pose
					// de 0.8s (p=0.75), cuando la mano ya esta en +1.55 ADELANTE. Como el poke, pero con las 2 manos.
					float spear = p < 0.4f ? MathUtils.Lerp(-0.6f, 1.55f, p / 0.4f) : 1.55f;
					m_targetHandAngles1 = new Vector2(spear, 0.15f);
					m_targetHandAngles2 = new Vector2(spear, -0.15f);
					m_targetLegAngles1 = new Vector2(0f, 0.1f);
					m_targetLegAngles2 = new Vector2(-0.2f, -0.1f);
					m_targetHeadAngles = new Vector2(-0.15f, 0f);
					break;
				case ComponentInfiniteBossCombat.InfinitePose.CastWall:
					// Sube ADELANTE mientras se carga (+0.4 -> +2.4). El pico (+2.4) es justo cuando el muro sale.
					// Antes era al reves (negativo = atras) y el muro salia con las manos atras / abajo.
					float wall = MathUtils.Lerp(0.4f, 2.4f, p);
					m_targetHandAngles1 = new Vector2(wall, 0.3f);
					m_targetHandAngles2 = new Vector2(wall, -0.3f);
					m_targetLegAngles1 = new Vector2(0f, 0.1f);
					m_targetLegAngles2 = new Vector2(0f, -0.1f);
					m_targetHeadAngles = new Vector2(-0.3f, 0f);
					break;
				case ComponentInfiniteBossCombat.InfinitePose.PhantomSplit:
					m_targetHandAngles1 = new Vector2(0.2f, 1.1f);
					m_targetHandAngles2 = new Vector2(0.2f, -1.1f);
					m_targetLegAngles1 = new Vector2(0f, 0.1f);
					m_targetLegAngles2 = new Vector2(0f, -0.1f);
					m_targetHeadAngles = new Vector2(0f, 0f);
					break;
				case ComponentInfiniteBossCombat.InfinitePose.TeleportAim:
					m_targetHandAngles1 = new Vector2(0.8f, 0.4f);
					m_targetHandAngles2 = new Vector2(0.8f, -0.4f);
					m_targetLegAngles1 = new Vector2(0.6f, 0.1f);
					m_targetLegAngles2 = new Vector2(0.6f, -0.1f);
					m_targetHeadAngles = new Vector2(0.3f, 0f);
					break;
				case ComponentInfiniteBossCombat.InfinitePose.Slash:
					// El dano pega en p=0 (UpdatePendingSlash). Ahi la mano 2 tiene que estar ADELANTE (+1.4, el corte)
					// y despues se recoge apenas atras (-0.2). El windup del tajo NO es esta pose:
					// es el TeleportAim de 1.0s que va antes. Antes esta pose empezaba atras y pegaba al aire.
					float slash = MathUtils.Lerp(1.4f, -0.2f, p);
					m_targetHandAngles1 = new Vector2(0.2f, 0.2f);
					m_targetHandAngles2 = new Vector2(slash, 0.5f);
					m_targetLegAngles1 = new Vector2(0.3f, 0.1f);
					m_targetLegAngles2 = new Vector2(-0.2f, -0.1f);
					m_targetHeadAngles = new Vector2(-0.1f, 0.2f);
					break;
				case ComponentInfiniteBossCombat.InfinitePose.RiftPush:
					// Empuja el rift ADELANTE: las dos manos adelante (+1.0) los 3.5s que dura el rift.
					m_targetHandAngles1 = new Vector2(1.0f, 0.2f);
					m_targetHandAngles2 = new Vector2(1.0f, -0.2f);
					m_targetLegAngles1 = new Vector2(-0.3f, 0.1f);
					m_targetLegAngles2 = new Vector2(-0.3f, -0.1f);
					m_targetHeadAngles = new Vector2(0.25f, 0f);
					break;
				case ComponentInfiniteBossCombat.InfinitePose.OverdriveCharge:
					m_targetHandAngles1 = new Vector2(0.9f + shake, 0.9f);
					m_targetHandAngles2 = new Vector2(0.9f - shake, -0.9f);
					m_targetLegAngles1 = new Vector2(0.3f, 0.1f);
					m_targetLegAngles2 = new Vector2(0.3f, -0.1f);
					m_targetHeadAngles = new Vector2(0.35f, 0f);
					break;
				case ComponentInfiniteBossCombat.InfinitePose.OverdriveDash:
					// Dash tipo Superman: las dos manos ADELANTE (+1.8) mientras vuela hacia ti.
					m_targetHandAngles1 = new Vector2(1.8f, 0.1f);
					m_targetHandAngles2 = new Vector2(1.8f, -0.1f);
					m_targetLegAngles1 = new Vector2(-0.8f, 0.1f);
					m_targetLegAngles2 = new Vector2(-0.8f, -0.1f);
					m_targetHeadAngles = new Vector2(-0.2f, 0f);
					break;
				case ComponentInfiniteBossCombat.InfinitePose.OverdriveRecover:
					// Recuperacion: manos CAIDAS, casi colgando (-0.1, apenas atras), no levantadas adelante ni atras.
					// Es cuando esta vendido 2s. Antes estaba en +0.1 (adelante) y antes de eso en +0.4.
					m_targetHandAngles1 = new Vector2(-0.1f, 0.2f);
					m_targetHandAngles2 = new Vector2(-0.1f, -0.2f);
					m_targetLegAngles1 = new Vector2(0.2f, 0.1f);
					m_targetLegAngles2 = new Vector2(0.2f, -0.1f);
					m_targetHeadAngles = new Vector2(0.4f, 0f);
					break;
				case ComponentInfiniteBossCombat.InfinitePose.PowerUp:
					// Power-up de cambio de fase: brazos arriba ADELANTE (+2.0), abiertos, temblando.
					m_targetHandAngles1 = new Vector2(2.0f + shake, 0.8f);
					m_targetHandAngles2 = new Vector2(2.0f - shake, -0.8f);
					m_targetLegAngles1 = new Vector2(0f, 0.1f);
					m_targetLegAngles2 = new Vector2(0f, -0.1f);
					m_targetHeadAngles = new Vector2(-0.35f + shake * 0.5f, 0f);
					break;
			}
		}

		// Métodos para ajustar parámetros dinámicamente
		public void SetSmoothFactor(float factor)
		{
			m_smoothFactor = MathUtils.Clamp(factor, 0.1f, 0.3f); // Rango ajustado
		}

		public void SetAnimationResponsiveness(float responsiveness)
		{
			m_animationResponsiveness = MathUtils.Clamp(responsiveness, 3f, 15f); // Rango ajustado
		}

		public void SetAimSmoothness(float smoothness)
		{
			m_aimSmoothFactor = MathUtils.Clamp(smoothness, 0.15f, 0.4f); // Rango ajustado
			m_aimTransitionSpeed = MathUtils.Clamp(8f - (smoothness * 15f), 4f, 7f); // Ajustado
		}

		private void ApplyVeemonPose()
		{
			if (m_digimonBehavior == null) return;
			if (m_digimonBehavior.Type != DigimonType.Veemon) return;
			if (m_digimonBehavior.CurrentMove == VeemonHitParticleSystem.VeemonMove.None) return;

			float p = m_digimonBehavior.MoveProgress;

			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = Vector2.Zero;
			Vector2 leg2 = Vector2.Zero;
			Vector2 head = Vector2.Zero;
			float pitch = 0f;
			float yOffset = 0f;
			float roll = 0f;

			if (m_digimonBehavior.CurrentMove == VeemonHitParticleSystem.VeemonMove.BoomBoom)
			{
				// Boom Boom Punch: molino con los 2 puños, no vaiven.
				// X = adelante/atras, Y = a los lados. Con Sin + Cos el puño traza circulo.
				// Los picos adelante caen en p = 0.1, 0.4 y 0.7, igual que los 3 golpes
				// del Behavior: 0.05s, 0.20s y 0.35s de 0.5s.
				float angle = (p - 0.1f) * 10.472f + 1.571f;
				float sin = MathF.Sin(angle);
				float cos = MathF.Cos(angle);
				float envelope = MathUtils.Saturate(p * 10f) * MathUtils.Saturate((1f - p) * 5f);

				hand1 = new Vector2(sin * 1.45f * envelope, 0.35f + cos * 0.5f * envelope);
				hand2 = new Vector2(-sin * 1.45f * envelope, -0.35f + cos * 0.5f * envelope);

				// Pasos cortos avanzando, pierna opuesta a la mano como al caminar.
				leg1 = new Vector2(-sin * 0.45f * envelope, 0.12f);
				leg2 = new Vector2(sin * 0.45f * envelope, -0.12f);

				head = new Vector2(-0.15f + cos * 0.08f, 0f);
				pitch = -0.28f * envelope;
				roll = sin * 0.08f * envelope;
				yOffset = Math.Abs(sin) * 0.04f * envelope;
			}
			else if (m_digimonBehavior.CurrentMove == VeemonHitParticleSystem.VeemonMove.Headbutt)
			{
				// Vee Headbutt: manda la cabeza y el cuerpo, las manos van ATRAS.
				// Antes las manos iban a 1.4 adelante y parecia doble puño.
				// El golpe del Behavior es a 0.12s de 0.35s, o sea p = 0.34.
				if (p < 0.34f)
				{
					float t = p / 0.34f;
					pitch = MathUtils.Lerp(0.18f, -0.65f, t);
					head = new Vector2(MathUtils.Lerp(0.35f, -0.55f, t), 0f);
					hand1 = new Vector2(MathUtils.Lerp(0.2f, -0.85f, t), 0.45f);
					hand2 = new Vector2(MathUtils.Lerp(0.2f, -0.85f, t), -0.45f);
					leg1 = new Vector2(MathUtils.Lerp(0.2f, 0.7f, t), 0.12f);
					leg2 = new Vector2(MathUtils.Lerp(-0.2f, -0.55f, t), -0.12f);
					yOffset = MathUtils.Lerp(-0.08f, 0.05f, t);
				}
				else if (p < 0.65f)
				{
					pitch = -0.65f;
					head = new Vector2(-0.55f, 0f);
					hand1 = new Vector2(-0.95f, 0.45f);
					hand2 = new Vector2(-0.95f, -0.45f);
					leg1 = new Vector2(0.7f, 0.12f);
					leg2 = new Vector2(-0.55f, -0.12f);
					yOffset = 0.05f;
				}
				else
				{
					float t = (p - 0.65f) / 0.35f;
					pitch = MathUtils.Lerp(-0.65f, -0.1f, t);
					head = new Vector2(MathUtils.Lerp(-0.55f, -0.1f, t), 0f);
					hand1 = new Vector2(MathUtils.Lerp(-0.95f, 0.1f, t), 0.3f);
					hand2 = new Vector2(MathUtils.Lerp(-0.95f, 0.1f, t), -0.3f);
					leg1 = new Vector2(MathUtils.Lerp(0.7f, 0.2f, t), 0.12f);
					leg2 = new Vector2(MathUtils.Lerp(-0.55f, -0.2f, t), -0.12f);
					yOffset = MathUtils.Lerp(0.05f, 0f, t);
				}
			}
			else if (m_digimonBehavior.CurrentMove == VeemonHitParticleSystem.VeemonMove.HoppingKick)
			{
				// Hopping Kick: salta hacia adelante y patea con una pierna.
				// El golpe del Behavior es a 0.22s de 0.5s, o sea p = 0.44.
				// El salto real ya lo da el impulso del Behavior, aca solo la pose.
				if (p < 0.44f)
				{
					float t = p / 0.44f;
					float kick = MathUtils.Lerp(-0.3f, 1.55f, t);
					leg1 = new Vector2(kick, 0.12f);
					leg2 = new Vector2(MathUtils.Lerp(-0.2f, 0.35f, t), -0.12f);
					hand1 = new Vector2(MathUtils.Lerp(0.2f, -0.8f, t), 0.45f);
					hand2 = new Vector2(MathUtils.Lerp(-0.2f, 1.0f, t), -0.35f);
					head = new Vector2(MathUtils.Lerp(0.1f, -0.2f, t), 0f);
					pitch = MathUtils.Lerp(-0.15f, -0.42f, t);
					yOffset = MathUtils.Lerp(0f, 0.18f, t);
					roll = MathUtils.Lerp(0f, 0.15f, t);
				}
				else
				{
					float t = (p - 0.44f) / 0.56f;
					float kick = MathUtils.Lerp(1.55f, 0.15f, t);
					leg1 = new Vector2(kick, 0.12f);
					leg2 = new Vector2(MathUtils.Lerp(0.35f, -0.15f, t), -0.12f);
					hand1 = new Vector2(MathUtils.Lerp(-0.8f, 0.1f, t), 0.35f);
					hand2 = new Vector2(MathUtils.Lerp(1.0f, 0.1f, t), -0.35f);
					head = new Vector2(MathUtils.Lerp(-0.2f, 0f, t), 0f);
					pitch = MathUtils.Lerp(-0.42f, -0.05f, t);
					yOffset = MathUtils.Lerp(0.18f, 0f, t);
					roll = MathUtils.Lerp(0.15f, 0f, t);
				}
			}

			m_targetHandAngles1 = hand1;
			m_targetHandAngles2 = hand2;
			m_targetLegAngles1 = leg1;
			m_targetLegAngles2 = leg2;
			m_targetHeadAngles = head;

			// Snap igual que Rocket Knight: sin esto el suavizado de Update()
			// se come la pose porque el movimiento dura 0.35-0.5s.
			this.m_handAngles1 = hand1;
			this.m_handAngles2 = hand2;
			this.m_legAngles1 = leg1;
			this.m_legAngles2 = leg2;
			this.m_headAngles = head;

			// Cuerpo: pitch negativo = inclinarse adelante.
			m_rkBodyPitchTarget = pitch;
			m_rkBodyYOffsetTarget = yOffset;
			m_rkBodyRoll = roll;
			m_rkBodyYawOffset = 0f;
		}

		// Snap comun para poses Digimon: sin esto el suavizado de Update()
		// se come la pose porque los movimientos duran 0.4-0.55s.
		// Igual que Veemon y Rocket Knight. Pitch negativo = adelante.
		private void ApplyDigimonPoseSnap(Vector2 hand1, Vector2 hand2, Vector2 leg1, Vector2 leg2, Vector2 head, float pitch, float yOffset, float roll, float yaw)
		{
			m_targetHandAngles1 = hand1;
			m_targetHandAngles2 = hand2;
			m_targetLegAngles1 = leg1;
			m_targetLegAngles2 = leg2;
			m_targetHeadAngles = head;
			this.m_handAngles1 = hand1;
			this.m_handAngles2 = hand2;
			this.m_legAngles1 = leg1;
			this.m_legAngles2 = leg2;
			this.m_headAngles = head;
			m_rkBodyPitchTarget = pitch;
			m_rkBodyYOffsetTarget = yOffset;
			m_rkBodyRoll = roll;
			m_rkBodyYawOffset = yaw;
		}

		private void ApplyAgumonPose()
		{
			if (m_digimonBehavior == null) return;
			if (m_digimonBehavior.Type != DigimonType.Agumon) return;
			if (m_digimonBehavior.CurrentAgumonMove == AgumonHitParticleSystem.AgumonMove.None) return;

			float p = m_digimonBehavior.AgumonMoveProgress;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = new Vector2(0.25f, 0.12f);
			Vector2 leg2 = new Vector2(-0.25f, -0.12f);
			Vector2 head = Vector2.Zero;
			float pitch = 0f;
			float yOffset = 0f;
			float roll = 0f;
			float yaw = 0f;

			if (m_digimonBehavior.CurrentAgumonMove == AgumonHitParticleSystem.AgumonMove.BabyFlame)
			{
				// Baby Flame sale de la BOCA a 0.18s de 0.45s, p = 0.4.
				// Inhala cabeza atras, escupe cabeza y cuerpo adelante. Manos atras.
				if (p < 0.4f)
				{
					float t = p / 0.4f;
					head = new Vector2(MathUtils.Lerp(0.1f, 0.45f, t), 0f);
					pitch = MathUtils.Lerp(0f, 0.18f, t);
					hand1 = new Vector2(MathUtils.Lerp(0f, -0.6f, t), 0.4f);
					hand2 = new Vector2(MathUtils.Lerp(0f, -0.6f, t), -0.4f);
					yOffset = MathUtils.Lerp(0f, -0.05f, t);
				}
				else
				{
					float t = (p - 0.4f) / 0.6f;
					head = new Vector2(MathUtils.Lerp(-0.35f, -0.05f, t) + MathF.Sin(p * 40f) * 0.03f * (1f - t), 0f);
					pitch = MathUtils.Lerp(-0.38f, -0.05f, t);
					hand1 = new Vector2(MathUtils.Lerp(-0.7f, -0.1f, t), 0.4f);
					hand2 = new Vector2(MathUtils.Lerp(-0.7f, -0.1f, t), -0.4f);
					leg1 = new Vector2(0.4f, 0.12f);
					leg2 = new Vector2(-0.35f, -0.12f);
				}
			}
			else if (m_digimonBehavior.CurrentAgumonMove == AgumonHitParticleSystem.AgumonMove.SharpClaw)
			{
				// Sharp Claw: 3 zarpazos alternados, golpes a p = 0.1, 0.4 y 0.7.
				// Garra que pega cruza hacia adentro, no molino como Veemon.
				float angle = (p - 0.1f) * 10.472f + 1.571f;
				float sin = MathF.Sin(angle);
				float envelope = MathUtils.Saturate(p * 10f) * MathUtils.Saturate((1f - p) * 5f);
				hand1 = new Vector2(sin * 1.5f * envelope, 0.5f - MathUtils.Saturate(sin) * 0.4f);
				hand2 = new Vector2(-sin * 1.5f * envelope, -0.5f + MathUtils.Saturate(-sin) * 0.4f);
				leg1 = new Vector2(-sin * 0.4f * envelope, 0.12f);
				leg2 = new Vector2(sin * 0.4f * envelope, -0.12f);
				head = new Vector2(-0.18f, 0f);
				pitch = -0.3f * envelope;
				yaw = sin * 0.22f * envelope;
				roll = sin * 0.1f * envelope;
			}
			else if (m_digimonBehavior.CurrentAgumonMove == AgumonHitParticleSystem.AgumonMove.ClawUppercut)
			{
				// Claw Uppercut de fuego: golpe a 0.15s de 0.4s, p = 0.375.
				// Agachado con garra abajo, sube de golpe hasta arriba.
				if (p < 0.375f)
				{
					float t = p / 0.375f;
					float e = t * t;
					hand1 = new Vector2(MathUtils.Lerp(-0.9f, 2.3f, e), 0.25f);
					hand2 = new Vector2(-0.6f, -0.4f);
					leg1 = new Vector2(MathUtils.Lerp(0.6f, 0.35f, e), 0.12f);
					leg2 = new Vector2(MathUtils.Lerp(-0.4f, -0.2f, e), -0.12f);
					head = new Vector2(MathUtils.Lerp(-0.3f, 0.25f, e), 0f);
					pitch = MathUtils.Lerp(-0.45f, 0.28f, e);
					yOffset = MathUtils.Lerp(-0.12f, 0.14f, e);
					yaw = MathUtils.Lerp(-0.2f, 0.2f, e);
				}
				else
				{
					float t = (p - 0.375f) / 0.625f;
					hand1 = new Vector2(MathUtils.Lerp(2.3f, 0.2f, t), 0.3f);
					hand2 = new Vector2(MathUtils.Lerp(-0.6f, -0.1f, t), -0.35f);
					head = new Vector2(MathUtils.Lerp(0.25f, 0f, t), 0f);
					pitch = MathUtils.Lerp(0.28f, 0f, t);
					yOffset = MathUtils.Lerp(0.14f, 0f, t);
					yaw = MathUtils.Lerp(0.2f, 0f, t);
				}
			}

			ApplyDigimonPoseSnap(hand1, hand2, leg1, leg2, head, pitch, yOffset, roll, yaw);
		}
		private void ApplyShoutmonPose()
		{
			if (m_digimonBehavior == null) return;
			if (m_digimonBehavior.Type != DigimonType.Shoutmon) return;
			if (m_digimonBehavior.CurrentShoutmonMove == ShoutmonHitParticleSystem.ShoutmonMove.None) return;

			float p = m_digimonBehavior.ShoutmonMoveProgress;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = new Vector2(0.3f, 0.12f);
			Vector2 leg2 = new Vector2(-0.3f, -0.12f);
			Vector2 head = Vector2.Zero;
			float pitch = 0f;
			float yOffset = 0f;
			float roll = 0f;
			float yaw = 0f;

			// Sin mic, como ya esta en tu Behavior: nada de agarrar baston invisible.
			// Caminar/pegar vanilla quedan intactos cuando CurrentMove es None:
			// la pose solo reemplaza durante la tecnica y con snap, igual que Veemon.
			if (m_digimonBehavior.CurrentShoutmonMove == ShoutmonHitParticleSystem.ShoutmonMove.RockDamashii)
			{
				// Rock Damashii: crea la bola de fuego en la mano y la tira como fastball.
				// Sale a 0.18s de 0.45s, p = 0.4. Mano arriba atras cargando, tira adelante.
				if (p < 0.4f)
				{
					float t = p / 0.4f;
					hand1 = new Vector2(MathUtils.Lerp(0.6f, 2.6f, t), 0.45f);
					hand2 = new Vector2(MathUtils.Lerp(0f, 0.7f, t), -0.35f);
					leg1 = new Vector2(MathUtils.Lerp(0.3f, -0.35f, t), 0.12f);
					leg2 = new Vector2(MathUtils.Lerp(-0.3f, 0.45f, t), -0.12f);
					head = new Vector2(MathUtils.Lerp(0f, 0.25f, t), 0f);
					pitch = MathUtils.Lerp(0f, 0.15f, t);
					yaw = MathUtils.Lerp(0f, -0.35f, t);
					yOffset = MathUtils.Lerp(0f, 0.04f, t);
				}
				else
				{
					float t = (p - 0.4f) / 0.6f;
					float throwArm = t < 0.25f ? MathUtils.Lerp(2.6f, 1.4f, t / 0.25f) : MathUtils.Lerp(1.4f, 0.2f, (t - 0.25f) / 0.75f);
					hand1 = new Vector2(throwArm, 0.25f);
					hand2 = new Vector2(MathUtils.Lerp(0.7f, -0.6f, MathUtils.Saturate(t * 3f)), -0.45f);
					leg1 = new Vector2(0.55f, 0.12f);
					leg2 = new Vector2(-0.4f, -0.12f);
					head = new Vector2(MathUtils.Lerp(-0.25f, -0.05f, t), 0f);
					pitch = MathUtils.Lerp(-0.35f, -0.05f, t);
					yaw = MathUtils.Lerp(0.3f, 0f, t);
				}
			}
			else if (m_digimonBehavior.CurrentShoutmonMove == ShoutmonHitParticleSystem.ShoutmonMove.SoulCrusher)
			{
				// Soul Crusher sin mic: carga la emocion en el pecho y la suelta golpeando.
				// Golpe a 0.15s de 0.4s, p = 0.375, con impulso adelante del Behavior.
				// Antes quedaba congelado en 1.4. Ahora inhala pecho abierto y empuja.
				if (p < 0.375f)
				{
					float t = p / 0.375f;
					hand1 = new Vector2(MathUtils.Lerp(0.8f, 0.3f, t), MathUtils.Lerp(0.3f, 0.85f, t));
					hand2 = new Vector2(MathUtils.Lerp(0.8f, 0.3f, t), MathUtils.Lerp(-0.3f, -0.85f, t));
					head = new Vector2(MathUtils.Lerp(0f, 0.45f, t), 0f);
					pitch = MathUtils.Lerp(0f, 0.25f, t);
					yOffset = MathUtils.Lerp(0f, 0.05f, t);
					leg1 = new Vector2(0.35f, 0.15f);
					leg2 = new Vector2(-0.35f, -0.15f);
				}
				else
				{
					float t = (p - 0.375f) / 0.625f;
					float push = t < 0.3f ? MathUtils.Lerp(0.3f, 1.55f, t / 0.3f) : MathUtils.Lerp(1.55f, 0.2f, (t - 0.3f) / 0.7f);
					float wide = t < 0.3f ? MathUtils.Lerp(0.85f, 0.25f, t / 0.3f) : 0.3f;
					hand1 = new Vector2(push, wide);
					hand2 = new Vector2(push, -wide);
					head = new Vector2(MathUtils.Lerp(-0.35f, -0.05f, t), 0f);
					pitch = MathUtils.Lerp(-0.55f, -0.05f, t);
					yOffset = MathUtils.Lerp(-0.06f, 0f, t);
					leg1 = new Vector2(0.65f, 0.12f);
					leg2 = new Vector2(-0.5f, -0.12f);
				}
			}
			else if (m_digimonBehavior.CurrentShoutmonMove == ShoutmonHitParticleSystem.ShoutmonMove.RowdyRocker)
			{
				// Rowdy Rocker sin mic: no molino de Veemon. Son barridos anchos
				// alternados con todo el cuerpo girando, como pegar con baston
				// pero sin baston. Golpes a p = 0.1, 0.4 y 0.7.
				float angle = (p - 0.1f) * 10.472f + 1.571f;
				float sin = MathF.Sin(angle);
				float envelope = MathUtils.Saturate(p * 10f) * MathUtils.Saturate((1f - p) * 5f);
				hand1 = new Vector2(sin * 1.65f * envelope, 0.85f - MathUtils.Saturate(sin) * 0.45f);
				hand2 = new Vector2(-sin * 1.65f * envelope, -0.85f + MathUtils.Saturate(-sin) * 0.45f);
				leg1 = new Vector2(-sin * 0.5f * envelope, 0.15f);
				leg2 = new Vector2(sin * 0.5f * envelope, -0.15f);
				head = new Vector2(-0.2f, -sin * 0.2f * envelope);
				pitch = -0.35f * envelope;
				yaw = sin * 0.45f * envelope;
				roll = sin * 0.2f * envelope;
				yOffset = Math.Abs(sin) * 0.05f * envelope;
			}

			ApplyDigimonPoseSnap(hand1, hand2, leg1, leg2, head, pitch, yOffset, roll, yaw);
		}
		private void ApplyGuilmonPose()
		{
			if (m_digimonBehavior == null) return;
			if (m_digimonBehavior.Type != DigimonType.Guilmon) return;
			if (m_digimonBehavior.CurrentGuilmonMove == GuilmonHitParticleSystem.GuilmonMove.None) return;

			float p = m_digimonBehavior.GuilmonMoveProgress;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = new Vector2(0.3f, 0.12f);
			Vector2 leg2 = new Vector2(-0.3f, -0.12f);
			Vector2 head = Vector2.Zero;
			float pitch = 0f;
			float yOffset = 0f;
			float roll = 0f;
			float yaw = 0f;

			if (m_digimonBehavior.CurrentGuilmonMove == GuilmonHitParticleSystem.GuilmonMove.PyroSphere)
			{
				// Pyro Sphere sale de la BOCA a 0.18s de 0.45s, p = 0.4.
				// Mas pesado que Baby Flame: garras abiertas atras, cuerpo mas adelante.
				if (p < 0.4f)
				{
					float t = p / 0.4f;
					head = new Vector2(MathUtils.Lerp(0.1f, 0.55f, t), 0f);
					pitch = MathUtils.Lerp(0f, 0.25f, t);
					hand1 = new Vector2(MathUtils.Lerp(0f, -0.7f, t), 0.7f);
					hand2 = new Vector2(MathUtils.Lerp(0f, -0.7f, t), -0.7f);
					yOffset = MathUtils.Lerp(0f, -0.06f, t);
				}
				else
				{
					float t = (p - 0.4f) / 0.6f;
					head = new Vector2(MathUtils.Lerp(-0.45f, -0.05f, t), 0f);
					pitch = MathUtils.Lerp(-0.5f, -0.05f, t);
					hand1 = new Vector2(MathUtils.Lerp(-0.8f, -0.1f, t), 0.65f);
					hand2 = new Vector2(MathUtils.Lerp(-0.8f, -0.1f, t), -0.65f);
					leg1 = new Vector2(0.5f, 0.12f);
					leg2 = new Vector2(-0.4f, -0.12f);
				}
			}
			else if (m_digimonBehavior.CurrentGuilmonMove == GuilmonHitParticleSystem.GuilmonMove.RockBreaker)
			{
				// Rock Breaker: rompe rocas con las garras. Golpe a 0.15s de 0.4s, p = 0.375.
				// Sube las 2 garras arriba de la cabeza y baja smash, no empuje adelante.
				if (p < 0.25f)
				{
					float t = p / 0.25f;
					float up = MathUtils.Lerp(0.2f, 2.7f, t);
					hand1 = new Vector2(up, 0.35f);
					hand2 = new Vector2(up, -0.35f);
					head = new Vector2(MathUtils.Lerp(0f, 0.3f, t), 0f);
					pitch = MathUtils.Lerp(0f, 0.2f, t);
					yOffset = MathUtils.Lerp(0f, 0.05f, t);
				}
				else if (p < 0.375f)
				{
					float t = (p - 0.25f) / 0.125f;
					float smash = MathUtils.Lerp(2.7f, 1.25f, t * t);
					hand1 = new Vector2(smash, 0.3f);
					hand2 = new Vector2(smash, -0.3f);
					head = new Vector2(MathUtils.Lerp(0.3f, -0.4f, t), 0f);
					pitch = MathUtils.Lerp(0.2f, -0.6f, t);
					yOffset = MathUtils.Lerp(0.05f, -0.12f, t);
					leg1 = new Vector2(0.65f, 0.12f);
					leg2 = new Vector2(-0.45f, -0.12f);
				}
				else
				{
					float t = (p - 0.375f) / 0.625f;
					float down = MathUtils.Lerp(1.25f, 0.1f, t);
					hand1 = new Vector2(down, 0.35f);
					hand2 = new Vector2(down, -0.35f);
					head = new Vector2(MathUtils.Lerp(-0.4f, -0.05f, t), 0f);
					pitch = MathUtils.Lerp(-0.6f, -0.05f, t);
					yOffset = MathUtils.Lerp(-0.12f, 0f, t);
				}
			}
			else if (m_digimonBehavior.CurrentGuilmonMove == GuilmonHitParticleSystem.GuilmonMove.WildScratch)
			{
				// Wild Scratch: salta y cae rascando frenetico. Golpes a p = 0.1, 0.4 y 0.7.
				// En el aire: piernas recogidas, cuerpo inclinado, garras anchas.
				float angle = (p - 0.1f) * 10.472f + 1.571f;
				float sin = MathF.Sin(angle);
				float envelope = MathUtils.Saturate(p * 10f) * MathUtils.Saturate((1f - p) * 5f);
				hand1 = new Vector2(sin * 1.6f * envelope, 0.65f - MathUtils.Saturate(sin) * 0.3f);
				hand2 = new Vector2(-sin * 1.6f * envelope, -0.65f + MathUtils.Saturate(-sin) * 0.3f);
				leg1 = new Vector2(0.8f * envelope, 0.2f);
				leg2 = new Vector2(0.45f * envelope, -0.2f);
				head = new Vector2(-0.3f, 0f);
				pitch = -0.5f * envelope;
				yOffset = MathF.Sin(p * 3.142f) * 0.22f;
				yaw = sin * 0.18f * envelope;
				roll = sin * 0.12f * envelope;
			}

			ApplyDigimonPoseSnap(hand1, hand2, leg1, leg2, head, pitch, yOffset, roll, yaw);
		}
		private void ApplyGumdramonPose()
		{
			if (m_digimonBehavior == null) return;
			if (m_digimonBehavior.Type != DigimonType.Gumdramon) return;
			if (m_digimonBehavior.CurrentGumdramonMove == GumdramonHitParticleSystem.GumdramonMove.None) return;

			float p = m_digimonBehavior.GumdramonMoveProgress;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = new Vector2(0.3f, 0.12f);
			Vector2 leg2 = new Vector2(-0.3f, -0.12f);
			Vector2 head = Vector2.Zero;
			float pitch = 0f;
			float yOffset = 0f;
			float roll = 0f;
			float yaw = 0f;

			// OJO: el arma es la COLA martillo Shippodzuchi, no las manos.
			// Como el modelo humano no tiene hueso de cola, el giro del cuerpo
			// (yaw/roll/pitch) es lo que mueve la cola. Manos solo de equilibrio.
			if (m_digimonBehavior.CurrentGumdramonMove == GumdramonHitParticleSystem.GumdramonMove.RanGumBreak)
			{
				// Ran-gum Break: agita la cola en todas direcciones.
				// Lengua/cola sale a p = 0.1, 0.4 y 0.7. Cuerpo torciendo lado a lado.
				float angle = (p - 0.1f) * 10.472f + 1.571f;
				float sin = MathF.Sin(angle);
				float cos = MathF.Cos(angle);
				float envelope = MathUtils.Saturate(p * 10f) * MathUtils.Saturate((1f - p) * 5f);
				yaw = sin * 0.65f * envelope;
				roll = cos * 0.35f * envelope;
				pitch = (-0.2f + cos * 0.15f) * envelope;
				hand1 = new Vector2(-sin * 0.9f * envelope, 0.7f);
				hand2 = new Vector2(sin * 0.9f * envelope, -0.7f);
				leg1 = new Vector2(sin * 0.4f * envelope, 0.15f);
				leg2 = new Vector2(-sin * 0.4f * envelope, -0.15f);
				head = new Vector2(-0.1f, -sin * 0.25f * envelope);
				yOffset = Math.Abs(cos) * 0.04f * envelope;
			}
			else if (m_digimonBehavior.CurrentGumdramonMove == GumdramonHitParticleSystem.GumdramonMove.JackedHammer)
			{
				// Jacked Hammer: voltereta de manos adelante y baja la cola agrandada.
				// Cola sale a 0.20s de 0.45s, p = 0.44. Manos apoyan, piernas arriba atras.
				if (p < 0.44f)
				{
					float t = p / 0.44f;
					pitch = MathUtils.Lerp(-0.1f, -0.9f, t * t);
					float support = MathUtils.Lerp(0.2f, 1.45f, t);
					hand1 = new Vector2(support, 0.25f);
					hand2 = new Vector2(support, -0.25f);
					float legsUp = MathUtils.Lerp(0.2f, -1.1f, t);
					leg1 = new Vector2(legsUp, 0.15f);
					leg2 = new Vector2(legsUp - 0.2f, -0.15f);
					head = new Vector2(-0.4f, 0f);
					yOffset = MathF.Sin(t * 3.142f) * 0.25f;
				}
				else
				{
					float t = (p - 0.44f) / 0.56f;
					pitch = MathUtils.Lerp(-0.9f, -0.1f, t);
					float support = MathUtils.Lerp(1.45f, 0.1f, t);
					hand1 = new Vector2(support, 0.3f);
					hand2 = new Vector2(support, -0.3f);
					leg1 = new Vector2(MathUtils.Lerp(-1.1f, 0.35f, t), 0.12f);
					leg2 = new Vector2(MathUtils.Lerp(-1.3f, -0.3f, t), -0.12f);
					head = new Vector2(MathUtils.Lerp(-0.4f, -0.05f, t), 0f);
					yOffset = MathUtils.Lerp(0.05f, 0f, t);
				}
			}
			else if (m_digimonBehavior.CurrentGumdramonMove == GumdramonHitParticleSystem.GumdramonMove.FireVortex)
			{
				// Fire Vortex: volteretas continuas y UN solo golpe de cola con fuego.
				// Cola sale a 0.20s de 0.5s, p = 0.4. Antes gira, despues smash y recupera.
				if (p < 0.4f)
				{
					float t = p / 0.4f;
					float angle = t * 12.566f;
					pitch = -0.6f - MathF.Sin(angle) * 0.45f;
					roll = MathF.Cos(angle) * 0.2f;
					hand1 = new Vector2(MathF.Sin(angle) * 1.1f, 0.5f);
					hand2 = new Vector2(-MathF.Sin(angle) * 1.1f, -0.5f);
					leg1 = new Vector2(-MathF.Sin(angle) * 0.9f, 0.15f);
					leg2 = new Vector2(MathF.Sin(angle) * 0.9f, -0.15f);
					head = new Vector2(-0.35f, 0f);
					yOffset = MathF.Sin(t * 3.142f) * 0.3f;
				}
				else
				{
					float t = (p - 0.4f) / 0.6f;
					pitch = MathUtils.Lerp(-0.6f, -0.05f, t);
					float smash = MathUtils.Lerp(1.3f, 0.1f, t);
					hand1 = new Vector2(smash, 0.4f);
					hand2 = new Vector2(smash, -0.4f);
					leg1 = new Vector2(MathUtils.Lerp(0.65f, 0.3f, t), 0.12f);
					leg2 = new Vector2(MathUtils.Lerp(-0.45f, -0.25f, t), -0.12f);
					head = new Vector2(MathUtils.Lerp(-0.4f, -0.05f, t), 0f);
					yOffset = MathUtils.Lerp(0.05f, 0f, t);
				}
			}

			ApplyDigimonPoseSnap(hand1, hand2, leg1, leg2, head, pitch, yOffset, roll, yaw);
		}
		private void ApplyBetelGammamonPose()
		{
			if (m_digimonBehavior == null) return;
			if (m_digimonBehavior.Type != DigimonType.BetelGammamon) return;
			if (m_digimonBehavior.CurrentBetelMove == BetelGammamonHitParticleSystem.BetelMove.None) return;

			float p = m_digimonBehavior.BetelMoveProgress;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = new Vector2(0.3f, 0.12f);
			Vector2 leg2 = new Vector2(-0.3f, -0.12f);
			Vector2 head = new Vector2(-0.15f, 0f);
			float pitch = -0.25f;
			float yOffset = 0f;
			float roll = 0f;
			float yaw = 0f;

			if (m_digimonBehavior.CurrentBetelMove == BetelGammamonHitParticleSystem.BetelMove.SolBlow)
			{
				// Sol Blow: punos con llamas acumuladas en las manos.
				// 2 golpes a 0.05s y 0.20s de 0.5s, p = 0.1 y 0.4.
				// Antes era pose fija 1.4 congelada. Ahora guardia -> puno -> guardia.
				float angle = (p - 0.1f) * 10.472f + 1.571f;
				float sin = MathF.Sin(angle);
				float envelope = MathUtils.Saturate(p * 10f) * MathUtils.Saturate((0.55f - p) * 6f);
				hand1 = new Vector2(0.55f + sin * 0.95f * envelope, 0.3f - MathUtils.Saturate(sin) * 0.15f);
				hand2 = new Vector2(0.55f - sin * 0.95f * envelope, -0.3f + MathUtils.Saturate(-sin) * 0.15f);
				leg1 = new Vector2(-sin * 0.35f * envelope + 0.2f, 0.12f);
				leg2 = new Vector2(sin * 0.35f * envelope - 0.2f, -0.12f);
				yaw = sin * 0.3f * envelope;
				roll = sin * 0.08f * envelope;
				pitch = -0.3f * envelope;
				yOffset = Math.Abs(sin) * 0.03f * envelope;
			}
			else if (m_digimonBehavior.CurrentBetelMove == BetelGammamonHitParticleSystem.BetelMove.SolShot)
			{
				// Sol Shot: lanza las llamas de las manos. Sale a 0.18s de 0.45s, p = 0.4.
				// Junta las 2 manos atras cargando, tira las 2 adelante.
				if (p < 0.4f)
				{
					float t = p / 0.4f;
					float charge = MathUtils.Lerp(0.6f, -0.7f, t);
					hand1 = new Vector2(charge, MathUtils.Lerp(0.4f, 0.15f, t));
					hand2 = new Vector2(charge, MathUtils.Lerp(-0.4f, -0.15f, t));
					head = new Vector2(MathUtils.Lerp(0f, -0.1f, t), 0f);
					pitch = MathUtils.Lerp(0f, 0.15f, t);
					yOffset = MathUtils.Lerp(0f, -0.05f, t);
				}
				else
				{
					float t = (p - 0.4f) / 0.6f;
					float throwArm = t < 0.25f ? MathUtils.Lerp(-0.7f, 1.55f, t / 0.25f) : MathUtils.Lerp(1.55f, 0.2f, (t - 0.25f) / 0.75f);
					hand1 = new Vector2(throwArm, 0.2f);
					hand2 = new Vector2(throwArm, -0.2f);
					head = new Vector2(MathUtils.Lerp(-0.3f, -0.05f, t), 0f);
					pitch = MathUtils.Lerp(-0.4f, -0.05f, t);
					leg1 = new Vector2(0.45f, 0.12f);
					leg2 = new Vector2(-0.35f, -0.12f);
				}
			}

			ApplyDigimonPoseSnap(hand1, hand2, leg1, leg2, head, pitch, yOffset, roll, yaw);
		}
		private void ApplyGaomonPose()
		{
			if (m_digimonBehavior == null) return;
			if (m_digimonBehavior.Type != DigimonType.Gaomon) return;
			if (m_digimonBehavior.CurrentGaomonMove == GaomonHitParticleSystem.GaomonMove.None) return;

			float p = m_digimonBehavior.GaomonMoveProgress;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = new Vector2(0.3f, 0.12f);
			Vector2 leg2 = new Vector2(-0.3f, -0.12f);
			Vector2 head = new Vector2(-0.15f, 0f);
			float pitch = -0.25f;
			float yOffset = 0f;
			float roll = 0f;
			float yaw = 0f;

			if (m_digimonBehavior.CurrentGaomonMove == GaomonHitParticleSystem.GaomonMove.GaoRush)
			{
				// Gao Rush: rafaga de punos a alta velocidad, de boxeador.
				// 4 golpes a 0.05, 0.17, 0.29 y 0.41s de 0.55s.
				// Puno que no pega queda en guardia, no atras como molino.
				float angle = (p - 0.09f) * 14.4f + 1.571f;
				float sin = MathF.Sin(angle);
				float envelope = MathUtils.Saturate(p * 10f) * MathUtils.Saturate((1f - p) * 5f);
				hand1 = new Vector2(0.6f + sin * 0.9f * envelope, 0.3f - MathUtils.Saturate(sin) * 0.15f);
				hand2 = new Vector2(0.6f - sin * 0.9f * envelope, -0.3f + MathUtils.Saturate(-sin) * 0.15f);
				leg1 = new Vector2(-sin * 0.35f * envelope + 0.2f, 0.12f);
				leg2 = new Vector2(sin * 0.35f * envelope - 0.2f, -0.12f);
				yaw = sin * 0.28f * envelope;
				roll = sin * 0.08f * envelope;
				pitch = -0.32f * envelope;
				yOffset = Math.Abs(sin) * 0.04f * envelope;
			}
			else if (m_digimonBehavior.CurrentGaomonMove == GaomonHitParticleSystem.GaomonMove.DoubleBackhand)
			{
				// Double Backhand: gira como tornado con los punos. El giro real
				// ya lo hace Behavior con Rotation, brazos en cruz FIJOS.
				// Si ademas moves las manos con Sin se ve que aletea, no que gira.
				float envelope = MathUtils.Saturate(p * 6f) * MathUtils.Saturate((1f - p) * 6f);
				hand1 = new Vector2(1.35f * envelope, 0.95f * envelope);
				hand2 = new Vector2(1.35f * envelope, -0.95f * envelope);
				leg1 = new Vector2(0.35f * envelope, 0.15f);
				leg2 = new Vector2(-0.35f * envelope, -0.15f);
				head = new Vector2(-0.1f, 0f);
				pitch = -0.18f * envelope;
				yOffset = 0.08f * envelope;
			}
			else if (m_digimonBehavior.CurrentGaomonMove == GaomonHitParticleSystem.GaomonMove.RollingUpper)
			{
				// Rolling Upper: rueda hacia el pecho y uppercut. Golpe a 0.20s de 0.45s, p = 0.44.
				// Primero enrollado agachado, despues se desenrolla subiendo el puno.
				if (p < 0.44f)
				{
					float t = p / 0.44f;
					pitch = -0.75f * MathF.Sin(t * 3.142f) + MathUtils.Lerp(0f, 0.25f, t * t);
					hand1 = new Vector2(MathUtils.Lerp(-0.8f, 2.35f, t * t), 0.25f);
					hand2 = new Vector2(-0.6f, -0.45f);
					leg1 = new Vector2(MathUtils.Lerp(0.7f, 0.35f, t), 0.12f);
					leg2 = new Vector2(MathUtils.Lerp(0.4f, -0.2f, t), -0.12f);
					head = new Vector2(MathUtils.Lerp(-0.4f, 0.2f, t), 0f);
					yOffset = MathF.Sin(t * 3.142f) * 0.22f;
					yaw = MathUtils.Lerp(-0.25f, 0.2f, t);
				}
				else
				{
					float t = (p - 0.44f) / 0.56f;
					hand1 = new Vector2(MathUtils.Lerp(2.35f, 0.2f, t), 0.3f);
					hand2 = new Vector2(MathUtils.Lerp(-0.6f, -0.1f, t), -0.35f);
					head = new Vector2(MathUtils.Lerp(0.2f, 0f, t), 0f);
					pitch = MathUtils.Lerp(0.25f, 0f, t);
					yOffset = MathUtils.Lerp(0.1f, 0f, t);
					yaw = MathUtils.Lerp(0.2f, 0f, t);
				}
			}

			ApplyDigimonPoseSnap(hand1, hand2, leg1, leg2, head, pitch, yOffset, roll, yaw);
		}
		private void ApplyImpmonPose()
		{
			if (m_digimonBehavior == null) return;
			if (m_digimonBehavior.Type != DigimonType.Impmon) return;
			if (m_digimonBehavior.CurrentImpmonMove == ImpmonHitParticleSystem.ImpmonMove.None) return;

			float p = m_digimonBehavior.ImpmonMoveProgress;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = new Vector2(0.25f, 0.12f);
			Vector2 leg2 = new Vector2(-0.25f, -0.12f);
			Vector2 head = Vector2.Zero;
			float pitch = 0f;
			float yOffset = 0f;
			float roll = 0f;
			float yaw = 0f;

			if (m_digimonBehavior.CurrentImpmonMove == ImpmonHitParticleSystem.ImpmonMove.NightOfFire)
			{
				// Night of Fire: bolita de fuego oscuro en la punta de los dedos y la tira.
				// Sale a 0.15s de 0.5s, p = 0.3. No puno: mano arriba al lado de la
				// cabeza cargando y flick adelante. La otra mano atras, pose sobrada.
				if (p < 0.3f)
				{
					float t = p / 0.3f;
					hand1 = new Vector2(MathUtils.Lerp(0.6f, 2.2f, t), MathUtils.Lerp(0.3f, 0.55f, t));
					hand2 = new Vector2(MathUtils.Lerp(0f, -0.5f, t), -0.65f);
					head = new Vector2(MathUtils.Lerp(0f, 0.15f, t), 0.2f * t);
					pitch = MathUtils.Lerp(0f, 0.12f, t);
					yaw = MathUtils.Lerp(0f, -0.25f, t);
					roll = MathUtils.Lerp(0f, 0.1f, t);
					leg1 = new Vector2(-0.2f, 0.18f);
					leg2 = new Vector2(0.35f, -0.05f);
				}
				else
				{
					float t = (p - 0.3f) / 0.7f;
					float flick = t < 0.25f ? MathUtils.Lerp(2.2f, 1.5f, t / 0.25f) : MathUtils.Lerp(1.5f, 0.4f, (t - 0.25f) / 0.75f);
					hand1 = new Vector2(flick, 0.3f);
					hand2 = new Vector2(-0.55f, -0.65f);
					head = new Vector2(MathUtils.Lerp(-0.2f, 0f, t), MathUtils.Lerp(-0.15f, 0f, t));
					pitch = MathUtils.Lerp(-0.25f, 0f, t);
					yaw = MathUtils.Lerp(0.25f, 0f, t);
					roll = MathUtils.Lerp(-0.08f, 0f, t);
					leg1 = new Vector2(0.45f, 0.15f);
					leg2 = new Vector2(-0.3f, -0.1f);
				}
			}
			else if (m_digimonBehavior.CurrentImpmonMove == ImpmonHitParticleSystem.ImpmonMove.Summon)
			{
				// Summon: invoca elementales de fuego y hielo, los junta en una
				// bola y la tira. Sale a 0.25s de 0.6s, p = 0.42.
				// Manos separadas arriba = cada elemental. Juntas = bola combinada.
				if (p < 0.25f)
				{
					float t = p / 0.25f;
					float up = MathUtils.Lerp(0.5f, 2.3f, t);
					hand1 = new Vector2(up, MathUtils.Lerp(0.35f, 0.9f, t));
					hand2 = new Vector2(up, MathUtils.Lerp(-0.35f, -0.9f, t));
					head = new Vector2(MathUtils.Lerp(0f, 0.4f, t), 0f);
					pitch = MathUtils.Lerp(0f, 0.18f, t);
					yOffset = MathUtils.Lerp(0f, 0.06f, t);
					leg1 = new Vector2(0.45f, 0.2f);
					leg2 = new Vector2(-0.45f, -0.2f);
				}
				else if (p < 0.42f)
				{
					float t = (p - 0.25f) / 0.17f;
					hand1 = new Vector2(MathUtils.Lerp(2.3f, 2.0f, t), MathUtils.Lerp(0.9f, 0.12f, t));
					hand2 = new Vector2(MathUtils.Lerp(2.3f, 2.0f, t), MathUtils.Lerp(-0.9f, -0.12f, t));
					head = new Vector2(MathUtils.Lerp(0.4f, 0.2f, t), 0f);
					pitch = MathUtils.Lerp(0.18f, 0.05f, t);
					yOffset = 0.06f;
					leg1 = new Vector2(0.45f, 0.2f);
					leg2 = new Vector2(-0.45f, -0.2f);
				}
				else
				{
					float t = (p - 0.42f) / 0.58f;
					float push = t < 0.3f ? MathUtils.Lerp(2.0f, 1.55f, t / 0.3f) : MathUtils.Lerp(1.55f, 0.2f, (t - 0.3f) / 0.7f);
					hand1 = new Vector2(push, 0.18f);
					hand2 = new Vector2(push, -0.18f);
					head = new Vector2(MathUtils.Lerp(-0.3f, -0.05f, t), 0f);
					pitch = MathUtils.Lerp(-0.4f, -0.05f, t);
					yOffset = MathUtils.Lerp(0.02f, 0f, t);
					leg1 = new Vector2(0.6f, 0.15f);
					leg2 = new Vector2(-0.45f, -0.15f);
				}
			}
			else if (m_digimonBehavior.CurrentImpmonMove == ImpmonHitParticleSystem.ImpmonMove.DadadadaKick)
			{
				// Dadadada Kick: pataditas continuas en el aire, piernas alternadas
				// rapido y manos atras de equilibrio. Golpes a p = 0.09, 0.31, 0.53, 0.75.
				float angle = (p - 0.09f) * 14.28f + 1.571f;
				float sin = MathF.Sin(angle);
				float envelope = MathUtils.Saturate(p * 10f) * MathUtils.Saturate((1f - p) * 4f);
				leg1 = new Vector2(sin * 1.15f * envelope, 0.12f);
				leg2 = new Vector2(-sin * 1.15f * envelope, -0.12f);
				hand1 = new Vector2(-0.6f * envelope, 0.55f);
				hand2 = new Vector2(-0.6f * envelope, -0.55f);
				head = new Vector2(-0.25f * envelope, sin * 0.12f * envelope);
				pitch = -0.45f * envelope;
				yOffset = MathF.Sin(p * 3.142f) * 0.12f;
				roll = sin * 0.12f * envelope;
			}
			else if (m_digimonBehavior.CurrentImpmonMove == ImpmonHitParticleSystem.ImpmonMove.DarkSong)
			{
				// Dark Song: grito que atrae. Inhala cabeza atras manos en garra
				// anchas, y suelta la nube adelante. Golpe a 0.3s de 0.6s, p = 0.5.
				if (p < 0.5f)
				{
					float t = p / 0.5f;
					hand1 = new Vector2(MathUtils.Lerp(0.4f, 0.2f, t), MathUtils.Lerp(0.4f, 0.9f, t));
					hand2 = new Vector2(MathUtils.Lerp(0.4f, 0.2f, t), MathUtils.Lerp(-0.4f, -0.9f, t));
					head = new Vector2(MathUtils.Lerp(0f, 0.55f, t), 0f);
					pitch = MathUtils.Lerp(0f, 0.3f, t);
					yOffset = MathUtils.Lerp(0f, 0.05f, t);
					leg1 = new Vector2(0.35f, 0.18f);
					leg2 = new Vector2(-0.35f, -0.18f);
				}
				else
				{
					float t = (p - 0.5f) / 0.5f;
					float claw = t < 0.3f ? MathUtils.Lerp(0.2f, 1.45f, t / 0.3f) : MathUtils.Lerp(1.45f, 0.3f, (t - 0.3f) / 0.7f);
					hand1 = new Vector2(claw, 0.45f);
					hand2 = new Vector2(claw, -0.45f);
					head = new Vector2(MathUtils.Lerp(-0.4f, -0.05f, t), 0f);
					pitch = MathUtils.Lerp(-0.5f, -0.05f, t);
					leg1 = new Vector2(0.55f, 0.15f);
					leg2 = new Vector2(-0.4f, -0.15f);
				}
			}
			else if (m_digimonBehavior.CurrentImpmonMove == ImpmonHitParticleSystem.ImpmonMove.NightOfBlizzard)
			{
				// Night of Blizzard: fragmentos de hielo de las dos manos.
				// Carga manos anchas arriba y las tira adelante. Sale a p = 0.33.
				if (p < 0.33f)
				{
					float t = p / 0.33f;
					hand1 = new Vector2(MathUtils.Lerp(0.5f, 2.1f, t), MathUtils.Lerp(0.4f, 0.8f, t));
					hand2 = new Vector2(MathUtils.Lerp(0.5f, 2.1f, t), MathUtils.Lerp(-0.4f, -0.8f, t));
					head = new Vector2(MathUtils.Lerp(0f, 0.3f, t), 0f);
					pitch = MathUtils.Lerp(0f, 0.15f, t);
					leg1 = new Vector2(-0.3f, 0.15f);
					leg2 = new Vector2(0.4f, -0.15f);
				}
				else
				{
					float t = (p - 0.33f) / 0.67f;
					float throwHands = t < 0.3f ? MathUtils.Lerp(2.1f, 1.5f, t / 0.3f) : MathUtils.Lerp(1.5f, 0.2f, (t - 0.3f) / 0.7f);
					hand1 = new Vector2(throwHands, 0.35f);
					hand2 = new Vector2(throwHands, -0.35f);
					head = new Vector2(MathUtils.Lerp(-0.3f, -0.05f, t), 0f);
					pitch = MathUtils.Lerp(-0.4f, -0.05f, t);
					roll = MathF.Sin(t * 18.85f) * 0.06f * (1f - t);
					leg1 = new Vector2(0.55f, 0.12f);
					leg2 = new Vector2(-0.4f, -0.12f);
				}
			}

			ApplyDigimonPoseSnap(hand1, hand2, leg1, leg2, head, pitch, yOffset, roll, yaw);
		}
		private void ApplyHawkmonPose()
		{
			if (m_digimonBehavior == null) return;
			if (m_digimonBehavior.Type != DigimonType.Hawkmon) return;
			if (m_digimonBehavior.CurrentHawkmonMove == HawkmonHitParticleSystem.HawkmonMove.None) return;

			float p = m_digimonBehavior.HawkmonMoveProgress;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = new Vector2(0.25f, 0.12f);
			Vector2 leg2 = new Vector2(-0.25f, -0.12f);
			Vector2 head = Vector2.Zero;
			float pitch = 0f;
			float yOffset = 0f;
			float roll = 0f;
			float yaw = 0f;

			if (m_digimonBehavior.CurrentHawkmonMove == HawkmonHitParticleSystem.HawkmonMove.BeakPecker)
			{
				// Beak Pecker: picotea violento como carpintero con el pico.
				// 4 golpes a 0.05, 0.17, 0.29 y 0.41s de 0.5s.
				// Cabeza Y cuerpo bajan juntos en cada picotazo, alas atras.
				float angle = (p - 0.1f) * 13.09f + 1.571f;
				float sin = MathF.Sin(angle);
				float peck = MathUtils.Saturate(sin);
				float envelope = MathUtils.Saturate(p * 10f) * MathUtils.Saturate((1f - p) * 5f);
				head = new Vector2(-0.15f - peck * 0.55f * envelope, 0f);
				pitch = (-0.15f - peck * 0.35f) * envelope;
				hand1 = new Vector2(-0.4f + MathF.Cos(angle) * 0.25f * envelope, 0.75f);
				hand2 = new Vector2(-0.4f + MathF.Cos(angle) * 0.25f * envelope, -0.75f);
				leg1 = new Vector2(sin * 0.35f * envelope, 0.12f);
				leg2 = new Vector2(-sin * 0.35f * envelope, -0.12f);
				yOffset = Math.Abs(sin) * 0.03f * envelope;
			}
			else if (m_digimonBehavior.CurrentHawkmonMove == HawkmonHitParticleSystem.HawkmonMove.FeatherSlash)
			{
				// Feather Slash: la pluma de la CABEZA como boomerang.
				// Sale a 0.18s de 0.55s, p = 0.33. Mano sube a agarrarla, la tira,
				// y al final sube a atraparla cuando vuelve.
				if (p < 0.33f)
				{
					float t = p / 0.33f;
					hand1 = new Vector2(MathUtils.Lerp(0.2f, 2.7f, t), 0.25f);
					hand2 = new Vector2(-0.5f, -0.6f);
					head = new Vector2(MathUtils.Lerp(0f, 0.35f, t), 0f);
					pitch = MathUtils.Lerp(0f, 0.12f, t);
					yaw = MathUtils.Lerp(0f, -0.3f, t);
				}
				else if (p < 0.5f)
				{
					float t = (p - 0.33f) / 0.17f;
					hand1 = new Vector2(MathUtils.Lerp(2.7f, 1.55f, t), 0.2f);
					hand2 = new Vector2(-0.6f, -0.6f);
					head = new Vector2(MathUtils.Lerp(0.35f, -0.2f, t), 0f);
					pitch = MathUtils.Lerp(0.12f, -0.3f, t);
					yaw = MathUtils.Lerp(-0.3f, 0.35f, t);
					leg1 = new Vector2(0.45f, 0.12f);
					leg2 = new Vector2(-0.35f, -0.12f);
				}
				else
				{
					float t = (p - 0.5f) / 0.5f;
					hand1 = new Vector2(MathUtils.Lerp(1.55f, 2.3f, t), 0.25f);
					hand2 = new Vector2(MathUtils.Lerp(-0.6f, -0.2f, t), -0.5f);
					head = new Vector2(MathUtils.Lerp(-0.2f, 0.25f, t), 0f);
					pitch = MathUtils.Lerp(-0.3f, 0f, t);
					yaw = MathUtils.Lerp(0.35f, 0f, t);
				}
			}

			ApplyDigimonPoseSnap(hand1, hand2, leg1, leg2, head, pitch, yOffset, roll, yaw);
		}
		private void ApplyGabumonPose()
		{
			if (m_digimonBehavior == null) return;
			if (m_digimonBehavior.Type != DigimonType.Gabumon) return;
			if (m_digimonBehavior.CurrentGabumonMove == GabumonHitParticleSystem.GabumonMove.None) return;

			float p = m_digimonBehavior.GabumonMoveProgress;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = new Vector2(0.3f, 0.12f);
			Vector2 leg2 = new Vector2(-0.3f, -0.12f);
			Vector2 head = Vector2.Zero;
			float pitch = 0f;
			float yOffset = 0f;
			float roll = 0f;
			float yaw = 0f;

			if (m_digimonBehavior.CurrentGabumonMove == GabumonHitParticleSystem.GabumonMove.PetitFire)
			{
				// Petit Fire: chorro de llama azul de la BOCA. Sale a 0.18s de 0.55s, p = 0.33.
				// Dura mas que Baby Flame porque es chorro: carga, sopla sostenido, recupera.
				if (p < 0.33f)
				{
					float t = p / 0.33f;
					head = new Vector2(MathUtils.Lerp(0.1f, 0.5f, t), 0f);
					pitch = MathUtils.Lerp(0f, 0.2f, t);
					hand1 = new Vector2(MathUtils.Lerp(0f, -0.65f, t), 0.5f);
					hand2 = new Vector2(MathUtils.Lerp(0f, -0.65f, t), -0.5f);
					yOffset = MathUtils.Lerp(0f, -0.05f, t);
				}
				else if (p < 0.75f)
				{
					head = new Vector2(-0.4f + MathF.Sin(p * 45f) * 0.04f, 0f);
					pitch = -0.42f;
					hand1 = new Vector2(-0.75f, 0.55f);
					hand2 = new Vector2(-0.75f, -0.55f);
					leg1 = new Vector2(0.5f, 0.12f);
					leg2 = new Vector2(-0.4f, -0.12f);
				}
				else
				{
					float t = (p - 0.75f) / 0.25f;
					head = new Vector2(MathUtils.Lerp(-0.4f, -0.05f, t), 0f);
					pitch = MathUtils.Lerp(-0.42f, -0.05f, t);
					hand1 = new Vector2(MathUtils.Lerp(-0.75f, -0.1f, t), 0.45f);
					hand2 = new Vector2(MathUtils.Lerp(-0.75f, -0.1f, t), -0.45f);
				}
			}
			else if (m_digimonBehavior.CurrentGabumonMove == GabumonHitParticleSystem.GabumonMove.HornAttack)
			{
				// Horn Attack: embiste con el cuerno de la cabeza. Dash a 0.05s,
				// golpe a 0.20s de 0.45s, p = 0.44. Manos atras, manda el cuerno.
				if (p < 0.44f)
				{
					float t = p / 0.44f;
					float gallop = MathF.Sin(p * 25f);
					pitch = MathUtils.Lerp(-0.1f, -0.62f, t);
					head = new Vector2(MathUtils.Lerp(0.2f, -0.6f, t), 0f);
					hand1 = new Vector2(MathUtils.Lerp(0f, -0.85f, t), 0.45f);
					hand2 = new Vector2(MathUtils.Lerp(0f, -0.85f, t), -0.45f);
					leg1 = new Vector2(gallop * 0.55f, 0.12f);
					leg2 = new Vector2(-gallop * 0.55f, -0.12f);
					yOffset = -0.05f + Math.Abs(gallop) * 0.04f;
				}
				else
				{
					float t = (p - 0.44f) / 0.56f;
					// Despues de clavar el cuerno, levanta la cabeza.
					head = new Vector2(MathUtils.Lerp(-0.6f, 0.35f, MathUtils.Saturate(t * 2f)) + MathUtils.Lerp(0f, -0.35f, MathUtils.Saturate((t - 0.5f) * 2f)), 0f);
					pitch = MathUtils.Lerp(-0.62f, -0.05f, t);
					hand1 = new Vector2(MathUtils.Lerp(-0.85f, 0.1f, t), 0.4f);
					hand2 = new Vector2(MathUtils.Lerp(-0.85f, 0.1f, t), -0.4f);
					leg1 = new Vector2(MathUtils.Lerp(0.6f, 0.3f, t), 0.12f);
					leg2 = new Vector2(MathUtils.Lerp(-0.45f, -0.25f, t), -0.12f);
				}
			}

			ApplyDigimonPoseSnap(hand1, hand2, leg1, leg2, head, pitch, yOffset, roll, yaw);
		}
		// ===== ROCKET KNIGHT: poses por tecnica (1994 / 2010) =====
		// Mano 2 = espada (ahi dibuja el modelo el item activo). Mano 1 = libre.
		// Hand X positivo = adelante, X 1.57 = horizontal, X 3.14 = arriba de la cabeza,
		// X negativo = atras. Hand1 Y positivo = hacia afuera, Hand2 Y negativo = hacia afuera.
		// Cabeza: misma convencion que las poses Digimon, X negativo = agacha/adelante.
		private void ApplyRocketKnightPose()
		{
			if (m_rocketKnightBehavior == null) return;
			ComponentRocketKnightBehavior rk = m_rocketKnightBehavior;
			bool axel = rk.Type == ComponentRocketKnightBehavior.RocketKnightType.AxelGear;
			Vector3 velocity = this.m_componentCreature.ComponentBody.Velocity;

			Vector2 hand1 = m_targetHandAngles1;
			Vector2 hand2 = m_targetHandAngles2;
			Vector2 leg1 = m_targetLegAngles1;
			Vector2 leg2 = m_targetLegAngles2;
			Vector2 head = m_targetHeadAngles;
			bool snap = false;

			if (rk.IsRocketDashing)
			{
				// Rocket Burst: cuerpo inclinado en la direccion del vuelo, espada
				// adelante en linea con el cuerpo. Como el torso ya va inclinado,
				// la espada va en X 2.75 (arriba respecto al torso), no en 1.57.
				// Drill: roll continuo, el sacacorchos del 2010.
				float p = MathUtils.Clamp(rk.DashProgress, 0f, 1f);
				float settle = p < 0.75f ? 0f : (p - 0.75f) / 0.25f;
				settle *= settle;
				float dashPitch = -1.12f + MathUtils.Clamp(velocity.Y / 12f, -1f, 1f) * 0.55f;
				if (rk.IsDrillDive) dashPitch -= 0.2f;
				m_rkBodyPitchTarget = MathUtils.Lerp(dashPitch, rk.IsDrillDive ? -0.9f : -0.45f, settle);
				m_rkBodyRoll = rk.IsDrillDive ? p * 12.566f : MathF.Sin(p * 3.1416f) * 0.12f;
				m_rkBodyYOffsetTarget = 0.34f * (1f - settle * 0.5f);
				hand2 = new Vector2(2.75f, -0.08f);
				hand1 = new Vector2(0.15f, 0.55f);
				leg1 = new Vector2(-0.15f, 0.12f);
				leg2 = new Vector2(0.28f, -0.12f);
				head = new Vector2(0.35f, 0f);
				snap = true;
			}
			else if (rk.IsSpinning)
			{
				// Spin Attack 1994: rueda en el sitio, brazos en T, espada horizontal.
				// El golpe pega a p = 0.5 y el brazo ya va abierto desde el inicio.
				float p = MathUtils.Clamp(rk.SpinProgress, 0f, 1f);
				m_rkBodyYawOffset = (axel ? -12.566f : 12.566f) * p;
				m_rkBodyPitchTarget = -0.18f;
				m_rkBodyYOffsetTarget = 0.08f * MathF.Sin(p * 3.1416f);
				hand2 = new Vector2(1.57f, -1.25f);
				hand1 = new Vector2(1.57f, 1.25f);
				leg1 = new Vector2(0.45f, 0.1f);
				leg2 = new Vector2(-0.45f, -0.1f);
				head = new Vector2(-0.1f, 0f);
				snap = true;
			}
			else if (rk.IsWave)
			{
				// Burst Shot: windup con la espada arriba atras y el torso girado,
				// el haz sale a p = 0.4 con el corte ya cruzando el pecho.
				float p = MathUtils.Clamp(rk.WaveProgress, 0f, 1f);
				if (p < 0.4f)
				{
					float t = p / 0.4f;
					float e = 1f - (1f - t) * (1f - t);
					hand2 = new Vector2(MathUtils.Lerp(0.6f, -1.9f, e), MathUtils.Lerp(-0.35f, -0.95f, e));
					hand1 = new Vector2(MathUtils.Lerp(0.2f, 0.9f, e), 0.6f);
					m_rkBodyYawOffset = MathUtils.Lerp(0f, 0.38f, e);
					m_rkBodyPitchTarget = MathUtils.Lerp(-0.05f, -0.12f, e);
				}
				else
				{
					float t = (p - 0.4f) / 0.6f;
					float e = 1f - (1f - t) * (1f - t);
					hand2 = new Vector2(MathUtils.Lerp(1.35f, 0.55f, e), MathUtils.Lerp(-0.2f, 0.75f, e));
					hand1 = new Vector2(MathUtils.Lerp(0.9f, -0.4f, e), 0.65f);
					m_rkBodyYawOffset = MathUtils.Lerp(0.38f, -0.32f, e);
					m_rkBodyPitchTarget = MathUtils.Lerp(-0.12f, -0.28f, e);
				}
				leg1 = new Vector2(0.6f, 0.1f);
				leg2 = new Vector2(-0.35f, -0.1f);
				head = new Vector2(-0.2f, 0f);
				snap = true;
			}
			else if (rk.IsSliding)
			{
				// Slide kick de Axel: bajo, inclinado atras, una pierna adelante.
				float p = MathUtils.Clamp(rk.SlideProgress, 0f, 1f);
				float kick = MathUtils.Min(p * 3f, 1f);
				m_rkBodyPitchTarget = 0.52f;
				m_rkBodyYawOffset = -0.25f;
				m_rkBodyYOffsetTarget = -0.34f;
				leg1 = new Vector2(MathUtils.Lerp(0.4f, 1.45f, kick), 0.08f);
				leg2 = new Vector2(-0.55f, -0.1f);
				hand2 = new Vector2(-0.85f, -0.7f);
				hand1 = new Vector2(-0.35f, 0.8f);
				head = new Vector2(0.15f, 0f);
				snap = true;
			}
			else if (rk.IsTeleporting)
			{
				// Axel: se encoge girando y desaparece, aparece cortando.
				float p = MathUtils.Clamp(rk.TeleportProgress, 0f, 1f);
				if (p < 0.4f)
				{
					float t = p / 0.4f;
					m_rkBodyPitchTarget = MathUtils.Lerp(-0.1f, -0.55f, t);
					m_rkBodyYawOffset = t * 1.2f;
					m_rkBodyYOffsetTarget = -0.22f * t;
					hand1 = new Vector2(MathUtils.Lerp(0.6f, 1.2f, t), -0.8f);
					hand2 = new Vector2(MathUtils.Lerp(0.6f, 1.2f, t), 0.8f);
					leg1 = new Vector2(0.7f, 0.1f);
					leg2 = new Vector2(0.7f, -0.1f);
					head = new Vector2(-0.3f, 0f);
				}
				else
				{
					float t = (p - 0.4f) / 0.6f;
					float e = 1f - (1f - t) * (1f - t);
					m_rkBodyPitchTarget = -0.35f;
					m_rkBodyYawOffset = MathUtils.Lerp(0.45f, -0.3f, e);
					m_rkBodyYOffsetTarget = 0.05f;
					hand2 = new Vector2(MathUtils.Lerp(2.0f, 0.45f, e), MathUtils.Lerp(-1.1f, 0.8f, e));
					hand1 = new Vector2(-0.5f, 0.7f);
					leg1 = new Vector2(0.6f, 0.1f);
					leg2 = new Vector2(-0.35f, -0.1f);
					head = new Vector2(-0.2f, 0f);
				}
				snap = true;
			}
			else if (rk.IsVortex)
			{
				// Burst Vortex 2010: remolino en el sitio, brazos diagonales arriba.
				// Gira al reves que el Spin para que no se lean igual.
				float p = MathUtils.Clamp(rk.VortexProgress, 0f, 1f);
				m_rkBodyYawOffset = -9.425f * p;
				m_rkBodyPitchTarget = -0.32f;
				m_rkBodyYOffsetTarget = 0.12f * MathF.Sin(p * 3.1416f);
				hand2 = new Vector2(2.2f, -0.95f);
				hand1 = new Vector2(2.2f, 0.95f);
				leg1 = new Vector2(0.35f, 0.08f);
				leg2 = new Vector2(0.35f, -0.08f);
				head = new Vector2(-0.2f, 0f);
				snap = true;
			}
			else if (rk.IsBarrier)
			{
				// Barrera de Axel: brazos cruzados al frente, temblando.
				float p = MathUtils.Clamp(rk.BarrierProgress, 0f, 1f);
				float pulse = MathF.Sin(p * 18f) * 0.08f;
				m_rkBodyPitchTarget = -0.22f;
				m_rkBodyYOffsetTarget = -0.06f;
				hand1 = new Vector2(1.25f + pulse, -0.75f);
				hand2 = new Vector2(1.25f - pulse, 0.75f);
				leg1 = new Vector2(0.35f, 0.12f);
				leg2 = new Vector2(-0.35f, -0.12f);
				head = new Vector2(-0.3f, 0f);
				snap = true;
			}
			else if (rk.IsMissile)
			{
				// Misiles de Axel: salen de la armadura, el cuerpo retrocede.
				float p = MathUtils.Clamp(rk.MissileProgress, 0f, 1f);
				m_rkBodyPitchTarget = MathUtils.Lerp(0.38f, 0.05f, p);
				m_rkBodyYOffsetTarget = -0.05f;
				hand1 = new Vector2(-0.55f, 1.0f);
				hand2 = new Vector2(-0.55f, -1.0f);
				leg1 = new Vector2(0.4f, 0.12f);
				leg2 = new Vector2(-0.4f, -0.12f);
				head = new Vector2(0.25f, 0f);
				snap = true;
			}
			else if (rk.IsChargingRocket)
			{
				// Carga del jetpack: agachado, espada atras, temblor que crece
				// con la carga. Gold tiembla mas rapido y mas fuerte.
				float p = MathUtils.Clamp(rk.ChargeProgress, 0f, 1f);
				float crouch = MathUtils.Min(p * 3f, 1f);
				float shake = MathF.Sin(m_animationTime * (rk.IsGoldSparkster ? 85f : 65f))
						* (0.02f + 0.075f * p) * (rk.IsGoldSparkster ? 1.35f : 1f);
				m_rkBodyPitchTarget = MathUtils.Lerp(-0.08f, axel ? -0.5f : -0.42f, crouch);
				m_rkBodyYOffsetTarget = -0.18f * crouch;
				hand2 = new Vector2(MathUtils.Lerp(0.55f, -1.15f, crouch) + shake, -0.55f);
				hand1 = new Vector2(MathUtils.Lerp(0.2f, -0.55f, crouch) - shake, 0.65f);
				leg1 = new Vector2(0.55f * crouch, 0.12f);
				leg2 = new Vector2(-0.45f * crouch, -0.12f);
				head = new Vector2(-0.25f, 0f);
				snap = true;
			}
			else if (rk.IsRecovering)
			{
				// Despues del rocket queda vendido: brazos caidos, mareado.
				float p = MathUtils.Clamp(rk.RecoverProgress, 0f, 1f);
				float wobble = MathF.Sin(m_animationTime * 10f) * (1f - p) * 0.15f;
				m_rkBodyPitchTarget = MathUtils.Lerp(0.42f, -0.05f, p);
				m_rkBodyYawOffset = MathF.Sin(p * 6.283f) * (1f - p) * 0.18f;
				m_rkBodyYOffsetTarget = MathUtils.Lerp(0.1f, -0.12f, MathF.Sin(p * 3.1416f));
				hand1 = new Vector2(MathUtils.Lerp(-0.7f, 0.15f, p), 0.75f);
				hand2 = new Vector2(MathUtils.Lerp(-0.7f, 0.15f, p), -0.75f);
				leg1 = new Vector2(0.3f + wobble, 0.12f);
				leg2 = new Vector2(-0.2f - wobble, -0.12f);
				head = new Vector2(MathUtils.Lerp(0.4f, 0f, p), 0f);
				snap = true;
			}
			else
			{
				// Sin tecnica del behavior: caminata, idle y punch normales.
				// No se escribe ningun target. Solo se limpia la salida de la
				// tecnica anterior para que no arrastre la pose caminando.
				if (m_rkWasPosing)
				{
					m_rkWasPosing = false;
					m_rkBodyPitch = 0f;
					m_rkBodyYOffset = 0f;
					this.m_handAngles1 = m_targetHandAngles1;
					this.m_handAngles2 = m_targetHandAngles2;
					this.m_legAngles1 = m_targetLegAngles1;
					this.m_legAngles2 = m_targetLegAngles2;
					this.m_headAngles = m_targetHeadAngles;
				}
				return;
			}

			m_targetHandAngles1 = hand1;
			m_targetHandAngles2 = hand2;
			m_targetLegAngles1 = leg1;
			m_targetLegAngles2 = leg2;
			m_targetHeadAngles = head;
			if (snap)
			{
				this.m_handAngles1 = hand1;
				this.m_handAngles2 = hand2;
				this.m_legAngles1 = leg1;
				this.m_legAngles2 = leg2;
				this.m_headAngles = head;
			}
			m_rkWasPosing = true;
		}
	}
}
