using System.Collections.Generic;
using Engine;
using Engine.Graphics;

namespace Game
{
	public static class WeaponCrosshair
	{
		// Enum interno: un valor por puntero.
		public enum CrosshairType
		{
			Weapon,
			Sniper
		}

		private static readonly Dictionary<ComponentPlayer, RectangleWidget> m_widgets =
			new Dictionary<ComponentPlayer, RectangleWidget>();

		private static readonly Dictionary<ComponentPlayer, CrosshairType> m_types =
			new Dictionary<ComponentPlayer, CrosshairType>();

		private static string GetTexturePath(CrosshairType type)
		{
			switch (type)
			{
				case CrosshairType.Sniper:
					return "Textures/Gui/puntero francotirador";
				default:
					return "Textures/Gui/puntero arma";
			}
		}

		// Tamaño por puntero. Aquí ajustas el del francotirador.
		private static float GetSize(CrosshairType type)
		{
			switch (type)
			{
				case CrosshairType.Sniper:
					return 192f;
				default:
					return 64f;
			}
		}

		private static RectangleWidget Ensure(ComponentPlayer player, CrosshairType type)
		{
			if (player == null || player.GuiWidget == null)
			{
				return null;
			}

			RectangleWidget widget;
			if (m_widgets.TryGetValue(player, out widget) && widget != null)
			{
				if (widget.ParentWidget != player.GuiWidget)
				{
					// El GuiWidget cambió (respawn / recarga): mover el mismo widget.
					if (widget.ParentWidget != null)
					{
						widget.ParentWidget.Children.Remove(widget);
					}
					player.GuiWidget.Children.Add(widget);
				}

				// Cambió de arma: cambiar textura Y tamaño, sin crear otro widget.
				CrosshairType currentType;
				if (!m_types.TryGetValue(player, out currentType) || currentType != type)
				{
					Texture2D texture = ContentManager.Get<Texture2D>(GetTexturePath(type));
					if (texture != null)
					{
						float size = GetSize(type);
						widget.Subtexture = new Subtexture(texture);
						widget.Size = new Vector2(size, size);
						m_types[player] = type;
					}
				}
				return widget;
			}

			// Textura suelta, NO atlas.
			Texture2D texture2 = ContentManager.Get<Texture2D>(GetTexturePath(type));
			if (texture2 == null)
			{
				return null;
			}

			float size2 = GetSize(type);
			widget = new RectangleWidget
			{
				Name = "WeaponCrosshair",
				Size = new Vector2(size2, size2),
				Margin = new Vector2(0f, 0f),
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				Subtexture = new Subtexture(texture2),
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
			m_types[player] = type;
			return widget;
		}

		public static void Show(ComponentPlayer player, CrosshairType type)
		{
			RectangleWidget widget = Ensure(player, type);
			if (widget != null)
			{
				widget.IsVisible = true;
			}
		}

		// Sin tipo = puntero de arma normal, para no romper las demás armas.
		public static void Show(ComponentPlayer player)
		{
			Show(player, CrosshairType.Weapon);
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
