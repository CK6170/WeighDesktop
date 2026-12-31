using System.Windows;

namespace WeighDesktop;

/// <summary>Simple dialog for getting text input from the user.</summary>
public partial class InputDialog : Window
{
    public string InputText { get; private set; } = "";

    public InputDialog(string prompt, string defaultValue = "")
    {
        InitializeComponent();
        PromptLabel.Content = prompt;
        InputTextBox.Text = defaultValue;
        InputTextBox.SelectAll();
    }

    private void OK_Click(object sender, RoutedEventArgs e)
    {
        InputText = InputTextBox.Text;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
