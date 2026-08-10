using System.Windows;
namespace Columbary.Desktop;
public partial class TextPromptWindow:Window{public string Value=>ValueBox.Text.Trim();public TextPromptWindow(string title,string prompt){InitializeComponent();Title=title;PromptText.Text=prompt;}private void Continue_Click(object sender,RoutedEventArgs e){if(string.IsNullOrWhiteSpace(Value)){MessageBox.Show("A reason is required.");return;}DialogResult=true;}}
