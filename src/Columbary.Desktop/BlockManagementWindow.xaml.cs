using System.Windows;
using System.Windows.Controls;
using Columbary.Application;

namespace Columbary.Desktop;

public partial class BlockManagementWindow:Window
{
    private readonly ICoreRecordsService _records;private readonly AuthenticatedUser _user;
    public bool RecordsChanged{get;private set;}public string? SelectedBlockCode=>(BlockList.SelectedItem as ColumbaryBlock)?.Code;
    public BlockManagementWindow(ICoreRecordsService records,AuthenticatedUser user)
    {
        _records=records;_user=user;InitializeComponent();
        LevelCombo.ItemsSource=new[]{"1 — Lower A","2 — Lower B","3 — Middle A","4 — Middle B","5 — Middle C","6 — Upper A","7 — Upper B"};LevelCombo.SelectedIndex=0;
        Loaded+=async(_,_)=>await RefreshBlocksAsync();
    }
    private async Task RefreshBlocksAsync(string? selected=null)
    {
        var blocks=await _records.GetBlocksAsync();BlockList.ItemsSource=blocks;
        BlockList.SelectedItem=blocks.FirstOrDefault(x=>x.Code.Equals(selected,StringComparison.OrdinalIgnoreCase))??blocks.FirstOrDefault();
        if(blocks.Count==0){NicheGrid.ItemsSource=null;NicheHeading.Text="No blocks defined";}
    }
    private async Task RefreshNichesAsync()
    {
        if(BlockList.SelectedItem is not ColumbaryBlock block)return;NicheHeading.Text=block.DisplayName;RenameBlockNameBox.Text=block.Name;
        NicheGrid.ItemsSource=await _records.GetNichesAsync(block.Code);
    }
    private async void BlockList_SelectionChanged(object sender,SelectionChangedEventArgs e)=>await RefreshNichesAsync();
    private async void AddBlock_Click(object sender,RoutedEventArgs e)
    {try{await _records.CreateBlockAsync(new(BlockCodeBox.Text,BlockNameBox.Text),_user);RecordsChanged=true;var code=BlockCodeBox.Text.Trim().ToUpperInvariant();BlockCodeBox.Clear();BlockNameBox.Clear();await RefreshBlocksAsync(code);StatusText.Text=$"Block {code} was added.";}catch(Exception ex){ShowError(ex);}}
    private async void RenameBlock_Click(object sender,RoutedEventArgs e)
    {try{if(BlockList.SelectedItem is not ColumbaryBlock block)throw new InvalidOperationException("Select a block to rename.");await _records.RenameBlockAsync(block.Code,RenameBlockNameBox.Text,_user);RecordsChanged=true;await RefreshBlocksAsync(block.Code);StatusText.Text=$"Block {block.Code} was renamed to {RenameBlockNameBox.Text.Trim()}.";}catch(Exception ex){ShowError(ex);}}
    private async void AddNiche_Click(object sender,RoutedEventArgs e)
    {try{if(BlockList.SelectedItem is not ColumbaryBlock block)throw new InvalidOperationException("Select a block first.");if(!int.TryParse(PositionBox.Text,out var position)||!int.TryParse(CapacityBox.Text,out var capacity))throw new InvalidOperationException("Enter valid whole numbers for row and capacity.");await _records.CreateNicheAsync(new(block.Code,position,LevelCombo.SelectedIndex+1,capacity),_user);RecordsChanged=true;await RefreshNichesAsync();StatusText.Text=$"Niche {Columbary.Domain.NicheCode.Format(block.Code,position,LevelCombo.SelectedIndex+1)} was added.";}catch(Exception ex){ShowError(ex);}}
    private async void DeleteNiche_Click(object sender,RoutedEventArgs e)
    {try{if(NicheGrid.SelectedItem is not NicheListItem niche)throw new InvalidOperationException("Select a niche to delete.");if(MessageBox.Show($"Permanently delete {niche.NicheCode}?\n\nThis is allowed only when it has no linked records.","Confirm niche deletion",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;await _records.DeleteNicheAsync(niche.NicheCode,_user);RecordsChanged=true;await RefreshNichesAsync();StatusText.Text=$"Niche {niche.NicheCode} was permanently deleted.";}catch(Exception ex){ShowError(ex);}}
    private async void DeleteBlock_Click(object sender,RoutedEventArgs e)
    {try{if(BlockList.SelectedItem is not ColumbaryBlock block)throw new InvalidOperationException("Select a block to delete.");if(MessageBox.Show($"Permanently delete {block.DisplayName} and all of its empty niches?\n\nThe operation will be refused if any niche has linked history.","Confirm block deletion",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;await _records.DeleteBlockAsync(block.Code,_user);RecordsChanged=true;await RefreshBlocksAsync();StatusText.Text=$"Block {block.Code} was permanently deleted.";}catch(Exception ex){ShowError(ex);}}
    private static void ShowError(Exception ex)=>MessageBox.Show(ex.Message,"Unable to manage block or niche",MessageBoxButton.OK,MessageBoxImage.Warning);
}
