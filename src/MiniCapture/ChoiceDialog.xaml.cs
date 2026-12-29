using System.Windows;
using System.Windows.Controls;

namespace MiniCapture;

/// <summary>A question with one large button per answer. The last answer is the harmless one: Esc and the X button pick it.</summary>
public partial class ChoiceDialog : Window
{
    private int _choice;

    public ChoiceDialog(string title, string message, params string[] choices)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        _choice = choices.Length - 1;
        for (var i = 0; i < choices.Length; i++)
        {
            var index = i;
            var button = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("ChoiceButtonStyle"),
                Content = new TextBlock { Text = choices[i], TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                IsCancel = i == choices.Length - 1
            };
            System.Windows.Automation.AutomationProperties.SetName(button, choices[i]);
            System.Windows.Automation.AutomationProperties.SetAutomationId(button, $"Choice{i}");
            button.Click += (_, _) =>
            {
                _choice = index;
                if (!button.IsCancel)
                {
                    DialogResult = true; // the cancel button already closes the dialog by itself
                }
            };
            ChoicePanel.Children.Add(button);
        }
    }

    /// <summary>Shows the question and returns the index of the chosen answer.</summary>
    public static int Ask(Window? owner, string title, string message, params string[] choices)
    {
        var dialog = new ChoiceDialog(title, message, choices);
        if (owner is { IsVisible: true })
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dialog.Topmost = true;
        }

        _ = dialog.ShowDialog();
        return dialog._choice;
    }
}
