using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	/// <summary>
	///     Base class of the two Rocket Knight swords (Rocket Knight Adventures 1993,
	///     Sparkster 1994, Rocket Knight 2010). They render with the vanilla machete
	///     model/texture, but the BLADE is tinted per knight:
	///     - SparksterSwordBlock -> steel blue (Sparkster's armor / energy in the games)
	///     - AxelGearSwordBlock -> crimson (Axel Gear's red armor in Rocket Knight 2010)
	///     The sword variant enum is nested INSIDE this class (no independent enum),
	///     and the runtime variant is resolved from the value the player is holding.
	/// </summary>
	public abstract class KnightSwordBlock : MacheteBlock
	{
		/// <summary>
		///     The two sword types of the series, nested on purpose (NOT an independent enum).
		///     None = the player is not holding a knight sword.
		/// </summary>
		public enum SwordType
		{
			None,
			Sparkster,
			AxelGear
		}

		protected KnightSwordBlock(int handleTextureSlot, int headTextureSlot, SwordType swordType, Color bladeTint)
			: base(handleTextureSlot, headTextureSlot)
		{
			this.m_swordType = swordType;
			this.m_bladeTint = bladeTint;
		}

		public SwordType Type
		{
			get
			{
				return this.m_swordType;
			}
		}

		public Color BladeTint
		{
			get
			{
				return this.m_bladeTint;
			}
		}

		/// <summary>
		///     MacheteBlock.Initialize() runs first (it also calls Block.Initialize()), then the
		///     standalone mesh is rebuilt here with the knight tint on the blade while the handle
		///     keeps its vanilla color. MacheteBlock itself stays untouched.
		/// </summary>
		public override void Initialize()
		{
			base.Initialize();
			Model model = ContentManager.Get<Model>("Models/Machete");
			Matrix handleBone = BlockMesh.GetBoneAbsoluteTransform(model.FindMesh("Handle", true).ParentBone);
			Matrix headBone = BlockMesh.GetBoneAbsoluteTransform(model.FindMesh("Head", true).ParentBone);
			BlockMesh handleMesh = new BlockMesh();
			handleMesh.AppendModelMeshPart(model.FindMesh("Handle", true).MeshParts[0], handleBone * Matrix.CreateTranslation(0f, -0.5f, 0f), false, false, false, false, Color.White);
			handleMesh.TransformTextureCoordinates(Matrix.CreateTranslation((float)(this.m_handleTextureSlot % 16) / 16f, (float)(this.m_handleTextureSlot / 16) / 16f, 0f), -1);
			BlockMesh headMesh = new BlockMesh();
			headMesh.AppendModelMeshPart(model.FindMesh("Head", true).MeshParts[0], headBone * Matrix.CreateTranslation(0f, -0.5f, 0f), false, false, false, false, this.m_bladeTint);
			headMesh.TransformTextureCoordinates(Matrix.CreateTranslation((float)(this.m_headTextureSlot % 16) / 16f, (float)(this.m_headTextureSlot / 16) / 16f, 0f), -1);
			this.m_standaloneBlockMesh = new BlockMesh();
			this.m_standaloneBlockMesh.AppendBlockMesh(handleMesh);
			this.m_standaloneBlockMesh.AppendBlockMesh(headMesh);
		}

		/// <summary>
		///     Swords are aimable items: holding the aim control charges the Burst Shot
		///     (Rocket Knight 2010), handled by SubsystemKnightSwords.OnAim.
		/// </summary>
		public override bool IsAimable_(int value)
		{
			return true;
		}

		/// <summary>
		///     Sword type of the value the player is holding (None if it is not a knight sword).
		/// </summary>
		public static KnightSwordBlock.SwordType SwordTypeOf(int value)
		{
			KnightSwordBlock knightSwordBlock = BlocksManager.Blocks[Terrain.ExtractContents(value)] as KnightSwordBlock;
			if (knightSwordBlock != null)
			{
				return knightSwordBlock.Type;
			}
			return KnightSwordBlock.SwordType.None;
		}

		public static bool IsKnightSword(int value)
		{
			return KnightSwordBlock.SwordTypeOf(value) != KnightSwordBlock.SwordType.None;
		}

		public override float GetMeleePower(int value)
		{
			// Entre machete de hierro (6) y diamante (7). No depende de que la fila
			// de BlocksData tenga el valor puesto.
			return 6.5f;
		}

		public override float GetMeleeHitProbability(int value)
		{
			// El default del Block es 0.66f, por eso 1 de cada 3 golpes fallaba.
			// 0.9f deja un pequeño fallo, como un arma normal, sin hacerlo infalible.
			return 0.9f;
		}

		public SwordType m_swordType;

		public Color m_bladeTint;
	}
}
