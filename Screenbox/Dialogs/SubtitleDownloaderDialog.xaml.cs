using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Core.Models.Subtitles;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace Screenbox.Dialogs;

/// <summary>
/// Modal dialog for searching, filtering, downloading, and applying online subtitles without interrupting playback.
/// </summary>
public sealed partial class SubtitleDownloaderDialog : ContentDialog
{
    internal SubtitleDownloaderViewModel ViewModel => (SubtitleDownloaderViewModel)DataContext;

    public bool SubtitleApplied { get; private set; }

    [DynamicWindowsRuntimeCast(typeof(FrameworkElement))]
    public SubtitleDownloaderDialog()
    {
        this.DefaultStyleKey = typeof(ContentDialog);
        this.InitializeComponent();
        FlowDirection = GlobalizationHelper.GetFlowDirection();
        RequestedTheme = (Window.Current?.Content as FrameworkElement)?.RequestedTheme ?? ElementTheme.Default;
        DataContext = Ioc.Default.GetRequiredService<SubtitleDownloaderViewModel>();
    }

    private async void ContentDialog_OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.InitializeForCurrentMediaAsync();
        }
        catch (Exception ex)
        {
            ViewModel.HasError = true;
            ViewModel.ErrorMessage = ex.Message;
        }
    }

    private void ContentDialog_OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        ViewModel.CancelPendingSearch();
    }

    private void SearchInput_OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && ViewModel.SearchCommand.CanExecute(null))
        {
            ViewModel.SearchCommand.Execute(null);
            e.Handled = true;
        }
    }

    [DynamicWindowsRuntimeCast(typeof(FrameworkElement))]
    private async void DownloadButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element &&
            (element.DataContext as OnlineSubtitleResult ?? element.Tag as OnlineSubtitleResult) is { } subtitle)
        {
            try
            {
                bool applied = await ViewModel.DownloadAndUseAsync(subtitle);
                if (applied)
                {
                    SubtitleApplied = true;
                    Hide();
                }
            }
            catch (Exception ex)
            {
                ViewModel.HasError = true;
                ViewModel.ErrorMessage = ex.Message;
            }
        }
    }

    private string FormatHashStatus(bool hasHash, string hash) =>
        hasHash && !string.IsNullOrWhiteSpace(hash)
            ? Strings.Resources.SubtitleHashDetectedLabel(hash)
            : Strings.Resources.SubtitleHashUnavailableLabel;

    private Visibility IsBusy(bool isSearching, bool isDownloading) =>
        isSearching || isDownloading ? Visibility.Visible : Visibility.Collapsed;

    private Visibility IsEmptyAfterSearch(bool isSearching, bool hasSearched, bool hasResults) =>
        !isSearching && hasSearched && !hasResults ? Visibility.Visible : Visibility.Collapsed;
}
