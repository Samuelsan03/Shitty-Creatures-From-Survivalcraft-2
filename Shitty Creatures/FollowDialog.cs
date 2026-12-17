using System;
using System.Xml.Linq;
using Engine;

namespace Game
{
	public class FollowDialog : Dialog
	{
		public FollowDialog(ComponentDefensiveCreatureAI defensiveAI, ComponentBody playerBody)
		{
			m_defensiveAI = defensiveAI;
			m_playerBody = playerBody;

			XElement node = ContentManager.Get<XElement>("Dialogs/FollowDialog");
			LoadContents(this, node);

			m_toggleButton = Children.Find<BevelledButtonWidget>("FollowDialog.ToggleButton", true);
			m_closeButton = Children.Find<BevelledButtonWidget>("FollowDialog.CloseButton", true);
			m_slider = Children.Find<SliderWidget>("FollowDialog.DistanceSlider", true);
			m_distanceLabel = Children.Find<LabelWidget>("FollowDialog.DistanceLabel", true);

			m_slider.MinValue = 2f;
			m_slider.MaxValue = 50f;
			m_slider.Granularity = 1f;
			m_slider.Value = m_defensiveAI != null ? m_defensiveAI.FollowDistance : 10f;
			m_lastDistance = m_slider.Value;

			// Si estaba activo y se recargó el mundo, re-enlazar al jugador que abrió el inventario.
			if (m_defensiveAI != null && m_defensiveAI.FollowEnabled && m_defensiveAI.FollowTarget == null)
			{
				m_defensiveAI.FollowTarget = m_playerBody;
			}

			UpdateToggleButton();
			UpdateDistanceLabel();
		}

		public override void Update()
		{
			if (m_toggleButton != null && m_toggleButton.IsClicked)
			{
				if (m_defensiveAI != null)
				{
					if (m_defensiveAI.FollowEnabled)
					{
						m_defensiveAI.StopFollow();
					}
					else
					{
						m_defensiveAI.SetFollow(m_playerBody, m_slider.Value);
					}
					AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
					UpdateToggleButton();
				}
			}

			if (m_slider != null && m_slider.Value != m_lastDistance)
			{
				m_lastDistance = m_slider.Value;
				UpdateDistanceLabel();
				if (m_defensiveAI != null && m_defensiveAI.FollowEnabled)
				{
					m_defensiveAI.FollowDistance = m_slider.Value;
				}
			}

			if ((m_closeButton != null && m_closeButton.IsClicked) || base.Input.Cancel)
			{
				Dismiss();
			}
		}

		private void UpdateToggleButton()
		{
			if (m_toggleButton == null) return;
			bool active = m_defensiveAI != null && m_defensiveAI.FollowEnabled;
			m_toggleButton.Text = active ? LanguageControl.GetContentWidgets("FollowDialog", 2) : LanguageControl.GetContentWidgets("FollowDialog", 1);
			if (active)
			{
				m_toggleButton.CenterColor = new Color(96, 190, 70, 255);
				m_toggleButton.BevelColor = new Color(45, 105, 35, 255);
			}
			else
			{
				m_toggleButton.CenterColor = new Color(150, 105, 60, 255);
				m_toggleButton.BevelColor = new Color(90, 60, 35, 255);
			}
		}

		private void UpdateDistanceLabel()
		{
			if (m_distanceLabel != null)
			{
				m_distanceLabel.Text = ((int)m_slider.Value).ToString() + " m";
			}
		}

		public void Dismiss()
		{
			DialogsManager.HideDialog(this);
		}

		public ComponentDefensiveCreatureAI m_defensiveAI;
		public ComponentBody m_playerBody;
		public BevelledButtonWidget m_toggleButton;
		public BevelledButtonWidget m_closeButton;
		public SliderWidget m_slider;
		public LabelWidget m_distanceLabel;
		private float m_lastDistance;
	}
}
