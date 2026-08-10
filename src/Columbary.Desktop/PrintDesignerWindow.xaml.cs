using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class PrintDesignerWindow : Window
{
    private readonly AuthenticatedUser _user; private readonly OrganizationProfile _organization; private readonly string _storePath;
    private List<PrintTemplateProfile> _templates=[]; private List<DesignerElementProfile> _elements=[]; private bool _loading; private Border? _selected; private Point _dragStart; private double _startX,_startY;
    private bool IsAdmin=>_user.Role==UserRole.Administrator;

    public PrintDesignerWindow(AuthenticatedUser user,OrganizationProfile organization)
    {
        _user=user;_organization=organization;_storePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ColumbaryManagementSystem","print-templates.json");
        InitializeComponent();DocumentTypeBox.SelectedIndex=2;OrientationBox.SelectedIndex=0;
        SaveButton.IsEnabled=PublishButton.IsEnabled=NewButton.IsEnabled=ImportButton.IsEnabled=AddTextButton.IsEnabled=AddDynamicFieldButton.IsEnabled=HideObjectButton.IsEnabled=ShowAllButton.IsEnabled=DeleteObjectButton.IsEnabled=ResetLayoutButton.IsEnabled=IsAdmin;
        AccessText.Text=IsAdmin?"Administrator design mode - drag, delete, save and publish objects":"Secretary preview mode - published templates are read-only";
        LoadTemplates();NewTemplate();
    }

    private void LoadTemplates(){try{if(File.Exists(_storePath))_templates=(JsonSerializer.Deserialize<List<PrintTemplateProfile>>(File.ReadAllText(_storePath))??[]).Select(x=>x.DocumentType=="Cash / Check Voucher"?x with{DocumentType="Check Voucher"}:x).ToList();}catch{_templates=[];StatusText.Text="Saved templates could not be read.";}RefreshList();}
    private void RefreshList(){TemplateList.ItemsSource=null;TemplateList.ItemsSource=_templates.OrderBy(x=>x.DocumentType).ThenBy(x=>x.Name).ToList();}
    private static string SelectedText(ComboBox box)=>(box.SelectedItem as ComboBoxItem)?.Content?.ToString()??"";
    private void NewTemplate(){_loading=true;TemplateNameBox.Text="Standard Voucher";DocumentTypeBox.SelectedIndex=2;OrientationBox.SelectedIndex=0;FontSizeSlider.Value=11;OffsetXSlider.Value=OffsetYSlider.Value=0;ShowAddressBox.IsChecked=ShowPhoneBox.IsChecked=ShowSignaturesBox.IsChecked=true;TemplateList.SelectedItem=null;_loading=false;ResetElements();UpdatePreview();}

    private void ResetElements()
    {
        _elements=[new("Organization",_organization.Name,80,45,560,true,true),new("Address",_organization.Address??"",80,78,560,false,true),new("Phone",_organization.PhoneNumber??"",80,102,560,false,true),new("PrintTimestamp",$"Printed: {DateTime.Now:MMM d, yyyy h:mm tt}",475,18,220,false,true),new("Title",SelectedText(DocumentTypeBox).ToUpperInvariant(),80,145,560,true,true),new("DocumentNumberLabel","Document Number",65,215,180,false,true),new("DocumentNumberValue","00001",65,238,180,true,true),new("DateLabel","Date",415,215,120,false,true),new("DateValue",$"{DateTime.Today:MMMM d, yyyy}",415,238,220,true,true),new("PartyLabel","Party / Payee / Donor",65,295,260,false,true),new("PartyValue","SYSTEM-CONTROLLED VALUE",65,320,500,true,true),new("AmountLabel","Amount",65,370,180,false,true),new("AmountValue","PHP 0.00",65,395,220,true,true),new("DescriptionLabel","Description / Particulars",65,445,280,false,true),new("DescriptionValue","System transaction details appear here.",65,470,590,true,true)];
        var designedType=SelectedText(DocumentTypeBox);
        if(designedType=="Check")
        {
            _elements=[new("DateValue",$"{DateTime.Today:MMMM d, yyyy}",650,10,190,true,true,35,13),new("PartyValue","PAYEE NAME",75,90,570,true,true,45,15,true),new("AmountInWordsValue","AMOUNT IN WORDS ONLY",75,170,650,true,true,55,13,true),new("AmountValue","0.00",700,255,170,true,true,38,14)];ShowAddressBox.IsChecked=ShowPhoneBox.IsChecked=ShowSignaturesBox.IsChecked=false;RenderCanvas();return;
        }
        if(designedType=="Petty Cash Voucher")
        {
            _elements=[
                new("Organization",_organization.Name,80,40,560,true,true,30,19),new("Address",_organization.Address??"",80,72,560,false,true,24,10),new("Phone",_organization.PhoneNumber??"",80,96,560,false,true,24,10),
                new("PrintTimestamp",$"Printed: {DateTime.Now:MMM d, yyyy h:mm:ss tt}",475,15,220,false,true,22,8),new("Title","PETTY CASH VOUCHER",80,135,560,true,true,32,17),
                new("DocumentNumberLabel","PCV Number",55,195,130,false,true,24,10),new("DocumentNumberValue","PCV#00001",190,195,170,true,true,24,12),new("DateLabel","Date",420,195,75,false,true,24,10),new("DateValue",$"{DateTime.Today:MMMM d, yyyy}",500,195,175,true,true,24,11),
                new("PartyLabel","Paid to",55,235,130,false,true,24,10),new("PartyValue","PAYEE NAME",190,235,485,true,true,30,12,true),new("DescriptionLabel","Particulars",55,280,130,false,true,24,10),new("DescriptionValue","Petty cash disbursement particulars",190,280,485,true,true,48,10),
                new("LineItemsLabel","ACCOUNT       DESCRIPTION / PARTICULARS                                  AMOUNT",55,350,620,true,true,30,10,true),new("LineItemsValue","5100           Expense description                                         ₱0.00",55,385,620,false,true,190,10),
                new("AmountLabel","TOTAL AMOUNT",410,600,145,false,true,26,11),new("AmountValue","₱0.00",555,600,120,true,true,28,15),new("AmountInWordsLabel","In Words",55,645,100,false,true,24,10),new("AmountInWordsValue","ZERO PESOS ONLY",155,645,520,true,true,45,11,true),
                new("StatusValue","MEMORANDUM ONLY — POST UPON CHECK VOUCHER REPLENISHMENT",55,705,620,false,true,30,9)
            ];ShowSignaturesBox.IsChecked=true;AddRequiredSignatures();RenderCanvas();return;
        }
        if(designedType=="Invoice")
        {
            _elements=[
                new("Organization",_organization.Name,80,40,560,true,true,30,19),
                new("Address",_organization.Address??"",80,72,560,false,true,24,10),
                new("Phone",_organization.PhoneNumber??"",80,96,560,false,true,24,10),
                new("PrintTimestamp",$"Printed: {DateTime.Now:MMM d, yyyy h:mm:ss tt}",470,15,225,false,true,22,8),
                new("Title","INVOICE",80,130,560,true,true,34,18),
                new("DocumentNumberLabel","Invoice Number",55,190,145,false,true,22,10),
                new("DocumentNumberValue","INV#00001",200,190,180,true,true,24,12),
                new("DateLabel","Invoice Date",410,190,110,false,true,22,10),
                new("DateValue",$"{DateTime.Today:MMMM d, yyyy}",520,190,155,true,true,24,11),
                new("PartyLabel","Donor",55,225,145,false,true,22,10),
                new("PartyValue","DONOR NAME",200,225,250,true,true,28,11),
                new("DueDateLabel","Due Date",410,225,110,false,true,22,10),
                new("DueDateValue",$"{DateTime.Today.AddDays(30):MMMM d, yyyy}",520,225,155,true,true,24,11),
                new("BlockLocationLabel","Niche / Location",55,260,145,false,true,22,10),
                new("BlockLocationValue","SISTER LUCIA — LOWER A-1 (A01-1)",200,260,310,true,true,38,10),
                new("StatusLabel","Status",520,260,70,false,true,22,10),
                new("StatusValue","PAYMENT DUE",590,260,100,true,true,24,10,true),
                new("LineItemsLabel","CODE     DESCRIPTION OF UNPAID CHARGE                                      AMOUNT",55,325,620,true,true,30,10,true),
                new("LineItemsValue","1100     Niche acquisition balance and particulars                         ₱0.00",55,358,620,false,true,245,10),
                new("AmountLabel","Total Amount Due",410,625,145,false,true,25,11),
                new("AmountValue","₱0.00",555,625,120,true,true,28,15),
                new("PaymentInstructionLabel","Payment Instruction",55,690,160,false,true,22,10),
                new("PaymentInstructionValue","Please pay on or before the due date. Kindly use the invoice number as the payment reference.",55,715,620,false,true,58,10),
                new("Prepared",$"{PreparedName}\n________________\nPrepared by",55,805,250,false,true,70,10)
            ];
            ShowSignaturesBox.IsChecked=true;RenderCanvas();return;
        }
        if(designedType is "Acknowledgement Receipt" or "Check Voucher" or "Cash / Check Voucher" or "Deposit Voucher" or "Journal Voucher" or "Annual Maintenance Notice")
        {
            if(designedType!="Acknowledgement Receipt")
            {
                _elements.First(x=>x.Key=="DescriptionLabel").Y=520;_elements.First(x=>x.Key=="DescriptionValue").Y=545;
                _elements.Add(new("AmountInWordsLabel","In Words",65,445,180,false,true));_elements.Add(new("AmountInWordsValue","AMOUNT IN WORDS",65,470,590,true,true));
                AddRequiredSignatures();RenderCanvas();return;
            }
            _elements.First(x=>x.Key=="AmountLabel").Y=430;_elements.First(x=>x.Key=="AmountValue").Y=455;
            _elements.First(x=>x.Key=="DescriptionLabel").Y=580;_elements.First(x=>x.Key=="DescriptionValue").Y=605;
            _elements.Add(new("BlockLocationLabel","Block / Location",65,360,220,false,true));_elements.Add(new("BlockLocationValue","BLOCK NAME — LEVEL-ROW (NICHE CODE)",65,385,590,true,true));
            _elements.Add(new("AmountInWordsLabel","In Words",65,505,180,false,true));_elements.Add(new("AmountInWordsValue","AMOUNT IN WORDS",65,530,590,true,true));
        }
        AddRequiredSignatures();RenderCanvas();
    }

    private void AddRequiredSignatures()
    {
        _elements.RemoveAll(x=>x.Key is "Prepared" or "Checked" or "Approved" or "Received");
        if(ShowSignaturesBox.IsChecked!=true)return;
        var type=SelectedText(DocumentTypeBox);var keys=type switch{"Check Voucher" or "Cash / Check Voucher"=>new[]{"Prepared","Checked","Approved","Received"},"Petty Cash Voucher"=>new[]{"Prepared","Received"},"Deposit Voucher"=>new[]{"Prepared","Checked"},"Journal Voucher"=>new[]{"Prepared","Checked","Approved"},"Check"=>Array.Empty<string>(),_=>new[]{"Prepared"}};
        var width=keys.Length switch{1=>300,2=>260,_=>150};var total=keys.Length*width;var left=(720-total)/2d;
        for(var i=0;i<keys.Length;i++){var label=keys[i] switch{"Prepared"=>$"{PreparedName}\n________________\nPrepared by","Checked"=>$"{_organization.CheckedBy?.ToUpperInvariant()??""}\n________________\nChecked by","Approved"=>$"{_organization.ApprovedBy?.ToUpperInvariant()??""}\n________________\nApproved by",_=>" \n________________\nReceived by / Date"};_elements.Add(new(keys[i],label,left+i*width,770,width,false,true));}
    }
    private string PreparedName=>(string.IsNullOrWhiteSpace(_organization.PreparedBy)?_user.DisplayName:_organization.PreparedBy).ToUpperInvariant();

    private void RenderCanvas()
    {
        PreviewCanvas.Children.Clear();_selected=null;
        foreach(var item in _elements.Where(x=>x.Visible))
        {
            if(item.Key=="Address"&&ShowAddressBox.IsChecked!=true||item.Key=="Phone"&&ShowPhoneBox.IsChecked!=true||IsSignature(item.Key)&&ShowSignaturesBox.IsChecked!=true)continue;
            var fontSize=EffectiveFontSize(item);var text=new TextBlock{Text=DisplayText(item),Foreground=TextBrush(item.TextColor),FontSize=fontSize,LineHeight=fontSize*Math.Max(1,item.LineSpacing),LineStackingStrategy=LineStackingStrategy.BlockLineHeight,FontWeight=item.Bold?FontWeights.Bold:FontWeights.Normal,TextAlignment=ElementAlignment(item),TextWrapping=TextWrapping.Wrap,Padding=new Thickness(4)};
            var border=new Border{Tag=item,Child=text,Width=item.Width,Height=item.Height>0?item.Height:double.NaN,MinHeight=22,ClipToBounds=true,BorderBrush=Brushes.Transparent,BorderThickness=new Thickness(1),Background=Brushes.Transparent,Cursor=IsAdmin?Cursors.SizeAll:Cursors.Arrow};
            border.MouseLeftButtonDown+=Object_MouseDown;border.MouseMove+=Object_MouseMove;border.MouseLeftButtonUp+=Object_MouseUp;Canvas.SetLeft(border,item.X);Canvas.SetTop(border,item.Y);PreviewCanvas.Children.Add(border);
        }
    }
    private static bool IsSignature(string key)=>key is "Prepared" or "Checked" or "Approved" or "Received";
    private double EffectiveFontSize(DesignerElementProfile item)=>item.FontSize>0?item.FontSize:item.Key=="Organization"?19:item.Key=="Title"?16:FontSizeSlider.Value;
    private static string DisplayText(DesignerElementProfile item)=>item.Uppercase?item.Text.ToUpperInvariant():item.Text;
    private static TextAlignment ElementAlignment(DesignerElementProfile item)=>item.Alignment switch{"Left"=>TextAlignment.Left,"Center"=>TextAlignment.Center,"Right"=>TextAlignment.Right,_=>item.Key is "Organization" or "Address" or "Phone" or "Title" or "Prepared" or "Checked" or "Approved" or "Received"?TextAlignment.Center:TextAlignment.Left};
    private static Brush TextBrush(string? value){try{return new BrushConverter().ConvertFromString(string.IsNullOrWhiteSpace(value)?"#000000":value) as Brush??Brushes.Black;}catch{return Brushes.Black;}}

    private void UpdatePreview(){if(PreviewCanvas is null)return;var title=_elements.FirstOrDefault(x=>x.Key=="Title");if(title is not null)title.Text=SelectedText(DocumentTypeBox).ToUpperInvariant();PagePreview.Width=PreviewCanvas.Width=SelectedText(OrientationBox)=="Landscape"?930:720;PagePreview.Height=PreviewCanvas.Height=SelectedText(OrientationBox)=="Landscape"?720:930;PagePreview.Margin=new Thickness(OffsetXSlider.Value*3.78,OffsetYSlider.Value*3.78,0,0);FontSizeText.Text=$"{FontSizeSlider.Value:0} pt";OffsetXText.Text=$"{OffsetXSlider.Value:0} mm";OffsetYText.Text=$"{OffsetYSlider.Value:0} mm";RenderCanvas();}
    private void EditorChanged(object sender,RoutedEventArgs e){if(!_loading)UpdatePreview();}
    private void DocumentTypeChanged(object sender,SelectionChangedEventArgs e){if(_loading||PreviewCanvas is null)return;ResetElements();UpdatePreview();StatusText.Text=SignatureSummary();}
    private string SignatureSummary()=>SelectedText(DocumentTypeBox) switch{"Check Voucher" or "Cash / Check Voucher"=>"Signature layout: Prepared by, Checked by, Approved by, and Received by / Date.","Petty Cash Voucher"=>"PCV layout includes an itemized expense breakdown, Prepared by, and Received by / Date.","Deposit Voucher"=>"Signature layout: Prepared by and Checked by.","Journal Voucher"=>"Signature layout: Prepared by, Checked by, and Approved by.","Invoice"=>"Invoice fields include donor, niche, dates, charge details, total, instruction, and preparer.","Check"=>"Check layout includes extended space above the payee line for positioning the payment date.",_=>"Signature layout: Prepared by only."};

    private void Object_MouseDown(object sender,MouseButtonEventArgs e){if(sender is not Border b)return;SelectObject(b);if(e.ClickCount==2){Object_DoubleClick(b,e);return;}if(!IsAdmin)return;_dragStart=e.GetPosition(PreviewCanvas);_startX=Canvas.GetLeft(b);_startY=Canvas.GetTop(b);b.CaptureMouse();e.Handled=true;}
    private void Object_MouseMove(object sender,MouseEventArgs e){if(!IsAdmin||sender is not Border b||!b.IsMouseCaptured)return;var p=e.GetPosition(PreviewCanvas);var x=Math.Max(0,Math.Min(PreviewCanvas.Width-b.ActualWidth,_startX+p.X-_dragStart.X));var y=Math.Max(0,Math.Min(PreviewCanvas.Height-b.ActualHeight,_startY+p.Y-_dragStart.Y));Canvas.SetLeft(b,x);Canvas.SetTop(b,y);if(b.Tag is DesignerElementProfile item){item.X=x;item.Y=y;}StatusText.Text=$"Moved {(b.Tag as DesignerElementProfile)?.Key} to X {x:0}, Y {y:0}.";}
    private void Object_MouseUp(object sender,MouseButtonEventArgs e){if(sender is Border b&&b.IsMouseCaptured)b.ReleaseMouseCapture();}
    private void Object_DoubleClick(object sender,MouseButtonEventArgs e){if(!IsAdmin||sender is not Border{Tag:DesignerElementProfile item})return;if(!IsEditableLabel(item.Key)){StatusText.Text="This value is controlled by the system and cannot be edited in the template.";return;}var dialog=new LabelEditWindow(item.Text){Owner=this};if(dialog.ShowDialog()==true){item.Text=dialog.LabelText;RenderCanvas();StatusText.Text=$"Updated label: {item.Key}.";}e.Handled=true;}
    private static bool IsEditableLabel(string key)=>key.EndsWith("Label",StringComparison.Ordinal)||key.StartsWith("Custom",StringComparison.Ordinal);
    private void SelectObject(Border b){if(_selected is not null)_selected.BorderBrush=Brushes.Transparent;_selected=b;b.BorderBrush=new SolidColorBrush(Color.FromRgb(38,115,77));LoadSelectedControls(b.Tag as DesignerElementProfile);StatusText.Text=$"Selected {(b.Tag as DesignerElementProfile)?.Key}. Drag to move; change width, height, bold, or label above.";}
    private void LoadSelectedControls(DesignerElementProfile? item){_loading=true;SelectedObjectText.Text=item?.Key??"None";ObjectWidthBox.Text=item is null?"":item.Width.ToString("0");ObjectHeightBox.Text=item is null?"":(item.Height>0?item.Height:Math.Max(22,_selected?.ActualHeight??22)).ToString("0");ObjectFontSizeBox.Text=item is null?"":EffectiveFontSize(item).ToString("0.#");ObjectLineSpacingBox.SelectedIndex=item?.LineSpacing>=1.75?2:item?.LineSpacing>=1.25?1:0;ObjectAlignmentBox.SelectedIndex=item?.Alignment switch{"Center"=>1,"Right"=>2,_=>0};SelectColor(item?.TextColor);ObjectBoldBox.IsChecked=item?.Bold==true;ObjectUppercaseBox.IsChecked=item?.Uppercase==true;ObjectLabelBox.IsChecked=item?.Visible==true;ObjectTextBox.Text=item is not null&&IsEditableLabel(item.Key)?item.Text:"";ObjectTextBox.IsEnabled=item is not null&&IsEditableLabel(item.Key)&&IsAdmin;ObjectWidthBox.IsEnabled=ObjectHeightBox.IsEnabled=ObjectFontSizeBox.IsEnabled=ObjectLineSpacingBox.IsEnabled=ObjectAlignmentBox.IsEnabled=ObjectColorBox.IsEnabled=ObjectBoldBox.IsEnabled=ObjectUppercaseBox.IsEnabled=ObjectLabelBox.IsEnabled=item is not null&&IsAdmin;_loading=false;}
    private void SelectColor(string? color){ObjectColorBox.SelectedItem=ObjectColorBox.Items.OfType<ComboBoxItem>().FirstOrDefault(x=>string.Equals(x.Tag?.ToString(),color,StringComparison.OrdinalIgnoreCase))??ObjectColorBox.Items[0];}
    private string SelectedColor()=>(ObjectColorBox.SelectedItem as ComboBoxItem)?.Tag?.ToString()??"#000000";
    private void SelectedFormatChanged(object sender,RoutedEventArgs e){if(_loading||!IsAdmin||_selected?.Tag is not DesignerElementProfile item)return;if(double.TryParse(ObjectWidthBox.Text,out var width))item.Width=Math.Clamp(width,30,PreviewCanvas.Width-item.X);if(double.TryParse(ObjectHeightBox.Text,out var height))item.Height=Math.Clamp(height,18,PreviewCanvas.Height-item.Y);if(double.TryParse(ObjectFontSizeBox.Text,out var fontSize))item.FontSize=Math.Clamp(fontSize,6,48);if(double.TryParse(SelectedText(ObjectLineSpacingBox),out var spacing))item.LineSpacing=spacing;item.Alignment=SelectedText(ObjectAlignmentBox);item.TextColor=SelectedColor();item.Bold=ObjectBoldBox.IsChecked==true;item.Uppercase=ObjectUppercaseBox.IsChecked==true;item.Visible=ObjectLabelBox.IsChecked==true;if(IsEditableLabel(item.Key))item.Text=ObjectTextBox.Text;RenderCanvas();var replacement=PreviewCanvas.Children.OfType<Border>().FirstOrDefault(x=>ReferenceEquals(x.Tag,item));if(replacement is not null){_selected=replacement;replacement.BorderBrush=new SolidColorBrush(Color.FromRgb(38,115,77));}StatusText.Text=$"Updated {item.Key}.";}
    private void CanvasBackground_Click(object sender,MouseButtonEventArgs e){if(e.OriginalSource==PreviewCanvas&&_selected is not null){_selected.BorderBrush=Brushes.Transparent;_selected=null;LoadSelectedControls(null);}}
    private void DeleteSelected_Click(object sender,RoutedEventArgs e){if(!IsAdmin||_selected?.Tag is not DesignerElementProfile item){StatusText.Text="Select an object first.";return;}_elements.Remove(item);RenderCanvas();StatusText.Text=$"Deleted {item.Key} from this template. Use Reset Layout to restore defaults.";}
    private void HideSelected_Click(object sender,RoutedEventArgs e){if(!IsAdmin||_selected?.Tag is not DesignerElementProfile item){StatusText.Text="Select an object first.";return;}item.Visible=false;RenderCanvas();StatusText.Text=$"Hidden {item.Key}. Use Show All to restore hidden objects.";}
    private void ShowAll_Click(object sender,RoutedEventArgs e){if(!IsAdmin)return;foreach(var item in _elements)item.Visible=true;RenderCanvas();StatusText.Text="All hidden objects are visible again.";}
    private void AddText_Click(object sender,RoutedEventArgs e){if(!IsAdmin)return;var n=_elements.Count(x=>x.Key.StartsWith("Custom",StringComparison.Ordinal))+1;var y=Math.Min(PreviewCanvas.Height-60,560+(n-1)*38);var item=new DesignerElementProfile($"Custom{n}","Double-click or type your custom text",80,y,320,true,true,34,12,false,1,"#B77900");_elements.Add(item);RenderCanvas();if(PreviewCanvas.Children.OfType<Border>().FirstOrDefault(x=>ReferenceEquals(x.Tag,item)) is {} added)SelectObject(added);ObjectTextBox.Focus();ObjectTextBox.SelectAll();StatusText.Text="New custom text added and selected. Type its wording, then choose its color and formatting.";}
    private void AddDynamicField_Click(object sender,RoutedEventArgs e)
    {
        if(!IsAdmin)return;if(DynamicFieldBox.SelectedItem is not ComboBoxItem selected||selected.Tag is not string key){StatusText.Text="Choose a dynamic field first.";return;}
        if(_elements.FirstOrDefault(x=>x.Key==key) is {} existing){existing.Visible=true;RenderCanvas();if(PreviewCanvas.Children.OfType<Border>().FirstOrDefault(x=>ReferenceEquals(x.Tag,existing)) is {} found)SelectObject(found);StatusText.Text=$"{selected.Content} already exists and has been selected.";return;}
        var n=_elements.Count(x=>x.Key.EndsWith("Value",StringComparison.Ordinal))+1;var y=Math.Min(PreviewCanvas.Height-65,540+(n%8)*40);var text=DynamicPlaceholder(key);var item=new DesignerElementProfile(key,text,80,y,key=="LineItemsValue"?600:340,true,true,key=="LineItemsValue"?150:34,11,key is "CurrentUserValue" or "StatusValue",1,"#17324D");_elements.Add(item);RenderCanvas();if(PreviewCanvas.Children.OfType<Border>().FirstOrDefault(x=>ReferenceEquals(x.Tag,item)) is {} added)SelectObject(added);StatusText.Text=$"Added dynamic field: {selected.Content}. Its value will be supplied by the system when printed.";
    }
    private string DynamicPlaceholder(string key)=>key switch{"CurrentUserValue"=>_user.DisplayName.ToUpperInvariant(),"Organization"=>_organization.Name,"Address"=>_organization.Address??"Organization address","Phone"=>_organization.PhoneNumber??"Contact number","PrintTimestamp"=>$"Printed: {DateTime.Now:MMM d, yyyy h:mm:ss tt}","DocumentNumberValue"=>"DOC#00001","DateValue"=>DateTime.Today.ToString("MMMM d, yyyy"),"PartyValue"=>"DONOR / PAYEE NAME","CheckNumberValue"=>"CHECK NO. 000001","BankNameValue"=>"BANK NAME / ACCOUNT","BlockLocationValue"=>"BLOCK / NICHE LOCATION","DescriptionValue"=>"Transaction description or particulars","AmountValue"=>"₱0.00","AmountInWordsValue"=>"ZERO PESOS ONLY","DueDateValue"=>DateTime.Today.AddDays(30).ToString("MMMM d, yyyy"),"StatusValue"=>"PAYMENT DUE","LineItemsValue"=>"CODE     DESCRIPTION / PARTICULARS                                  AMOUNT","Prepared"=>$"{PreparedName}\n________________\nPrepared by","Checked"=>$"{_organization.CheckedBy?.ToUpperInvariant()??""}\n________________\nChecked by","Approved"=>$"{_organization.ApprovedBy?.ToUpperInvariant()??""}\n________________\nApproved by","Received"=>" \n________________\nReceived by / Date",_=>"SYSTEM VALUE"};
    private void ResetLayout_Click(object sender,RoutedEventArgs e){if(IsAdmin){ResetElements();StatusText.Text="Default layout restored for the selected document type.";}}

    private PrintTemplateProfile FromEditor(bool published=false)=>new(TemplateNameBox.Text.Trim(),SelectedText(DocumentTypeBox),SelectedText(OrientationBox),FontSizeSlider.Value,OffsetXSlider.Value,OffsetYSlider.Value,ShowAddressBox.IsChecked==true,ShowPhoneBox.IsChecked==true,ShowSignaturesBox.IsChecked==true,published,DateTimeOffset.Now,_elements.Select(x=>x with{}).ToList());
    private void Save(bool publish){if(!IsAdmin)throw new UnauthorizedAccessException("Only an administrator may save or publish print templates.");if(string.IsNullOrWhiteSpace(TemplateNameBox.Text))throw new InvalidOperationException("Enter a template name.");var item=FromEditor(publish);_templates.RemoveAll(x=>x.Name.Equals(item.Name,StringComparison.OrdinalIgnoreCase)&&x.DocumentType==item.DocumentType);_templates.Add(item);Directory.CreateDirectory(Path.GetDirectoryName(_storePath)!);File.WriteAllText(_storePath,JsonSerializer.Serialize(_templates,new JsonSerializerOptions{WriteIndented=true}));RefreshList();StatusText.Text=publish?$"Published {item.Name}.":$"Saved draft {item.Name}.";}
    private void TemplateSelected(object sender,SelectionChangedEventArgs e){if(TemplateList.SelectedItem is not PrintTemplateProfile x)return;_loading=true;TemplateNameBox.Text=x.Name;Select(DocumentTypeBox,x.DocumentType);Select(OrientationBox,x.Orientation);FontSizeSlider.Value=x.FontSize;OffsetXSlider.Value=x.OffsetX;OffsetYSlider.Value=x.OffsetY;ShowAddressBox.IsChecked=x.ShowAddress;ShowPhoneBox.IsChecked=x.ShowPhone;ShowSignaturesBox.IsChecked=x.ShowSignatures;_elements=x.Elements?.Select(y=>y with{}).ToList()??[];if(_elements.Count==0)ResetElements();_loading=false;UpdatePreview();StatusText.Text=x.Published?"Published template selected.":"Draft template selected.";}
    private static void Select(ComboBox box,string value){foreach(var item in box.Items.OfType<ComboBoxItem>())if(item.Content?.ToString()==value){box.SelectedItem=item;return;}}
    private void Save_Click(object sender,RoutedEventArgs e){try{Save(false);}catch(Exception ex){MessageBox.Show(ex.Message,"Print Designer",MessageBoxButton.OK,MessageBoxImage.Warning);}}
    private void Publish_Click(object sender,RoutedEventArgs e){try{Save(true);}catch(Exception ex){MessageBox.Show(ex.Message,"Print Designer",MessageBoxButton.OK,MessageBoxImage.Warning);}}
    private void New_Click(object sender,RoutedEventArgs e)=>NewTemplate();
    private void Preview_Click(object sender,RoutedEventArgs e){var timestamp=_elements.FirstOrDefault(x=>x.Key=="PrintTimestamp");if(timestamp is not null)timestamp.Text=$"Printed: {DateTime.Now:MMM d, yyyy h:mm:ss tt}";if(_elements.FirstOrDefault(x=>x.Key=="CurrentUserValue") is {} current)current.Text=_user.DisplayName.ToUpperInvariant();SetSignature("Prepared",PreparedName,"Prepared by");SetSignature("Checked",_organization.CheckedBy,"Checked by");SetSignature("Approved",_organization.ApprovedBy,"Approved by");new DesignerPrintPreviewWindow(FromEditor(),$"Template Test - {TemplateNameBox.Text}"){Owner=this}.ShowDialog();RenderCanvas();}
    private void SetSignature(string key,string? name,string label){if(_elements.FirstOrDefault(x=>x.Key==key) is {} item)item.Text=$"{name?.ToUpperInvariant()??""}\n________________\n{label}";}
    private void Export_Click(object sender,RoutedEventArgs e){var item=TemplateList.SelectedItem as PrintTemplateProfile??FromEditor();var dialog=new SaveFileDialog{Filter="Columbary print template (*.cmtemplate)|*.cmtemplate",FileName=$"{item.Name}.cmtemplate"};if(dialog.ShowDialog()==true){File.WriteAllText(dialog.FileName,JsonSerializer.Serialize(item,new JsonSerializerOptions{WriteIndented=true}));StatusText.Text="Template exported.";}}
    private void Import_Click(object sender,RoutedEventArgs e){try{var dialog=new OpenFileDialog{Filter="Columbary print template (*.cmtemplate)|*.cmtemplate"};if(dialog.ShowDialog()!=true)return;var item=JsonSerializer.Deserialize<PrintTemplateProfile>(File.ReadAllText(dialog.FileName))??throw new InvalidDataException("Invalid template file.");_templates.RemoveAll(x=>x.Name.Equals(item.Name,StringComparison.OrdinalIgnoreCase)&&x.DocumentType==item.DocumentType);_templates.Add(item with{Published=false,ModifiedAt=DateTimeOffset.Now});Directory.CreateDirectory(Path.GetDirectoryName(_storePath)!);File.WriteAllText(_storePath,JsonSerializer.Serialize(_templates,new JsonSerializerOptions{WriteIndented=true}));RefreshList();StatusText.Text="Template imported as a draft.";}catch(Exception ex){MessageBox.Show(ex.Message,"Import template",MessageBoxButton.OK,MessageBoxImage.Warning);}}
    private void Close_Click(object sender,RoutedEventArgs e)=>Close();
}

public sealed record PrintTemplateProfile(string Name,string DocumentType,string Orientation,double FontSize,double OffsetX,double OffsetY,bool ShowAddress,bool ShowPhone,bool ShowSignatures,bool Published,DateTimeOffset ModifiedAt,List<DesignerElementProfile>? Elements=null){public string DisplayName=>$"{Name} - {DocumentType}{(Published?" (Published)":" (Draft)")}";}
public sealed record DesignerElementProfile(string Key,string Text,double X,double Y,double Width,bool Bold,bool Visible,double Height=0,double FontSize=0,bool Uppercase=false,double LineSpacing=1,string TextColor="#000000",string Alignment="Auto"){public double X{get;set;}=X;public double Y{get;set;}=Y;public double Width{get;set;}=Width;public double Height{get;set;}=Height;public double FontSize{get;set;}=FontSize;public bool Uppercase{get;set;}=Uppercase;public double LineSpacing{get;set;}=LineSpacing<=0?1:LineSpacing;public string TextColor{get;set;}=string.IsNullOrWhiteSpace(TextColor)?"#000000":TextColor;public string Alignment{get;set;}=string.IsNullOrWhiteSpace(Alignment)?"Auto":Alignment;public string Text{get;set;}=Text;public bool Bold{get;set;}=Bold;public bool Visible{get;set;}=Visible;}
