using System;
using System.Xml.Linq;
using Engine;

namespace Game
{
	public class FestivalConfigDialog : Dialog
	{
		public FestivalConfigDialog(ComponentPlayer player)
		{
			XElement node = ContentManager.Get<XElement>("Dialogs/FestivalConfigDialog");
			this.LoadContents(this, node);
			this.m_titleLabel = this.Children.Find<LabelWidget>("FestivalConfigDialog.TitleLabel", true);
			this.m_configPage = this.Children.Find<ContainerWidget>("FestivalConfigDialog.ConfigPage", true);
			this.m_musicToggle = this.Children.Find<BevelledButtonWidget>("FestivalConfigDialog.MusicButton", true);
			this.m_fireworksToggle = this.Children.Find<BevelledButtonWidget>("FestivalConfigDialog.FireworksButton", true);
			this.m_dancesToggle = this.Children.Find<BevelledButtonWidget>("FestivalConfigDialog.DancesButton", true);
			this.m_startButton = this.Children.Find<BevelledButtonWidget>("FestivalConfigDialog.StartButton", true);
			this.m_cancelButton = this.Children.Find<BevelledButtonWidget>("FestivalConfigDialog.CancelButton", true);
			this.m_componentPlayer = player;

			this.m_cancelFestivalButton = new BevelledButtonWidget
			{
				Text = LanguageControl.Get(fName, 7),
				Size = new Vector2(160f, 36f),
				FontScale = 0.7f,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				CenterColor = new Color(120, 0, 0),
				BevelColor = new Color(200, 30, 30),
				IsVisible = false
			};

			this.m_cancelButton.ParentWidget.Children.Add(this.m_cancelFestivalButton);

			this.UpdateControls();
		}

		public override void Update()
		{
			this.UpdateControls();
			if (this.m_musicToggle.IsClicked)
			{
				AchievementsManager.FestivalMusicEnabled = !AchievementsManager.FestivalMusicEnabled;
				if (AchievementsManager.IsCelebrationActive)
				{
					if (!AchievementsManager.FestivalMusicEnabled) AchievementsManager.StopFestivalMusic();
					else AchievementsManager.ResumeFestivalMusic(this.m_componentPlayer);
				}
				this.UpdateControls();
			}
			if (this.m_fireworksToggle.IsClicked)
			{
				AchievementsManager.FestivalFireworksEnabled = !AchievementsManager.FestivalFireworksEnabled;
				this.UpdateControls();
			}
			if (this.m_dancesToggle.IsClicked)
			{
				AchievementsManager.FestivalDancesEnabled = !AchievementsManager.FestivalDancesEnabled;
				this.UpdateControls();
			}
			if (this.m_cancelFestivalButton != null && this.m_cancelFestivalButton.IsVisible && this.m_cancelFestivalButton.IsClicked)
			{
				AchievementsManager.CancelFestival();
				this.Dismiss();
				return;
			}
			if (this.m_startButton.IsVisible && this.m_startButton.IsClicked)
			{
				if (!AchievementsManager.FestivalMusicEnabled && !AchievementsManager.FestivalFireworksEnabled && !AchievementsManager.FestivalDancesEnabled)
				{
					this.m_componentPlayer.ComponentGui.DisplaySmallMessage(
	LanguageControl.Get(fName, 8),
	Color.White, false, false);
					return;
				}
				AchievementsManager.StartFestivalWithConfig(this.m_componentPlayer);
				this.Dismiss();
				return;
			}
			if (base.Input.Cancel || this.m_cancelButton.IsClicked)
			{
				this.Dismiss();
				return;
			}
		}

		public virtual void UpdateControls()
		{
			bool active = AchievementsManager.IsCelebrationActive;
			this.m_configPage.IsVisible = true;
			this.m_titleLabel.Text = active ? LanguageControl.Get(fName, 1) : LanguageControl.Get(fName, 0);
			this.m_cancelFestivalButton.IsVisible = active;
			this.m_startButton.Text = LanguageControl.Get(fName, 5);
			this.m_cancelButton.Text = LanguageControl.Get(fName, 6);
			this.m_cancelFestivalButton.Text = LanguageControl.Get(fName, 7);
			bool musicOn = AchievementsManager.FestivalMusicEnabled;
			this.m_musicToggle.Text = LanguageControl.Get(fName, 2) + ": " + (musicOn ? LanguageControl.On : LanguageControl.Off);
			this.m_startButton.IsVisible = !active;
			this.m_musicToggle.CenterColor = musicOn ? new Color(0, 90, 0) : new Color(70, 70, 70);
			bool fireworksOn = AchievementsManager.FestivalFireworksEnabled;
			this.m_fireworksToggle.Text = LanguageControl.Get(fName, 3) + ": " + (fireworksOn ? LanguageControl.On : LanguageControl.Off);
			this.m_fireworksToggle.CenterColor = fireworksOn ? new Color(0, 90, 0) : new Color(70, 70, 70);
			bool dancesOn = AchievementsManager.FestivalDancesEnabled;
			this.m_dancesToggle.Text = LanguageControl.Get(fName, 4) + ": " + (dancesOn ? LanguageControl.On : LanguageControl.Off);
			this.m_dancesToggle.CenterColor = dancesOn ? new Color(0, 90, 0) : new Color(70, 70, 70);
			this.FitButton(this.m_musicToggle, 280f);
			this.FitButton(this.m_fireworksToggle, 280f);
			this.FitButton(this.m_dancesToggle, 280f);
			this.FitButton(this.m_startButton, 220f);
			this.FitButton(this.m_cancelButton, 220f);
			this.FitButton(this.m_cancelFestivalButton, 220f);
		}

		private void FitButton(BevelledButtonWidget button, float maxWidth)
		{
			if (button == null) return;
			float scale = button.FontScale;
			float textWidth = LabelWidget.BitmapFont.MeasureText(button.Text, new Vector2(scale, scale), Vector2.Zero).X;
			float width = textWidth + 32f;
			if (width < 110f) width = 110f;
			if (width > maxWidth) width = maxWidth;
			button.Size = new Vector2(width, 40f);
		}

		public void Dismiss()
		{
			DialogsManager.HideDialog(this);
		}

		public ComponentPlayer m_componentPlayer;
		public LabelWidget m_titleLabel;
		public ContainerWidget m_configPage;
		public BevelledButtonWidget m_musicToggle;
		public BevelledButtonWidget m_fireworksToggle;
		public BevelledButtonWidget m_dancesToggle;
		public BevelledButtonWidget m_startButton;
		public BevelledButtonWidget m_cancelButton;
		public BevelledButtonWidget m_liveMusicButton;
		public BevelledButtonWidget m_cancelFestivalButton;
		public BevelledButtonWidget m_liveCloseButton;
		public static string fName = "FestivalConfigDialog";
	}
}
