using System.Xml.Linq;
using Engine;
using Game;

namespace Game
{
	public class ShittyCreaturesAboutDialog : Dialog
	{
		public LabelWidget m_titleLabel;
		public LabelWidget m_contentLabel;
		public LabelWidget m_creatorTitleLabel;
		public LabelWidget m_creatorNameLabel;
		public LabelWidget m_socialTitleLabel;
		public LabelWidget m_youtubeLabel;
		public LabelWidget m_twitterLabel;
		public LabelWidget m_discordLabel;
		public LabelWidget m_biliBiliLabel;
		public LabelWidget m_modPageLabel;
		public LabelWidget m_finalMessageLabel;
		public BevelledButtonWidget m_okButton;
		public LabelWidget m_buttonLabel;
		public ScrollPanelWidget m_scrollPanel;
		public RectangleWidget m_outerBorder;
		public RectangleWidget m_avatarFrame;
		public RectangleWidget m_buttonFill;

		public static readonly Color[] GradientColors = new Color[]
		{
			new Color((byte)255, (byte)183, (byte)197, (byte)255),
			new Color((byte)255, (byte)133, (byte)179, (byte)255),
			new Color((byte)255, (byte)95, (byte)171, (byte)255),
			new Color((byte)255, (byte)45, (byte)149, (byte)255),
			new Color((byte)255, (byte)0, (byte)128, (byte)255),
			new Color((byte)255, (byte)0, (byte)255, (byte)255),
			new Color((byte)155, (byte)0, (byte)220, (byte)255),
			new Color((byte)128, (byte)0, (byte)255, (byte)255),
			new Color((byte)102, (byte)0, (byte)153, (byte)255),
			new Color((byte)75, (byte)0, (byte)130, (byte)255),
			new Color((byte)98, (byte)80, (byte)220, (byte)255)
		};

		public ShittyCreaturesAboutDialog()
		{
			XElement node = ContentManager.Get<XElement>("Dialogs/ShittyCreaturesAboutDialog");
			this.LoadContents(this, node);
			this.m_okButton = this.Children.Find<BevelledButtonWidget>("OkButton", true);
			this.m_buttonLabel = this.Children.Find<LabelWidget>("ButtonLabel", true);
			this.m_titleLabel = this.Children.Find<LabelWidget>("Title", true);
			this.m_contentLabel = this.Children.Find<LabelWidget>("Content", true);
			this.m_creatorTitleLabel = this.Children.Find<LabelWidget>("CreatorTitle", true);
			this.m_creatorNameLabel = this.Children.Find<LabelWidget>("CreatorName", true);
			this.m_socialTitleLabel = this.Children.Find<LabelWidget>("SocialTitle", true);
			this.m_youtubeLabel = this.Children.Find<LabelWidget>("YoutubeLabel", true);
			this.m_twitterLabel = this.Children.Find<LabelWidget>("TwitterLabel", true);
			this.m_discordLabel = this.Children.Find<LabelWidget>("DiscordLabel", true);
			this.m_biliBiliLabel = this.Children.Find<LabelWidget>("BiliBiliLabel", true);
			this.m_modPageLabel = this.Children.Find<LabelWidget>("ModPageLabel", true);
			this.m_finalMessageLabel = this.Children.Find<LabelWidget>("FinalMessage", true);
			this.m_scrollPanel = this.Children.Find<ScrollPanelWidget>("ScrollPanel", true);
			this.m_outerBorder = this.Children.Find<RectangleWidget>("OuterBorder", true);
			this.m_avatarFrame = this.Children.Find<RectangleWidget>("AvatarFrame", true);
			this.m_buttonFill = this.Children.Find<RectangleWidget>("ButtonFill", true);
			if (this.m_scrollPanel != null)
			{
				this.m_scrollPanel.ScrollPosition = 0f;
				this.m_scrollPanel.ScrollSpeed = 0f;
			}
			ApplyTranslations();
		}

		private void ApplyTranslations()
		{
			SetLabelText(m_titleLabel, "ShittyCreaturesAbout", "Title");
			SetLabelText(m_contentLabel, "ShittyCreaturesAbout", "Description");
			SetLabelText(m_creatorTitleLabel, "ShittyCreaturesAbout", "CreatorTitle");
			SetLabelText(m_creatorNameLabel, "ShittyCreaturesAbout", "CreatorName");
			SetLabelText(m_socialTitleLabel, "ShittyCreaturesAbout", "SocialTitle");
			SetLabelText(m_youtubeLabel, "ShittyCreaturesAbout", "YoutubeLabel");
			SetLabelText(m_twitterLabel, "ShittyCreaturesAbout", "TwitterLabel");
			SetLabelText(m_discordLabel, "ShittyCreaturesAbout", "DiscordLabel");
			SetLabelText(m_biliBiliLabel, "ShittyCreaturesAbout", "BiliBiliLabel");
			SetLabelText(m_modPageLabel, "ShittyCreaturesAbout", "ModPageLabel");
			SetLabelText(m_finalMessageLabel, "ShittyCreaturesAbout", "FinalMessage");
			SetLabelText(m_buttonLabel, "ShittyCreaturesAbout", "ExitButton");
		}

		private void SetLabelText(LabelWidget label, string category, string key)
		{
			if (label != null)
			{
				string translation = LanguageControl.Get(new string[] { category, key });
				if (!string.IsNullOrEmpty(translation) && translation != $"{category}:{key}")
				{
					label.Text = translation;
				}
			}
		}

		private Color GetGradientColor()
		{
			float position = (float)((Time.RealTime * 1.8) % GradientColors.Length);
			int index = (int)position;
			int next = (index + 1) % GradientColors.Length;
			float t = position - index;
			return LerpColor(GradientColors[index], GradientColors[next], t);
		}

		private Color LerpColor(Color a, Color b, float t)
		{
			byte r = (byte)(a.R + (b.R - a.R) * t);
			byte g = (byte)(a.G + (b.G - a.G) * t);
			byte bl = (byte)(a.B + (b.B - a.B) * t);
			return new Color(r, g, bl, (byte)255);
		}

		private Color GetContrastColor(Color background)
		{
			float luminance = (0.299f * background.R + 0.587f * background.G + 0.114f * background.B) / 255f;
			if (luminance > 0.55f)
			{
				return new Color((byte)18, (byte)18, (byte)22, (byte)255);
			}
			return Color.White;
		}

		public override void Update()
		{
			Color gradient = GetGradientColor();
			if (this.m_titleLabel != null)
			{
				this.m_titleLabel.Color = gradient;
			}
			if (this.m_creatorTitleLabel != null)
			{
				this.m_creatorTitleLabel.Color = gradient;
			}
			if (this.m_socialTitleLabel != null)
			{
				this.m_socialTitleLabel.Color = gradient;
			}
			if (this.m_outerBorder != null)
			{
				this.m_outerBorder.OutlineColor = gradient;
			}
			if (this.m_avatarFrame != null)
			{
				this.m_avatarFrame.OutlineColor = gradient;
			}
			if (this.m_okButton != null)
			{
				this.m_okButton.BevelColor = gradient;
				this.m_okButton.CenterColor = gradient;
				this.m_okButton.Color = Color.White;
			}
			if (this.m_buttonFill != null)
			{
				this.m_buttonFill.FillColor = gradient;
				this.m_buttonFill.OutlineColor = gradient;
			}
			if (this.m_buttonLabel != null)
			{
				this.m_buttonLabel.Color = GetContrastColor(gradient);
			}
			if (this.m_okButton.IsClicked)
			{
				DialogsManager.HideDialog(this);
			}
		}
	}
}
