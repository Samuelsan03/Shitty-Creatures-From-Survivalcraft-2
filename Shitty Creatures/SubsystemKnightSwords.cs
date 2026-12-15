using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	/// <summary>
	///     Rocket Knight sword combat subsystem, styled after the source games WITHOUT any jetpack usage:
	///     - Rapid slash: every real swing also emits a short-range energy arc that damages enemies in
	///       front of the player (RKA 1993: the sword "injures up-close enemies, and also sends a
	///       projectile spinning forward in a medium range").
	///     - Spin slash: attack while crouching for a 360-degree flurry of slashes around the player,
	///       in place (Sparkster 1994 Genesis ground spin attack).
	///     - Burst Shot: hold the AIM control to charge the sword, release (or fill the meter) to fire
	///       a piercing energy bolt (Rocket Knight 2010; the SNES game charges "until a meter is full").
	///     - Parry: while a slash is freshly active the player deflects most attack damage, with sparks
	///       as feedback (RKA 1993 duels: block Axel's projectiles with your own attacks;
	///       Rocket Knight 2010: "defend himself from projectiles using attacks").
	///     Self-contained SubsystemBlockBehavior: no edits to ComponentMiner/ComponentPlayer/ComponentHealth.
	///     Swing detection is driven by the vanilla PlayerStats.MeleeAttacks counter, so it works with
	///     both the immediate and the pending (ExecuteHit) melee paths of this codebase.
	/// </summary>
	public class SubsystemKnightSwords : SubsystemBlockBehavior, IUpdateable
	{
		// ------------------------------------------------------------------ tuning (game feel)

		public const float SlashArcReach = 3.2f;

		public const float SlashArcConeDot = 0.45f;

		public const float SlashArcDamageFactor = 0.6f;

		public const float SpinRadius = 2.75f;

		public const float SpinDamageFactor = 0.8f;

		public const float SpinCooldown = 1.5f;

		public const float ChargeDuration = 1.2f;

		public const float MinChargeToFire = 0.3f;

		public const float BeamRange = 12f;

		public const float BeamCorridorWidth = 0.9f;

		public const float ParryWindowDuration = 0.3f;

		public const float ParryResilienceFactor = 6f;

		public const bool AutoReleaseAtFullCharge = true;

		public const float FallbackMeleePower = 6.5f;

		// ------------------------------------------------------------------ SubsystemBlockBehavior

		public override int[] HandledBlocks
		{
			get
			{
				return new int[] { SparksterSwordBlock.Index, AxelGearSwordBlock.Index };
			}
		}

		/// <summary>
		///     Aim control = charge the sword (Rocket Knight 2010 Burst Shot). InProgress begins (and
		///     keeps) the charge, Completed fires the bolt (auto-fires at full meter from Update as
		///     well), Cancelled drops the charge without firing.
		/// </summary>
		public override bool OnAim(Ray3 aim, ComponentMiner componentMiner, AimState state)
		{
			ComponentPlayer componentPlayer = componentMiner.ComponentPlayer;
			if (componentPlayer == null)
			{
				return false;
			}
			KnightSwordBlock.SwordType swordType = KnightSwordBlock.SwordTypeOf(componentMiner.ActiveBlockValue);
			if (swordType == KnightSwordBlock.SwordType.None)
			{
				return false;
			}
			PlayerState playerState = this.GetPlayerState(componentPlayer);
			if (state == AimState.InProgress)
			{
				// InProgress keeps arriving while the aim is held, so begin the charge only once.
				if (!playerState.Charging)
				{
					playerState.Charging = true;
					playerState.ChargeTime = 0f;
					playerState.ChargingSword = swordType;
					playerState.ChargeParticles = KnightSwordParticleSystem.CreateCharge(SubsystemKnightSwords.ToParticleSwordType(swordType), this.GetBladeTip(componentPlayer));
					this.m_subsystemParticles.AddParticleSystem(playerState.ChargeParticles, false);
				}
				return true;
			}
			if (state == AimState.Completed)
			{
				if (playerState.Charging)
				{
					this.FireBurstBeam(componentPlayer, playerState, componentMiner);
				}
				return true;
			}
			if (state == AimState.Cancelled)
			{
				this.CancelCharge(playerState);
			}
			return playerState.Charging;
		}

		public override void Load(ValuesDictionary valuesDictionary)
		{
			base.Load(valuesDictionary);
			this.m_subsystemTime = base.Project.FindSubsystem<SubsystemTime>(true);
			this.m_subsystemBodies = base.Project.FindSubsystem<SubsystemBodies>(true);
			this.m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
			this.m_subsystemAudio = base.Project.FindSubsystem<SubsystemAudio>(true);
		}

		public override void OnEntityAdded(Entity entity)
		{
			ComponentPlayer componentPlayer = entity.FindComponent<ComponentPlayer>();
			if (componentPlayer != null)
			{
				this.m_players.Add(componentPlayer);
			}
		}

		public override void OnEntityRemoved(Entity entity)
		{
			ComponentPlayer componentPlayer = entity.FindComponent<ComponentPlayer>();
			if (componentPlayer != null)
			{
				PlayerState playerState;
				if (this.m_states.TryGetValue(componentPlayer, out playerState))
				{
					this.CleanupPlayer(playerState);
					this.m_states.Remove(componentPlayer);
				}
				this.m_players.Remove(componentPlayer);
			}
		}

		// ------------------------------------------------------------------ IUpdateable

		public UpdateOrder UpdateOrder
		{
			get
			{
				return UpdateOrder.Default;
			}
		}

		public void Update(float dt)
		{
			for (int i = 0; i < this.m_players.Count; i++)
			{
				this.UpdatePlayer(this.m_players[i], dt);
			}
		}

		// ------------------------------------------------------------------ per-player logic

		private void UpdatePlayer(ComponentPlayer player, float dt)
		{
			PlayerState state = this.GetPlayerState(player);
			ComponentMiner componentMiner = player.Entity.FindComponent<ComponentMiner>();
			KnightSwordBlock.SwordType swordType = KnightSwordBlock.SwordType.None;
			if (componentMiner != null)
			{
				swordType = KnightSwordBlock.SwordTypeOf(componentMiner.ActiveBlockValue);
			}
			state.SwordVisualType = swordType;

			// charge bookkeeping (Burst Shot)
			if (state.Charging)
			{
				if (componentMiner == null || swordType != state.ChargingSword)
				{
					this.CancelCharge(state);
				}
				else
				{
					state.ChargeTime += dt;
					if (state.ChargeParticles != null)
					{
						state.ChargeParticles.MoveTo(this.GetBladeTip(player));
					}
					if (AutoReleaseAtFullCharge && state.ChargeTime >= ChargeDuration)
					{
						this.FireBurstBeam(player, state, componentMiner);
					}
				}
			}

			// swing detection via the vanilla melee counter (only real swings count)
			PlayerStats playerStats = player.PlayerStats;
			if (playerStats != null)
			{
				long attacks = playerStats.MeleeAttacks;
				if (attacks > state.LastMeleeAttacks)
				{
					state.LastMeleeAttacks = attacks;
					if (componentMiner != null && swordType != KnightSwordBlock.SwordType.None)
					{
						this.OnSwordSwing(player, state, componentMiner, swordType);
					}
				}
				else
				{
					state.LastMeleeAttacks = attacks;
				}
			}

			this.UpdateParry(player, state);
		}

		private void OnSwordSwing(ComponentPlayer player, PlayerState state, ComponentMiner componentMiner, KnightSwordBlock.SwordType swordType)
		{
			ComponentBody componentBody = player.ComponentBody;
			ComponentCreatureModel componentCreatureModel = player.ComponentCreatureModel;
			Vector3 eyePosition = componentCreatureModel.EyePosition;
			Vector3 forwardVector = Vector3.Normalize(componentCreatureModel.EyeRotation.GetForwardVector());
			float meleePower = this.GetSwordPower(componentMiner);
			if (componentBody.IsCrouching)
			{
				// Sparkster 1994: crouching attack = ground spin slash, a flurry in all directions, in place
				this.TrySpinSlash(player, state, swordType, meleePower);
				return;
			}
			this.SlashArc(player, state, swordType, eyePosition, forwardVector, meleePower);
		}

		/// <summary>Rapid slash + short-range energy arc (RKA 1993).</summary>
		private void SlashArc(ComponentPlayer player, PlayerState state, KnightSwordBlock.SwordType swordType, Vector3 eyePosition, Vector3 forwardVector, float meleePower)
		{
			Vector3 bladeTip = eyePosition + 0.55f * forwardVector - 0.15f * Vector3.UnitY;
			KnightSwordParticleSystem particleSystem = KnightSwordParticleSystem.CreateSlashArc(SubsystemKnightSwords.ToParticleSwordType(swordType), bladeTip, forwardVector);
			this.m_subsystemParticles.AddParticleSystem(particleSystem, false);
			// El objetivo del punto de mira ya recibe el golpe del juego base.
			// El arco solo debe pegar a los demás, si no el golpe principal es doble.
			ComponentBody primary = this.FindPrimaryTarget(player, eyePosition, forwardVector);
			int hits = this.DamageCone(player, eyePosition, forwardVector, SlashArcReach, SlashArcConeDot, meleePower * SlashArcDamageFactor, true, primary);
			if (hits > 0)
			{
				this.m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, this.m_random.Float(-0.1f, 0.1f), player.ComponentBody.Position, 3f, false);
			}
			this.OpenParryWindow(player, state);
		}

		private int DamageCone(ComponentCreature attacker, Vector3 start, Vector3 direction, float reach, float coneDot, float damage, bool isMeleeAttack, ComponentBody primaryToSkip)
		{
			ComponentBody attackerBody = attacker.ComponentBody;
			Vector3 horizontalDirection = new Vector3(direction.X, 0f, direction.Z);
			if (horizontalDirection.LengthSquared() < 0.0001f)
			{
				horizontalDirection = Vector3.UnitX;
			}
			else
			{
				horizontalDirection = Vector3.Normalize(horizontalDirection);
			}
			// Origen a la altura del torso, no en el ojo. Así no depende del pitch de la cámara.
			Vector3 coneOrigin = attackerBody.Position + new Vector3(0f, 0.9f, 0f);
			Vector3 end = coneOrigin + horizontalDirection * reach;
			this.m_bodies.Clear();
			this.m_subsystemBodies.FindBodiesInArea(new Vector2(coneOrigin.X, coneOrigin.Z), new Vector2(end.X, end.Z), this.m_bodies);
			int hits = 0;
			for (int i = 0; i < this.m_bodies.Count; i++)
			{
				ComponentBody target = this.m_bodies.Array[i];
				if (target == primaryToSkip)
				{
					continue;
				}
				if (!SubsystemKnightSwords.IsTargetable(target, attackerBody))
				{
					continue;
				}
				// Solape vertical: la espada barre a la altura del cuerpo.
				if (target.BoundingBox.Max.Y < coneOrigin.Y - 1.1f || target.BoundingBox.Min.Y > coneOrigin.Y + 1.1f)
				{
					continue;
				}
				Vector3 targetCenter = target.BoundingBox.Center();
				float dx = targetCenter.X - coneOrigin.X;
				float dz = targetCenter.Z - coneOrigin.Z;
				float distance = MathF.Sqrt(dx * dx + dz * dz);
				if (distance > reach + 0.75f || distance < 0.05f)
				{
					continue;
				}
				float dot = (dx * horizontalDirection.X + dz * horizontalDirection.Z) / distance;
				if (dot < coneDot)
				{
					continue;
				}
				float along = dx * horizontalDirection.X + dz * horizontalDirection.Z;
				Vector3 hitPoint = new Vector3(coneOrigin.X + horizontalDirection.X * along, targetCenter.Y, coneOrigin.Z + horizontalDirection.Z * along);
				ComponentMiner.AttackBody(target, attacker, hitPoint, horizontalDirection, damage * this.m_random.Float(0.9f, 1.1f), isMeleeAttack);
				hits++;
			}
			return hits;
		}

		/// <summary>360-degree spin slash around the player (Sparkster 1994 ground spin).</summary>
		private void TrySpinSlash(ComponentPlayer player, PlayerState state, KnightSwordBlock.SwordType swordType, float meleePower)
		{
			if (this.m_subsystemTime.GameTime < state.SpinCooldownTime)
			{
				return;
			}
			state.SpinCooldownTime = this.m_subsystemTime.GameTime + SpinCooldown;
			ComponentBody componentBody = player.ComponentBody;
			Vector3 center = componentBody.Position + new Vector3(0f, 0.7f, 0f);
			this.m_subsystemParticles.AddParticleSystem(KnightSwordParticleSystem.CreateSpinRing(SubsystemKnightSwords.ToParticleSwordType(swordType), center), false);
			ComponentCreatureModel componentCreatureModel = player.ComponentCreatureModel;
			Vector3 forwardVector = Vector3.Normalize(componentCreatureModel.EyeRotation.GetForwardVector());
			ComponentBody primary = this.FindPrimaryTarget(player, componentCreatureModel.EyePosition, forwardVector);
			this.m_bodies.Clear();
			this.m_subsystemBodies.FindBodiesAroundPoint(new Vector2(componentBody.Position.X, componentBody.Position.Z), SpinRadius, this.m_bodies);
			int hits = 0;
			for (int i = 0; i < this.m_bodies.Count; i++)
			{
				ComponentBody target = this.m_bodies.Array[i];
				if (target == primary)
				{
					continue;
				}
				if (!SubsystemKnightSwords.IsTargetable(target, componentBody))
				{
					continue;
				}
				Vector3 targetCenter = target.BoundingBox.Center();
				float dx = targetCenter.X - componentBody.Position.X;
				float dz = targetCenter.Z - componentBody.Position.Z;
				float distance = MathF.Sqrt(dx * dx + dz * dz);
				if (distance > SpinRadius + 0.75f)
				{
					continue;
				}
				Vector3 hitDirection = (distance > 0.01f) ? new Vector3(dx / distance, 0f, dz / distance) : Vector3.UnitX;
				ComponentMiner.AttackBody(target, player, targetCenter, hitDirection, meleePower * SpinDamageFactor * this.m_random.Float(0.9f, 1.1f), true);
				hits++;
			}
			if (hits > 0)
			{
				this.m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, this.m_random.Float(-0.35f, -0.15f), componentBody.Position, 3f, false);
			}
			this.OpenParryWindow(player, state);
		}

		/// <summary>Charged piercing energy bolt (Rocket Knight 2010 Burst Shot).</summary>
		private void FireBurstBeam(ComponentPlayer player, PlayerState state, ComponentMiner componentMiner)
		{
			bool wasCharging = state.Charging;
			KnightSwordBlock.SwordType chargingSword = state.ChargingSword;
			float chargeTime = state.ChargeTime;
			this.CancelCharge(state);
			if (!wasCharging)
			{
				return;
			}
			if (chargeTime < MinChargeToFire)
			{
				// not enough charge: just a puff of sparks at the blade
				this.m_subsystemParticles.AddParticleSystem(KnightSwordParticleSystem.CreateDeflectSpark(SubsystemKnightSwords.ToParticleSwordType(chargingSword), this.GetBladeTip(player)), false);
				return;
			}
			float chargeRatio = MathUtils.Saturate(chargeTime / ChargeDuration);
			ComponentCreatureModel componentCreatureModel = player.ComponentCreatureModel;
			Vector3 eyePosition = componentCreatureModel.EyePosition;
			Vector3 forwardVector = Vector3.Normalize(componentCreatureModel.EyeRotation.GetForwardVector());
			Vector3 start = eyePosition + 0.4f * forwardVector;
			Vector3 end = eyePosition + BeamRange * forwardVector;
			this.m_subsystemParticles.AddParticleSystem(KnightSwordParticleSystem.CreateBurstBeam(SubsystemKnightSwords.ToParticleSwordType(chargingSword), start, end), false);
			// the Burst Shot "does less damage than other attacks" but pierces everything in the line
			float damage = this.GetSwordPower(componentMiner) * (0.45f + 0.55f * chargeRatio);
			this.DamageCorridor(player, eyePosition, forwardVector, BeamRange, BeamCorridorWidth, damage);
			this.m_subsystemAudio.PlaySound("Audio/Swoosh", 1f, this.m_random.Float(-0.05f, 0.15f), player.ComponentBody.Position, 3f, false);
		}

		// ------------------------------------------------------------------ parry (deflect)

		/// <summary>
		///     While a slash is freshly active most attack damage is deflected (RKA 1993 duel blocking /
		///     RK 2010 "defend himself from projectiles using attacks"), with sparks on blocked hits.
		/// </summary>
		private void OpenParryWindow(ComponentPlayer player, PlayerState state)
		{
			ComponentHealth componentHealth = state.Health;
			if (componentHealth == null)
			{
				return;
			}
			if (!state.ParryActive)
			{
				state.ParryActive = true;
				state.SavedAttackResilienceFactor = componentHealth.AttackResilienceFactor;
			}
			state.ParryWindowEnd = this.m_subsystemTime.GameTime + ParryWindowDuration;
			componentHealth.AttackResilienceFactor = MathUtils.Max(state.SavedAttackResilienceFactor, ParryResilienceFactor);
		}

		private void UpdateParry(ComponentPlayer player, PlayerState state)
		{
			ComponentHealth componentHealth = state.Health;
			if (componentHealth == null)
			{
				return;
			}
			if (state.ParryActive && this.m_subsystemTime.GameTime > state.ParryWindowEnd)
			{
				componentHealth.AttackResilienceFactor = state.SavedAttackResilienceFactor;
				state.ParryActive = false;
			}
			float health = componentHealth.Health;
			if (state.ParryActive && state.LastHealth - health > 0.0001f)
			{
				this.m_subsystemParticles.AddParticleSystem(KnightSwordParticleSystem.CreateDeflectSpark(SubsystemKnightSwords.ToParticleSwordType(state.SwordVisualType), player.ComponentBody.Position + new Vector3(0f, 1.1f, 0f)), false);
			}
			state.LastHealth = health;
		}

		// ------------------------------------------------------------------ damage helpers

		private int DamageCone(ComponentCreature attacker, Vector3 start, Vector3 direction, float reach, float coneDot, float damage, bool isMeleeAttack)
		{
			Vector3 end = start + direction * reach;
			this.m_bodies.Clear();
			this.m_subsystemBodies.FindBodiesInArea(new Vector2(start.X, start.Z), new Vector2(end.X, end.Z), this.m_bodies);
			ComponentBody attackerBody = attacker.ComponentBody;
			int hits = 0;
			for (int i = 0; i < this.m_bodies.Count; i++)
			{
				ComponentBody target = this.m_bodies.Array[i];
				if (!SubsystemKnightSwords.IsTargetable(target, attackerBody))
				{
					continue;
				}
				Vector3 targetCenter = target.BoundingBox.Center();
				Vector3 toTarget = targetCenter - start;
				float distance = toTarget.Length();
				if (distance > reach + 0.75f || distance < 0.05f)
				{
					continue;
				}
				if (Vector3.Dot(toTarget * (1f / distance), direction) < coneDot)
				{
					continue;
				}
				Vector3 hitPoint = start + Vector3.Dot(toTarget, direction) * direction;
				ComponentMiner.AttackBody(target, attacker, hitPoint, direction, damage * this.m_random.Float(0.9f, 1.1f), isMeleeAttack);
				hits++;
			}
			return hits;
		}

		private int DamageCorridor(ComponentCreature attacker, Vector3 start, Vector3 direction, float range, float width, float damage)
		{
			Vector3 end = start + direction * range;
			this.m_bodies.Clear();
			this.m_subsystemBodies.FindBodiesInArea(new Vector2(start.X, start.Z), new Vector2(end.X, end.Z), this.m_bodies);
			ComponentBody attackerBody = attacker.ComponentBody;
			int hits = 0;
			for (int i = 0; i < this.m_bodies.Count; i++)
			{
				ComponentBody target = this.m_bodies.Array[i];
				if (!SubsystemKnightSwords.IsTargetable(target, attackerBody))
				{
					continue;
				}
				Vector3 targetCenter = target.BoundingBox.Center();
				Vector3 toTarget = targetCenter - start;
				float along = Vector3.Dot(toTarget, direction);
				if (along < -0.5f || along > range + 0.75f)
				{
					continue;
				}
				float lateral = (toTarget - along * direction).Length();
				if (lateral > width + 0.55f)
				{
					continue;
				}
				float clamped = MathUtils.Min(MathUtils.Max(along, 0f), range);
				Vector3 hitPoint = start + clamped * direction;
				ComponentMiner.AttackBody(target, attacker, hitPoint, direction, damage * this.m_random.Float(0.9f, 1.1f), false);
				hits++;
			}
			return hits;
		}

		private static bool IsTargetable(ComponentBody target, ComponentBody attackerBody)
		{
			if (target == null || target == attackerBody || target.Entity == attackerBody.Entity)
			{
				return false;
			}
			if (target.IsChildOfBody(attackerBody) || attackerBody.IsChildOfBody(target))
			{
				return false;
			}
			return target.Entity.IsAddedToProject;
		}

		// ------------------------------------------------------------------ misc helpers

		private ComponentBody FindPrimaryTarget(ComponentPlayer player, Vector3 eyePosition, Vector3 forwardVector)
		{
			ComponentBody attackerBody = player.ComponentBody;
			BodyRaycastResult? result = this.m_subsystemBodies.Raycast(
				eyePosition,
				eyePosition + forwardVector * SlashArcReach,
				0.1f,
				(ComponentBody body, float distance) => SubsystemKnightSwords.IsTargetable(body, attackerBody));
			return (result != null) ? result.Value.ComponentBody : null;
		}

		private float GetSwordPower(ComponentMiner componentMiner)
		{
			int value = componentMiner.ActiveBlockValue;
			Block block = BlocksManager.Blocks[Terrain.ExtractContents(value)];
			float meleePower = block.GetMeleePower(value);
			if (meleePower <= 1.01f)
			{
				// 1f es el DefaultMeleePower del Block base, no un poder real.
				// Antes el fallback pedía <= 0f y nunca se disparaba.
				return FallbackMeleePower;
			}
			return meleePower;
		}

		private Vector3 GetBladeTip(ComponentPlayer player)
		{
			ComponentCreatureModel componentCreatureModel = player.ComponentCreatureModel;
			Vector3 eyePosition = componentCreatureModel.EyePosition;
			Vector3 forwardVector = Vector3.Normalize(componentCreatureModel.EyeRotation.GetForwardVector());
			return eyePosition + 0.55f * forwardVector - 0.15f * Vector3.UnitY;
		}

		private PlayerState GetPlayerState(ComponentPlayer player)
		{
			PlayerState state;
			if (!this.m_states.TryGetValue(player, out state))
			{
				state = new PlayerState();
				state.Health = player.Entity.FindComponent<ComponentHealth>();
				state.LastHealth = (state.Health != null) ? state.Health.Health : 1f;
				PlayerStats playerStats = player.PlayerStats;
				if (playerStats != null)
				{
					state.LastMeleeAttacks = playerStats.MeleeAttacks;
				}
				this.m_states.Add(player, state);
			}
			return state;
		}

		private void CancelCharge(PlayerState state)
		{
			state.Charging = false;
			state.ChargeTime = 0f;
			if (state.ChargeParticles != null)
			{
				state.ChargeParticles.Stop();
				state.ChargeParticles = null;
			}
		}

		private void CleanupPlayer(PlayerState state)
		{
			this.CancelCharge(state);
			if (state.ParryActive && state.Health != null)
			{
				state.Health.AttackResilienceFactor = state.SavedAttackResilienceFactor;
				state.ParryActive = false;
			}
		}

		private static KnightSwordParticleSystem.SwordType ToParticleSwordType(KnightSwordBlock.SwordType swordType)
		{
			if (swordType == KnightSwordBlock.SwordType.AxelGear)
			{
				return KnightSwordParticleSystem.SwordType.AxelGear;
			}
			return KnightSwordParticleSystem.SwordType.Sparkster;
		}

		// ------------------------------------------------------------------ fields

		public readonly List<ComponentPlayer> m_players = new List<ComponentPlayer>();

		public readonly Dictionary<ComponentPlayer, PlayerState> m_states = new Dictionary<ComponentPlayer, PlayerState>();

		public DynamicArray<ComponentBody> m_bodies = new DynamicArray<ComponentBody>();

		public Random m_random = new Random();

		public SubsystemTime m_subsystemTime;

		public SubsystemBodies m_subsystemBodies;

		public SubsystemParticles m_subsystemParticles;

		public SubsystemAudio m_subsystemAudio;

		/// <summary>Per-player sword combat state.</summary>
		public class PlayerState
		{
			public long LastMeleeAttacks;

			// SubsystemTime.GameTime is a double (see SubsystemTime.cs), so this cooldown is
			// stored in double units to avoid implicit double -> float conversion errors.
			public double SpinCooldownTime;

			public bool ParryActive;

			public double ParryWindowEnd;

			public float SavedAttackResilienceFactor = 1f;

			public float LastHealth = 1f;

			public KnightSwordBlock.SwordType SwordVisualType;

			public bool Charging;

			public float ChargeTime;

			public KnightSwordBlock.SwordType ChargingSword;

			public KnightSwordParticleSystem ChargeParticles;

			public ComponentHealth Health;
		}
	}
}
