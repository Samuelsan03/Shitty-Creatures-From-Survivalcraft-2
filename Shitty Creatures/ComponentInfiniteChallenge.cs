using System;
using System.Collections.Generic;
using System.Reflection;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;
using static Game.InfiniteChallengeWidget;

namespace Game
{
	public class ComponentInfiniteChallenge : Component, IUpdateable
	{
		private SubsystemTime m_subsystemTime;
		private SubsystemAudio m_subsystemAudio;
		private ComponentCreature m_infiniteCreature;
		private ComponentCollectPickableBehavior m_collectBehavior;
		private ComponentCreatureCollect m_creatureCollect;

		private enum ChallengeState
		{
			Idle,
			WaitingResponse,
			Countdown,
			DuelInProgress,
			Finished
		}

		private ChallengeState m_state = ChallengeState.Idle;
		private bool m_hasBeenDefeated = false;

		private int m_countdownValue = 5;
		private double m_countdownTimer = 0;

		private string m_originalHerdName;
		private bool m_originalAttacksPlayer;
		private bool m_originalAttacksNonPlayerCreature;
		private bool m_originalSuppressedNewChase;
		private bool m_originalSuppressedBaseChase;
		private float m_originalAttackResilienceFactor;
		private float m_originalAttackPower;
		private float m_originalWalkSpeed;
		private float m_originalFlySpeed;
		private bool m_valuesSaved = false;

		private ComponentNewHerdBehavior m_herd;
		private ComponentInfiniteBossCombat m_bossCombat;
		private ComponentNewChaseBehavior m_newChase;
		private ComponentChaseBehavior m_baseChase;
		private ComponentHealth m_health;
		private ComponentMiner m_miner;
		private ComponentLocomotion m_locomotion;

		private Dictionary<ComponentCreature, bool> m_alliesOriginalSuppressed = new Dictionary<ComponentCreature, bool>();

		public float BossHealthMultiplier = 3f;
		public float BossDamageMultiplier = 2.5f;
		public float BossSpeedMultiplier = 1.4f;
		public float VictoryHealthThreshold = 0.1f;

		private const double CountdownInterval = 1.0;
		private const float NumberDisplayDuration = 0.9f;
		private const float NumberDisplayDelay = 0f;

		// ===== RASTREO DE DAÑO DEL JUGADOR =====
		private float m_previousHealth = -1f;
		private double m_lastPlayerHitTime = -10f;
		private const double PLAYER_HIT_VALIDITY_WINDOW = 1.5;

		// Cache del campo de Injury para no buscarlo cada frame
		private bool m_injuryFieldCached = false;
		private FieldInfo m_injuryFieldInfo = null;

		public UpdateOrder UpdateOrder => UpdateOrder.Default;
		public bool HasBeenDefeated => m_hasBeenDefeated;
		// Derrotado (NO muerto) + sin duelo: Infinite es aliado, manada "player".
		public bool IsAlly => m_hasBeenDefeated && !IsDuelActive;
		public bool IsDuelActive => m_state == ChallengeState.Countdown || m_state == ChallengeState.DuelInProgress;
		public ComponentPlayer Challenger => m_challenger;

		private ComponentPlayer m_challenger;

		// ===== FLAGS para restaurar en primer Update después de Load =====
		private bool m_needsPostLoadCleanup = false;

		// Flag interno: si nosotros prendimos la musica del duelo. Sin campos publicos: la ruta y el fade van adentro del metodo.
		private bool m_duelMusicPlaying;
		private double m_duelMusicStartTime; // Time.FrameStartTime cuando arranco el tema. Para contar los 210s completos.

		public void StartChallenge(ComponentPlayer player)
		{
			if (m_state != ChallengeState.Idle || m_hasBeenDefeated) return;

			m_challenger = player;
			m_state = ChallengeState.WaitingResponse;

			// ✅ NUEVO: si el jugador ya desbloqueó el logro de derrotar a Infinite (69),
			// ofrecer la opción de saltarse el duelo.
			bool canSkip = AchievementsManager.IsAchievementUnlocked(player, 69);

			InfiniteChallengeWidget.Show(player, canSkip, OnChallengeResponse);
		}

		private void OnChallengeResponse(InfiniteChallengeWidget.InfiniteChallengeResponse response)
		{
			if (m_state != ChallengeState.WaitingResponse) return;

			if (response == InfiniteChallengeResponse.Skip)     // <-- Skip correcto
			{
				SkipDuel();
				return;
			}

			if (response == InfiniteChallengeResponse.Reject)
			{
				m_state = ChallengeState.Idle;
				m_challenger = null;
				return;
			}

			StartCountdown();
		}

		/// <summary>
		/// Salta el duelo: hace a Infinite amigable (manada "player") directamente,
		/// sin countdown ni combate. Solo disponible si el jugador ya derrotó a Infinite antes.
		/// </summary>
		private void SkipDuel()
		{
			CacheComponents();
			SaveOriginalValues();

			// Detener cualquier ataque en curso
			if (m_baseChase != null)
				m_baseChase.StopAttack();
			if (m_newChase != null)
				m_newChase.StopAttack();

			// Restaurar comportamiento de persecución a sus valores originales
			RestoreChaseBehavior();

			// Cambiar manada a "player" (amistoso)
			if (m_herd != null)
				m_herd.HerdName = "player";

			ApplyAllyChaseConfig();

			m_hasBeenDefeated = true;
			m_state = ChallengeState.Finished;

			// ✅ Mensaje específico de skip (clave 2), NO el de victoria (clave 1)
			if (m_challenger != null)
			{
				string skipMsg = LanguageControl.Get("ComponentInfiniteChallenge", 2);
				m_challenger.ComponentGui.DisplaySmallMessage(
					skipMsg,
					new Color(255, 220, 120),   // dorado, acorde al botón
					false,
					true);                       // con sonido de notificación
			}

			m_challenger = null;
		}

		// ===== MUSICA DEL DUELO: todo adentro del metodo, sin campos =====
		// Arranca en StartDuel, fade out en EndDuel / Dispose. Loop lo manda UpdateDuelMusicLoop a los 210s completos.
		// Contexto Chase (prioridad 1): le gana a la ambiente InGame (0), pero Muerte (3) y Logro (2) la pueden pisar.
		private void StartDuelMusic()
		{
			if (m_duelMusicPlaying && InGameMusicManager.CurrentTrack == "MenuMusic/Battle with Infinite - First Bout" && InGameMusicManager.IsPlaying) return;
			if (!InGameMusicManager.CanPlayInContext(InGameMusicManager.MusicContext.Chase)) return;
			try
			{
				// Loop=false: que el manager NO reinicie solo al 98% (IsPlaybackComplete). El loop lo manda UpdateDuelMusicLoop a los 210s completos.
				InGameMusicManager.PlayMusic("MenuMusic/Battle with Infinite - First Bout", 0f, InGameMusicManager.MusicContext.Chase, false);
				m_duelMusicPlaying = true;
				m_duelMusicStartTime = Time.FrameStartTime; // Arranca a contar los 210s desde aca.
			}
			catch { }
		}

		private void StopDuelMusic()
		{
			if (!m_duelMusicPlaying) return;
			m_duelMusicPlaying = false;
			m_duelMusicStartTime = 0;
			// Solo fade si todavia suena nuestro tema. Si ya lo piso otra musica (muerte/logro), no tocarla.
			if (InGameMusicManager.CurrentTrack != "MenuMusic/Battle with Infinite - First Bout") return;
			// Aca jugas el valor: 0.5f = segundos que tarda en bajar la musica.
			try { InGameMusicManager.FadeOutAndStop(2.0f); } catch { }
		}

		// Loop del tema (3:30): si se termina, repetir hasta que termine el duelo.
		// No depende de que alguien llame a InGameMusicManager.Update(): ese Update es el que
		// hace el loop del manager, pero nadie lo llama desde estos archivos. Este Update del
		// duelo SI corre cada frame, asi que el loop queda garantizado.
		// Si el Update del manager tambien corre en otro lado, no hay doble reinicio: despues de
		// reiniciar, IsPlaybackComplete() da false (posicion 0), asi que el otro no vuelve a disparar.
		// Loop por DURACION DEL ARCHIVO, no por IsPlaybackComplete().
		// IsPlaybackComplete() del manager es >=98%: cortaba los ultimos ~4s del tema.
		// Aca la ruta -> su duracion original en segundos, y suena COMPLETO:
		// "MenuMusic/Battle with Infinite - First Bout" -> 210s (3:30).
		// Si cambias el archivo, cambias ese 210 por lo que dure el nuevo.
		// Reloj = Time.FrameStartTime (tiempo real, el mismo que usa MusicManager para m_nextSongTime).
		// NO SubsystemTime.GameTime: ese se acelera x60 al dormir y se frena con el menu, la musica no.
		private void UpdateDuelMusicLoop()
		{
			if (!m_duelMusicPlaying) return;
			if (m_state != ChallengeState.DuelInProgress) return;
			if (InGameMusicManager.IsFadingOut || InGameMusicManager.IsPaused) return;
			if (InGameMusicManager.CurrentTrack != "MenuMusic/Battle with Infinite - First Bout") return;
			// Todavia no cumplio los 210s completos -> que siga sonando, no tocar nada.
			if (Time.FrameStartTime - m_duelMusicStartTime < 210.0) return;
			try
			{
				// Loop=false tambien aca: que el manager no meta su corte al 98% en la siguiente vuelta.
				InGameMusicManager.PlayMusic("MenuMusic/Battle with Infinite - First Bout", 0f, InGameMusicManager.MusicContext.Chase, false);
				m_duelMusicStartTime = Time.FrameStartTime; // A contar los 210s de la siguiente vuelta.
			}
			catch { }
		}

		private void StartCountdown()
		{
			m_state = ChallengeState.Countdown;
			m_countdownValue = 5;
			m_countdownTimer = 0;

			LockInventory();
			DisplayCountdownNumber(m_countdownValue);
		}

		private void DisplayCountdownNumber(int number)
		{
			if (m_challenger == null) return;

			m_challenger.ComponentGui.DisplayLargeMessage(
				number.ToString(),
				string.Empty,
				NumberDisplayDuration,
				NumberDisplayDelay);

			// Sonido de conteo para cada número
			if (m_subsystemAudio != null)
			{
				m_subsystemAudio.PlaySound("Audio/UI/count", 1f, 0f, 0f, 0f);
			}
		}

		private void UpdateCountdown(float dt)
		{
			m_countdownTimer += dt;

			while (m_countdownTimer >= CountdownInterval)
			{
				m_countdownTimer -= CountdownInterval;
				m_countdownValue--;

				if (m_countdownValue <= 0)
				{
					// Sin sonido aqui: el anuncio suena UNA sola vez en StartDuel, junto con el mensaje.
					// Antes sonaba aqui Y en StartDuel (doble).
					StartDuel();
					return;
				}

				DisplayCountdownNumber(m_countdownValue);
			}
		}

		private void CacheComponents()
		{
			m_herd = m_infiniteCreature.Entity.FindComponent<ComponentNewHerdBehavior>();
			m_newChase = m_infiniteCreature.Entity.FindComponent<ComponentNewChaseBehavior>();
			m_baseChase = m_infiniteCreature.Entity.FindComponent<ComponentChaseBehavior>();
			m_bossCombat = m_infiniteCreature.Entity.FindComponent<ComponentInfiniteBossCombat>();
			m_collectBehavior = m_infiniteCreature.Entity.FindComponent<ComponentCollectPickableBehavior>();
			m_creatureCollect = m_infiniteCreature.Entity.FindComponent<ComponentCreatureCollect>();
			m_health = m_infiniteCreature.ComponentHealth;
			m_miner = m_infiniteCreature.Entity.FindComponent<ComponentMiner>();
			m_locomotion = m_infiniteCreature.ComponentLocomotion;
		}

		private void SaveOriginalValues()
		{
			if (m_valuesSaved) return;

			if (m_herd != null)
				m_originalHerdName = m_herd.HerdName;

			if (m_newChase != null)
			{
				m_originalAttacksPlayer = m_newChase.AttacksPlayer;
				m_originalAttacksNonPlayerCreature = m_newChase.AttacksNonPlayerCreature;
				m_originalSuppressedNewChase = m_newChase.Suppressed;
			}

			if (m_baseChase != null)
			{
				if (m_newChase == null)
				{
					m_originalAttacksPlayer = m_baseChase.AttacksPlayer;
					m_originalAttacksNonPlayerCreature = m_baseChase.AttacksNonPlayerCreature;
				}
				m_originalSuppressedBaseChase = m_baseChase.Suppressed;
			}

			if (m_health != null)
				m_originalAttackResilienceFactor = m_health.AttackResilienceFactor;

			if (m_miner != null)
				m_originalAttackPower = m_miner.AttackPower;

			if (m_locomotion != null)
			{
				m_originalWalkSpeed = m_locomotion.WalkSpeed;
				m_originalFlySpeed = m_locomotion.FlySpeed;
			}

			m_valuesSaved = true;
		}

		private void ForceImmediateChase()
		{
			if (m_baseChase == null) return;

			try
			{
				FieldInfo targetInRangeField = typeof(ComponentChaseBehavior).GetField("m_targetInRangeTime",
					BindingFlags.Instance | BindingFlags.NonPublic);
				if (targetInRangeField != null)
					targetInRangeField.SetValue(m_baseChase, 10f);

				FieldInfo stateMachineField = typeof(ComponentChaseBehavior).GetField("m_stateMachine",
					BindingFlags.Instance | BindingFlags.NonPublic);
				if (stateMachineField != null)
				{
					StateMachine stateMachine = stateMachineField.GetValue(m_baseChase) as StateMachine;
					if (stateMachine != null && stateMachine.CurrentState == "LookingForTarget")
					{
						MethodInfo transitionMethod = typeof(StateMachine).GetMethod("TransitionTo",
							BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
						transitionMethod?.Invoke(stateMachine, new object[] { "Chasing" });
					}
				}

				MethodInfo updateMethod = typeof(ComponentChaseBehavior).GetMethod("Update",
					BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				updateMethod?.Invoke(m_baseChase, new object[] { 0.033f });
			}
			catch (Exception ex)
			{
				Log.Error($"[InfiniteChallenge] Error al forzar persecución inmediata: {ex.Message}");
			}
		}

		private void StartDuel()
		{
			m_state = ChallengeState.DuelInProgress;

			if (m_challenger == null || m_infiniteCreature == null)
			{
				EndDuel(false, true);
				return;
			}

			CacheComponents();
			SaveOriginalValues();

			if (m_health != null)
			{
				m_previousHealth = m_health.Health;
				m_lastPlayerHitTime = -10f;
			}

			if (m_herd != null)
				m_herd.HerdName = "duel_enemy";

			ApplyBossStats();

			if (m_bossCombat != null)
				m_bossCombat.StartCombat(m_challenger);

			StartDuelMusic();

			SetAllyAttackBlock(true);

			// Sin esto los aliados pegan: DisableAlliesChase estaba definido pero NUNCA
			// se llamaba en StartDuel (solo RestoreAlliesChase en EndDuel, con el
			// diccionario vacio). Y BossFightBlocker solo anota una bandera que nadie lee:
			// IsAttackBlocked() no lo lee nadie en estos archivos. La supresion del Chase
			// es lo unico real, y hay que llamarla.
			DisableAlliesChase();

			// UNICO anuncio 'a luchar!': suena solo aqui, junto con el mensaje de inicio.
			// No usar Audio/UI/Attack en Combat: ahi sonaba 'por Infinite' a cada ataque.
			if (m_subsystemAudio != null)
			{
				m_subsystemAudio.PlaySound("Audio/UI/Attack", 1f, 0f, 0f, 0f);
			}

			// ✅ SOLO mostrar mensaje de inicio si Infinite NO ha sido derrotado antes
			if (!m_hasBeenDefeated)
			{
				string duelStartMsg = LanguageControl.Get("ComponentInfiniteChallenge", 0);
				m_challenger.ComponentGui.DisplaySmallMessage(
					duelStartMsg,
					Color.Yellow,
					false,
					false);
			}

			// ===== CHASE OFF DURANTE TODO EL DUELO (causa real del "se gira") =====
			// ANTES: aqui se hacia Suppressed=false + Attack(50,600) + ForceImmediateChase().
			// Eso encendia el Chase melee justo cuando BossCombat lo quiere apagado.
			// BossCombat ponia Suppressed=true cada frame, pero si Chase.Update corria
			// despues de BossCombat en ese frame, Chase ponia Pathfinding.Destination = jugador
			// y Locomotion.TurnOrder para girar hacia ahi. Y Pathfinding nunca se paraba con
			// StopAttack(), asi que seguia girandolo hacia la posicion vieja aunque ya estuviera suprimido.
			// AHORA: Chase queda APAGADO todo el duelo. BossCombat es el unico que mueve y gira
			// (Body.Velocity + Body.Rotation directos). El melee vanilla no debe pelear con el boss.
			// Al terminar el duelo, RestoreChaseBehavior() devuelve los valores originales.
			if (m_baseChase != null)
			{
				m_baseChase.Suppressed = true;
				m_baseChase.AttacksPlayer = false;
				m_baseChase.AttacksNonPlayerCreature = false;
				m_baseChase.StopAttack();
			}

			if (m_newChase != null)
			{
				m_newChase.Suppressed = true;
				m_newChase.AttacksPlayer = false;
				m_newChase.AttacksNonPlayerCreature = false;
				m_newChase.StopAttack();
			}
			// Pathfinding y Locomotion a cero: si queda un Destination viejo, Pathfinding lo sigue girando.
			try
			{
				ComponentPathfinding pf = m_infiniteCreature?.Entity?.FindComponent<ComponentPathfinding>();
				if (pf != null) pf.Stop();
			}
			catch { }
			if (m_locomotion != null)
			{
				m_locomotion.FlyOrder = null;
				m_locomotion.WalkOrder = null;
				m_locomotion.SwimOrder = null;
			}
		}

		/// <summary>
		/// Verifica si el último daño recibido por Infinite fue causado por el jugador.
		/// Usa reflection para acceder al campo m_injury de ComponentHealth.
		/// </summary>
		private bool WasLastDamageFromPlayer()
		{
			if (m_health == null || m_challenger == null) return false;

			try
			{
				// Cache del campo para evitar buscar cada frame
				if (!m_injuryFieldCached)
				{
					m_injuryFieldInfo = typeof(ComponentHealth).GetField("m_injury",
						BindingFlags.Instance | BindingFlags.NonPublic);
					m_injuryFieldCached = true;
				}

				if (m_injuryFieldInfo != null)
				{
					Injury injury = m_injuryFieldInfo.GetValue(m_health) as Injury;
					if (injury != null && injury.Attacker != null)
					{
						return injury.Attacker.Entity == m_challenger.Entity;
					}
				}
			}
			catch (Exception ex)
			{
				Log.Warning($"[InfiniteChallenge] Error verificando atacante via Injury: {ex.Message}");
			}

			// Fallback: verificar si el jugador hizo daño melee reciente
			bool recentPlayerHit = (m_subsystemTime.GameTime - m_lastPlayerHitTime) < PLAYER_HIT_VALIDITY_WINDOW;
			return recentPlayerHit;
		}

		/// <summary>
		/// Rastrea si el jugador acaba de golpear a Infinite en melee.
		/// Se llama cuando se detecta que la salud de Infinite bajó.
		/// </summary>
		private void TrackPlayerMeleeHit()
		{
			if (m_challenger == null || m_infiniteCreature == null) return;

			// PokingPhase > 0 indica que el jugador acaba de hacer un golpe melee
			if (m_challenger.ComponentMiner.PokingPhase > 0f)
			{
				float distance = Vector3.Distance(
					m_challenger.ComponentBody.Position,
					m_infiniteCreature.ComponentBody.Position);

				// Rango de melee es ~5 bloques, damos margen de 6
				if (distance < 6f)
				{
					m_lastPlayerHitTime = m_subsystemTime.GameTime;
				}
			}
		}

		private void UpdateDuel()
		{
			if (m_challenger == null || m_challenger.Entity == null || m_challenger.ComponentHealth == null)
			{
				m_challenger = null;
				EndDuel(false, false);
				return;
			}
			// Verificar si el jugador murió
			if (m_challenger != null && m_challenger.ComponentHealth.Health <= 0f)
			{
				EndDuel(false, true);
				return;
			}

			// REGLA DEL DUELO: Infinite contra el jugador, SIN aliados. Cada frame, no solo en StartDuel.
			// Por que cada frame: al cambiar la manada de Infinite a "duel_enemy" en StartDuel,
			// ShouldAttackCreature(Infinite) pasa a true para toda la manada "player" (antes era
			// la misma manada, por eso no lo atacaban). Y cada vez que Infinite te pega,
			// el OnPlayerInjured de cada aliado + Herd.CallNearbyCreaturesHelp(Infinite)
			// re-arma a toda la manada. Y un aliado que aparece / se doma / se contrata a
			// mitad del duelo nunca paso por StartDuel. Todo eso pasa por Chase.Attack(),
			// que respeta Suppressed=true, asi que mantenerlo suprimido tapa todos los caminos.
			DisableAlliesChase();

			if (m_infiniteCreature != null && m_health != null)
			{
				float currentHealth = m_health.Health;

				// Detectar si Infinite recibió daño este frame.
				// OJO: se calcula ANTES de pisar m_previousHealth, si no siempre da false.
				bool justDamaged = m_previousHealth > 0f && currentHealth < m_previousHealth;
				if (justDamaged)
				{
					TrackPlayerMeleeHit();
				}

				m_previousHealth = currentHealth;

				// ✅ VERIFICAR UMBRAL (NO muerte)
				// Solo si hubo dano ESTE frame: si Infinite ya estaba por debajo del umbral
				// desde la revancha anterior (ej. lo dejaste al 0.05 y moriste), no se regala victoria
				// sin pegar. Antes se revisaba cada frame y WasLastDamageFromPlayer seguia
				// viendo el golpe viejo del duelo anterior.
				if (justDamaged && currentHealth <= VictoryHealthThreshold && currentHealth > 0f)
				{
					bool playerDefeatedInfinite = WasLastDamageFromPlayer();
					if (playerDefeatedInfinite)
					{
						EndDuel(true, false);  // Victoria por umbral
						return;
					}
				}

				// ❌ Si la vida llega a 0 (muerte real), NO es victoria (solo si el umbral es 0)
				// Nota: Si VictoryHealthThreshold = 0, entonces esto aplicaría, pero normalmente es >0
				if (currentHealth <= 0f)
				{
					// Muerte real - NO mostrar mensaje de victoria
					EndDuel(false, false);
					return;
				}
			}
		}

		private void EndDuel(bool playerWon, bool playerDied)
		{
			StopDuelMusic();
			if (m_state == ChallengeState.Finished) return;
			if (m_bossCombat != null)
				m_bossCombat.StopCombat();

			// Detener ataques
			if (m_baseChase != null)
				m_baseChase.StopAttack();
			if (m_newChase != null)
				m_newChase.StopAttack();

			RestoreChaseBehavior();
			RestoreAlliesChase();
			UnlockInventory();
			SetAllyAttackBlock(false);

			if (playerWon)
			{
				m_hasBeenDefeated = true;

				// ✅ Permitir recolección tras ganar el duelo
				SetCollectionSuppressed(false);
				RestoreOriginalStats();
				if (m_herd != null)
					m_herd.HerdName = "player";
				ApplyAllyChaseConfig(); // aliado: persigue + habilidades, no contra el jugador

				string victoryMsg = LanguageControl.Get("ComponentInfiniteChallenge", 1);
				m_challenger?.ComponentGui?.DisplaySmallMessage(victoryMsg, new Color(100, 255, 100), false, true);

				// Desbloquear logro
				if (m_challenger != null)
				{
					string achievementTitle = LanguageControl.Get(AchievementsWidget.fName, 134);
					AchievementsManager.UnlockAchievementStatic(m_challenger, 69, "DefeatInfinite", achievementTitle);
				}

				m_state = ChallengeState.Finished;
			}
			else if (playerDied)
			{
				RestoreOriginalStats();
				if (m_herd != null)
					m_herd.HerdName = m_originalHerdName ?? "player";
				// BUG FIX: limpiar flag para que la revancha vuelva a guardar los valores ORIGINALES
				// frescos. Antes m_valuesSaved quedaba en true para siempre y SaveOriginalValues()
				// no re-guardaba AttackResilienceFactor en la revancha, usando un original rancio
				// si algo lo cambio fuera del duelo. Se limpia DESPUES de restaurar, no antes.
				m_valuesSaved = false;
				m_state = ChallengeState.Idle;
			}
			else
			{
				// ❌ El jugador MATÓ a Infinite (vida llegó a 0 sin alcanzar victoria por umbral)
				RestoreOriginalStats();
				if (m_herd != null)
					m_herd.HerdName = m_originalHerdName ?? "player";
				m_valuesSaved = false;

				// ✅ NUEVO: Mostrar mensaje grande de fracaso (estilo FireworksBlockBehavior)
				// usando DisplayLargeMessage con mensaje principal + subtítulo
				if (m_challenger != null)
				{
					string failureLargeMsg = LanguageControl.Get("ComponentInfiniteChallenge", 3);
					string failureSmallMsg = LanguageControl.Get("ComponentInfiniteChallenge", 4);
					m_challenger.ComponentGui.DisplayLargeMessage(
						failureLargeMsg,   // "Infinite has fallen in battle"
						failureSmallMsg,   // "The duel ended in tragedy. You went too far, warrior."
						6f,                // 6 segundos de duración (coincide con el audio)
						0f);               // Sin delay
				}

				// ✅ NUEVO: Reproducir audio de Game Over (dura 6 segundos)
				if (m_subsystemAudio != null)
				{
					m_subsystemAudio.PlaySound("Audio/UI/Sonic Advance 1 Game Over", 1f, 0f, 0f, 0f);
				}

				m_state = ChallengeState.Idle;
			}

			m_challenger = null;
		}


		// Config de aliado tras ganar (o Skip): NO restaurar los valores originales tal cual.
		// El original era AttacksPlayer=true (enemigo). Como aliado debe ser:
		// - AttacksPlayer=false: nunca contra el jugador (doble seguro, ademas la manada ya lo bloquea).
		// - AttacksNonPlayerCreature=true: si contra enemigos.
		// - Suppressed=false: si no, el Chase no persigue nunca.
		// - MinHealthToAttackActively=0: tras ganar queda al ~10% de vida (umbral). Con el
		//   minimo original (0.4) LookingForTarget nunca auto-atacaria. Con 0, persigue igual
		//   aunque este bajo de vida, y BossCombat igual castea habilidades sin checar eso.
		private void ApplyAllyChaseConfig()
		{
			if (m_newChase != null)
			{
				m_newChase.AttacksPlayer = false;
				m_newChase.AttacksNonPlayerCreature = true;
				m_newChase.Suppressed = false;
				m_newChase.MinHealthToAttackActively = 0f;
			}
			if (m_baseChase != null)
			{
				try { m_baseChase.AttacksPlayer = false; } catch { }
				try { m_baseChase.AttacksNonPlayerCreature = true; } catch { }
				try { m_baseChase.Suppressed = false; } catch { }
				// BaseChase vanilla: mismo campo, por reflexion para no depender de su firma.
				try
				{
					var f = typeof(ComponentChaseBehavior).GetField("MinHealthToAttackActively");
					if (f != null) f.SetValue(m_baseChase, 0f);
				}
				catch { }
			}
		}

		private void RestoreChaseBehavior()
		{
			if (m_baseChase != null && m_valuesSaved)
			{
				m_baseChase.AttacksPlayer = m_originalAttacksPlayer;
				m_baseChase.AttacksNonPlayerCreature = m_originalAttacksNonPlayerCreature;
				m_baseChase.Suppressed = m_originalSuppressedBaseChase;
			}

			if (m_newChase != null && m_valuesSaved)
			{
				m_newChase.AttacksPlayer = m_originalAttacksPlayer;
				m_newChase.AttacksNonPlayerCreature = m_originalAttacksNonPlayerCreature;
				m_newChase.Suppressed = m_originalSuppressedNewChase;
			}
		}

		private void LockInventory()
		{
			if (m_challenger == null) return;
			InventoryBlocker.LockForPlayer(m_challenger, true);
		}

		private void UnlockInventory()
		{
			if (m_challenger == null) return;
			InventoryBlocker.LockForPlayer(m_challenger, false);
		}

		private void ApplyBossStats()
		{
			if (m_infiniteCreature == null) return;
			if (m_health != null)
				m_health.AttackResilienceFactor = m_originalAttackResilienceFactor * BossHealthMultiplier;
			if (m_miner != null)
				m_miner.AttackPower = m_originalAttackPower * BossDamageMultiplier;
			if (m_locomotion != null)
			{
				m_locomotion.WalkSpeed = m_originalWalkSpeed * BossSpeedMultiplier;
				m_locomotion.FlySpeed = m_originalFlySpeed * BossSpeedMultiplier;
			}
		}

		private void RestoreOriginalStats()
		{
			if (!m_valuesSaved || m_infiniteCreature == null) return;
			if (m_health != null)
				m_health.AttackResilienceFactor = m_originalAttackResilienceFactor;
			if (m_miner != null)
				m_miner.AttackPower = m_originalAttackPower;
			if (m_locomotion != null)
			{
				m_locomotion.WalkSpeed = m_originalWalkSpeed;
				m_locomotion.FlySpeed = m_originalFlySpeed;
			}
		}

		private void SetAllyAttackBlock(bool block)
		{
			if (block)
				BossFightBlocker.BlockAttacksOnCreature(m_infiniteCreature);
			else
				BossFightBlocker.UnblockAttacksOnCreature(m_infiniteCreature);
		}

		// BossFightBlocker vive ADENTRO de ComponentInfiniteChallenge: antes estaba metido
		// adentro de InventoryBlocker, por eso el compilador decia que ComponentInfiniteChallenge
		// no lo contenia (CS0117) en SetAllyAttackBlock. Ahora si es miembro de esta clase.
		// OJO: solo anota en un HashSet que nadie lee (IsAttackBlocked). No bloquea nada por
		// si solo: lo que de verdad frena a los aliados es DisableAlliesChase().
		public static class BossFightBlocker
		{
			private static HashSet<ComponentCreature> s_blockedCreatures = new HashSet<ComponentCreature>();

			public static void BlockAttacksOnCreature(ComponentCreature creature)
			{
				s_blockedCreatures.Add(creature);
			}

			public static void UnblockAttacksOnCreature(ComponentCreature creature)
			{
				s_blockedCreatures.Remove(creature);
			}

			public static bool IsAttackBlocked(ComponentCreature creature)
			{
				return s_blockedCreatures.Contains(creature);
			}
		}

		private void SetCollectionSuppressed(bool suppressed)
		{
			try
			{
				if (m_collectBehavior != null)
					m_collectBehavior.CollectionSuppressed = suppressed;

				if (m_creatureCollect != null)
					m_creatureCollect.CollectionSuppressed = suppressed;
			}
			catch (Exception ex)
			{
				Log.Error($"[InfiniteChallenge] Error al cambiar supresión de recolección: {ex.Message}");
			}
		}

		private void DisableAlliesChase()
		{
			if (Project == null) return;
			var creatureSpawn = Project.FindSubsystem<SubsystemCreatureSpawn>(true);
			if (creatureSpawn == null) return;

			// SIN Clear(): se llama en StartDuel Y cada frame del duelo (UpdateDuel).
			// Clear() borraria los originales guardados y RestoreAlliesChase devolveria
			// Suppressed=true para siempre. Solo se guarda el original la primera vez
			// que se ve la criatura: si ya esta en el diccionario, su valor ES el original,
			// no el Suppressed=true que le pusimos nosotros.
			foreach (ComponentCreature creature in creatureSpawn.Creatures)
			{
				if (creature == null || creature == m_infiniteCreature) continue;
				if (creature.Entity.FindComponent<ComponentPlayer>() != null) continue;

				bool isAlly = false;
				ComponentNewHerdBehavior herd = creature.Entity.FindComponent<ComponentNewHerdBehavior>();
				if (herd != null && !string.IsNullOrEmpty(herd.HerdName))
				{
					string herdName = herd.HerdName.ToLower();
					if (herdName == "player" || herdName.Contains("guardian"))
						isAlly = true;
				}
				ComponentHireableNPC hireable = creature.Entity.FindComponent<ComponentHireableNPC>();
				if (hireable != null && hireable.IsHired)
					isAlly = true;

				if (!isAlly) continue;

				ComponentNewChaseBehavior chase = creature.Entity.FindComponent<ComponentNewChaseBehavior>();
				if (chase != null)
				{
					if (!m_alliesOriginalSuppressed.ContainsKey(creature))
						m_alliesOriginalSuppressed[creature] = chase.Suppressed;
					chase.Suppressed = true;
					chase.StopAttack();
				}
				ComponentChaseBehavior baseChase = creature.Entity.FindComponent<ComponentChaseBehavior>();
				if (baseChase != null)
				{
					if (!m_alliesOriginalSuppressed.ContainsKey(creature))
						m_alliesOriginalSuppressed[creature] = baseChase.Suppressed;
					baseChase.Suppressed = true;
					baseChase.StopAttack();
				}
			}
		}

		private void RestoreAlliesChase()
		{
			if (Project == null) return;
			foreach (var kvp in m_alliesOriginalSuppressed)
			{
				ComponentCreature creature = kvp.Key;
				if (creature == null || creature.Entity == null) continue;
				ComponentNewChaseBehavior chase = creature.Entity.FindComponent<ComponentNewChaseBehavior>();
				if (chase != null)
					chase.Suppressed = kvp.Value;
				ComponentChaseBehavior baseChase = creature.Entity.FindComponent<ComponentChaseBehavior>();
				if (baseChase != null)
					baseChase.Suppressed = kvp.Value;
			}
			m_alliesOriginalSuppressed.Clear();
		}

		public void Update(float dt)
		{
			// ===== Limpieza post-Load: ejecutar UNA VEZ cuando el juego ya está corriendo =====
			if (m_needsPostLoadCleanup)
			{
				m_needsPostLoadCleanup = false;
				PerformPostLoadCleanup();
			}

			// Si estamos esperando respuesta pero el widget ya no está, cancelar
			if (m_state == ChallengeState.WaitingResponse && m_challenger != null)
			{
				Widget currentModal = m_challenger.ComponentGui.ModalPanelWidget;
				if (!(currentModal is InfiniteChallengeWidget))
				{
					OnChallengeResponse(InfiniteChallengeResponse.Reject);   // ✅
				}
			}

			switch (m_state)
			{
				case ChallengeState.Countdown:
					UpdateCountdown(dt);
					break;
				case ChallengeState.DuelInProgress:
					UpdateDuel();
					// Despues de UpdateDuel: si el duelo sigue, y el tema de 3:30 se acabo, repetirlo.
					// Si UpdateDuel termino el duelo (EndDuel), el estado ya no es DuelInProgress
					// y UpdateDuelMusicLoop no reinicia nada: el fade out manda.
					if (m_state == ChallengeState.DuelInProgress) UpdateDuelMusicLoop();
					break;
			}
		}

		/// <summary>
		/// Limpieza que se ejecuta en el primer Update() después del Load()
		/// </summary>
		private void PerformPostLoadCleanup()
		{
			// Si ya era aliado al guardar, NO suprimir el Chase: si no, al cargar queda quieto.
			if (m_hasBeenDefeated)
			{
				StopDuelMusic();
				ApplyAllyChaseConfig();
				return;
			}
			StopDuelMusic();
			try
			{
				if (m_baseChase != null)
				{
					m_baseChase.Suppressed = true;
					m_baseChase.StopAttack();
				}
				if (m_newChase != null)
				{
					m_newChase.Suppressed = true;
					m_newChase.StopAttack();
				}

				if (m_locomotion != null)
				{
					m_locomotion.FlyOrder = null;
					m_locomotion.WalkOrder = null;
					m_locomotion.SwimOrder = null;
				}

				ComponentPathfinding pathfinding = m_infiniteCreature?.Entity?.FindComponent<ComponentPathfinding>();
				if (pathfinding != null)
					pathfinding.Stop();
			}
			catch (Exception ex)
			{
				Log.Error($"[InfiniteChallenge] Error en limpieza post-load: {ex.Message}");
			}
		}

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
			m_infiniteCreature = Entity.FindComponent<ComponentCreature>(true);

			BossHealthMultiplier = valuesDictionary.GetValue<float>("BossHealthMultiplier", BossHealthMultiplier);
			BossDamageMultiplier = valuesDictionary.GetValue<float>("BossDamageMultiplier", BossDamageMultiplier);
			BossSpeedMultiplier = valuesDictionary.GetValue<float>("BossSpeedMultiplier", BossSpeedMultiplier);
			VictoryHealthThreshold = valuesDictionary.GetValue<float>("VictoryHealthThreshold", VictoryHealthThreshold);

			m_hasBeenDefeated = valuesDictionary.GetValue<bool>("HasBeenDefeated", false);

			CacheComponents(); // ANTES de usar m_herd/m_chase abajo (antes eran null aqui)

			// 🔥 CORRECCIÓN: Si no ha sido derrotado, resetear completamente el estado para permitir nuevo duelo
			if (!m_hasBeenDefeated)
			{
				m_state = ChallengeState.Idle;
				m_valuesSaved = false;

				// Restaurar manada si estaba como "player"
				if (m_herd != null && m_herd.HerdName == "player")
					m_herd.HerdName = null;   // Valor por defecto (sin manada)

				// Asegurar que los comportamientos de persecución no estén suprimidos
				if (m_baseChase != null)
					m_baseChase.Suppressed = false;
				if (m_newChase != null)
					m_newChase.Suppressed = false;

				// Eliminar cualquier bloqueo de ataques aliados que hubiera quedado
				SetAllyAttackBlock(false);
			}
			else
			{
				// Si ya fue derrotado, cargar el estado guardado (pero solo si no está en medio de un duelo)
				int savedState = valuesDictionary.GetValue<int>("ChallengeState", 0);
				m_state = (ChallengeState)savedState;
			}

			// ✅ Si nunca ha sido derrotado, Infinite NO debe recolectar pickables
			// hasta que el jugador gane el duelo (o salte con Skip).
			SetCollectionSuppressed(!m_hasBeenDefeated);

			// Limpieza para estados de duelo activo (cuando la partida se guardó en medio del duelo)
			if (m_state == ChallengeState.Countdown || m_state == ChallengeState.DuelInProgress)
			{
				if (m_baseChase != null)
					m_baseChase.Suppressed = true;
				if (m_newChase != null)
					m_newChase.Suppressed = true;

				if (m_herd != null)
					m_herd.HerdName = "player";

				SetAllyAttackBlock(false);

				m_needsPostLoadCleanup = true;

				m_state = ChallengeState.Idle;
				m_valuesSaved = false;
			}

			// Si el Infinite ya fue derrotado, asegurar que su manada sea "player" (amigable)
			if (m_hasBeenDefeated)
			{
				if (m_herd != null)
					m_herd.HerdName = "player";
			}
			if (m_hasBeenDefeated && m_state != ChallengeState.Countdown && m_state != ChallengeState.DuelInProgress)
			{
				// Al cargar partida con Infinite ya aliado: misma config que al ganar.
				ApplyAllyChaseConfig();
				SetAllyAttackBlock(false);
			}
		}

		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			valuesDictionary.SetValue<bool>("HasBeenDefeated", m_hasBeenDefeated);
			valuesDictionary.SetValue<int>("ChallengeState", (int)m_state);
		}

		public override void Dispose()
		{
			StopDuelMusic();
			if (m_state == ChallengeState.Countdown || m_state == ChallengeState.DuelInProgress)
			{
				RestoreAlliesChase();
				UnlockInventory();
				SetAllyAttackBlock(false);
			}
			base.Dispose();
		}
	}

	public static class InventoryBlocker
	{
		private static Dictionary<ComponentPlayer, bool> s_lockedPlayers = new Dictionary<ComponentPlayer, bool>();

		public static void LockForPlayer(ComponentPlayer player, bool locked)
		{
			if (locked)
				s_lockedPlayers[player] = true;
			else
				s_lockedPlayers.Remove(player);
		}

		public static bool IsInventoryLocked(ComponentPlayer player)
		{
			return s_lockedPlayers.ContainsKey(player);
		}
	}
}
