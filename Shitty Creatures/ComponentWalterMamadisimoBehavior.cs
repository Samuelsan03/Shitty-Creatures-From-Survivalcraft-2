using System;
using System.Collections.Generic;
using Engine;
using Engine.Graphics;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentWalterMamadisimoBehavior : ComponentBehavior, IUpdateable, IDrawable
	{
		public enum WalterPhase
		{
			Consciente,
			Fermentando,
			Mamadisimo,
			Agotado
		}

		public enum WalterAttack
		{
			Ninguno,
			AbrazoDeCuajo,
			TosDeChernobil,
			SaltoDeLaAlianza
		}

		public enum WalterAttackStage
		{
			Ninguna,
			Avisando,
			Ejecutando
		}

		public override float ImportanceLevel
		{
			get { return 0f; }
		}

		public UpdateOrder UpdateOrder
		{
			get { return UpdateOrder.Default; }
		}

		public int[] DrawOrders
		{
			get { return new int[] { 1100 }; }
		}

		public override string DebugInfo
		{
			get { return "Walter " + this.m_phase + " " + this.m_attack + " " + this.m_stage; }
		}

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			this.m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
			this.m_subsystemBodies = base.Project.FindSubsystem<SubsystemBodies>(true);
			this.m_subsystemCreatureSpawn = base.Project.FindSubsystem<SubsystemCreatureSpawn>(true);
			this.m_componentCreature = base.Entity.FindComponent<ComponentCreature>(true);
			this.m_componentBody = base.Entity.FindComponent<ComponentBody>(true);
			this.m_componentHealth = base.Entity.FindComponent<ComponentHealth>(true);
			this.m_componentChaseBehavior = base.Entity.FindComponent<ComponentChaseBehavior>();
			this.m_componentLocomotion = base.Entity.FindComponent<ComponentLocomotion>();
			this.m_componentCreatureModel = base.Entity.FindComponent<ComponentCreatureModel>();
			this.m_componentCreatureSounds = base.Entity.FindComponent<ComponentCreatureSounds>();
			this.m_memoryDuration = valuesDictionary.GetValue<float>("MemoryDuration", 25f);
			this.m_auraRange = valuesDictionary.GetValue<float>("AuraRange", 8f);
			this.m_allyHealPerSecond = valuesDictionary.GetValue<float>("AllyHealPerSecond", 0.005f);
			this.m_radiationDamagePerSecond = valuesDictionary.GetValue<float>("RadiationDamagePerSecond", 0.008f);
			this.m_fermentingHealth = valuesDictionary.GetValue<float>("FermentingHealth", 0.66f);
			this.m_overgrownHealth = valuesDictionary.GetValue<float>("OvergrownHealth", 0.33f);
			this.m_coughRange = valuesDictionary.GetValue<float>("CoughRange", 9f);
			this.m_coughDamage = valuesDictionary.GetValue<float>("CoughDamage", 0.02f);
			this.m_coughCooldownDuration = valuesDictionary.GetValue<float>("CoughCooldown", 9f);
			this.m_grabRange = valuesDictionary.GetValue<float>("GrabRange", 2.7f);
			this.m_grabDamage = valuesDictionary.GetValue<float>("GrabDamage", 0.03f);
			this.m_grabCooldownDuration = valuesDictionary.GetValue<float>("GrabCooldown", 14f);
			this.m_leapDamage = valuesDictionary.GetValue<float>("LeapDamage", 0.025f);
			this.m_leapCooldownDuration = valuesDictionary.GetValue<float>("LeapCooldown", 12f);
			this.m_exhaustedDuration = valuesDictionary.GetValue<float>("ExhaustedDuration", 3f);
			ComponentHealth componentHealth = this.m_componentHealth;
			componentHealth.Injured = (Action<Injury>)Delegate.Combine(componentHealth.Injured, new Action<Injury>(delegate (Injury injury)
			{
				if (injury == null || injury.Attacker == null || injury.Attacker == this.m_componentCreature)
				{
					return;
				}
				if (this.IsAlianza(injury.Attacker))
				{
					return;
				}
				this.m_target = injury.Attacker;
				this.m_memoryTime = this.m_memoryDuration;
				this.m_provocationStacks = Math.Min(this.m_provocationStacks + 1, 5);
			}));
			this.m_auraParticleSystem = new WalterMamadisimoParticleSystem(WalterMamadisimoParticleSystem.ParticleKind.Leche, this.m_componentBody.Position, this.m_componentBody.BoundingBox, Vector3.Zero, -1f);
			this.m_subsystemParticles.AddParticleSystem(this.m_auraParticleSystem, false);
		}

		public override void OnEntityRemoved()
		{
			if (this.m_auraParticleSystem != null)
			{
				this.m_auraParticleSystem.IsStopped = true;
			}
			base.OnEntityRemoved();
		}

		public virtual void Update(float dt)
		{
			this.m_lastDt = dt;
			if (this.m_componentCreature == null || this.m_componentHealth.Health <= 0f)
			{
				if (this.m_auraParticleSystem != null)
				{
					this.m_auraParticleSystem.IsStopped = true;
				}
				this.m_target = null;
				this.UpdateRadiationExposure(dt);
				this.EndAttack();
				return;
			}
			this.m_coughCooldownTime = MathUtils.Max(0f, this.m_coughCooldownTime - dt);
			this.m_grabCooldownTime = MathUtils.Max(0f, this.m_grabCooldownTime - dt);
			this.m_leapCooldownTime = MathUtils.Max(0f, this.m_leapCooldownTime - dt);
			this.m_exhaustedTime = MathUtils.Max(0f, this.m_exhaustedTime - dt);
			this.m_coughAnimationTime = MathUtils.Max(0f, this.m_coughAnimationTime - dt);
			this.m_landAnimationTime = MathUtils.Max(0f, this.m_landAnimationTime - dt);
			this.m_phaseAnimationTime = MathUtils.Max(0f, this.m_phaseAnimationTime - dt);
			this.UpdatePhase();
			this.UpdateTarget(dt);
			this.UpdateAura(dt);
			this.UpdateRadiationExposure(dt);
			if (this.m_attack != WalterAttack.Ninguno)
			{
				this.UpdateAttack(dt);
			}
			else
			{
				this.m_decisionTime -= dt;
				if (this.m_decisionTime <= 0f)
				{
					this.m_decisionTime = 0.2f;
					this.DecideAttack();
				}
			}
		}

		public void UpdatePhase()
		{
			WalterPhase newPhase;
			if (this.m_exhaustedTime > 0f)
			{
				newPhase = WalterPhase.Agotado;
			}
			else if (this.m_componentHealth.Health <= this.m_overgrownHealth)
			{
				newPhase = WalterPhase.Mamadisimo;
			}
			else if (this.m_componentHealth.Health <= this.m_fermentingHealth)
			{
				newPhase = WalterPhase.Fermentando;
			}
			else
			{
				newPhase = WalterPhase.Consciente;
			}
			if (newPhase != this.m_phase)
			{
				bool moreSevere = (newPhase == WalterPhase.Fermentando && this.m_phase == WalterPhase.Consciente) || (newPhase == WalterPhase.Mamadisimo && (this.m_phase == WalterPhase.Consciente || this.m_phase == WalterPhase.Fermentando));
				this.m_phase = newPhase;
				if (moreSevere)
				{
					this.m_phaseAnimationTime = 0.7f;
					this.SpawnBurst(WalterMamadisimoParticleSystem.ParticleKind.Radiacion, this.GetCreatureBox(this.m_componentCreature, 0.35f), Vector3.Zero, 0.9f);
					this.PlayAttackSound();
				}
			}
		}

		public void UpdateTarget(float dt)
		{
			if (this.m_componentChaseBehavior != null && this.IsValidCreatureTarget(this.m_componentChaseBehavior.Target))
			{
				if (this.m_target != this.m_componentChaseBehavior.Target)
				{
					this.m_target = this.m_componentChaseBehavior.Target;
					this.m_provocationStacks = Math.Max(this.m_provocationStacks, 1);
				}
				this.m_memoryTime = MathUtils.Max(this.m_memoryTime, 5f);
			}
			if (this.m_target == null)
			{
				return;
			}
			if (!this.IsValidCreatureTarget(this.m_target))
			{
				this.ClearTarget();
				return;
			}
			float distance = Vector3.Distance(this.m_componentBody.Position, this.m_target.ComponentBody.Position);
			if (distance > 45f)
			{
				this.ClearTarget();
				return;
			}
			if (distance > this.GetAuraRange())
			{
				this.m_memoryTime -= dt;
				if (this.m_memoryTime <= 0f)
				{
					this.ClearTarget();
					this.SpawnBurst(WalterMamadisimoParticleSystem.ParticleKind.Leche, this.GetCreatureBox(this.m_componentCreature, 0.25f), Vector3.Zero, 0.7f);
					this.PlayIdleSound();
				}
			}
		}

		public void ClearTarget()
		{
			this.m_target = null;
			this.m_memoryTime = 0f;
			this.m_provocationStacks = 0;
		}

		public void UpdateAura(float dt)
		{
			float range = this.GetAuraRange();
			if (range <= 0f || this.m_phase == WalterPhase.Agotado)
			{
				if (this.m_auraParticleSystem != null)
				{
					this.m_auraParticleSystem.IsStopped = true;
				}
				return;
			}
			if (this.m_auraParticleSystem != null)
			{
				if (!this.m_subsystemParticles.ContainsParticleSystem(this.m_auraParticleSystem))
				{
					this.m_subsystemParticles.AddParticleSystem(this.m_auraParticleSystem, false);
				}
				this.m_auraParticleSystem.IsStopped = false;
				this.m_auraParticleSystem.Kind = (this.m_phase == WalterPhase.Consciente) ? WalterMamadisimoParticleSystem.ParticleKind.Leche : WalterMamadisimoParticleSystem.ParticleKind.Radiacion;
				this.m_auraParticleSystem.Position = this.m_componentBody.Position;
				BoundingBox box = this.m_componentBody.BoundingBox;
				float expand = range * 0.55f;
				this.m_auraParticleSystem.BoundingBox = new BoundingBox(box.Min - new Vector3(expand, 0f, expand), box.Max + new Vector3(expand, 0.4f, expand));
			}
			this.m_auraTickTime -= dt;
			if (this.m_auraTickTime > 0f)
			{
				return;
			}
			this.m_auraTickTime = 1f;
			float healMultiplier = 0.6f;
			float radiationMultiplier = 0f;
			if (this.m_phase == WalterPhase.Fermentando)
			{
				healMultiplier = 1f;
				radiationMultiplier = 1f;
			}
			else if (this.m_phase == WalterPhase.Mamadisimo)
			{
				healMultiplier = 1.5f;
				radiationMultiplier = 1.8f;
			}
			foreach (ComponentCreature creature in this.m_subsystemCreatureSpawn.Creatures)
			{
				if (creature == null || creature == this.m_componentCreature || creature.ComponentBody == null || creature.ComponentHealth == null)
				{
					continue;
				}
				if (creature.ComponentHealth.Health <= 0f || !this.IsAlianza(creature))
				{
					continue;
				}
				if (Vector3.Distance(this.m_componentBody.Position, creature.ComponentBody.Position) <= range)
				{
					creature.ComponentHealth.Heal(this.m_allyHealPerSecond * healMultiplier);
				}
			}
			if (radiationMultiplier > 0f && this.IsValidCreatureTarget(this.m_target))
			{
				if (Vector3.Distance(this.m_componentBody.Position, this.m_target.ComponentBody.Position) <= range)
				{
					float amount = this.m_radiationDamagePerSecond * radiationMultiplier * (1f + 0.12f * (float)this.m_provocationStacks);
					this.m_target.ComponentHealth.Injure(amount, this.m_componentCreature, false, LanguageControl.Get("ComponentWalterMamadisimoBehavior", 1));
				}
			}
		}

		public void UpdateRadiationExposure(float dt)
		{
			this.m_radiationMessageCooldownTime = MathUtils.Max(0f, this.m_radiationMessageCooldownTime - dt);
			ComponentPlayer player = null;
			float targetFactor = 0f;
			float range = this.GetAuraRange();
			if ((this.m_phase == WalterPhase.Fermentando || this.m_phase == WalterPhase.Mamadisimo) && range > 0f && this.IsValidCreatureTarget(this.m_target))
			{
				float distance = Vector3.Distance(this.m_componentBody.Position, this.m_target.ComponentBody.Position);
				if (distance <= range)
				{
					player = this.m_target.Entity.FindComponent<ComponentPlayer>();
					if (player != null)
					{
						float closeness = MathUtils.Saturate(1f - distance / range);
						float phaseFactor = (this.m_phase == WalterPhase.Mamadisimo) ? 0.34f : 0.22f;
						targetFactor = phaseFactor * (0.5f + 0.5f * closeness);
					}
				}
			}
			if (player != null)
			{
				this.m_exposedPlayer = player;
			}
			this.m_radiationExposureFactor = MathUtils.Saturate(this.m_radiationExposureFactor + 2f * dt * (targetFactor - this.m_radiationExposureFactor));
			if (this.m_exposedPlayer == null)
			{
				this.m_wasPlayerExposed = false;
				return;
			}
			if (targetFactor > 0f && !this.m_wasPlayerExposed && this.m_radiationMessageCooldownTime <= 0f && this.m_exposedPlayer.ComponentGui != null)
			{
				this.m_exposedPlayer.ComponentGui.DisplaySmallMessage(LanguageControl.Get("ComponentWalterMamadisimoBehavior", 4), new Color(120, 255, 80), true, false);
				this.m_radiationMessageCooldownTime = 8f;
			}
			this.m_wasPlayerExposed = targetFactor > 0f;
			if (this.m_radiationExposureFactor > 0.01f && this.m_exposedPlayer.ComponentScreenOverlays != null)
			{
				this.m_exposedPlayer.ComponentScreenOverlays.FloatingMessage = LanguageControl.Get("ComponentWalterMamadisimoBehavior", 5);
				this.m_exposedPlayer.ComponentScreenOverlays.FloatingMessageFactor = MathUtils.Saturate(4f * (this.m_radiationExposureFactor - 0.1f));
			}
			if (targetFactor <= 0f && this.m_radiationExposureFactor <= 0.01f)
			{
				this.m_radiationExposureFactor = 0f;
				this.m_exposedPlayer = null;
			}
		}

		public void Draw(Camera camera, int drawOrder)
		{
			if (this.m_exposedPlayer == null || this.m_radiationExposureFactor <= 0.01f || this.m_exposedPlayer.GameWidget != camera.GameWidget)
			{
				return;
			}
			Vector2 viewportSize = camera.ViewportSize;
			Vector2 vector = new Vector2(0f, 0f);
			Vector2 vector2 = new Vector2(viewportSize.X, 0f);
			Vector2 vector3 = new Vector2(viewportSize.X, viewportSize.Y);
			Vector2 vector4 = new Vector2(0f, viewportSize.Y);
			Vector2 p = new Vector2(viewportSize.X / 2f, viewportSize.Y / 2f);
			Color color = new Color(120, 255, 80);
			Color outerColor = color * MathUtils.Saturate(2f * this.m_radiationExposureFactor);
			Color innerColor = color * this.m_radiationExposureFactor;
			FlatBatch2D flatBatch2D = this.m_primitivesRenderer2D.FlatBatch(0, DepthStencilState.None, null, BlendState.AlphaBlend);
			int count = flatBatch2D.TriangleVertices.Count;
			flatBatch2D.QueueTriangle(vector, vector2, p, 0f, outerColor, outerColor, innerColor);
			flatBatch2D.QueueTriangle(vector2, vector3, p, 0f, outerColor, outerColor, innerColor);
			flatBatch2D.QueueTriangle(vector3, vector4, p, 0f, outerColor, outerColor, innerColor);
			flatBatch2D.QueueTriangle(vector4, vector, p, 0f, outerColor, outerColor, innerColor);
			flatBatch2D.TransformTriangles(camera.ViewportMatrix, count, -1);
			flatBatch2D.Flush(true);
		}

		public bool AnimateMechanics()
		{
			if (this.m_humanModel == null || this.m_componentHealth == null || this.m_componentHealth.Health <= 0f || this.m_humanModel.m_lieDownFactorModel > 0f)
			{
				this.m_animPoseActive = false;
				this.m_animRecoverTime = 0f;
				return false;
			}
			if (this.m_humanModel.m_bodyBone == null || this.m_humanModel.m_hand1Bone == null || this.m_humanModel.m_hand2Bone == null)
			{
				return false;
			}
			Vector2 targetHand1 = Vector2.Zero;
			Vector2 targetHand2 = Vector2.Zero;
			float targetDip = 0f;
			bool active = true;
			if (this.m_attack == WalterAttack.AbrazoDeCuajo && this.m_stage == WalterAttackStage.Avisando)
			{
				float charge = MathUtils.Saturate(1f - this.m_attackTime / 0.55f);
				float x = MathUtils.Lerp(0.35f, 1.15f, charge);
				float y = MathUtils.Lerp(0.25f, 0.9f, charge);
				targetHand1 = new Vector2(x, y);
				targetHand2 = new Vector2(x, -y);
			}
			else if (this.m_attack == WalterAttack.AbrazoDeCuajo && this.m_stage == WalterAttackStage.Ejecutando)
			{
				float squeeze = MathF.Sin(this.m_attackTime * 14f);
				float x = 1.4f + 0.12f * squeeze;
				float y = -0.5f - 0.18f * squeeze;
				targetHand1 = new Vector2(x, y);
				targetHand2 = new Vector2(x, -y);
			}
			else if (this.m_attack == WalterAttack.TosDeChernobil && this.m_stage == WalterAttackStage.Avisando)
			{
				float charge = MathUtils.Saturate(1f - this.m_attackTime / 0.85f);
				float x = MathUtils.Lerp(0.1f, -0.7f, charge);
				float y = MathUtils.Lerp(0.15f, 0.4f, charge);
				targetHand1 = new Vector2(x, y);
				targetHand2 = new Vector2(x, -y);
				targetDip = -0.08f * charge;
			}
			else if (this.m_attack == WalterAttack.SaltoDeLaAlianza && this.m_stage == WalterAttackStage.Avisando)
			{
				float charge = MathUtils.Saturate(1f - this.m_attackTime / 0.7f);
				float x = MathUtils.Lerp(0.1f, -0.95f, charge);
				float y = MathUtils.Lerp(0.15f, 0.55f, charge);
				targetHand1 = new Vector2(x, y);
				targetHand2 = new Vector2(x, -y);
				targetDip = -0.22f * charge;
			}
			else if (this.m_attack == WalterAttack.SaltoDeLaAlianza && this.m_stage == WalterAttackStage.Ejecutando)
			{
				targetHand1 = new Vector2(2.55f, 0.65f);
				targetHand2 = new Vector2(2.55f, -0.65f);
			}
			else if (this.m_coughAnimationTime > 0f)
			{
				float progress = MathUtils.Saturate(1f - this.m_coughAnimationTime / 0.5f);
				float x;
				if (progress < 0.35f)
				{
					x = MathUtils.Lerp(-0.7f, 1.85f, progress / 0.35f);
				}
				else
				{
					x = MathUtils.Lerp(1.85f, 0.2f, (progress - 0.35f) / 0.65f);
				}
				targetHand1 = new Vector2(x, -0.25f);
				targetHand2 = new Vector2(x, 0.25f);
			}
			else if (this.m_landAnimationTime > 0f)
			{
				float progress = MathUtils.Saturate(1f - this.m_landAnimationTime / 0.6f);
				float x = MathUtils.Lerp(2.2f, 0.55f, progress);
				targetHand1 = new Vector2(x, 0.8f);
				targetHand2 = new Vector2(x, -0.8f);
				targetDip = -0.28f * MathF.Sin(progress * 3.1415927f);
			}
			else if (this.m_phaseAnimationTime > 0f)
			{
				float progress = MathUtils.Saturate(1f - this.m_phaseAnimationTime / 0.7f);
				float curve = MathF.Sin(progress * 3.1415927f);
				targetHand1 = new Vector2(2.75f * curve, 1f * curve);
				targetHand2 = new Vector2(2.75f * curve, -1f * curve);
			}
			else if (this.m_phase == WalterPhase.Agotado)
			{
				targetHand1 = new Vector2(-0.35f, 0.25f);
				targetHand2 = new Vector2(-0.35f, -0.25f);
				targetDip = -0.12f;
			}
			else
			{
				active = false;
			}
			if (!active && !this.m_animPoseActive && this.m_animRecoverTime <= 0f)
			{
				return false;
			}
			this.m_humanModel.AnimateCreatureFallback();
			float dt = (this.m_lastDt > 0f) ? this.m_lastDt : 0.016f;
			if (active)
			{
				if (!this.m_animPoseActive)
				{
					this.m_animHand1 = this.m_humanModel.m_handAngles1;
					this.m_animHand2 = this.m_humanModel.m_handAngles2;
					this.m_animBodyDip = 0f;
				}
				this.m_animPoseActive = true;
				this.m_animRecoverTime = 0.25f;
			}
			else
			{
				this.m_animPoseActive = false;
				this.m_animRecoverTime -= dt;
				targetHand1 = this.m_humanModel.m_handAngles1;
				targetHand2 = this.m_humanModel.m_handAngles2;
				targetDip = 0f;
			}
			float blend = MathUtils.Min(14f * dt, 1f);
			this.m_animHand1 += blend * (targetHand1 - this.m_animHand1);
			this.m_animHand2 += blend * (targetHand2 - this.m_animHand2);
			this.m_animBodyDip += blend * (targetDip - this.m_animBodyDip);
			this.m_humanModel.SetBoneTransform(this.m_humanModel.m_hand1Bone.Index, new Matrix?(Matrix.CreateRotationY(this.m_animHand1.Y) * Matrix.CreateRotationX(this.m_animHand1.X)));
			this.m_humanModel.SetBoneTransform(this.m_humanModel.m_hand2Bone.Index, new Matrix?(Matrix.CreateRotationY(this.m_animHand2.Y) * Matrix.CreateRotationX(this.m_animHand2.X)));
			if (MathF.Abs(this.m_animBodyDip) > 0.001f)
			{
				Vector3 position = this.m_componentBody.Position;
				position.Y += this.m_humanModel.Bob;
				position.Y -= MathUtils.Lerp(0f, 0.7f, MathUtils.Sigmoid(this.m_componentBody.CrouchFactor, 4f));
				position.Y += this.m_animBodyDip;
				float yaw = this.m_componentBody.Rotation.ToYawPitchRoll().X + this.m_humanModel.m_headingOffset;
				this.m_humanModel.SetBoneTransform(this.m_humanModel.m_bodyBone.Index, new Matrix?(Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(position)));
			}
			return true;
		}

		public void DecideAttack()
		{
			if (!this.IsValidCreatureTarget(this.m_target) || this.m_phase == WalterPhase.Agotado)
			{
				return;
			}
			Vector3 toTarget = this.m_target.ComponentBody.Position - this.m_componentBody.Position;
			float distance = toTarget.Length();
			Vector3 direction = this.HorizontalNormalize(toTarget, this.GetForward());
			float frontDot = Vector3.Dot(this.GetForward(), direction);
			if (this.m_grabCooldownTime <= 0f && this.m_phase != WalterPhase.Mamadisimo && distance >= 1.1f && distance <= this.m_grabRange && frontDot > 0.25f)
			{
				this.StartAttack(WalterAttack.AbrazoDeCuajo, 0.55f, direction);
				return;
			}
			Vector3 leapDestination;
			if (this.m_leapCooldownTime <= 0f && this.TryGetLeapDestination(distance, out leapDestination))
			{
				this.m_leapDestination = leapDestination;
				this.StartAttack(WalterAttack.SaltoDeLaAlianza, 0.7f, direction);
				return;
			}
			if (this.m_coughCooldownTime <= 0f && distance >= 3.5f && distance <= this.m_coughRange && frontDot > 0.5f)
			{
				this.StartAttack(WalterAttack.TosDeChernobil, 0.85f, direction);
			}
		}

		public bool TryGetLeapDestination(float targetDistance, out Vector3 destination)
		{
			ComponentCreature nearestAlly = null;
			float nearestAllyToTarget = float.MaxValue;
			foreach (ComponentCreature creature in this.m_subsystemCreatureSpawn.Creatures)
			{
				if (creature == null || creature == this.m_componentCreature || creature.ComponentBody == null || creature.ComponentHealth == null)
				{
					continue;
				}
				if (creature.ComponentHealth.Health <= 0f || !this.IsAlianza(creature))
				{
					continue;
				}
				float allyToTarget = Vector3.Distance(creature.ComponentBody.Position, this.m_target.ComponentBody.Position);
				float walterToAlly = Vector3.Distance(this.m_componentBody.Position, creature.ComponentBody.Position);
				if (allyToTarget <= 5f && walterToAlly >= 6f && walterToAlly <= 15f && allyToTarget < nearestAllyToTarget)
				{
					nearestAlly = creature;
					nearestAllyToTarget = allyToTarget;
				}
			}
			if (nearestAlly != null)
			{
				Vector3 away = this.HorizontalNormalize(nearestAlly.ComponentBody.Position - this.m_target.ComponentBody.Position, this.GetForward());
				destination = nearestAlly.ComponentBody.Position + away * 1.6f;
				return true;
			}
			if (this.m_phase == WalterPhase.Mamadisimo && targetDistance >= 9f && targetDistance <= 16f)
			{
				Vector3 awayFromWalter = this.HorizontalNormalize(this.m_target.ComponentBody.Position - this.m_componentBody.Position, this.GetForward());
				float fleeSpeed = Vector3.Dot(this.m_target.ComponentBody.Velocity, awayFromWalter);
				if (fleeSpeed > 2f)
				{
					destination = this.m_target.ComponentBody.Position + this.m_target.ComponentBody.Velocity * 0.55f;
					destination.Y = this.m_target.ComponentBody.Position.Y;
					return true;
				}
			}
			destination = Vector3.Zero;
			return false;
		}

		public void StartAttack(WalterAttack attack, float telegraphTime, Vector3 direction)
		{
			this.m_attack = attack;
			this.m_stage = WalterAttackStage.Avisando;
			this.m_attackTime = telegraphTime;
			this.m_attackDirection = this.HorizontalNormalize(direction, this.GetForward());
			if (attack == WalterAttack.AbrazoDeCuajo)
			{
				this.SpawnBurst(WalterMamadisimoParticleSystem.ParticleKind.Cuajo, this.GetCreatureBox(this.m_componentCreature, 0.35f), Vector3.Zero, telegraphTime);
			}
			else if (attack == WalterAttack.SaltoDeLaAlianza)
			{
				this.SpawnBurst(WalterMamadisimoParticleSystem.ParticleKind.Aterrizaje, this.GetFeetBox(1.6f), Vector3.Zero, telegraphTime);
			}
			else
			{
				this.SpawnBurst(WalterMamadisimoParticleSystem.ParticleKind.Leche, this.GetCreatureBox(this.m_componentCreature, 0.2f), Vector3.Zero, telegraphTime);
			}
			this.PlayIdleSound();
		}

		public void UpdateAttack(float dt)
		{
			this.m_attackTime -= dt;
			if (this.m_stage == WalterAttackStage.Avisando)
			{
				this.DampHorizontalVelocity(dt);
				if (this.m_attack == WalterAttack.SaltoDeLaAlianza && this.m_componentLocomotion != null)
				{
					this.m_componentLocomotion.WalkOrder = null;
					this.m_componentLocomotion.JumpOrder = 0f;
				}
				if (!this.IsValidCreatureTarget(this.m_target))
				{
					this.CancelAttack();
					return;
				}
				if (this.m_attackTime <= 0f)
				{
					this.ExecuteAttack();
				}
				return;
			}
			if (this.m_stage == WalterAttackStage.Ejecutando)
			{
				if (this.m_attack == WalterAttack.AbrazoDeCuajo)
				{
					this.UpdateGrab(dt);
				}
				else if (this.m_attack == WalterAttack.SaltoDeLaAlianza)
				{
					this.UpdateLeap();
				}
				else
				{
					this.EndAttack();
				}
			}
		}

		public void ExecuteAttack()
		{
			if (this.m_attack == WalterAttack.TosDeChernobil)
			{
				this.ExecuteCough();
				this.m_coughAnimationTime = 0.5f;
				this.m_coughCooldownTime = this.m_coughCooldownDuration * this.GetCooldownMultiplier() * (1f - 0.05f * (float)this.m_provocationStacks);
				this.EndAttack();
			}
			else if (this.m_attack == WalterAttack.AbrazoDeCuajo)
			{
				Vector3 toTarget = this.m_target.ComponentBody.Position - this.m_componentBody.Position;
				float distance = toTarget.Length();
				float frontDot = Vector3.Dot(this.GetForward(), this.HorizontalNormalize(toTarget, this.GetForward()));
				if (distance > this.m_grabRange + 0.9f || frontDot < 0f)
				{
					this.CancelAttack();
					return;
				}
				this.m_stage = WalterAttackStage.Ejecutando;
				this.m_attackTime = this.m_grabDuration;
				this.m_grabStartHealth = this.m_componentHealth.Health;
				this.m_grabTickTime = 0f;
				this.SpawnBurst(WalterMamadisimoParticleSystem.ParticleKind.Cuajo, this.GetCreatureBox(this.m_target, 0.3f), Vector3.Zero, this.m_grabDuration);
				this.PlayAttackSound();
			}
			else if (this.m_attack == WalterAttack.SaltoDeLaAlianza)
			{
				this.ExecuteLeap();
			}
		}

		public void ExecuteCough()
		{
			Vector3 eye = this.GetEyePosition();
			Vector3 direction = this.m_attackDirection;
			this.SpawnBurst(WalterMamadisimoParticleSystem.ParticleKind.Tos, this.GetPointBox(eye + direction * 0.7f, 0.35f), direction, 0.65f);
			this.PlayAttackSound();
			List<ComponentCreature> hits = new List<ComponentCreature>();
			List<float> falloffs = new List<float>();
			this.m_bodies.Clear();
			this.m_subsystemBodies.FindBodiesAroundPoint(new Vector2(this.m_componentBody.Position.X, this.m_componentBody.Position.Z), this.m_coughRange, this.m_bodies);
			for (int i = 0; i < this.m_bodies.Count; i++)
			{
				ComponentBody body = this.m_bodies[i];
				if (body == null || body.ParentBody != null)
				{
					continue;
				}
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (!this.IsValidCreatureTarget(creature))
				{
					continue;
				}
				Vector3 toCreature = creature.ComponentBody.Position - eye;
				float distance = toCreature.Length();
				if (distance > this.m_coughRange || MathF.Abs(toCreature.Y) > 3f)
				{
					continue;
				}
				float dot = Vector3.Dot(this.HorizontalNormalize(toCreature, direction), direction);
				if (dot < 0.62f)
				{
					continue;
				}
				hits.Add(creature);
				falloffs.Add(1f - 0.5f * distance / this.m_coughRange);
			}
			for (int i = 0; i < hits.Count; i++)
			{
				hits[i].ComponentBody.ApplyImpulse(direction * 5f + Vector3.UnitY * 2.2f);
				hits[i].ComponentHealth.Injure(this.m_coughDamage * falloffs[i], this.m_componentCreature, false, LanguageControl.Get("ComponentWalterMamadisimoBehavior", 0));
			}
		}

		public void ExecuteLeap()
		{
			Vector3 delta = this.m_leapDestination - this.m_componentBody.Position;
			float horizontalDistance = MathF.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
			if (horizontalDistance < 3f)
			{
				this.CancelAttack();
				return;
			}
			float flightTime = MathUtils.Max(0.65f, MathUtils.Min(1.15f, horizontalDistance / 11f));
			Vector3 velocity = new Vector3(delta.X / flightTime, delta.Y / flightTime + 5f * flightTime, delta.Z / flightTime);
			ComponentLocomotion locomotion = this.m_componentLocomotion;
			bool canJump = locomotion != null && locomotion.JumpSpeed > 0f && locomotion.LadderValue == null && locomotion.StunTime <= 0f && !locomotion.DisableInputMovement && (this.m_componentBody.StandingOnValue != null || this.m_componentBody.ImmersionFactor > 0.5f);
			if (canJump)
			{
				float jumpSpeed = locomotion.JumpSpeed;
				float discriminant = jumpSpeed * jumpSpeed - 20f * delta.Y;
				if (discriminant >= 0f)
				{
					flightTime = (jumpSpeed + MathF.Sqrt(discriminant)) / 10f;
					velocity = new Vector3(delta.X / flightTime, 0f, delta.Z / flightTime);
					locomotion.WalkOrder = null;
					locomotion.JumpOrder = 1f;
				}
			}
			this.m_componentBody.Velocity = velocity;
			this.m_stage = WalterAttackStage.Ejecutando;
			this.m_attackTime = MathUtils.Max(1.8f, flightTime + 0.6f);
			this.m_wasAirborne = false;
			this.m_leapCooldownTime = this.m_leapCooldownDuration * this.GetCooldownMultiplier();
			this.SpawnBurst(WalterMamadisimoParticleSystem.ParticleKind.Aterrizaje, this.GetFeetBox(1.6f), Vector3.Zero, 0.5f);
			this.PlayAttackSound();
		}

		public void UpdateLeap()
		{
			if (this.m_componentLocomotion != null)
			{
				this.m_componentLocomotion.WalkOrder = null;
				this.m_componentLocomotion.JumpOrder = 0f;
			}
			if (this.m_componentBody.StandingOnValue == null && this.m_componentBody.StandingOnBody == null)
			{
				this.m_wasAirborne = true;
			}
			bool landed = this.m_wasAirborne && this.m_attackTime < 1.55f && (this.m_componentBody.StandingOnValue != null || this.m_componentBody.StandingOnBody != null) && this.m_componentBody.Velocity.Y <= 0.5f;
			if (landed || this.m_attackTime <= 0f)
			{
				this.LandLeap();
			}
		}

		public void LandLeap()
		{
			float radius = 3.6f;
			this.SpawnBurst(WalterMamadisimoParticleSystem.ParticleKind.Aterrizaje, this.GetFeetBox(2.4f), Vector3.Zero, 0.9f);
			this.PlayAttackSound();
			List<ComponentCreature> hits = new List<ComponentCreature>();
			List<float> falloffs = new List<float>();
			List<Vector3> directions = new List<Vector3>();
			this.m_bodies.Clear();
			this.m_subsystemBodies.FindBodiesAroundPoint(new Vector2(this.m_componentBody.Position.X, this.m_componentBody.Position.Z), radius, this.m_bodies);
			for (int i = 0; i < this.m_bodies.Count; i++)
			{
				ComponentBody body = this.m_bodies[i];
				if (body == null || body.ParentBody != null)
				{
					continue;
				}
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (!this.IsValidCreatureTarget(creature))
				{
					continue;
				}
				Vector3 delta = creature.ComponentBody.Position - this.m_componentBody.Position;
				if (MathF.Abs(delta.Y) > 2.5f)
				{
					continue;
				}
				float horizontalDistance = MathF.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
				if (horizontalDistance > radius)
				{
					continue;
				}
				hits.Add(creature);
				falloffs.Add(1f - 0.5f * horizontalDistance / radius);
				directions.Add(this.HorizontalNormalize(delta, this.GetForward()));
			}
			for (int i = 0; i < hits.Count; i++)
			{
				hits[i].ComponentBody.ApplyImpulse(directions[i] * (3f + 4f * falloffs[i]) + Vector3.UnitY * 3.5f);
				hits[i].ComponentHealth.Injure(this.m_leapDamage * falloffs[i], this.m_componentCreature, false, LanguageControl.Get("ComponentWalterMamadisimoBehavior", 3));
			}
			this.m_exhaustedTime = this.m_exhaustedDuration;
			this.m_landAnimationTime = 0.6f;
			if (this.m_target != null)
			{
				this.m_memoryTime = MathUtils.Min(this.m_memoryTime, 8f);
			}
			this.EndAttack();
		}

		public void UpdateGrab(float dt)
		{
			if (!this.IsValidCreatureTarget(this.m_target))
			{
				this.EndGrab(false);
				return;
			}
			float distance = Vector3.Distance(this.m_componentBody.Position, this.m_target.ComponentBody.Position);
			if (distance > 4f || this.m_grabStartHealth - this.m_componentHealth.Health >= 0.015f)
			{
				this.EndGrab(false);
				return;
			}
			this.DampHorizontalVelocity(dt);
			Vector3 holdPoint = this.m_componentBody.Position + this.GetForward() * 1.45f + Vector3.UnitY * 0.15f;
			Vector3 move = holdPoint - this.m_target.ComponentBody.Position;
			float maxMove = 7f * dt;
			if (move.Length() > maxMove)
			{
				move = Vector3.Normalize(move) * maxMove;
			}
			this.m_target.ComponentBody.ApplyDirectMove(move);
			Vector3 targetVelocity = this.m_target.ComponentBody.Velocity;
			this.m_target.ComponentBody.Velocity = new Vector3(targetVelocity.X * 0.25f, MathUtils.Max(targetVelocity.Y, -0.5f), targetVelocity.Z * 0.25f);
			this.m_grabTickTime -= dt;
			if (this.m_grabTickTime <= 0f)
			{
				this.m_grabTickTime = 0.5f;
				this.m_target.ComponentHealth.Injure(this.m_grabDamage * 0.2f, this.m_componentCreature, false, LanguageControl.Get("ComponentWalterMamadisimoBehavior", 2));
			}
			if (this.m_attackTime <= 0f)
			{
				this.EndGrab(true);
			}
		}

		public void EndGrab(bool completed)
		{
			if (completed && this.IsValidCreatureTarget(this.m_target))
			{
				Vector3 away = this.HorizontalNormalize(this.m_target.ComponentBody.Position - this.m_componentBody.Position, this.GetForward());
				this.m_target.ComponentBody.ApplyImpulse(away * 6f + Vector3.UnitY * 2.5f);
				this.m_target.ComponentHealth.Injure(this.m_grabDamage, this.m_componentCreature, false, LanguageControl.Get("ComponentWalterMamadisimoBehavior", 2));
				this.SpawnBurst(WalterMamadisimoParticleSystem.ParticleKind.Cuajo, this.GetCreatureBox(this.m_target, 0.3f), Vector3.Zero, 0.6f);
			}
			this.m_grabCooldownTime = this.m_grabCooldownDuration * (completed ? 1f : 0.5f) * this.GetCooldownMultiplier();
			this.EndAttack();
		}

		public void CancelAttack()
		{
			if (this.m_attack == WalterAttack.TosDeChernobil)
			{
				this.m_coughCooldownTime = this.m_coughCooldownDuration * 0.5f;
			}
			else if (this.m_attack == WalterAttack.AbrazoDeCuajo)
			{
				this.m_grabCooldownTime = this.m_grabCooldownDuration * 0.5f;
			}
			else if (this.m_attack == WalterAttack.SaltoDeLaAlianza)
			{
				this.m_leapCooldownTime = this.m_leapCooldownDuration * 0.5f;
			}
			this.EndAttack();
		}

		public void EndAttack()
		{
			this.m_attack = WalterAttack.Ninguno;
			this.m_stage = WalterAttackStage.Ninguna;
			this.m_attackTime = 0f;
			this.m_wasAirborne = false;
		}

		public bool IsAlianza(ComponentCreature creature)
		{
			if (creature == null || creature == this.m_componentCreature)
			{
				return false;
			}
			ComponentHerdBehavior herd = creature.Entity.FindComponent<ComponentHerdBehavior>();
			return herd != null && herd.HerdName == "Alianza";
		}

		public bool IsValidCreatureTarget(ComponentCreature creature)
		{
			return creature != null && creature != this.m_componentCreature && creature.ComponentBody != null && creature.ComponentHealth != null && creature.ComponentHealth.Health > 0f && !this.IsAlianza(creature);
		}

		public float GetAuraRange()
		{
			if (this.m_phase == WalterPhase.Agotado)
			{
				return 0f;
			}
			if (this.m_phase == WalterPhase.Consciente)
			{
				return this.m_auraRange * 0.85f;
			}
			if (this.m_phase == WalterPhase.Mamadisimo)
			{
				return this.m_auraRange * 1.3f;
			}
			return this.m_auraRange;
		}

		public float GetCooldownMultiplier()
		{
			return (this.m_phase == WalterPhase.Mamadisimo) ? 0.7f : 1f;
		}

		public Vector3 GetForward()
		{
			return this.HorizontalNormalize(this.m_componentBody.Matrix.Forward, new Vector3(0f, 0f, 1f));
		}

		public Vector3 GetEyePosition()
		{
			if (this.m_componentCreatureModel != null)
			{
				return this.m_componentCreatureModel.EyePosition;
			}
			return this.m_componentBody.Position + Vector3.UnitY * 1.5f;
		}

		public Vector3 HorizontalNormalize(Vector3 vector, Vector3 fallback)
		{
			vector.Y = 0f;
			if (vector.LengthSquared() < 0.0001f)
			{
				fallback.Y = 0f;
				if (fallback.LengthSquared() < 0.0001f)
				{
					return new Vector3(0f, 0f, 1f);
				}
				return Vector3.Normalize(fallback);
			}
			return Vector3.Normalize(vector);
		}

		public void DampHorizontalVelocity(float dt)
		{
			Vector3 velocity = this.m_componentBody.Velocity;
			float factor = MathUtils.Saturate(1f - 6f * dt);
			this.m_componentBody.Velocity = new Vector3(velocity.X * factor, velocity.Y, velocity.Z * factor);
		}

		public void SpawnBurst(WalterMamadisimoParticleSystem.ParticleKind kind, BoundingBox box, Vector3 direction, float duration)
		{
			WalterMamadisimoParticleSystem particleSystem = new WalterMamadisimoParticleSystem(kind, box.Center(), box, direction, duration);
			this.m_subsystemParticles.AddParticleSystem(particleSystem, false);
		}

		public BoundingBox GetCreatureBox(ComponentCreature creature, float expand)
		{
			BoundingBox box = creature.ComponentBody.BoundingBox;
			return new BoundingBox(box.Min - new Vector3(expand, 0f, expand), box.Max + new Vector3(expand, expand, expand));
		}

		public BoundingBox GetFeetBox(float radius)
		{
			Vector3 position = this.m_componentBody.Position;
			return new BoundingBox(position + new Vector3(-radius, 0f, -radius), position + new Vector3(radius, 0.35f, radius));
		}

		public BoundingBox GetPointBox(Vector3 center, float radius)
		{
			return new BoundingBox(center - new Vector3(radius, radius, radius), center + new Vector3(radius, radius, radius));
		}

		public void PlayAttackSound()
		{
			if (this.m_componentCreatureSounds != null)
			{
				this.m_componentCreatureSounds.PlayAttackSound();
			}
		}

		public void PlayIdleSound()
		{
			if (this.m_componentCreatureSounds != null)
			{
				this.m_componentCreatureSounds.PlayIdleSound(false);
			}
		}

		public SubsystemParticles m_subsystemParticles;
		public SubsystemBodies m_subsystemBodies;
		public SubsystemCreatureSpawn m_subsystemCreatureSpawn;
		public ComponentCreature m_componentCreature;
		public ComponentBody m_componentBody;
		public ComponentHealth m_componentHealth;
		public ComponentChaseBehavior m_componentChaseBehavior;
		public ComponentLocomotion m_componentLocomotion;
		public ComponentCreatureModel m_componentCreatureModel;
		public ComponentCreatureSounds m_componentCreatureSounds;
		public WalterMamadisimoParticleSystem m_auraParticleSystem;
		public DynamicArray<ComponentBody> m_bodies = new DynamicArray<ComponentBody>();
		public ComponentCreature m_target;
		public WalterPhase m_phase = WalterPhase.Consciente;
		public WalterAttack m_attack = WalterAttack.Ninguno;
		public WalterAttackStage m_stage = WalterAttackStage.Ninguna;
		public Vector3 m_attackDirection;
		public Vector3 m_leapDestination;
		public float m_memoryDuration = 25f;
		public float m_auraRange = 8f;
		public float m_allyHealPerSecond = 0.005f;
		public float m_radiationDamagePerSecond = 0.008f;
		public float m_fermentingHealth = 0.66f;
		public float m_overgrownHealth = 0.33f;
		public float m_coughRange = 9f;
		public float m_coughDamage = 0.02f;
		public float m_coughCooldownDuration = 9f;
		public float m_grabRange = 2.7f;
		public float m_grabDamage = 0.03f;
		public float m_grabCooldownDuration = 14f;
		public float m_leapDamage = 0.025f;
		public float m_leapCooldownDuration = 12f;
		public float m_exhaustedDuration = 3f;
		public float m_grabDuration = 1.4f;
		public float m_memoryTime;
		public float m_decisionTime;
		public float m_auraTickTime;
		public float m_attackTime;
		public float m_grabTickTime;
		public float m_grabStartHealth;
		public float m_coughCooldownTime;
		public float m_grabCooldownTime;
		public float m_leapCooldownTime;
		public float m_exhaustedTime;
		public int m_provocationStacks;
		public bool m_wasAirborne;
		public ComponentPlayer m_exposedPlayer;
		public float m_radiationExposureFactor;
		public float m_radiationMessageCooldownTime;
		public bool m_wasPlayerExposed;
		public float m_coughAnimationTime;
		public float m_landAnimationTime;
		public float m_phaseAnimationTime;
		public ComponentHumanModel m_humanModel;
		public float m_lastDt;
		public Vector2 m_animHand1;
		public Vector2 m_animHand2;
		public float m_animBodyDip;
		public float m_animRecoverTime;
		public bool m_animPoseActive;
		public PrimitivesRenderer2D m_primitivesRenderer2D = new PrimitivesRenderer2D();
	}
}
