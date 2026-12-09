using System;
using System.Collections.Generic;
using Engine;
using TemplatesDatabase;

namespace Game
{
	public class SubsystemBulletsFromFirearms : SubsystemBlockBehavior
	{
		int[] m_handledBlocks = Array.Empty<int>();

		public override int[] HandledBlocks => m_handledBlocks;

		public override bool OnHitAsProjectile(CellFace? cellFace, ComponentBody componentBody, WorldItem worldItem)
		{
			// Solo suena si pegó en terreno. Si pegó en cuerpo, cellFace es null.
			if (cellFace != null)
			{
				m_subsystemAudio.PlayRandomSound(
					"Audio/Ricochets",
					1f,
					m_random.Float(-0.2f, 0.2f),
					new Vector3(cellFace.Value.X, cellFace.Value.Y, cellFace.Value.Z),
					8f,
					true);
			}
			return true; // El proyectil se destruye, no rebota
		}

		public override void Load(ValuesDictionary valuesDictionary)
		{
			base.Load(valuesDictionary);
			m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
			m_handledBlocks = new int[]
			{
				BlocksManager.GetBlockIndex(typeof(FirearmProjectileBlock), true, false)
			};
		}

		SubsystemAudio m_subsystemAudio;
		Random m_random = new Random();
	}
}
