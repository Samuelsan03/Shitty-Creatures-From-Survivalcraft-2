using System;
using System.Xml.Linq;
using Engine;
using Engine.Input;
using Game;

namespace Game
{
	public class InfiniteChallengeWidget : CanvasWidget
	{
		/// <summary>
		/// Respuesta del jugador al desafio de Infinite.
		/// </summary>
		public enum InfiniteChallengeResponse
		{
			Reject,
			Accept,
			Skip
		}
		public const string fName = "InfiniteChallengeWidget";

		private ComponentPlayer m_componentPlayer;
		private ButtonWidget m_acceptButton;
		private ButtonWidget m_rejectButton;
		private ButtonWidget m_skipButton;
		private Action<InfiniteChallengeResponse> m_onComplete;
		private bool m_completed;
		private bool m_skipAvailable;

		// Labels que necesitan actualizacion dinamica
		private LabelWidget m_titleLabel;
		private LabelWidget m_subtitleLabel;
		private LabelWidget m_line1Label;
		private LabelWidget m_line2Label;
		private LabelWidget m_line3Label;
		private LabelWidget m_line4Label;
		private LabelWidget m_questionLabel;
		private LabelWidget m_acceptLabel;
		private LabelWidget m_rejectLabel;
		private LabelWidget m_skipLabel;

		// ===== RESPONSIVE MOVIL (misma idea que VitalStats) =====
		// VitalStats es 614x382 y deja aire para botones tactiles + inventario.
		// Estos dialogos eran 660-720 x 520-560 y en celular tapaban el inventario (CERRAR / CONTRATAR).
		// En PC (pantalla grande) no se toca nada. En celular se encoge el dialogo para que quepa
		// en: ancho - 100 (botones laterales) x alto - 140 (HUD arriba + inventario abajo).
		// API REAL verificada en ButtonWidget.cs / ComponentGui.cs:
		// - ComponentGui NO tiene GuiWidget. El que existe es ComponentPlayer.GuiWidget (ContainerWidget).
		// - Widget NO tiene Children ni Size. Children es de ContainerWidget, Size es de CanvasWidget.
		// - El tamano de pantalla es GuiWidget.ActualSize (lo usa ComponentGui para posicionar controles).
		// - FontScale NO existe en ButtonWidget abstracto (solo Font/Text/Color). Solo existe en LabelWidget y BevelledButtonWidget.
		private float m_scaleX = 1f;
		private float m_scaleY = 1f;
		private float m_fontScale = 1f;

		private Vector2 GetScreenSize()
		{
			ContainerWidget guiWidget = m_componentPlayer != null ? m_componentPlayer.GuiWidget : null;
			if (guiWidget != null && guiWidget.ActualSize.X > 100f && guiWidget.ActualSize.Y > 100f)
				return guiWidget.ActualSize;
			return new Vector2(1280f, 720f);
		}

		private void ApplyResponsiveLayout()
		{
			Vector2 screen = GetScreenSize();
			float availW = screen.X - 100f;
			float availH = screen.Y - 140f;
			float sx = availW / Size.X;
			float sy = availH / Size.Y;
			if (sx >= 0.98f && sy >= 0.98f) { m_scaleX = 1f; m_scaleY = 1f; m_fontScale = 1f; return; }
			m_scaleX = Math.Max(0.62f, Math.Min(1f, sx));
			m_scaleY = Math.Max(0.55f, Math.Min(1f, sy));
			m_fontScale = Math.Max(0.72f, Math.Min(m_scaleX, m_scaleY));
			Size = new Vector2(Size.X * m_scaleX, Size.Y * m_scaleY);
			ScaleWidgetTree(this);
		}

		private void ScaleWidgetTree(ContainerWidget widget)
		{
			foreach (Widget child in widget.Children)
			{
				// Size solo en CanvasWidget (Label, botones, rectangulos, Canvas...), no en Widget ni en ContainerWidget/StackPanel/ScrollPanel.
				if (child is CanvasWidget canvas)
				{
					float ox = canvas.Size.X;
					float oy = canvas.Size.Y;
					float nx = ox;
					float ny = oy;
					if (ox > 0f && ox < 10000f) nx = ox * m_scaleX;
					if (oy > 0f && oy < 10000f) ny = oy * m_scaleY;
					if (nx != ox || ny != oy) canvas.Size = new Vector2(nx, ny);
					// MarginLeft/Right/Top/Bottom via CanvasWidget (BevelledButtonWidget los usa, ej. boton BG)
					if (canvas.MarginLeft != 0f) canvas.MarginLeft *= m_scaleX;
					if (canvas.MarginRight != 0f) canvas.MarginRight *= m_scaleX;
					if (canvas.MarginTop != 0f) canvas.MarginTop *= m_scaleY;
					if (canvas.MarginBottom != 0f) canvas.MarginBottom *= m_scaleY;
				}
				// Margin (Vector2) es de ContainerWidget (lo usa ComponentGui: m_moveContainerWidget.Margin, GuiWidget.MarginLeft).
				// Como CanvasWidget tambien es ContainerWidget, esto cubre Canvas + StackPanel + ScrollPanel sin duplicar.
				if (child is ContainerWidget containerForMargin)
				{
					if (containerForMargin.Margin.X != 0f || containerForMargin.Margin.Y != 0f)
						containerForMargin.Margin = new Vector2(containerForMargin.Margin.X * m_scaleX, containerForMargin.Margin.Y * m_scaleY);
				}
				// FontScale SOLO en LabelWidget y BevelledButtonWidget. ButtonWidget abstracto NO lo tiene.
				if (child is LabelWidget label)
					label.FontScale = Math.Max(0.6f, label.FontScale * m_fontScale);
				else if (child is BevelledButtonWidget bevelled)
					bevelled.FontScale = Math.Max(0.6f, bevelled.FontScale * m_fontScale);
				// Recursion solo si es contenedor, porque Widget no tiene Children.
				if (child is ContainerWidget container)
					ScaleWidgetTree(container);
			}
		}



		public InfiniteChallengeWidget(ComponentPlayer componentPlayer, bool skipAvailable, Action<InfiniteChallengeResponse> onComplete)
		{
			m_componentPlayer = componentPlayer;
			m_onComplete = onComplete;
			m_skipAvailable = skipAvailable;

			XElement node = ContentManager.Get<XElement>("Widgets/InfiniteChallengeWidget");
			LoadContents(this, node);

			// Obtener referencias a los widgets
			m_acceptButton = Children.Find<ButtonWidget>("AcceptButton", true);
			m_rejectButton = Children.Find<ButtonWidget>("RejectButton", true);
			m_skipButton = Children.Find<ButtonWidget>("SkipButton", true);
			m_titleLabel = Children.Find<LabelWidget>("TitleLabel", true);
			m_subtitleLabel = Children.Find<LabelWidget>("SubtitleLabel", true);
			m_line1Label = Children.Find<LabelWidget>("Line1Label", true);
			m_line2Label = Children.Find<LabelWidget>("Line2Label", true);
			m_line3Label = Children.Find<LabelWidget>("Line3Label", true);
			m_line4Label = Children.Find<LabelWidget>("Line4Label", true);
			m_questionLabel = Children.Find<LabelWidget>("QuestionLabel", true);
			m_acceptLabel = Children.Find<LabelWidget>("AcceptLabel", true);
			m_rejectLabel = Children.Find<LabelWidget>("RejectLabel", true);
			m_skipLabel = Children.Find<LabelWidget>("SkipLabel", true);

			// Skip fuera del scroll y junto a los otros botones.
			// Si no esta disponible, se oculta por completo para que no quede hueco.
			if (m_skipButton != null)
				m_skipButton.IsVisible = skipAvailable;
			if (m_skipLabel != null)
				m_skipLabel.IsVisible = skipAvailable;

			// Aplicar textos localizados
			UpdateTexts();
			ApplyResponsiveLayout();
		}

		private void UpdateTexts()
		{
			if (m_titleLabel != null)
				m_titleLabel.Text = LanguageControl.Get(fName, 0);
			if (m_subtitleLabel != null)
				m_subtitleLabel.Text = LanguageControl.Get(fName, 1);
			if (m_line1Label != null)
				m_line1Label.Text = LanguageControl.Get(fName, 2);
			if (m_line2Label != null)
				m_line2Label.Text = LanguageControl.Get(fName, 3);
			if (m_line3Label != null)
				m_line3Label.Text = LanguageControl.Get(fName, 4);
			if (m_line4Label != null)
				m_line4Label.Text = LanguageControl.Get(fName, 5);
			if (m_acceptLabel != null)
				m_acceptLabel.Text = LanguageControl.Get(fName, 7);
			if (m_rejectLabel != null)
				m_rejectLabel.Text = LanguageControl.Get(fName, 8);

			if (m_skipAvailable)
			{
				// Texto alternativo: ya lo derrotaste antes, explicar y ofrecer saltar
				if (m_questionLabel != null)
					m_questionLabel.Text = LanguageControl.Get(fName, 9);
				if (m_skipLabel != null)
					m_skipLabel.Text = LanguageControl.Get(fName, 10);
			}
			else
			{
				// Texto original
				if (m_questionLabel != null)
					m_questionLabel.Text = LanguageControl.Get(fName, 6);
			}
		}

		public override void Update()
		{
			if (m_completed) return;

			if (Input.IsKeyDown(Key.Escape))
			{
				Close(InfiniteChallengeResponse.Reject);
				return;
			}

			if (m_acceptButton != null && m_acceptButton.IsClicked)
			{
				Close(InfiniteChallengeResponse.Accept);
			}
			else if (m_rejectButton != null && m_rejectButton.IsClicked)
			{
				Close(InfiniteChallengeResponse.Reject);
			}
			else if (m_skipAvailable && m_skipButton != null && m_skipButton.IsClicked)
			{
				Close(InfiniteChallengeResponse.Skip);
			}
		}

		private void Close(InfiniteChallengeResponse result)
		{
			if (m_completed) return;
			m_completed = true;

			Action<InfiniteChallengeResponse> callback = m_onComplete;
			m_onComplete = null;

			if (m_componentPlayer?.ComponentGui != null &&
					m_componentPlayer.ComponentGui.ModalPanelWidget == this)
			{
				m_componentPlayer.ComponentGui.ModalPanelWidget = null;
			}

			callback?.Invoke(result);
		}

		public static void Show(ComponentPlayer player, bool skipAvailable, Action<InfiniteChallengeResponse> onComplete)
		{
			if (player?.ComponentGui == null) return;

			if (player.ComponentGui.ModalPanelWidget is InfiniteChallengeWidget existing)
			{
				existing.m_completed = true;
				existing.m_onComplete = null;
			}

			player.ComponentGui.ModalPanelWidget = new InfiniteChallengeWidget(player, skipAvailable, onComplete);
		}
	}
}
