using System;
using System.Xml.Linq;
using Engine;

namespace Game
{
	public class CreatureInventoryWidget : CanvasWidget
	{
		private ComponentDefensiveCreatureAI m_defensiveAI;
		private BevelledButtonWidget m_seguirButton;
		private ComponentBody m_playerBody;
		private ComponentCreatureInventory m_creatureInventory;
		private ComponentFarmerBehavior m_farmerBehavior;
		private GridPanelWidget m_creatureGrid;
		private BevelledButtonWidget m_agricultorButton;
		private bool m_lastFollowState;
		private bool m_lastCheckedState;

		public CreatureInventoryWidget(IInventory playerInventory, ComponentCreatureInventory creatureInventory, ComponentPlayer player)
		{
			m_creatureInventory = creatureInventory;
			m_farmerBehavior = creatureInventory.Entity.FindComponent<ComponentFarmerBehavior>();
			m_defensiveAI = creatureInventory.Entity.FindComponent<ComponentDefensiveCreatureAI>();
			m_playerBody = player != null ? player.ComponentBody : null;
			m_creatureInventory = creatureInventory;
			m_farmerBehavior = creatureInventory.Entity.FindComponent<ComponentFarmerBehavior>();

			XElement node = ContentManager.Get<XElement>("Widgets/CreatureInventoryWidget");
			LoadContents(this, node);

			m_creatureGrid = Children.Find<GridPanelWidget>("CreatureGrid", true);
			m_agricultorButton = Children.Find<BevelledButtonWidget>("AgricultorButton", true);
			m_seguirButton = Children.Find<BevelledButtonWidget>("SeguirButton", true);
			if (m_seguirButton != null)
			{
				m_seguirButton.Text = LanguageControl.GetContentWidgets("CreatureInventoryWidget", 3);
				m_seguirButton.Color = new Color(255, 245, 220, 255);
				if (m_defensiveAI == null || m_playerBody == null)
				{
					m_seguirButton.IsEnabled = false;
					m_seguirButton.Text = LanguageControl.GetContentWidgets("CreatureInventoryWidget", 4);
				}
				bool initialFollow = m_defensiveAI != null ? m_defensiveAI.FollowEnabled : false;
				m_lastFollowState = initialFollow;
				UpdateSeguirButtonColors(initialFollow);
			}

			int creatureSlots = creatureInventory.SlotsCount;
			int columns = 4;
			int rows = (creatureSlots + columns - 1) / columns;
			m_creatureGrid.RowsCount = rows;
			m_creatureGrid.ColumnsCount = columns;

			int slotIndex = 0;
			for (int row = 0; row < rows; row++)
			{
				for (int col = 0; col < columns; col++)
				{
					if (slotIndex >= creatureSlots) break;
					InventorySlotWidget slot = new InventorySlotWidget();
					slot.AssignInventorySlot(creatureInventory, slotIndex);
					m_creatureGrid.Children.Add(slot);
					m_creatureGrid.SetWidgetCell(slot, new Point2(col, row));
					slotIndex++;
				}
			}

			m_agricultorButton.IsAutoCheckingEnabled = true;
			m_agricultorButton.Color = new Color(255, 245, 220, 255);

			bool initialState = m_farmerBehavior?.FarmerEnabled ?? false;
			m_agricultorButton.IsChecked = initialState;
			m_lastCheckedState = initialState;
			UpdateButtonColors(initialState);

			if (m_farmerBehavior == null)
			{
				m_agricultorButton.IsEnabled = false;
				m_agricultorButton.Text = LanguageControl.GetContentWidgets("CreatureInventoryWidget", 2);
			}
			else
			{
				m_agricultorButton.Text = LanguageControl.GetContentWidgets("CreatureInventoryWidget", 1);
			}
		}

		private void UpdateButtonColors(bool isActive)
		{
			if (m_agricultorButton == null) return;

			if (isActive)
			{
				m_agricultorButton.CenterColor = new Color(96, 190, 70, 255);
				m_agricultorButton.BevelColor = new Color(45, 105, 35, 255);
			}
			else
			{
				m_agricultorButton.CenterColor = new Color(150, 105, 60, 255);
				m_agricultorButton.BevelColor = new Color(90, 60, 35, 255);
			}
		}

		public override void Update()
		{
			if (!m_creatureInventory.IsAddedToProject)
			{
				ParentWidget.Children.Remove(this);
				return;
			}

			if (m_agricultorButton != null && m_farmerBehavior != null)
			{
				if (m_agricultorButton.IsChecked != m_lastCheckedState)
				{
					m_lastCheckedState = m_agricultorButton.IsChecked;
					m_farmerBehavior.FarmerEnabled = m_agricultorButton.IsChecked;
					UpdateButtonColors(m_agricultorButton.IsChecked);
					AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
				}

				if (m_agricultorButton.IsChecked != m_farmerBehavior.FarmerEnabled)
				{
					m_agricultorButton.IsChecked = m_farmerBehavior.FarmerEnabled;
					m_lastCheckedState = m_farmerBehavior.FarmerEnabled;
					UpdateButtonColors(m_farmerBehavior.FarmerEnabled);
				}
			}
			// Botón Seguir, sincronizar color con el estado real
			if (m_seguirButton != null && m_defensiveAI != null)
			{
				if (m_defensiveAI.FollowEnabled != m_lastFollowState)
				{
					m_lastFollowState = m_defensiveAI.FollowEnabled;
					UpdateSeguirButtonColors(m_lastFollowState);
				}
			}

			// Botón Seguir, abrir diálogo
			if (m_seguirButton != null &&
				m_seguirButton.IsClicked &&
				m_defensiveAI != null &&
				m_playerBody != null)
			{
				bool followOpen = false;
				foreach (Dialog dialog in DialogsManager.Dialogs)
				{
					if (dialog is FollowDialog)
					{
						followOpen = true;
						break;
					}
				}
				if (!followOpen)
				{
					DialogsManager.ShowDialog(null, new FollowDialog(m_defensiveAI, m_playerBody));
					AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
				}
			}
		}

		private void UpdateSeguirButtonColors(bool isActive)
		{
			if (m_seguirButton == null) return;

			if (isActive)
			{
				m_seguirButton.CenterColor = new Color(96, 190, 70, 255);
				m_seguirButton.BevelColor = new Color(45, 105, 35, 255);
			}
			else
			{
				m_seguirButton.CenterColor = new Color(150, 105, 60, 255);
				m_seguirButton.BevelColor = new Color(90, 60, 35, 255);
			}
		}
	}
}
