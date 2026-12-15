using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ExtremeUltraDeepCleaner.Views.Dialogs
{
    public enum DialogTone
    {
        Info,
        Question,
        Warning,
        Danger,
        Error
    }

    /// <summary>
    /// Fluent Light/Dark themed confirmation and feedback dialog.
    /// Preserves exact safety defaults: Cancel/No is always default-focused on confirmation prompts.
    /// </summary>
    public partial class ConfirmationDialogWindow : Window
    {
        public bool IsDangerousPrompt { get; }

        public ConfirmationDialogWindow(
            string title,
            string message,
            DialogTone tone = DialogTone.Question,
            bool showCancelButton = true,
            string confirmLabel = "Confirm",
            string cancelLabel = "Cancel")
        {
            InitializeComponent();

            Title = title;
            TitleText.Text = title;
            MessageText.Text = message;
            IsDangerousPrompt = tone == DialogTone.Danger;

            ConfirmActionButton.Content = confirmLabel;
            CancelActionButton.Content = cancelLabel;
            CancelActionButton.Visibility = showCancelButton ? Visibility.Visible : Visibility.Collapsed;

            ConfigureTone(tone, showCancelButton);

            Loaded += (_, _) =>
            {
                // Safety-first focus: confirmation prompts default focus to Cancel/No
                if (showCancelButton)
                    CancelActionButton.Focus();
                else
                    ConfirmActionButton.Focus();
            };
        }

        private void ConfigureTone(DialogTone tone, bool showCancelButton)
        {
            string iconKey = tone switch
            {
                DialogTone.Warning or DialogTone.Danger => "IconWarning",
                DialogTone.Error                        => "IconError",
                _                                       => "IconInfo"
            };

            string surfaceKey = tone switch
            {
                DialogTone.Warning => "WarningSurfaceBrush",
                DialogTone.Danger  => "ErrorSurfaceBrush",
                DialogTone.Error   => "ErrorSurfaceBrush",
                _                  => "InfoSurfaceBrush"
            };

            string strokeKey = tone switch
            {
                DialogTone.Warning => "WarningBrush",
                DialogTone.Danger  => "ErrorBrush",
                DialogTone.Error   => "ErrorBrush",
                _                  => "InfoBrush"
            };

            if (TryFindResource(iconKey) is Geometry geo)
                IconPath.Data = geo;

            IconBadge.SetResourceReference(Border.BackgroundProperty, surfaceKey);
            IconPath.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, strokeKey);

            if (tone == DialogTone.Danger)
            {
                if (TryFindResource("DangerButton") is Style dangerStyle)
                    ConfirmActionButton.Style = dangerStyle;
            }

            if (showCancelButton)
            {
                // Preserve MessageBoxResult.No safety default on both standard & dangerous confirmations
                CancelActionButton.IsDefault = true;
                ConfirmActionButton.IsDefault = false;
            }
            else
            {
                ConfirmActionButton.IsDefault = true;
            }
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
