using System.Collections.Generic;
using Engine;
using Engine.Graphics;

namespace Game
{
	public static class WeaponCrosshair
	{
		// Único número a tocar si se ve chico o grande.
		private const float Size = 64f;

		private static readonly Dictionary<ComponentPlayer, RectangleWidget> m_widgets =
			new Dictionary<ComponentPlayer, RectangleWidget>();

		private static RectangleWidget Ensure(ComponentPlayer player)
		{
			if (player == null || player.GuiWidget == null)
			{
				return null;
			}

			RectangleWidget widget;
			if (m_widgets.TryGetValue(player, out widget) && widget != null)
			{
				if (widget.ParentWidget == player.GuiWidget)
				{
					return widget;
				}
				// El GuiWidget cambió (respawn / recarga): mover el mismo widget.
				if (widget.ParentWidget != null)
				{
					widget.ParentWidget.Children.Remove(widget);
				}
				player.GuiWidget.Children.Add(widget);
				return widget;
			}

			// Textura suelta, NO atlas.
			Texture2D texture = ContentManager.Get<Texture2D>("Textures/Gui/puntero arma");
			if (texture == null)
			{
				return null;
			}

			widget = new RectangleWidget
			{
				Name = "WeaponCrosshair",
				Size = new Vector2(Size, Size),
				Margin = new Vector2(0f, 0f),
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				Subtexture = new Subtexture(texture),
				OutlineColor = Color.Transparent,
				FillColor = Color.White,
				TextureLinearFilter = true,
				TextureAnisotropicFilter = true,
				BlendState = BlendState.NonPremultiplied,
				IsHitTestVisible = false,
				IsVisible = false
			};
			player.GuiWidget.Children.Add(widget);
			m_widgets[player] = widget;
			return widget;
		}

		public static void Show(ComponentPlayer player)
		{
			RectangleWidget widget = Ensure(player);
			if (widget != null)
			{
				widget.IsVisible = true;
			}
		}

		public static void Hide(ComponentPlayer player)
		{
			RectangleWidget widget;
			if (player != null && m_widgets.TryGetValue(player, out widget) && widget != null)
			{
				widget.IsVisible = false;
			}
		}

		public static bool IsVisible(ComponentPlayer player)
		{
			RectangleWidget widget;
			return player != null
				&& m_widgets.TryGetValue(player, out widget)
				&& widget != null
				&& widget.IsVisible;
		}
	}
}
