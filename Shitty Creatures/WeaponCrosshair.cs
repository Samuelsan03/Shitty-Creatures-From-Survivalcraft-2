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

		// Como la mira original: si nadie refresca el puntero en este tiempo, se apaga solo.
		// ComponentAimingSights.Update pone IsSightsVisible = false cada frame y
		// ShowAimingSights lo vuelve a encender; por eso el mosquete no apaga nada
		// en Cancelled ni en Completed. Aquí Show refresca y esto vence.
		private const double ExpireTime = 0.12;

		private static readonly Dictionary<ComponentPlayer, RectangleWidget> m_widgets =
			new Dictionary<ComponentPlayer, RectangleWidget>();

		private static readonly Dictionary<ComponentPlayer, CrosshairType> m_types =
			new Dictionary<ComponentPlayer, CrosshairType>();

		private static readonly Dictionary<ComponentPlayer, double> m_lastShowTimes =
			new Dictionary<ComponentPlayer, double>();

		private static readonly HashSet<ComponentPlayer> m_expiryScheduled =
			new HashSet<ComponentPlayer>();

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

				CrosshairType currentType;
				if (!m_types.TryGetValue(player, out currentType) || currentType != type)
				{
					Texture2D texture = ContentManager.Get<Texture2D>(GetTexturePath(type));
					if (texture == null)
					{
						return null;
					}
					widget.Subtexture = new Subtexture(texture);
					float size = GetSize(type);
					widget.Size = new Vector2(size, size);
					m_types[player] = type;
				}
				return widget;
			}

			// Textura suelta, NO atlas.
			Texture2D newTexture = ContentManager.Get<Texture2D>(GetTexturePath(type));
			if (newTexture == null)
			{
				return null;
			}

			float newSize = GetSize(type);
			widget = new RectangleWidget
			{
				Name = "WeaponCrosshair",
				Size = new Vector2(newSize, newSize),
				Margin = new Vector2(0f, 0f),
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				Subtexture = new Subtexture(newTexture),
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

		private static void ScheduleExpiry(ComponentPlayer player)
		{
			if (!m_expiryScheduled.Add(player))
			{
				return;
			}

			Time.QueueTimeDelayedExecution(Time.RealTime + ExpireTime, delegate
			{
				double lastShowTime;
				if (m_lastShowTimes.TryGetValue(player, out lastShowTime)
					&& Time.RealTime - lastShowTime < ExpireTime)
				{
					// Todavía lo están refrescando: revisar de nuevo cuando venza.
					m_expiryScheduled.Remove(player);
					ScheduleExpiry(player);
					return;
				}

				// Nadie lo refrescó: cambió de arma, soltó el aim o murió.
				m_expiryScheduled.Remove(player);
				Hide(player);
			});
		}

		public static void Show(ComponentPlayer player, CrosshairType type)
		{
			RectangleWidget widget = Ensure(player, type);
			if (widget != null)
			{
				widget.IsVisible = true;
				// En celular, ComponentPlayer pone Look = Zero mientras apuntas
				// si m_doAimBlockLook es true. Con puntero al centro, la mirada
				// debe moverse: se desbloquea aquí y se restaura en Hide.
				player.m_doAimBlockLook = false;
				m_lastShowTimes[player] = Time.RealTime;
				ScheduleExpiry(player);
			}
		}

		public static void Show(ComponentPlayer player)
		{
			Show(player, CrosshairType.Weapon);
		}

		public static void Hide(ComponentPlayer player)
		{
			if (player != null)
			{
				player.m_doAimBlockLook = true;
			}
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
