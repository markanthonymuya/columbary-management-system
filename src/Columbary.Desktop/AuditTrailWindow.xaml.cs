using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Columbary.Application;

namespace Columbary.Desktop;

public partial class AuditTrailWindow:Window
{
 private readonly IAuditTrailService _audit;private readonly AuthenticatedUser _user;
 public AuditTrailWindow(IAuditTrailService audit,AuthenticatedUser user)
 {
  _audit=audit;_user=user;InitializeComponent();BeginningDate.SelectedDate=DateTime.Today.AddMonths(-1);EndingDate.SelectedDate=DateTime.Today;
  Loaded+=async(_,_)=>{await LoadOptionsAsync();await SearchAsync();};
 }
 private async Task LoadOptionsAsync()
 {
  var options=await _audit.GetFilterOptionsAsync(_user);
  Fill(UserFilter,options.Users);Fill(RoleFilter,options.Roles);Fill(ActionFilter,options.Actions);Fill(EntityFilter,options.EntityTypes);
  static void Fill(ComboBox box,IReadOnlyList<string> values){box.ItemsSource=new[]{"All"}.Concat(values).ToList();box.SelectedIndex=0;}
 }
 private async Task SearchAsync()
 {
  try
  {
   string? Selected(ComboBox box)=>box.SelectedItem?.ToString() is { } x&&x!="All"?x:null;
   var filter=new AuditSearchFilter(DateOnly.FromDateTime(BeginningDate.SelectedDate??DateTime.Today),
    DateOnly.FromDateTime(EndingDate.SelectedDate??DateTime.Today),Selected(UserFilter),Selected(RoleFilter),
    Selected(ActionFilter),Selected(EntityFilter),IdentifierBox.Text,KeywordBox.Text);
   var rows=await _audit.SearchAsync(filter,_user);AuditGrid.ItemsSource=rows;
   SummaryText.Text=$"{rows.Count:N0} audit event(s). Double-click an entry to view the complete audit evidence and connected records.";
  }
  catch(Exception ex){MessageBox.Show(ex.Message,"Audit Log",MessageBoxButton.OK,MessageBoxImage.Warning);}
 }
 private async void Search_Click(object sender,RoutedEventArgs e)=>await SearchAsync();
 private async void FilterBox_KeyDown(object sender,KeyEventArgs e){if(e.Key==Key.Enter){await SearchAsync();e.Handled=true;}}
 private async void ClearFilters_Click(object sender,RoutedEventArgs e)
 {
  BeginningDate.SelectedDate=DateTime.Today.AddMonths(-1);EndingDate.SelectedDate=DateTime.Today;
  UserFilter.SelectedIndex=RoleFilter.SelectedIndex=ActionFilter.SelectedIndex=EntityFilter.SelectedIndex=0;
  IdentifierBox.Clear();KeywordBox.Clear();await SearchAsync();
 }
 private async void AuditGrid_DoubleClick(object sender,MouseButtonEventArgs e)
 {
  try
  {
   if(AuditGrid.SelectedItem is not AuditTrailItem item)return;
   var connected=await _audit.GetConnectedRecordsAsync(item,_user);
   new AuditEventDetailWindow(item,connected){Owner=this}.ShowDialog();
  }
  catch(Exception ex){MessageBox.Show(ex.Message,"Audit Log",MessageBoxButton.OK,MessageBoxImage.Warning);}
 }
}

public sealed class AuditEventDetailWindow:Window
{
 public AuditEventDetailWindow(AuditTrailItem item,IReadOnlyList<AuditConnectedRecord> records)
 {
  Title="Audit Event and Connected Records";Width=1050;Height=650;MinWidth=760;MinHeight=480;WindowStartupLocation=WindowStartupLocation.CenterOwner;
  var root=new Grid{Margin=new Thickness(18)};root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition());root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  root.Children.Add(new TextBlock{Text="Audit Event Evidence",FontSize=24,FontWeight=FontWeights.SemiBold,Foreground=System.Windows.Media.Brushes.DarkSlateBlue});
  var detail=new TextBox{Text=$"Date: {item.LocalDateTime}\nUser: {item.UserName} ({item.UserRole})\nAction: {item.Action}\nRecord: {item.EntityType}\nIdentifier: {item.EntityId??"—"}\n\nChange details:\n{item.Details??"—"}\n\nStored payload:\n{item.ChangePayload??"—"}",IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=190,MaxHeight=260,Margin=new Thickness(0,10,0,12),Padding=new Thickness(8)};Grid.SetRow(detail,1);root.Children.Add(detail);
  var table=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,ItemsSource=records,ToolTip="Records resolved from the audit event identifier or document reference."};
  Add("Record Type","RecordType",150);Add("Identifier","Identifier",160);Add("Date","Date",105);Add("Description","Description",1,true);Add("Amount","Amount",115);Add("Status","Status",140);
  Grid.SetRow(table,2);root.Children.Add(table);
  var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};footer.Children.Add(new TextBlock{Text=records.Count==0?"No directly connected database record was found; the immutable audit payload above remains available as evidence.":$"{records.Count} connected supporting record(s) found.",VerticalAlignment=VerticalAlignment.Center,Foreground=System.Windows.Media.Brushes.DimGray});var close=new Button{Content="Close",Width=100,IsCancel=true};DockPanel.SetDock(close,Dock.Right);footer.Children.Add(close);Grid.SetRow(footer,3);root.Children.Add(footer);Content=root;
  void Add(string header,string path,double width,bool star=false)=>table.Columns.Add(new DataGridTextColumn{Header=header,Binding=new Binding(path),Width=star?new DataGridLength(width,DataGridLengthUnitType.Star):new DataGridLength(width)});
 }
}
