using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class FirearmWidget : CanvasWidget
	{
		public enum FirearmType
		{
			Manual,
			BoltAction,
			LeverAction,
			PumpAction,
			DoubleBarrel,
			Revolver,
			Semiautomatic,
			Burst,
			Automatic
		}

		public enum AmmoState
		{
			Empty,
			Partial,
			Full
		}

		public class Info
		{
			public int BlockIndex;
			public string WeaponNameKey;
			public string AmmoNameKey;
			public FirearmType Type;
			public int Capacity;
			public float FireInterval;
			public float ProjectileSpeed;
			public FirearmProjectileBlock.FirearmProjectileType ProjectileType;
			public Func<int, int> GetBulletNum;
		}

		// En el orden de AmmoState: Empty, Partial, Full.
		public static Color[] m_stateColors = new Color[]
		{
			Color.LightRed,
			Color.Orange,
			Color.LightGreen
		};

		public static Dictionary<int, Info> m_infos = new Dictionary<int, Info>();

		public static void Register(Info info)
		{
			if (info != null)
			{
				m_infos[info.BlockIndex] = info;
			}
		}

		public static bool TryToggle(IInventory inventory, int slotIndex, ComponentPlayer componentPlayer)
		{
			if (componentPlayer == null)
			{
				return false;
			}
			if (componentPlayer.ComponentGui.ModalPanelWidget != null)
			{
				componentPlayer.ComponentGui.ModalPanelWidget = null;
				return true;
			}
			Info info;
			if (!m_infos.TryGetValue(Terrain.ExtractContents(inventory.GetSlotValue(slotIndex)), out info))
			{
				return false;
			}
			componentPlayer.ComponentGui.ModalPanelWidget = new FirearmWidget(inventory, slotIndex, info, componentPlayer);
			return true;
		}

		public FirearmWidget(IInventory inventory, int slotIndex, Info info, ComponentPlayer componentPlayer)
		{
			m_inventory = inventory;
			m_slotIndex = slotIndex;
			m_info = info;
			m_componentPlayer = componentPlayer;
			XElement node = ContentManager.Get<XElement>("Widgets/FirearmWidget");
			LoadContents(this, node);
			m_weaponNameLabel = Children.Find<LabelWidget>("WeaponNameLabel", true);
			m_inventorySlotWidget = Children.Find<InventorySlotWidget>("InventorySlot", true);
			m_instructionsLabel = Children.Find<LabelWidget>("InstructionsLabel", true);
			m_ammoLabel = Children.Find<LabelWidget>("AmmoLabel", true);
			m_typeLabel = Children.Find<LabelWidget>("TypeLabel", true);
			m_loadedLabel = Children.Find<LabelWidget>("LoadedLabel", true);
			m_stateLabel = Children.Find<LabelWidget>("StateLabel", true);
			m_powerLabel = Children.Find<LabelWidget>("PowerLabel", true);
			m_fireRateLabel = Children.Find<LabelWidget>("FireRateLabel", true);
			m_speedLabel = Children.Find<LabelWidget>("SpeedLabel", true);
			m_closeButton = Children.Find<BevelledButtonWidget>("CloseButton", true);

			m_weaponNameLabel.Text = LanguageControl.Get("Blocks", m_info.WeaponNameKey, "DisplayName");
			m_ammoLabel.Text = string.Format(LanguageControl.Get("FirearmWidget", 0), LanguageControl.Get("Blocks", m_info.AmmoNameKey, "DisplayName"));
			m_typeLabel.Text = string.Format(LanguageControl.Get("FirearmWidget", 3), LanguageControl.Get("FirearmWidget", "FirearmType", ((int)m_info.Type).ToString()));
			m_powerLabel.Text = string.Format(LanguageControl.Get("FirearmWidget", 4), FirearmProjectileBlock.m_projectilePowers[(int)m_info.ProjectileType].ToString("0.#"));
			m_fireRateLabel.Text = string.Format(LanguageControl.Get("FirearmWidget", 5), m_info.FireInterval > 0f ? ((int)Math.Round(60f / m_info.FireInterval)).ToString() : "—");
			m_speedLabel.Text = string.Format(LanguageControl.Get("FirearmWidget", 6), m_info.ProjectileSpeed.ToString("0"));
			m_instructionsLabel.TextAnchor = TextAnchor.HorizontalCenter;

			m_inventorySlotWidget.AssignInventorySlot(inventory, slotIndex);
		}

		public override void Update()
		{
			if (m_closeButton.IsClicked)
			{
				m_componentPlayer.ComponentGui.ModalPanelWidget = null;
				return;
			}
			int slotValue = m_inventory.GetSlotValue(m_slotIndex);
			int slotCount = m_inventory.GetSlotCount(m_slotIndex);
			if (Terrain.ExtractContents(slotValue) != m_info.BlockIndex || slotCount <= 0)
			{
				ParentWidget.Children.Remove(this);
				return;
			}
			if (m_hasLastValue && slotValue == m_lastSlotValue)
			{
				return;
			}
			m_hasLastValue = true;
			m_lastSlotValue = slotValue;

			int bulletNum = m_info.GetBulletNum(Terrain.ExtractData(slotValue));
			m_loadedLabel.Text = string.Format(LanguageControl.Get("FirearmWidget", 1), bulletNum, m_info.Capacity);

			AmmoState state = bulletNum <= 0 ? AmmoState.Empty : bulletNum < m_info.Capacity ? AmmoState.Partial : AmmoState.Full;
			m_stateLabel.Text = string.Format(LanguageControl.Get("FirearmWidget", 2), LanguageControl.Get("FirearmWidget", "AmmoState", ((int)state).ToString()));
			m_instructionsLabel.Text = LanguageControl.Get("FirearmWidget", "AmmoStateInstructions", ((int)state).ToString());
			m_loadedLabel.Color = m_stateColors[(int)state];
			m_stateLabel.Color = m_stateColors[(int)state];
			m_instructionsLabel.Color = m_stateColors[(int)state];
		}

		public IInventory m_inventory;
		public int m_slotIndex;
		public Info m_info;
		public int m_lastSlotValue;
		public bool m_hasLastValue;
		public ComponentPlayer m_componentPlayer;
		public BevelledButtonWidget m_closeButton;
		public LabelWidget m_weaponNameLabel;
		public InventorySlotWidget m_inventorySlotWidget;
		public LabelWidget m_instructionsLabel;
		public LabelWidget m_ammoLabel;
		public LabelWidget m_typeLabel;
		public LabelWidget m_loadedLabel;
		public LabelWidget m_stateLabel;
		public LabelWidget m_powerLabel;
		public LabelWidget m_fireRateLabel;
		public LabelWidget m_speedLabel;
	}
}
