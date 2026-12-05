using System;
using System.Xml.Linq;
using Engine;
using GameEntitySystem;

namespace Game
{
	public class PirateTradeWidget : CanvasWidget
	{
		private ComponentTrader m_trader;
		private ComponentPlayer m_player;
		private IInventory m_playerInventory;
		private SubsystemTerrain m_subsystemTerrain;
		private SubsystemAudio m_subsystemAudio;
		private SubsystemGameInfo m_subsystemGameInfo;

		private GridPanelWidget m_traderGrid;
		private GridPanelWidget m_inventoryGrid;
		private BevelledButtonWidget m_buyButton;
		private LabelWidget m_infoLabel;
		private LabelWidget m_itemNameLabel;
		private LabelWidget m_timerLabel;
		private LabelWidget m_coinsLabel;
		private int m_selectedSlot = -1;

		public PirateTradeWidget(IInventory playerInventory, ComponentTrader trader, ComponentPlayer player)
		{
			m_trader = trader;
			m_player = player;
			m_playerInventory = playerInventory;
			m_subsystemTerrain = player.Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemAudio = player.Project.FindSubsystem<SubsystemAudio>(true);
			m_subsystemGameInfo = player.Project.FindSubsystem<SubsystemGameInfo>(true);

			XElement node = ContentManager.Get<XElement>("Widgets/PirateTradeWidget");
			LoadContents(this, node);

			m_traderGrid = Children.Find<GridPanelWidget>("TraderGrid", true);
			m_inventoryGrid = Children.Find<GridPanelWidget>("InventoryGrid", true);
			m_buyButton = Children.Find<BevelledButtonWidget>("BuyButton", true);
			m_infoLabel = Children.Find<LabelWidget>("InfoLabel", true);
			m_itemNameLabel = Children.Find<LabelWidget>("ItemNameLabel", true);
			m_timerLabel = Children.Find<LabelWidget>("TimerLabel", true);
			m_coinsLabel = Children.Find<LabelWidget>("CoinsLabel", true);

			int slotIndex = 0;
			for (int row = 0; row < m_traderGrid.RowsCount; row++)
			{
				for (int col = 0; col < m_traderGrid.ColumnsCount; col++)
				{
					if (slotIndex >= 8) break;
					var slotWidget = new InventorySlotWidget();
					slotWidget.AssignInventorySlot(trader, slotIndex++);
					slotWidget.Size = new Vector2(68, 68);
					slotWidget.ProcessingOnly = true;
					m_traderGrid.Children.Add(slotWidget);
					m_traderGrid.SetWidgetCell(slotWidget, new Point2(col, row));
				}
			}

			int invSlot = 10;
			for (int row = 0; row < m_inventoryGrid.RowsCount; row++)
			{
				for (int col = 0; col < m_inventoryGrid.ColumnsCount; col++)
				{
					var slotWidget = new InventorySlotWidget();
					slotWidget.AssignInventorySlot(playerInventory, invSlot++);
					slotWidget.Size = new Vector2(68, 68);
					m_inventoryGrid.Children.Add(slotWidget);
					m_inventoryGrid.SetWidgetCell(slotWidget, new Point2(col, row));
				}
			}

			UpdateInfoLabel();
			UpdateCoinsLabel();
		}

		public override void Update()
		{
			if (!m_trader.IsAddedToProject || m_player.ComponentHealth.Health == 0f)
			{
				ParentWidget.Children.Remove(this);
				return;
			}

			double timeLeft = m_trader.TimeUntilRestock;
			int minutes = (int)(timeLeft / 60.0);
			int seconds = (int)(timeLeft % 60.0);
			m_timerLabel.Text = string.Format("{0:00}:{1:00}", minutes, seconds);
			m_timerLabel.Color = timeLeft <= 30.0 ? new Color(255, 60, 60) : new Color(255, 170, 60);

			UpdateCoinsLabel();

			if (Input.Click != null)
			{
				var hit = HitTestGlobal(Input.Click.Value.Start);
				if (hit is InventorySlotWidget slotWidget && slotWidget.m_inventory == m_trader && slotWidget.m_slotIndex < 8)
				{
					m_selectedSlot = slotWidget.m_slotIndex;
					m_trader.ActiveSlotIndex = m_selectedSlot;
					UpdateInfoLabel();
				}
			}

			if (m_selectedSlot >= 0 && m_trader.GetSlotValue(m_selectedSlot) == 0)
			{
				m_selectedSlot = -1;
				UpdateInfoLabel();
			}

			m_buyButton.IsEnabled = m_selectedSlot >= 0;

			if (m_buyButton.IsClicked)
			{
				if (m_selectedSlot >= 0)
				{
					if (m_trader.TryBuy(m_selectedSlot, m_player))
					{
						m_selectedSlot = -1;
						UpdateInfoLabel();
					}
				}
				else
				{
					m_player.ComponentGui.DisplaySmallMessage(
							LanguageControl.GetContentWidgets("Trader", "SelectItemFirst"),
							Color.Red, true, false);
					m_subsystemAudio.PlaySound("Audio/UI/warning", 1f, 0f, 0f, 0f);
				}
			}

			base.Update();
		}

		private int GetCoinsInInventory()
		{
			// Sin casilla: todo el inventario del jugador, con BlocksManager dentro de CountCoins.
			return ComponentTrader.CountCoins(m_playerInventory);
		}

		private void UpdateCoinsLabel()
		{
			int coins = GetCoinsInInventory();
			m_coinsLabel.Text = coins.ToString();
			if (m_selectedSlot >= 0)
			{
				int price = m_trader.GetPrice(m_selectedSlot);
				m_coinsLabel.Color = price > 0 && coins < price ? new Color(255, 60, 60) : Color.White;
			}
			else
			{
				m_coinsLabel.Color = Color.White;
			}
		}

		private void UpdateInfoLabel()
		{
			UpdateCoinsLabel();
			if (m_selectedSlot < 0)
			{
				m_itemNameLabel.Text = LanguageControl.GetContentWidgets("Trader", "SelectItemFirst");
				m_infoLabel.Text = string.Empty;
				return;
			}
			int value = m_trader.GetSlotValue(m_selectedSlot);
			if (value == 0)
			{
				m_itemNameLabel.Text = LanguageControl.GetContentWidgets("Trader", "SlotEmpty");
				m_infoLabel.Text = string.Empty;
				return;
			}
			Block block = BlocksManager.Blocks[Terrain.ExtractContents(value)];
			m_itemNameLabel.Text = block.GetDisplayName(m_subsystemTerrain, value);
			int price = m_trader.GetPrice(m_selectedSlot);
			m_infoLabel.Text = string.Format(
							LanguageControl.GetContentWidgets("Trader", "InfoLabelFormat"),
							price);
			m_infoLabel.Color = GetCoinsInInventory() < price ? new Color(255, 60, 60) : new Color(255, 205, 70);
		}
	}
}
