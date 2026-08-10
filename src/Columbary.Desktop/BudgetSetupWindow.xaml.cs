using System.Collections.ObjectModel;
using System.Windows;
using Columbary.Application;

namespace Columbary.Desktop;

public partial class BudgetSetupWindow:Window
{
 private readonly IReportService _reports;private readonly AuthenticatedUser _user;private readonly DateOnly _begin;private readonly DateOnly _end;private readonly ObservableCollection<Row> _rows=[];
 public BudgetSetupWindow(IReportService reports,AuthenticatedUser user,DateOnly begin,DateOnly end){_reports=reports;_user=user;_begin=begin;_end=end;InitializeComponent();PeriodText.Text=$"Budget period: {begin:MMMM d, yyyy} to {end:MMMM d, yyyy}";BudgetGrid.ItemsSource=_rows;Loaded+=LoadAsync;}
 private async void LoadAsync(object sender,RoutedEventArgs e){try{foreach(var x in await _reports.GetBudgetAsync(_begin,_end))_rows.Add(new Row{AccountCode=x.AccountCode,AccountName=x.AccountName,AccountClass=x.AccountClass,BudgetAmount=x.BudgetAmount});}catch(Exception ex){MessageBox.Show(ex.Message,"Unable to load budget",MessageBoxButton.OK,MessageBoxImage.Warning);}}
 private async void Save_Click(object sender,RoutedEventArgs e){try{await _reports.SaveBudgetAsync(_begin,_end,_rows.ToDictionary(x=>x.AccountCode,x=>x.BudgetAmount),_user.UserId.ToString());DialogResult=true;}catch(Exception ex){MessageBox.Show(ex.Message,"Unable to save budget",MessageBoxButton.OK,MessageBoxImage.Warning);}}
 private void Close_Click(object sender,RoutedEventArgs e)=>DialogResult=false;
 public sealed class Row{public required string AccountCode{get;init;}public required string AccountName{get;init;}public required string AccountClass{get;init;}public decimal BudgetAmount{get;set;}}
}
