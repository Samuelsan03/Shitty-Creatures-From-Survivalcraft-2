using System;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class SubsystemBreadFeeding : SubsystemBlockBehavior
	{
		public override int[] HandledBlocks
		{
			get
			{
				// Sin 177 hardcodeado: el índice real lo da BlocksManager.
				int breadIndex = BlocksManager.GetBlockIndex<BreadBlock>();
				if (breadIndex < 0)
					return Array.Empty<int>();
				return new int[] { breadIndex };
			}
		}

		public override bool OnUse(Ray3 ray, ComponentMiner componentMiner)
		{
			if (componentMiner == null || componentMiner.ComponentPlayer == null)
				return false;
			if (componentMiner.Inventory == null)
				return false;

			// Solo si lo que tiene en la mano es pan.
			int breadIndex = BlocksManager.GetBlockIndex<BreadBlock>();
			if (breadIndex < 0)
				return false;
			int heldContents = Terrain.ExtractContents(componentMiner.ActiveBlockValue);
			if (heldContents != breadIndex)
				return false;

			// Raycast como el del juego: si hay terreno más cerca que la criatura, no la cuenta.
			BodyRaycastResult? bodyResult = componentMiner.Raycast<BodyRaycastResult>(
				ray,
				RaycastMode.Interaction,
				true,
				true,
				false);
			if (bodyResult == null || bodyResult.Value.ComponentBody == null)
				return false;

			ComponentBody targetBody = bodyResult.Value.ComponentBody;
			ComponentAimep3EvolutionBehavior evolution = targetBody.Entity
				.FindComponent<ComponentAimep3EvolutionBehavior>();
			if (evolution == null)
				return false;

			// Ya está al máximo: no gasta pan y no deja que te lo comas por accidente apuntándole.
			if (evolution.EvolutionLevel >= evolution.MaxEvolutionLevel)
				return true;

			// TryEvolve() ya bloquea si está evolucionando, si está muerto o si ya está al máximo.
			// Y es el que dispara el logro 71 / 72 en ApplyEvolution().
			if (!evolution.TryEvolve())
				return true;

			// Crujido / masticar: mismo sonido que usa ComponentVitalStats.Eat().
			SubsystemAudio audio = Project.FindSubsystem<SubsystemAudio>(true);
			if (audio != null && targetBody != null)
				audio.PlayRandomSound("Audio/Creatures/HumanEat", 1f, 0f, targetBody.Position, 2f, 0f);

			// Solo gasta 1 pan si la evolución sí arrancó.
			SubsystemGameInfo gameInfo = Project.FindSubsystem<SubsystemGameInfo>(true);
			bool isCreative = gameInfo != null && gameInfo.WorldSettings.GameMode == GameMode.Creative;
			if (!isCreative)
				componentMiner.Inventory.RemoveSlotItems(componentMiner.Inventory.ActiveSlotIndex, 1);

			return true;
		}
	}
}
