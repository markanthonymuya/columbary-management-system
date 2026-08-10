using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Columbary.Desktop;

public partial class DesignerPrintPreviewWindow : Window
{
    private readonly PrintTemplateProfile _profile; private readonly string _jobTitle; private readonly Border _page; private readonly Canvas _printCanvas; private double _zoom=1.15;
    public DesignerPrintPreviewWindow(PrintTemplateProfile profile,string title)
    {
        _profile=profile;_jobTitle=title;InitializeComponent();TitleText.Text=title;
        var width=profile.Orientation=="Landscape"?930d:720d;var height=profile.Orientation=="Landscape"?720d:930d;
        _printCanvas=new Canvas{Width=width,Height=height,Background=Brushes.White,ClipToBounds=true};var dx=profile.OffsetX*3.78;var dy=profile.OffsetY*3.78;
        foreach(var item in profile.Elements?.Where(x=>x.Visible)??[])
        {
            if(item.Key=="Address"&&!profile.ShowAddress||item.Key=="Phone"&&!profile.ShowPhone||IsSignature(item.Key)&&!profile.ShowSignatures)continue;
            var fontSize=item.FontSize>0?item.FontSize:item.Key=="Organization"?19:item.Key=="Title"?16:profile.FontSize;var text=new TextBlock{Text=item.Uppercase?item.Text.ToUpperInvariant():item.Text,Foreground=TextBrush(item.TextColor),Width=item.Width,Height=item.Height>0?item.Height:double.NaN,ClipToBounds=true,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(4),FontSize=fontSize,LineHeight=fontSize*Math.Max(1,item.LineSpacing),LineStackingStrategy=LineStackingStrategy.BlockLineHeight,FontWeight=item.Bold?FontWeights.Bold:FontWeights.Normal,TextAlignment=Alignment(item)};
            Canvas.SetLeft(text,item.X+dx);Canvas.SetTop(text,item.Y+dy);_printCanvas.Children.Add(text);
        }
        _page=new Border{Width=width,Height=height,Background=Brushes.White,Child=_printCanvas,Margin=new Thickness(15),Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=10,Opacity=.25}};PreviewHost.Children.Add(_page);ApplyZoom();
    }
    private static bool IsSignature(string key)=>key is "Prepared" or "Checked" or "Approved" or "Received";
    private static bool Centered(string key)=>key is "Organization" or "Address" or "Phone" or "Title" or "Prepared" or "Checked" or "Approved" or "Received" or "PrintTimestamp";
    private static TextAlignment Alignment(DesignerElementProfile item)=>item.Alignment switch{"Left"=>TextAlignment.Left,"Center"=>TextAlignment.Center,"Right"=>TextAlignment.Right,_=>Centered(item.Key)?TextAlignment.Center:TextAlignment.Left};
    private static Brush TextBrush(string? value){try{return new BrushConverter().ConvertFromString(string.IsNullOrWhiteSpace(value)?"#000000":value) as Brush??Brushes.Black;}catch{return Brushes.Black;}}
    private void ApplyZoom()=>_page.LayoutTransform=new ScaleTransform(_zoom,_zoom);
    private void ZoomOut_Click(object sender,RoutedEventArgs e){_zoom=Math.Max(.5,_zoom-.15);ApplyZoom();}
    private void ActualSize_Click(object sender,RoutedEventArgs e){_zoom=1;ApplyZoom();}
    private void ZoomIn_Click(object sender,RoutedEventArgs e){_zoom=Math.Min(3,_zoom+.15);ApplyZoom();}
    private void Print_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var dialog=new PrintDialog();LetterPrintSettings.Apply(dialog,_printCanvas.Width>_printCanvas.Height);if(dialog.ShowDialog()!=true)return;
            _printCanvas.Measure(new Size(_printCanvas.Width,_printCanvas.Height));
            _printCanvas.Arrange(new Rect(0,0,_printCanvas.Width,_printCanvas.Height));
            _printCanvas.UpdateLayout();
            var scale=Math.Min(1d,Math.Min(dialog.PrintableAreaWidth/_printCanvas.Width,dialog.PrintableAreaHeight/_printCanvas.Height));
            var printedWidth=_printCanvas.Width*scale;var printedHeight=_printCanvas.Height*scale;
            var left=Math.Max(0,(dialog.PrintableAreaWidth-printedWidth)/2);
            var top=_profile.DocumentType is "Check" or "Petty Cash Voucher"
                ? 0
                : Math.Max(0,(dialog.PrintableAreaHeight-printedHeight)/2);
            var visual=new DrawingVisual();
            using(var drawing=visual.RenderOpen())drawing.DrawRectangle(new VisualBrush(_printCanvas){Stretch=Stretch.Fill},null,new Rect(left,top,printedWidth,printedHeight));
            dialog.PrintVisual(visual,_jobTitle);
            Close();
        }
        catch(Exception ex){MessageBox.Show(ex.Message,"Unable to print designed document",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private void Close_Click(object sender,RoutedEventArgs e)=>Close();
}
