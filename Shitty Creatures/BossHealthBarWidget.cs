using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// WIDGET UNIFICADO - UNA SOLA CLASE: solo BossHealthBarWidget.
	// Loader y HUD aparte.
	// Barra: un solo rectangulo, un solo color original del jefe.
	// Fondo oscuro solo se ve cuando de verdad falta vida.
	// Lang: directo, sin respaldo.
	public class BossHealthBarWidget : CanvasWidget
	{
		public string TemplateName;

		public LabelWidget NameLabel;

		private RectangleWidget m_fill;

		private float m_barWidth = 420f;

		public BossHealthBarWidget(string templateName, string displayName)
		{
			this.TemplateName = templateName;
			this.Size = new Vector2(460f, 68f);
			this.HorizontalAlignment = WidgetAlignment.Center;
			this.VerticalAlignment = WidgetAlignment.Center;
			this.Margin = new Vector2(0f, 3f);
			this.IsHitTestVisible = false;

			Color panelCenter = new Color(18, 8, 8, 215);
			Color panelBevel = new Color(200, 30, 30, 255);
			Color barColor = new Color(255, 45, 45, 255);
			Color nameColor = new Color(255, 220, 220, 255);

			if (templateName == "Tank1")
			{
				panelCenter = new Color(28, 22, 14, 215);
				panelBevel = new Color(217, 198, 160, 255);
				barColor = new Color(232, 212, 172, 255);
				nameColor = new Color(255, 242, 212, 255);
			}
			else if (templateName == "Tank2")
			{
				panelCenter = new Color(8, 20, 16, 215);
				panelBevel = new Color(80, 220, 180, 255);
				barColor = new Color(90, 225, 185, 255);
				nameColor = new Color(200, 255, 230, 255);
			}
			else if (templateName == "Tank3")
			{
				panelCenter = new Color(12, 24, 12, 215);
				panelBevel = new Color(170, 255, 130, 255);
				barColor = new Color(175, 255, 135, 255);
				nameColor = new Color(220, 255, 210, 255);
			}
			else if (templateName == "TankGhost1")
			{
				panelCenter = new Color(18, 18, 22, 215);
				panelBevel = new Color(245, 245, 245, 255);
				barColor = new Color(255, 255, 255, 255);
				nameColor = Color.White;
			}
			else if (templateName == "TankGhost2")
			{
				panelCenter = new Color(24, 6, 6, 215);
				panelBevel = new Color(255, 30, 30, 255);
				barColor = new Color(255, 35, 35, 255);
				nameColor = new Color(255, 210, 210, 255);
			}
			else if (templateName == "TankGhost3")
			{
				panelCenter = new Color(6, 20, 10, 215);
				panelBevel = new Color(40, 230, 80, 255);
				barColor = new Color(45, 235, 85, 255);
				nameColor = new Color(210, 255, 220, 255);
			}
			else if (templateName == "MachineGunInfected")
			{
				panelCenter = new Color(14, 12, 12, 215);
				panelBevel = new Color(255, 150, 30, 255);
				barColor = new Color(255, 155, 35, 255);
				nameColor = new Color(255, 220, 180, 255);
			}
			else if (templateName == "FlyingInfectedBoss")
			{
				panelCenter = new Color(26, 12, 14, 215);
				panelBevel = new Color(205, 85, 105, 255);
				barColor = new Color(210, 90, 110, 255);
				nameColor = new Color(255, 210, 220, 255);
			}
			else if (templateName == "FrozenTank")
			{
				panelCenter = new Color(8, 18, 28, 215);
				panelBevel = new Color(180, 225, 255, 255);
				barColor = new Color(210, 240, 255, 255);
				nameColor = new Color(220, 245, 255, 255);
			}
			else if (templateName == "FrozenTankGhost")
			{
				panelCenter = new Color(6, 18, 26, 215);
				panelBevel = new Color(0, 215, 245, 255);
				barColor = new Color(0, 215, 245, 255);
				nameColor = new Color(200, 245, 255, 255);
			}
			else if (templateName == "LaBandida")
			{
				panelCenter = new Color(28, 20, 6, 215);
				panelBevel = new Color(255, 225, 30, 255);
				barColor = new Color(255, 228, 35, 255);
				nameColor = new Color(255, 245, 180, 255);
			}
			else if (templateName != null && templateName.Contains("InfiniteTheJackal"))
			{
				panelCenter = new Color(20, 5, 12, 215);
				panelBevel = new Color(255, 30, 45, 255);
				barColor = new Color(255, 120, 140, 255);
				nameColor = new Color(255, 205, 215, 255);
			}

			BevelledRectangleWidget panel = new BevelledRectangleWidget
			{
				BevelSize = 4f,
				CenterColor = panelCenter,
				BevelColor = panelBevel,
				HorizontalAlignment = WidgetAlignment.Stretch,
				VerticalAlignment = WidgetAlignment.Stretch,
				IsHitTestVisible = false
			};
			this.Children.Add(panel);

			StackPanelWidget content = new StackPanelWidget
			{
				Direction = LayoutDirection.Vertical,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				IsHitTestVisible = false
			};
			this.Children.Add(content);

			this.NameLabel = new LabelWidget
			{
				Text = displayName,
				Color = nameColor,
				FontScale = 0.65f,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				DropShadow = true,
				IsHitTestVisible = false
			};
			content.Children.Add(this.NameLabel);

			content.Children.Add(new CanvasWidget
			{
				Size = new Vector2(0f, 4f),
				IsHitTestVisible = false
			});

			CanvasWidget barHolder = new CanvasWidget
			{
				Size = new Vector2(428f, 22f),
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				IsHitTestVisible = false
			};
			content.Children.Add(barHolder);

			BevelledRectangleWidget barFrame = new BevelledRectangleWidget
			{
				BevelSize = -2f,
				CenterColor = new Color(0, 0, 0, 0),
				BevelColor = new Color(0, 0, 0, 220),
				HorizontalAlignment = WidgetAlignment.Stretch,
				VerticalAlignment = WidgetAlignment.Stretch,
				IsHitTestVisible = false
			};
			barHolder.Children.Add(barFrame);

			RectangleWidget barBackground = new RectangleWidget
			{
				Size = new Vector2(this.m_barWidth, 16f),
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				FillColor = new Color(28, 28, 32, 200),
				OutlineColor = Color.Transparent,
				IsHitTestVisible = false
			};
			barHolder.Children.Add(barBackground);

			this.m_fill = new RectangleWidget
			{
				Size = new Vector2(this.m_barWidth, 16f),
				HorizontalAlignment = WidgetAlignment.Near,
				VerticalAlignment = WidgetAlignment.Center,
				Margin = new Vector2(4f, 0f),
				FillColor = barColor,
				OutlineColor = Color.Transparent,
				IsHitTestVisible = false
			};
			barHolder.Children.Add(this.m_fill);
		}

		public void Update(float health, float attackResilience, string displayName)
		{
			float clampedHealth = MathUtils.Saturate(health);
			float fillWidth = this.m_barWidth * clampedHealth;
			this.m_fill.Size = new Vector2(fillWidth, 16f);

			string hpLabel = LanguageControl.Get("BossHealthBarWidget", 0);

			if (attackResilience > 0f)
			{
				float remaining = Math.Max(0f, clampedHealth * attackResilience);
				float total = attackResilience;
				this.NameLabel.Text = displayName + "  " + hpLabel + " " + remaining.ToString("F2") + " / " + total.ToString("F2");
			}
			else
			{
				this.NameLabel.Text = displayName;
			}
		}
	}
}
