using System.Windows;
using System.Windows.Controls;

namespace Columbary.Desktop;

internal sealed class LabelEditWindow : Window
{
    private readonly TextBox _textBox;
    public string LabelText => _textBox.Text.Trim();

    public LabelEditWindow(string currentText)
    {
        Title="Edit Label";Width=480;Height=230;WindowStartupLocation=WindowStartupLocation.CenterOwner;ResizeMode=ResizeMode.NoResize;Background=System.Windows.Media.Brushes.White;
        var root=new Grid{Margin=new Thickness(18)};root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition());root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var note=new TextBlock{Text="Edit only the printed label. The corresponding system value remains locked.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};root.Children.Add(note);
        _textBox=new TextBox{Text=currentText,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(8),MinHeight=78};Grid.SetRow(_textBox,1);root.Children.Add(_textBox);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};var save=new Button{Content="Save Label",MinWidth=110,MinHeight=34,Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(38,115,77)),Foreground=System.Windows.Media.Brushes.White,BorderBrush=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(25,82,53)),BorderThickness=new Thickness(1),FontWeight=FontWeights.SemiBold,HorizontalContentAlignment=HorizontalAlignment.Center};save.Click+=(_,_)=>{if(string.IsNullOrWhiteSpace(_textBox.Text)){MessageBox.Show("The label cannot be blank. Use Hide Selected if you do not want it displayed.","Edit Label",MessageBoxButton.OK,MessageBoxImage.Information);return;}DialogResult=true;};var cancel=new Button{Content="Cancel",MinWidth=85,MinHeight=34,Margin=new Thickness(8,0,0,0),Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(79,100,117)),Foreground=System.Windows.Media.Brushes.White,HorizontalContentAlignment=HorizontalAlignment.Center};cancel.Click+=(_,_)=>DialogResult=false;actions.Children.Add(save);actions.Children.Add(cancel);Grid.SetRow(actions,2);root.Children.Add(actions);Content=root;Loaded+=(_,_)=>{_textBox.Focus();_textBox.SelectAll();};
    }
}
