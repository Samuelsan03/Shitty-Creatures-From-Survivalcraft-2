using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;
using Engine.Graphics;

namespace Game
{
	public class ComponentTumbasMoradasBehavior : ComponentBehavior, IUpdateable, IDrawable
	{
		public enum Anim
		{
			None,
			RockThrow,
			FireballCast,
			FlamePush,
			ScytheSlash,
			SummonTombs,
			Drain,
			Combo,
			Heavy,
			Slam,
			Charge,
			Dash,
			Strafe,
			Dodge,
			Transform,
			Roar,
			PackCall
		}
		public float m_overlayFactor;
		public float m_overlayDuration;
		public ComponentPlayer m_overlayPlayer;

		public int[] DrawOrders
		{
			get { return new int[] { 1102 }; }
		}
		public ComponentHumanModel m_humanModel;
		public Anim m_anim = Anim.None;
		public float m_animTime;
		public float m_animDuration = 1f;
		public enum Type
		{
			LaMuerteX,
			ElSenorDeLasTumbasMoradas,
			LiderCalavericoSupremo,
			LiderCalavericoSupremoAlfa
		}

		public enum MoonForm
		{
			None,
			FullMoon,
			NewMoon
		}

		public Type CreatureType { get; set; }

		public override float ImportanceLevel
		{
			get { return 0f; }
		}

		public UpdateOrder UpdateOrder
		{
			get { return UpdateOrder.Default; }
		}

		public SubsystemBodies m_subsystemBodies;
		public SubsystemTerrain m_subsystemTerrain;
		public SubsystemSky m_subsystemSky;
		public SubsystemGameInfo m_subsystemGameInfo;
		public SubsystemParticles m_subsystemParticles;
		public ComponentCreature m_componentCreature;
		public ComponentChaseBehavior m_chaseBehavior;
		public ComponentHerdBehavior m_herdBehavior;
		public Random m_random = new Random();

		public float m_baseWalkSpeed;
		public Vector3 m_baseBoxSize;
		public bool m_baseCaptured;
		public float m_lastSpeedMultiplier = -1f;
		public float m_lastBoxScale = -1f;

		public float m_flameTimer;
		public float m_fireballTimer;
		public float m_rockTimer;
		public float m_scytheTimer;
		public float m_summonTimer;
		public float m_comboTimer;
		public int m_comboCount;
		public float m_heavyTimer;
		public float m_slamTimer;
		public float m_chargeTimer;
		public float m_chargeHitTimer;
		public float m_chargeDamage;
		public float m_roarTimer;
		public float m_packCallTimer;
		public float m_packBuffTimer;
		public float m_recoveryTimer;
		public float m_dashTimer;
		public float m_dashStepTimer;
		public int m_dashCount;

		public float m_strafeTimer;
		public float m_strafeSide = 1f;
		public float m_dodgeTimer;
		public float m_reengageTimer;
		public int m_furyStacks;
		public float m_huntTimer;
		public float m_huntSpeed;

		public int m_marks;
		public ComponentCreature m_markedTarget;
		public float m_markTimer;
		public float m_rootTimer;
		public float m_drainTimer;
		public bool m_vengeance;
		public ComponentCreature m_vengeanceTarget;

		public MoonForm m_moonForm = MoonForm.None;
		public MoonForm m_pendingMoonForm = MoonForm.None;
		public bool m_transforming;
		public float m_transformTimer;
		public float m_moonCheckTimer;

		public bool m_phase2;
		public bool m_phase2RoarPending;
		public bool m_companionAlive;
		public float m_companionTimer;
		public float m_tombTickTimer;
		public bool m_tombsCleaned;
		public bool m_deathNotified;
		public bool m_minion;

		public List<PlacedTomb> m_tombs = new List<PlacedTomb>();

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);
			m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemSky = Project.FindSubsystem<SubsystemSky>(true);
			m_subsystemGameInfo = Project.FindSubsystem<SubsystemGameInfo>(true);
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_chaseBehavior = Entity.FindComponent<ComponentChaseBehavior>();
			m_herdBehavior = Entity.FindComponent<ComponentHerdBehavior>();
			m_humanModel = Entity.FindComponent<ComponentHumanModel>();
			CreatureType = valuesDictionary.GetValue<Type>("Type", Type.LaMuerteX);
			m_minion = valuesDictionary.GetValue<bool>("Minion", false);
			if (m_subsystemGameInfo.DirectoryName.EndsWith(SubsystemTumbasMoradasPortalBehavior.TumbasMoradasFolderName))
			{
				ComponentShapeshifter shapeshifter = Entity.FindComponent<ComponentShapeshifter>();
				if (shapeshifter != null)
				{
					shapeshifter.IsEnabled = false;
				}
			}
			if (m_herdBehavior != null)
			{
				if (string.IsNullOrEmpty(m_herdBehavior.HerdName))
				{
					m_herdBehavior.HerdName = "Muerte";
				}
				m_herdBehavior.m_autoNearbyCreaturesHelp = true;
			}
			ComponentHealth health = m_componentCreature.ComponentHealth;
			health.Injured = (Action<Injury>)Delegate.Combine(health.Injured, new Action<Injury>(OnInjured));
		}

		public bool AnimateMechanics()
		{
			if (m_componentCreature == null || m_componentCreature.ComponentHealth.Health <= 0f)
			{
				return false;
			}
			if (m_humanModel == null)
			{
				m_humanModel = Entity.FindComponent<ComponentHumanModel>();
			}
			if (m_humanModel == null || m_humanModel.Model == null)
			{
				return false;
			}
			if (m_humanModel.m_bodyBone == null)
			{
				m_humanModel.m_bodyBone = m_humanModel.Model.FindBone("Body", false);
			}
			if (m_humanModel.m_headBone == null)
			{
				m_humanModel.m_headBone = m_humanModel.Model.FindBone("Head", false);
			}
			if (m_humanModel.m_leg1Bone == null)
			{
				m_humanModel.m_leg1Bone = m_humanModel.Model.FindBone("Leg1", false);
			}
			if (m_humanModel.m_leg2Bone == null)
			{
				m_humanModel.m_leg2Bone = m_humanModel.Model.FindBone("Leg2", false);
			}
			if (m_humanModel.m_hand1Bone == null)
			{
				m_humanModel.m_hand1Bone = m_humanModel.Model.FindBone("Hand1", false);
			}
			if (m_humanModel.m_hand2Bone == null)
			{
				m_humanModel.m_hand2Bone = m_humanModel.Model.FindBone("Hand2", false);
			}
			if (m_humanModel.m_bodyBone == null || m_humanModel.m_headBone == null || m_humanModel.m_leg1Bone == null || m_humanModel.m_leg2Bone == null || m_humanModel.m_hand1Bone == null || m_humanModel.m_hand2Bone == null)
			{
				return false;
			}
			float phase;
			Anim anim = GetCurrentAnim(out phase);
			if (anim == Anim.None)
			{
				return false;
			}
			m_humanModel.AnimateCreatureFallback();
			float swing = MathF.Sin(3.1415927f * phase);
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			float headPitch = 0f;
			if (anim == Anim.RockThrow)
			{
				hand1 = new Vector2(3f - 2.4f * phase, 0.2f);
				hand2 = new Vector2(-0.4f * swing, -0.3f);
			}
			else if (anim == Anim.FireballCast)
			{
				hand1 = new Vector2(2f * swing, 0.5f * swing);
				hand2 = new Vector2(2f * swing, -0.5f * swing);
				headPitch = -0.15f * swing;
			}
			else if (anim == Anim.FlamePush)
			{
				hand1 = new Vector2(2.1f * swing, 0.15f);
				hand2 = new Vector2(2.1f * swing, -0.15f);
			}
			else if (anim == Anim.ScytheSlash)
			{
				float sweep = MathUtils.Lerp(-0.7f, 0.7f, phase);
				hand1 = new Vector2(1.9f * swing, sweep);
				hand2 = new Vector2(1.7f * swing, sweep * 0.85f);
			}
			else if (anim == Anim.SummonTombs)
			{
				hand1 = new Vector2(3f * swing, 0.6f * swing);
				hand2 = new Vector2(3f * swing, -0.6f * swing);
				headPitch = 0.5f * swing;
			}
			else if (anim == Anim.Drain)
			{
				float pulse = 0.5f + 0.5f * MathF.Sin(12.566371f * phase);
				hand1 = new Vector2(2f, 0.3f * pulse);
				hand2 = new Vector2(1f, -0.3f * pulse);
			}
			else if (anim == Anim.Combo)
			{
				float punch = (0f - MathUtils.DegToRad(90f)) * MathF.Sin(6.2831855f * MathUtils.Sigmoid(phase, 4f));
				if ((m_comboCount & 1) == 0)
				{
					hand1 = new Vector2(punch, 0.2f);
					hand2 = new Vector2(0.7f, -0.3f);
				}
				else
				{
					hand1 = new Vector2(0.7f, 0.3f);
					hand2 = new Vector2(punch, -0.2f);
				}
			}
			else if (anim == Anim.Heavy)
			{
				hand1 = new Vector2(2.7f - 1.5f * phase, 0.3f);
				hand2 = new Vector2(2.7f - 1.5f * phase, -0.3f);
			}
			else if (anim == Anim.Slam)
			{
				hand1 = new Vector2(2.8f * (1f - phase) + 0.2f, 0.4f);
				hand2 = new Vector2(2.8f * (1f - phase) + 0.2f, -0.4f);
				headPitch = -0.3f * phase;
			}
			else if (anim == Anim.Charge || anim == Anim.Dash)
			{
				hand1 = new Vector2(0.9f, 0.3f);
				hand2 = new Vector2(0.9f, -0.3f);
				headPitch = -0.2f;
			}
			else if (anim == Anim.Roar)
			{
				hand1 = new Vector2(0.8f * swing, 0.7f * swing);
				hand2 = new Vector2(0.8f * swing, -0.7f * swing);
				headPitch = 0.6f * swing;
			}
			else if (anim == Anim.PackCall)
			{
				hand1 = new Vector2(2.8f * swing, 0.3f);
				hand2 = new Vector2(0.4f * swing, -0.4f);
				headPitch = 0.5f * swing;
			}
			else if (anim == Anim.Transform)
			{
				hand1 = new Vector2(2.4f * swing, 0.6f * swing);
				hand2 = new Vector2(2.4f * swing, -0.6f * swing);
				headPitch = 0.5f * swing;
			}
			else if (anim == Anim.Strafe || anim == Anim.Dodge)
			{
				hand1 = new Vector2(0.6f * swing, 0.6f * swing);
				hand2 = new Vector2(0.6f * swing, -0.6f * swing);
				headPitch = -0.1f * swing;
			}
			else
			{
				return false;
			}
			Vector2 look = m_componentCreature.ComponentLocomotion.LookAngles;
			m_humanModel.m_handAngles1 = hand1;
			m_humanModel.m_handAngles2 = hand2;
			m_humanModel.SetBoneTransform(m_humanModel.m_headBone.Index, new Matrix?(Matrix.CreateRotationX(look.Y + headPitch) * Matrix.CreateRotationZ(0f - look.X)));
			m_humanModel.SetBoneTransform(m_humanModel.m_hand1Bone.Index, new Matrix?(Matrix.CreateRotationY(hand1.Y) * Matrix.CreateRotationX(hand1.X)));
			m_humanModel.SetBoneTransform(m_humanModel.m_hand2Bone.Index, new Matrix?(Matrix.CreateRotationY(hand2.Y) * Matrix.CreateRotationX(hand2.X)));
			return true;
		}

		public void OnInjured(Injury injury)
		{
			if (m_componentCreature != null && m_componentCreature.ComponentHealth.Health <= 0f)
			{
				NotifyDeathOnce();
				RemoveAllTombas();
				return;
			}
			if (injury == null || injury.Attacker == null || injury.Attacker == m_componentCreature)
			{
				return;
			}
			if (IsFaction(injury.Attacker))
			{
				return;
			}
			if (m_minion)
			{
				if (m_chaseBehavior != null && m_chaseBehavior.Target == null)
				{
					AttackTarget(injury.Attacker);
				}
				return;
			}
			CallFactionHelp(injury.Attacker);
			if (CreatureType == Type.LiderCalavericoSupremo && m_moonForm == MoonForm.None && !m_transforming && m_dodgeTimer <= 0f)
			{
				m_dodgeTimer = 4f;
				PlayAnim(Anim.Dodge, 0.5f);
				Vector3 side = Vector3.Cross(Vector3.UnitY, DirectionTo(injury.Attacker));
				m_componentCreature.ComponentBody.ApplyImpulse(side * m_strafeSide * 6f - DirectionTo(injury.Attacker) * 2f + Vector3.UnitY * 2f);
				m_strafeSide = -m_strafeSide;
				SpawnParticles(m_componentCreature.ComponentBody, 0.6f);
			}
			if (CreatureType == Type.LiderCalavericoSupremoAlfa && m_furyStacks < 3)
			{
				m_furyStacks++;
				SpawnParticles(m_componentCreature.ComponentBody, 0.5f);
			}
			if (CreatureType == Type.ElSenorDeLasTumbasMoradas)
			{
				m_vengeance = true;
				m_vengeanceTarget = injury.Attacker;
				AttackTarget(injury.Attacker);
			}
			else if (m_chaseBehavior != null && m_chaseBehavior.Target == null)
			{
				AttackTarget(injury.Attacker);
			}
		}

		public void Update(float dt)
		{
			if (m_subsystemGameInfo != null && m_subsystemGameInfo.DirectoryName.EndsWith(SubsystemTumbasMoradasPortalBehavior.TumbasMoradasFolderName))
			{
				ComponentShapeshifter shapeshifter = Entity.FindComponent<ComponentShapeshifter>();
				if (shapeshifter != null)
				{
					shapeshifter.IsEnabled = false;
				}
			}
			if (m_componentCreature == null)
			{
				return;
			}
			if (m_componentCreature.ComponentHealth.Health <= 0f)
			{
				NotifyDeathOnce();
				RemoveAllTombas();
				UpdatePlayerOverlay(dt);
				return;
			}
			CaptureBase();
			EnsureAnimationHook();
			DecrementTimers(dt);
			UpdatePlayerOverlay(dt);
			UpdateTombas(dt);
			UpdateTransform(dt);
			m_moonCheckTimer -= dt;
			if (m_moonCheckTimer <= 0f)
			{
				m_moonCheckTimer = 1f;
				UpdateMoonForm();
			}
			m_companionTimer -= dt;
			if (m_companionTimer <= 0f)
			{
				m_companionTimer = 1f;
				UpdateCompanion();
			}
			if (CreatureType == Type.LiderCalavericoSupremoAlfa && !m_phase2 && m_componentCreature.ComponentHealth.Health <= 0.5f)
			{
				m_phase2 = true;
				m_phase2RoarPending = true;
				m_roarTimer = 0f;
				SpawnParticles(m_componentCreature.ComponentBody, 1.5f);
			}
			ApplySpeedAndSize();
			ComponentCreature target = m_chaseBehavior != null ? m_chaseBehavior.Target : null;
			if (target != null && (target.ComponentHealth.Health <= 0f || IsFaction(target)))
			{
				m_chaseBehavior.StopAttack();
				target = null;
			}
			if (CreatureType == Type.ElSenorDeLasTumbasMoradas && m_vengeance)
			{
				if (m_vengeanceTarget == null || m_vengeanceTarget.ComponentHealth.Health <= 0f)
				{
					m_vengeance = false;
					m_vengeanceTarget = null;
				}
				else if (target != m_vengeanceTarget)
				{
					AttackTarget(m_vengeanceTarget);
					target = m_vengeanceTarget;
				}
			}
			if (target == null || m_transforming || m_minion)
			{
				return;
			}
			float distance = Vector3.Distance(m_componentCreature.ComponentBody.Position, target.ComponentBody.Position);
			if (CreatureType == Type.LaMuerteX)
			{
				UpdateLaMuerteX(target, distance);
			}
			else if (CreatureType == Type.ElSenorDeLasTumbasMoradas)
			{
				UpdateElSenor(target, distance, dt);
			}
			else if (CreatureType == Type.LiderCalavericoSupremo)
			{
				UpdateLider(target, distance, dt);
			}
			else if (CreatureType == Type.LiderCalavericoSupremoAlfa)
			{
				UpdateAlfa(target, distance, dt);
			}
		}

		public void UpdateLaMuerteX(ComponentCreature target, float distance)
		{
			bool inWater = m_componentCreature.ComponentBody.ImmersionFactor > 0.5f;
			float damageFactor = m_companionAlive ? 1.15f : 1f;
			if (!inWater && distance > 15f && distance < 32f && m_rockTimer <= 0f)
			{
				LaunchParticle(TumbasMoradasParticleSystem.Mode.Rock, target, 14f, 10f, 0.99f, false, 0.16f * damageFactor, 3f, LanguageControl.Get("ComponentTumbasMoradasBehavior", 0));
				PlayAnim(Anim.RockThrow, 0.8f);
				m_rockTimer = 8f;
				return;
			}
			if (!inWater && m_componentCreature.ComponentHealth.Health < 0.5f && distance > 6f && distance < 28f && m_rockTimer <= 0f)
			{
				LaunchParticle(TumbasMoradasParticleSystem.Mode.Rock, target, 14f, 10f, 0.99f, false, 0.16f * damageFactor, 3f, LanguageControl.Get("ComponentTumbasMoradasBehavior", 0));
				PlayAnim(Anim.RockThrow, 0.8f);
				m_rockTimer = 8f;
				return;
			}
			if (!inWater && distance > 8f && distance < 28f && m_fireballTimer <= 0f)
			{
				LaunchParticle(TumbasMoradasParticleSystem.Mode.Fireball, target, 16f, 0f, 1f, true, 0.10f * damageFactor, 0f, LanguageControl.Get("ComponentTumbasMoradasBehavior", 1));
				PlayAnim(Anim.FireballCast, 0.8f);
				m_fireballTimer = 3.5f;
				return;
			}
			if (!inWater && distance <= 2.8f && m_flameTimer <= 0f && IsFacing(target, 0.3f))
			{
				target.ComponentHealth.Injure(0.03f * damageFactor, m_componentCreature, false, LanguageControl.Get("ComponentTumbasMoradasBehavior", 2));
				target.ComponentBody.ApplyImpulse(DirectionTo(target) * 2f + Vector3.UnitY * 1f);
				SpawnParticles(target.ComponentBody, 0.6f);
				PlayAnim(Anim.FlamePush, 0.7f);
				m_flameTimer = 2.5f;
				m_recoveryTimer = MathUtils.Max(m_recoveryTimer, 0.6f);
			}
		}

		public void UpdateElSenor(ComponentCreature target, float distance, float dt)
		{
			if (m_rootTimer > 0f && m_markedTarget != null && m_markedTarget.ComponentHealth.Health > 0f)
			{
				m_drainTimer -= dt;
				if (m_drainTimer <= 0f)
				{
					m_drainTimer = 0.5f;
					m_markedTarget.ComponentHealth.Injure(0.02f, m_componentCreature, false, LanguageControl.Get("ComponentTumbasMoradasBehavior", 3));
					m_componentCreature.ComponentHealth.Heal(0.01f);
				}
			}
			if (distance >= 6f && distance < 15f && m_summonTimer <= 0f && m_tombs.Count < 2)
			{
				Vector3 forward = DirectionTo(target);
				Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
				Vector3 center = target.ComponentBody.Position;
				int placed = 0;
				if (PlaceTombAt(center + right * 3f))
				{
					placed++;
				}
				if (PlaceTombAt(center - right * 3f))
				{
					placed++;
				}
				SpawnParticles(m_componentCreature.ComponentBody, 1f);
				PlayAnim(Anim.SummonTombs, 1f);
				m_summonTimer = placed > 0 ? 16f : 3f;
				m_scytheTimer = MathUtils.Max(m_scytheTimer, 1f);
				return;
			}
			if (distance <= 3.2f && m_scytheTimer <= 0f && IsFacing(target, 0.2f))
			{
				float damage = m_vengeance ? 0.084f : 0.07f;
				target.ComponentHealth.Injure(damage, m_componentCreature, false, LanguageControl.Get("ComponentTumbasMoradasBehavior", 4));
				PlayAnim(Anim.ScytheSlash, 0.7f);
				if (m_markedTarget != target)
				{
					m_markedTarget = target;
					m_marks = 0;
				}
				m_marks++;
				m_markTimer = 8f;
				SpawnParticles(target.ComponentBody, 0.5f);
				if (m_marks >= 3)
				{
					m_marks = 0;
					m_rootTimer = 2.5f;
					PlayAnim(Anim.Drain, 2.5f);
					m_drainTimer = 0f;
					ComponentLocomotion locomotion = target.ComponentLocomotion;
					if (locomotion != null)
					{
						locomotion.StunTime = MathUtils.Max(locomotion.StunTime, 2.5f);
					}
					PlaceTombAt(target.ComponentBody.Position + DirectionTo(target) * 1.5f);
				}
				m_scytheTimer = 1.6f;
			}
		}

		public void UpdateLider(ComponentCreature target, float distance, float dt)
		{
			if (m_moonForm == MoonForm.FullMoon)
			{
				UpdateChargeHit(target, distance);
			}
			if (m_moonForm == MoonForm.NewMoon)
			{
				UpdateDash(target, distance, dt, 0.03f);
			}
			if (m_moonForm == MoonForm.None)
			{
				if (distance > 3.5f)
				{
					m_comboCount = 0;
				}
				if (distance >= 3f && distance <= 10f && m_strafeTimer <= 0f)
				{
					Vector3 side = Vector3.Cross(Vector3.UnitY, DirectionTo(target));
					m_componentCreature.ComponentBody.ApplyImpulse(side * m_strafeSide * 5f + Vector3.UnitY * 1.5f);
					m_strafeSide = -m_strafeSide;
					m_strafeTimer = m_random.Float(1.2f, 2f);
					PlayAnim(Anim.Strafe, 0.5f);
				}
				if (distance <= 2.2f && m_comboTimer <= 0f)
				{
					target.ComponentHealth.Injure(0.02f, m_componentCreature, false, LanguageControl.Get("ComponentTumbasMoradasBehavior", 5));
					SpawnParticles(target.ComponentBody, 0.4f);
					m_comboCount++;
					m_comboTimer = 0.6f;
					PlayAnim(Anim.Combo, 0.35f);
					if (m_comboCount >= 4)
					{
						m_comboCount = 0;
						m_comboTimer = 1.6f;
						PlayAnim(Anim.Heavy, 0.6f);
						target.ComponentBody.ApplyImpulse(DirectionTo(target) * 4f + Vector3.UnitY * 2f);
						m_componentCreature.ComponentBody.ApplyImpulse(-DirectionTo(target) * 6f + Vector3.UnitY * 2.5f);
						m_reengageTimer = 1.5f;
					}
					else
					{
						m_componentCreature.ComponentBody.ApplyImpulse(DirectionTo(target) * 2.5f + Vector3.UnitY * 0.5f);
					}
				}
			}
			else if (m_moonForm == MoonForm.FullMoon)
			{
				if (distance <= 4f && m_slamTimer <= 0f)
				{
					DamageArea(m_componentCreature.ComponentBody.Position, 4f, 0.08f, 4f, 2f, LanguageControl.Get("ComponentTumbasMoradasBehavior", 6));
					SpawnParticles(m_componentCreature.ComponentBody, 0.8f);
					m_slamTimer = 7f;
					PlayAnim(Anim.Slam, 0.7f);
					m_recoveryTimer = MathUtils.Max(m_recoveryTimer, 1.2f);
				}
				else if (distance >= 6f && distance <= 12f && m_chargeTimer <= 0f)
				{
					StartCharge(target, 11f, 0.08f);
					m_chargeTimer = 6f;
				}
				else if (distance <= 2.6f && m_heavyTimer <= 0f)
				{
					target.ComponentHealth.Injure(0.08f, m_componentCreature, false, LanguageControl.Get("ComponentTumbasMoradasBehavior", 5));
					target.ComponentBody.ApplyImpulse(DirectionTo(target) * 4f + Vector3.UnitY * 1f);
					m_heavyTimer = 1.6f;
				}
			}
			else if (m_moonForm == MoonForm.NewMoon)
			{
				if (distance > 3.5f)
				{
					m_comboCount = 0;
				}
				if (distance >= 4f && distance <= 10f && m_dashTimer <= 0f && m_dashCount <= 0)
				{
					m_dashCount = 3;
					m_dashStepTimer = 0f;
					m_dashTimer = 5f;
				}
				else if (distance <= 2.2f && m_comboTimer <= 0f)
				{
					target.ComponentHealth.Injure(0.03f, m_componentCreature, false, LanguageControl.Get("ComponentTumbasMoradasBehavior", 5));
					m_comboCount++;
					m_comboTimer = 0.35f;
					PlayAnim(Anim.Combo, 0.35f);
					if (m_comboCount >= 2)
					{
						m_comboCount = 0;
						m_comboTimer = 0.9f;
					}
				}
			}
		}

		public void UpdateAlfa(ComponentCreature target, float distance, float dt)
		{
			if (distance > 28f)
			{
				m_huntTimer = 0f;
				m_huntSpeed = 0f;
			}
			else if (distance > 10f)
			{
				m_huntTimer += dt;
				if (m_huntTimer >= 3f)
				{
					m_huntSpeed = MathUtils.Min(m_huntSpeed + 0.05f * dt, 0.35f);
				}
			}
			else
			{
				m_huntTimer = 0f;
			}
			if (m_moonForm == MoonForm.NewMoon)
			{
				UpdateDash(target, distance, dt, 0.08f);
			}
			if (m_phase2 && m_roarTimer <= 0f && distance <= 8f)
			{
				ComponentLocomotion locomotion = target.ComponentLocomotion;
				if (locomotion != null)
				{
					locomotion.StunTime = MathUtils.Max(locomotion.StunTime, 0.8f);
				}
				target.ComponentBody.ApplyImpulse(DirectionTo(target) * 3f + Vector3.UnitY * 1f);
				SpawnParticles(m_componentCreature.ComponentBody, 1f);
				m_roarTimer = 15f;
				PlayAnim(Anim.Roar, 0.7f);
				m_phase2RoarPending = false;
				return;
			}
			if ((m_moonForm == MoonForm.FullMoon || m_phase2) && distance <= 4.5f && m_slamTimer <= 0f)
			{
				float slamDamage = 0.10f * (1f + 0.2f * m_furyStacks);
				DamageArea(m_componentCreature.ComponentBody.Position, 5f, slamDamage, 6f, 3f, LanguageControl.Get("ComponentTumbasMoradasBehavior", 6));
				SpawnParticles(m_componentCreature.ComponentBody, 0.8f);
				m_slamTimer = 8f;
				PlayAnim(Anim.Slam, 0.7f);
				m_recoveryTimer = MathUtils.Max(m_recoveryTimer, 1.2f);
				m_furyStacks = 0;
				m_huntSpeed = 0f;
				return;
			}
			if (m_moonForm == MoonForm.FullMoon && distance > 8f && distance < 28f && m_packCallTimer <= 0f)
			{
				m_packCallTimer = 12f;
				PlayAnim(Anim.PackCall, 0.6f);
				m_packBuffTimer = 6f;
				CallPack(target);
				SpawnParticles(m_componentCreature.ComponentBody, 1f);
				return;
			}
			if (m_moonForm == MoonForm.NewMoon && distance >= 4f && distance <= 10f && m_dashTimer <= 0f && m_dashCount <= 0)
			{
				m_dashCount = 3;
				m_dashStepTimer = 0f;
				m_dashTimer = 5f;
				return;
			}
			if (distance <= 3.2f && m_heavyTimer <= 0f)
			{
				float damage = 0.07f;
				if (m_moonForm == MoonForm.FullMoon)
				{
					damage = 0.10f;
				}
				else if (m_moonForm == MoonForm.NewMoon)
				{
					damage = 0.08f;
				}
				if (m_phase2)
				{
					damage *= 1.4f;
				}
				damage *= 1f + 0.2f * m_furyStacks;
				if (CountEnemiesAround(3.5f) >= 2)
				{
					DamageArea(m_componentCreature.ComponentBody.Position, 3.5f, damage * 0.7f, 5f + m_furyStacks, 2f, LanguageControl.Get("ComponentTumbasMoradasBehavior", 7));
					SpawnParticles(m_componentCreature.ComponentBody, 0.8f);
					m_furyStacks = 0;
					m_huntSpeed = 0f;
					m_heavyTimer = 1.8f;
					PlayAnim(Anim.Heavy, 0.5f);
				}
				else if (distance <= 2.6f)
				{
					target.ComponentHealth.Injure(damage, m_componentCreature, false, LanguageControl.Get("ComponentTumbasMoradasBehavior", 5));
					target.ComponentBody.ApplyImpulse(DirectionTo(target) * (5f + m_furyStacks) + Vector3.UnitY * 2f);
					if (m_furyStacks > 0)
					{
						SpawnParticles(target.ComponentBody, 0.6f);
					}
					m_furyStacks = 0;
					m_huntSpeed = 0f;
					m_heavyTimer = m_moonForm == MoonForm.NewMoon ? 0.9f : 1.8f;
					PlayAnim(Anim.Heavy, 0.5f);
				}
			}
		}

		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			base.Save(valuesDictionary, entityToIdMap);

			valuesDictionary.SetValue<bool>("Minion", m_minion);
		}

		public int CountEnemiesAround(float radius)
		{
			if (m_subsystemBodies == null)
			{
				return 0;
			}
			Vector3 center = m_componentCreature.ComponentBody.Position;
			DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
			m_subsystemBodies.FindBodiesAroundPoint(new Vector2(center.X, center.Z), radius, bodies);
			int count = 0;
			for (int i = 0; i < bodies.Count; i++)
			{
				ComponentBody body = bodies.Array[i];
				if (body == m_componentCreature.ComponentBody)
				{
					continue;
				}
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature == null || creature.ComponentHealth.Health <= 0f || IsFaction(creature))
				{
					continue;
				}
				if (Vector3.Distance(body.Position, center) <= radius + 1f)
				{
					count++;
				}
			}
			return count;
		}

		public void CallPack(ComponentCreature target)
		{
			if (m_subsystemBodies == null || target == null)
			{
				return;
			}
			Vector3 position = m_componentCreature.ComponentBody.Position;
			DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
			m_subsystemBodies.FindBodiesAroundPoint(new Vector2(position.X, position.Z), 20f, bodies);
			for (int i = 0; i < bodies.Count; i++)
			{
				ComponentTumbasMoradasBehavior other = bodies.Array[i].Entity.FindComponent<ComponentTumbasMoradasBehavior>();
				if (other == null || other == this)
				{
					continue;
				}
				ComponentCreature creature = bodies.Array[i].Entity.FindComponent<ComponentCreature>();
				if (creature == null || creature.ComponentHealth.Health <= 0f)
				{
					continue;
				}
				other.m_packBuffTimer = 6f;
				other.SpawnParticles(creature.ComponentBody, 1f);
				other.AttackTarget(target);
			}
		}

		public void StartCharge(ComponentCreature target, float impulse, float damage)
		{
			Vector3 direction = DirectionTo(target);
			m_componentCreature.ComponentBody.ApplyImpulse(direction * impulse + Vector3.UnitY * 1f);
			m_chargeHitTimer = 0.7f;
			m_chargeDamage = damage;
			PlayAnim(Anim.Charge, 0.7f);
		}

		public void UpdateChargeHit(ComponentCreature target, float distance)
		{
			if (m_chargeDamage <= 0f)
			{
				return;
			}
			if (m_chargeHitTimer > 0f && distance <= 2.6f)
			{
				target.ComponentHealth.Injure(m_chargeDamage, m_componentCreature, false, LanguageControl.Get("ComponentTumbasMoradasBehavior", 8));
				target.ComponentBody.ApplyImpulse(DirectionTo(target) * 4f + Vector3.UnitY * 1f);
				m_chargeDamage = 0f;
				m_chargeHitTimer = 0f;
				m_recoveryTimer = MathUtils.Max(m_recoveryTimer, 1.5f);
			}
			else if (m_chargeHitTimer <= 0f)
			{
				m_chargeDamage = 0f;
				m_recoveryTimer = MathUtils.Max(m_recoveryTimer, 1.5f);
			}
		}

		public void UpdateDash(ComponentCreature target, float distance, float dt, float damage)
		{
			if (m_dashCount <= 0)
			{
				return;
			}
			m_dashStepTimer -= dt;
			if (m_dashStepTimer > 0f)
			{
				return;
			}
			m_dashStepTimer = 0.35f;
			m_dashCount--;
			PlayAnim(Anim.Dash, 0.35f);
			m_componentCreature.ComponentBody.ApplyImpulse(DirectionTo(target) * 8f + Vector3.UnitY * 1f);
			if (distance <= 2.5f)
			{
				target.ComponentHealth.Injure(damage, m_componentCreature, false, LanguageControl.Get("ComponentTumbasMoradasBehavior", 9));
			}
		}

		public void LaunchParticle(TumbasMoradasParticleSystem.Mode mode, ComponentCreature target, float speed, float gravity, float damping, bool incendiary, float damage, float areaRadius, string cause)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			Vector3 start = m_componentCreature.ComponentCreatureModel.EyePosition + ForwardHorizontal() * 0.9f + Vector3.UnitY * 0.2f;
			Vector3 targetPosition = target.ComponentCreatureModel.EyePosition;
			float distance = Vector3.Distance(start, targetPosition);
			targetPosition += target.ComponentBody.Velocity * (distance / speed * 0.5f);
			Vector3 velocity = Vector3.Normalize(targetPosition - start) * speed;
			if (gravity > 0f)
			{
				velocity += Vector3.UnitY * (distance * 0.22f);
			}
			TumbasMoradasParticleSystem system = new TumbasMoradasParticleSystem(mode);
			system.Position = start;
			system.Velocity = velocity;
			system.Gravity = gravity;
			system.Damping = damping;
			system.Owner = m_componentCreature;
			system.Damage = damage;
			system.AreaRadius = areaRadius;
			system.Cause = cause;
			system.IsIncendiary = incendiary;
			system.Bodies = m_subsystemBodies;
			system.TerrainSubsystem = m_subsystemTerrain;
			system.ParticlesSubsystem = m_subsystemParticles;
			system.Duration = 4f;
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		public bool PlaceTombAt(Vector3 position)
		{
			if (m_subsystemTerrain == null)
			{
				return false;
			}
			int x = (int)Math.Floor(position.X);
			int z = (int)Math.Floor(position.Z);
			int baseY = (int)Math.Floor(position.Y);
			for (int y = baseY + 2; y >= baseY - 3; y--)
			{
				int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
				if (Terrain.ExtractContents(cellValue) != 0)
				{
					continue;
				}
				int belowValue = m_subsystemTerrain.Terrain.GetCellValue(x, y - 1, z);
				int belowContents = Terrain.ExtractContents(belowValue);
				if (belowContents == 0 || belowContents == TumbaMoradaBlock.Index)
				{
					continue;
				}
				if (BlocksManager.Blocks[belowContents].IsNonAttachable(belowValue))
				{
					continue;
				}
				for (int i = 0; i < m_tombs.Count; i++)
				{
					if (m_tombs[i].X == x && m_tombs[i].Y == y && m_tombs[i].Z == z)
					{
						return false;
					}
				}
				int variant = (int)m_random.Float(0f, 3.999f);
				int rotation = m_random.Bool(0.5f) ? 1 : 0;
				int data = TumbaMoradaBlock.SetRotation(TumbaMoradaBlock.SetVariant(0, variant), rotation);
				int value = Terrain.MakeBlockValue(TumbaMoradaBlock.Index, 0, data);
				m_subsystemTerrain.ChangeCell(x, y, z, value);
				PlacedTomb tomb = new PlacedTomb();
				tomb.X = x;
				tomb.Y = y;
				tomb.Z = z;
				tomb.TimeLeft = 10f;
				m_tombs.Add(tomb);
				Vector3 center = new Vector3(x + 0.5f, y, z + 0.5f);
				SpawnParticlesAt(center, 1f);
				return true;
			}
			return false;
		}

		public void UpdateTombas(float dt)
		{
			if (m_tombs.Count == 0)
			{
				return;
			}
			m_tombTickTimer -= dt;
			bool tick = m_tombTickTimer <= 0f;
			if (tick)
			{
				m_tombTickTimer = 1.5f;
			}
			for (int i = m_tombs.Count - 1; i >= 0; i--)
			{
				PlacedTomb tomb = m_tombs[i];
				tomb.TimeLeft -= dt;
				Vector3 center = new Vector3(tomb.X + 0.5f, tomb.Y, tomb.Z + 0.5f);
				int contents = Terrain.ExtractContents(m_subsystemTerrain.Terrain.GetCellValue(tomb.X, tomb.Y, tomb.Z));
				if (contents != TumbaMoradaBlock.Index)
				{
					SpawnParticlesAt(center, 0.7f);
					m_tombs.RemoveAt(i);
					continue;
				}
				if (tomb.TimeLeft <= 0f)
				{
					m_subsystemTerrain.ChangeCell(tomb.X, tomb.Y, tomb.Z, 0);
					m_tombs.RemoveAt(i);
					continue;
				}
				if (tick)
				{
					SpawnParticlesAt(center, 0.7f);
					int hits = DamageArea(center, 3f, 0.01f, -1.2f, 0f, LanguageControl.Get("ComponentTumbasMoradasBehavior", 10));
					if (hits > 0)
					{
						m_componentCreature.ComponentHealth.Heal(MathUtils.Min(hits, 1) * 0.002f);
					}
				}
			}
		}

		public void RemoveAllTombas()
		{
			if (m_tombsCleaned)
			{
				return;
			}
			m_tombsCleaned = true;
			if (m_subsystemTerrain == null)
			{
				m_tombs.Clear();
				return;
			}
			for (int i = 0; i < m_tombs.Count; i++)
			{
				PlacedTomb tomb = m_tombs[i];
				int contents = Terrain.ExtractContents(m_subsystemTerrain.Terrain.GetCellValue(tomb.X, tomb.Y, tomb.Z));
				if (contents == TumbaMoradaBlock.Index)
				{
					m_subsystemTerrain.DestroyCell(0, tomb.X, tomb.Y, tomb.Z, 0, true, false);
				}
			}
			m_tombs.Clear();
		}

		public int DamageArea(Vector3 center, float radius, float damage, float knockback, float upImpulse, string cause)
		{
			if (m_subsystemBodies == null)
			{
				return 0;
			}
			int hits = 0;
			DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
			m_subsystemBodies.FindBodiesAroundPoint(new Vector2(center.X, center.Z), radius, bodies);
			for (int i = 0; i < bodies.Count; i++)
			{
				ComponentBody body = bodies.Array[i];
				if (body == m_componentCreature.ComponentBody)
				{
					continue;
				}
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature == null || creature.ComponentHealth.Health <= 0f || IsFaction(creature))
				{
					continue;
				}
				if (Vector3.Distance(body.Position, center) > radius + 1f)
				{
					continue;
				}
				creature.ComponentHealth.Injure(damage, m_componentCreature, false, cause);
				hits++;
				Vector3 direction = body.Position - center;
				direction.Y = 0f;
				if (direction.LengthSquared() > 0.01f)
				{
					direction = Vector3.Normalize(direction);
					body.ApplyImpulse(direction * knockback + Vector3.UnitY * upImpulse);
				}
			}
			return hits;
		}

		public void UpdateMoonForm()
		{
			if (CreatureType != Type.LiderCalavericoSupremo && CreatureType != Type.LiderCalavericoSupremoAlfa)
			{
				return;
			}
			if (m_transforming || m_subsystemSky == null)
			{
				return;
			}
			MoonForm desired = m_moonForm;
			// En su casa la luna no le afecta: el normal se queda normal
			// y el Alfa se queda Alfa, se pueden ver los dos.
			if (m_subsystemGameInfo != null && m_subsystemGameInfo.DirectoryName.EndsWith(SubsystemTumbasMoradasPortalBehavior.TumbasMoradasFolderName))
			{
				desired = m_moonForm;
			}
			else if (m_subsystemSky.SkyLightIntensity > 0.25f)
			{
				desired = MoonForm.None;
			}
			else if (m_subsystemSky.SkyLightIntensity < 0.1f)
			{
				if (m_subsystemSky.MoonPhase == 0)
				{
					desired = MoonForm.FullMoon;
				}
				else if (m_subsystemSky.MoonPhase == 4)
				{
					desired = MoonForm.NewMoon;
				}
				else
				{
					desired = MoonForm.None;
				}
			}
			if (desired != m_moonForm)
			{
				m_pendingMoonForm = desired;
				m_transforming = true;
				m_transformTimer = 2f;
				PlayAnim(Anim.Transform, 2f);
				SpawnParticles(m_componentCreature.ComponentBody, 2f);
			}
		}

		public void UpdateTransform(float dt)
		{
			if (!m_transforming)
			{
				return;
			}
			m_transformTimer -= dt;
			if (m_transformTimer <= 0f)
			{
				m_transforming = false;
				m_moonForm = m_pendingMoonForm;
				m_comboCount = 0;
				m_dashCount = 0;
				m_chargeHitTimer = 0f;
				m_chargeDamage = 0f;
			}
		}

		public void UpdateCompanion()
		{
			m_companionAlive = false;
			if (CreatureType != Type.LaMuerteX && CreatureType != Type.ElSenorDeLasTumbasMoradas)
			{
				return;
			}
			Vector3 position = m_componentCreature.ComponentBody.Position;
			DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
			m_subsystemBodies.FindBodiesAroundPoint(new Vector2(position.X, position.Z), 20f, bodies);
			for (int i = 0; i < bodies.Count; i++)
			{
				ComponentTumbasMoradasBehavior other = bodies.Array[i].Entity.FindComponent<ComponentTumbasMoradasBehavior>();
				if (other == null || other == this || other.m_minion)
				{
					continue;
				}
				ComponentCreature creature = bodies.Array[i].Entity.FindComponent<ComponentCreature>();
				if (creature == null || creature.ComponentHealth.Health <= 0f)
				{
					continue;
				}
				if (CreatureType == Type.LaMuerteX && other.CreatureType == Type.ElSenorDeLasTumbasMoradas)
				{
					m_companionAlive = true;
				}
				if (CreatureType == Type.ElSenorDeLasTumbasMoradas && other.CreatureType == Type.LaMuerteX)
				{
					m_companionAlive = true;
				}
			}
		}

		public void CallFactionHelp(ComponentCreature attacker)
		{
			Vector3 position = m_componentCreature.ComponentBody.Position;
			DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
			m_subsystemBodies.FindBodiesAroundPoint(new Vector2(position.X, position.Z), 20f, bodies);
			for (int i = 0; i < bodies.Count; i++)
			{
				ComponentTumbasMoradasBehavior other = bodies.Array[i].Entity.FindComponent<ComponentTumbasMoradasBehavior>();
				if (other == null || other == this || other.m_chaseBehavior == null)
				{
					continue;
				}
				if (other.m_chaseBehavior.Target == null)
				{
					other.AttackTarget(attacker);
				}
			}
		}

		public void AttackTarget(ComponentCreature target)
		{
			if (m_chaseBehavior != null && target != null && !IsFaction(target))
			{
				m_chaseBehavior.Attack(target, 32f, 60f, true);
			}
		}

		public bool IsFaction(ComponentCreature creature)
		{
			return creature != null && creature.Entity.FindComponent<ComponentTumbasMoradasBehavior>() != null;
		}

		public Vector3 ForwardHorizontal()
		{
			Vector3 forward = m_componentCreature.ComponentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() < 0.001f)
			{
				return Vector3.UnitZ;
			}
			return Vector3.Normalize(forward);
		}

		public Vector3 DirectionTo(ComponentCreature target)
		{
			Vector3 direction = target.ComponentBody.Position - m_componentCreature.ComponentBody.Position;
			direction.Y = 0f;
			if (direction.LengthSquared() < 0.001f)
			{
				return ForwardHorizontal();
			}
			return Vector3.Normalize(direction);
		}

		public bool IsFacing(ComponentCreature target, float threshold)
		{
			return Vector3.Dot(ForwardHorizontal(), DirectionTo(target)) > threshold;
		}

		public void CaptureBase()
		{
			if (m_baseCaptured)
			{
				return;
			}
			ComponentLocomotion locomotion = m_componentCreature.ComponentLocomotion;
			if (locomotion != null && locomotion.WalkSpeed > 0f)
			{
				m_baseWalkSpeed = locomotion.WalkSpeed;
				m_baseBoxSize = m_componentCreature.ComponentBody.BoxSize;
				m_baseCaptured = true;
			}
		}

		public float GetSpeedMultiplier()
		{
			float multiplier = 1f;
			if (m_transforming)
			{
				multiplier *= 0.2f;
			}
			if (m_recoveryTimer > 0f)
			{
				multiplier *= 0.3f;
			}
			if (m_packBuffTimer > 0f)
			{
				multiplier *= 1.2f;
			}
			if (CreatureType == Type.LaMuerteX && m_componentCreature.ComponentHealth.Health < 0.5f)
			{
				multiplier *= 1.1f;
			}
			if (CreatureType == Type.ElSenorDeLasTumbasMoradas)
			{
				if (m_companionAlive)
				{
					multiplier *= 1.15f;
				}
				if (m_vengeance)
				{
					multiplier *= 1.1f;
				}
			}
			if (CreatureType == Type.LiderCalavericoSupremo)
			{
				if (m_moonForm == MoonForm.FullMoon)
				{
					multiplier *= 0.62f;
				}
				else if (m_moonForm == MoonForm.NewMoon)
				{
					multiplier *= 1.28f;
				}
				else if (m_reengageTimer > 0f)
				{
					multiplier *= 1.25f;
				}
			}
			if (CreatureType == Type.LiderCalavericoSupremoAlfa)
			{
				if (m_moonForm == MoonForm.FullMoon)
				{
					multiplier *= 0.88f;
				}
				else if (m_moonForm == MoonForm.NewMoon)
				{
					multiplier *= 1.4f;
				}
				multiplier *= 1f + m_huntSpeed;
			}
			if (m_minion)
			{
				multiplier *= 1.1f;
			}
			return multiplier;
		}

		public void ApplySpeedAndSize()
		{
			if (!m_baseCaptured)
			{
				return;
			}
			float multiplier = GetSpeedMultiplier();
			if (multiplier != m_lastSpeedMultiplier)
			{
				m_lastSpeedMultiplier = multiplier;
				m_componentCreature.ComponentLocomotion.WalkSpeed = m_baseWalkSpeed * multiplier;
			}
			float boxScale = 1f;
			if (m_minion)
			{
				boxScale = 0.75f;
			}
			else if (CreatureType == Type.LiderCalavericoSupremoAlfa && m_phase2)
			{
				boxScale = 1.3f;
			}
			if (boxScale != m_lastBoxScale)
			{
				m_lastBoxScale = boxScale;
				m_componentCreature.ComponentBody.BoxSize = new Vector3(
					m_baseBoxSize.X * boxScale,
					m_baseBoxSize.Y * boxScale,
					m_baseBoxSize.Z * boxScale);
			}
		}

		public void SpawnParticles(ComponentBody followBody, float duration)
		{
			if (m_subsystemParticles == null || followBody == null)
			{
				return;
			}
			TumbasMoradasParticleSystem system = new TumbasMoradasParticleSystem(TumbasMoradasParticleSystem.Mode.Aura);
			system.FollowBody = followBody;
			system.BoundingBox = followBody.BoundingBox;
			system.Position = followBody.Position;
			system.Duration = duration;
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		public void DecrementTimers(float dt)
		{
			m_animTime = MathUtils.Max(m_animTime - dt, 0f);
			m_flameTimer = MathUtils.Max(m_flameTimer - dt, 0f);
			m_fireballTimer = MathUtils.Max(m_fireballTimer - dt, 0f);
			m_rockTimer = MathUtils.Max(m_rockTimer - dt, 0f);
			m_scytheTimer = MathUtils.Max(m_scytheTimer - dt, 0f);
			m_summonTimer = MathUtils.Max(m_summonTimer - dt, 0f);
			m_comboTimer = MathUtils.Max(m_comboTimer - dt, 0f);
			m_heavyTimer = MathUtils.Max(m_heavyTimer - dt, 0f);
			m_slamTimer = MathUtils.Max(m_slamTimer - dt, 0f);
			m_chargeTimer = MathUtils.Max(m_chargeTimer - dt, 0f);
			m_chargeHitTimer = MathUtils.Max(m_chargeHitTimer - dt, 0f);
			m_roarTimer = MathUtils.Max(m_roarTimer - dt, 0f);
			m_packCallTimer = MathUtils.Max(m_packCallTimer - dt, 0f);
			m_packBuffTimer = MathUtils.Max(m_packBuffTimer - dt, 0f);
			m_recoveryTimer = MathUtils.Max(m_recoveryTimer - dt, 0f);
			m_dashTimer = MathUtils.Max(m_dashTimer - dt, 0f);
			m_strafeTimer = MathUtils.Max(m_strafeTimer - dt, 0f);
			m_dodgeTimer = MathUtils.Max(m_dodgeTimer - dt, 0f);
			m_reengageTimer = MathUtils.Max(m_reengageTimer - dt, 0f);
			if (m_rootTimer > 0f)
			{
				m_rootTimer -= dt;
			}
			if (m_markTimer > 0f)
			{
				m_markTimer -= dt;
				if (m_markTimer <= 0f)
				{
					m_marks = 0;
					m_markedTarget = null;
				}
			}
		}

		public void SpawnParticlesAt(Vector3 position, float duration)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			TumbasMoradasParticleSystem system = new TumbasMoradasParticleSystem(TumbasMoradasParticleSystem.Mode.Aura);
			system.FollowBody = null;
			BoundingBox box = new BoundingBox();
			box.Min = position + new Vector3(-0.5f, 0f, -0.5f);
			box.Max = position + new Vector3(0.5f, 1.5f, 0.5f);
			system.BoundingBox = box;
			system.Position = position;
			system.Duration = duration;
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		public void PlayAnim(Anim anim, float duration)
		{
			m_anim = anim;
			m_animDuration = duration;
			m_animTime = duration;
		}

		public void EnsureAnimationHook()
		{
			if (m_humanModel == null && m_componentCreature != null)
			{
				m_humanModel = m_componentCreature.ComponentCreatureModel as ComponentHumanModel;
				if (m_humanModel == null)
				{
					m_humanModel = Entity.FindComponent<ComponentHumanModel>();
				}
			}
			if (m_humanModel != null && m_humanModel.OnAnimate != null)
			{
				m_humanModel.OnAnimate = null;
			}
		}

		public Anim GetCurrentAnim(out float phase)
		{
			phase = 0f;
			if (m_animTime > 0f && m_anim != Anim.None && m_animDuration > 0f)
			{
				phase = MathUtils.Saturate(1f - m_animTime / m_animDuration);
				return m_anim;
			}
			return Anim.None;
		}

		public void UpdatePlayerOverlay(float dt)
		{
			if (m_minion)
			{
				m_overlayFactor = 0f;
				m_overlayDuration = 0f;
				m_overlayPlayer = null;
				return;
			}
			ComponentPlayer player = m_markedTarget as ComponentPlayer;
			if (player == null)
			{
				player = m_vengeanceTarget as ComponentPlayer;
			}
			if (player == null && m_chaseBehavior != null)
			{
				player = m_chaseBehavior.Target as ComponentPlayer;
			}
			if (player == null)
			{
				player = m_overlayPlayer;
			}
			float exposureFactor = 0f;
			if (player != null && player.ComponentHealth.Health > 0f && m_componentCreature.ComponentHealth.Health > 0f)
			{
				float distance = Vector3.Distance(m_componentCreature.ComponentBody.Position, player.ComponentBody.Position);
				float rangeFactor = 0f;
				if (CreatureType == Type.ElSenorDeLasTumbasMoradas)
				{
					if (m_chaseBehavior != null && m_chaseBehavior.Target == player)
					{
						exposureFactor = 0.25f;
					}
					if (m_rootTimer > 0f && m_markedTarget == player)
					{
						exposureFactor = 0.85f + 0.15f * MathF.Sin((2.5f - m_rootTimer) * 12f);
					}
					else if (m_markedTarget == player && m_marks == 1)
					{
						exposureFactor = 0.35f;
					}
					else if (m_markedTarget == player && m_marks >= 2)
					{
						exposureFactor = 0.6f;
					}
					if (m_vengeance && m_vengeanceTarget == player)
					{
						exposureFactor = MathUtils.Max(exposureFactor, 0.45f);
					}
					rangeFactor = MathUtils.Saturate(1f - (distance - 8f) / 12f);
				}
				else if (CreatureType == Type.LaMuerteX)
				{
					if (m_fireballTimer > 3f || m_flameTimer > 2.05f || m_rockTimer > 7.45f)
					{
						exposureFactor = 0.5f;
					}
					rangeFactor = MathUtils.Saturate(1f - (distance - 16f) / 16f);
				}
				exposureFactor *= rangeFactor;
			}
			if (exposureFactor > 0f)
			{
				m_overlayDuration = MathUtils.Max(m_overlayDuration, 2f * exposureFactor);
			}
			m_overlayDuration -= dt;
			float targetFactor = MathUtils.Saturate(0.5f * m_overlayDuration);
			m_overlayFactor = MathUtils.Saturate(m_overlayFactor + 2f * dt * (targetFactor - m_overlayFactor));
			if (m_overlayFactor <= 0.01f)
			{
				m_overlayFactor = 0f;
				m_overlayDuration = 0f;
				m_overlayPlayer = null;
				return;
			}
			m_overlayPlayer = player;
			if (player == null || player.ComponentScreenOverlays == null)
			{
				return;
			}
			if (CreatureType == Type.ElSenorDeLasTumbasMoradas && m_overlayFactor > 0.15f)
			{
				if (m_rootTimer > 0f && m_markedTarget == player)
				{
					ComponentScreenOverlays overlays = player.ComponentScreenOverlays;
					overlays.FloatingMessage = LanguageControl.Get("ComponentTumbasMoradasBehavior", 13);
					overlays.FloatingMessageFactor = MathUtils.Saturate(2f * (m_overlayFactor - 0.5f));
				}
			}
		}

		public void Draw(Camera camera, int drawOrder)
		{
			if (m_overlayPlayer == null || m_overlayFactor <= 0.01f || m_overlayPlayer.ComponentScreenOverlays == null)
			{
				return;
			}
			if (m_overlayPlayer.GameWidget != camera.GameWidget)
			{
				return;
			}
			float innerFactor = MathUtils.Saturate(2f * (m_overlayFactor - 0.5f));
			m_overlayPlayer.ComponentScreenOverlays.DrawOverlay(camera, new Color(110, 50, 190), innerFactor, m_overlayFactor);
		}

		// Fase 5: avisa una sola vez al portal para el sello de la zona.
		public void NotifyDeathOnce()
		{
			if (m_deathNotified || m_componentCreature == null || m_componentCreature.ComponentBody == null)
			{
				return;
			}
			m_deathNotified = true;
			if (m_minion)
			{
				return;
			}
			SubsystemTumbasMoradasPortalBehavior portalBehavior = Project.FindSubsystem<SubsystemTumbasMoradasPortalBehavior>(true);
			if (portalBehavior != null)
			{
				portalBehavior.OnFactionCreatureDeath(CreatureType, m_componentCreature.ComponentBody.Position, m_componentCreature.DisplayName);
			}
		}

		public class PlacedTomb
		{
			public int X;
			public int Y;
			public int Z;
			public float TimeLeft;
		}
	}
}
