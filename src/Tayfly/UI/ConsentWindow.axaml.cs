using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Tayfly.UI;

/// <summary>Asks for permission before any text is sent to Google.</summary>
public partial class ConsentWindow : Window
{
    /// <summary>False when the window was closed in any other way than with "Agree".</summary>
    public bool Agreed { get; private set; }

    public ConsentWindow()
    {
        InitializeComponent();
        FontFamily = App.TextFont;
        Icon = App.Icon("icon.png");
        Logo.Source = new Bitmap(AssetLoader.Open(App.Asset("icon.png")));
        Root.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
        PolicyButton.Click += (_, _) => App.OpenLink(this, AppInfo.PrivacyPolicy);
        GooglePolicyButton.Click += (_, _) => App.OpenLink(this, "https://policies.google.com/privacy");
        QuitButton.Click += (_, _) => Close();
        AgreeButton.Click += (_, _) => { Agreed = true; Close(); };
    }
}
