using System;
using System.Linq;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Screenbox.UI;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class PlayerControls : UserControl
{
    public static readonly DependencyProperty BackgroundTransitionProperty = DependencyProperty.Register(
        nameof(BackgroundTransition),
        typeof(BrushTransition),
        typeof(PlayerControls),
        new PropertyMetadata(null));

    public BrushTransition BackgroundTransition
    {
        [DynamicWindowsRuntimeCast(typeof(BrushTransition))]
        get => (BrushTransition)GetValue(BackgroundTransitionProperty);
        set => SetValue(BackgroundTransitionProperty, value);
    }

    public MenuFlyout? PlayerContextMenu
    {
        [DynamicWindowsRuntimeCast(typeof(MenuFlyout))]
        get => (MenuFlyout?)MoreButton.Flyout;
    }

    internal PlayerControlsViewModel ViewModel => (PlayerControlsViewModel)DataContext;

    internal CommonViewModel Common { get; }

    internal PlaybackSessionViewModel PlaybackSession { get; }

    private Flyout? _castFlyout;
    private Flyout? _videoAdjustFlyout;

    public PlayerControls()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<PlayerControlsViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        PlaybackSession = Ioc.Default.GetRequiredService<PlaybackSessionViewModel>();
    }

    private void AudioTrackSubtitlePicker_OnFlyoutCloseRequested(object? sender, EventArgs e)
    {
        AudioSubtitlePickerFlyout.Hide();
    }

    public void FocusFirstButton(FocusState value = FocusState.Programmatic)
    {
        PlayPauseButton.Focus(value);
    }

    private void CastMenuFlyoutItem_OnClick(object sender, RoutedEventArgs e)
    {
        _castFlyout ??= CastControl.GetFlyout();
        _castFlyout.ShowAt(MoreButton, new FlyoutShowOptions { Placement = GlobalizationHelper.MirrorWhenRightToLeft(FlyoutPlacementMode.TopEdgeAlignedRight) });
    }

    [DynamicWindowsRuntimeCast(typeof(Flyout))]
    private void CustomSpeedMenuItem_OnClick(object sender, RoutedEventArgs e)
    {
        Flyout customSpeedFlyout = (Flyout)Resources["CustomPlaybackSpeedFlyout"];
        customSpeedFlyout.ShowAt(MoreButton);
    }

    [DynamicWindowsRuntimeCast(typeof(Flyout))]
    private void CustomAspectRatioMenuItem_OnClick(object sender, RoutedEventArgs e)
    {
        Flyout customAspectFlyout = (Flyout)Resources["CustomAspectRatioFlyout"];
        AspectRatioTextBox.Header = Strings.Resources.CustomAspectRatio;
        customAspectFlyout.ShowAt(MoreButton);
    }

    private void VideoSettingsMenuItem_OnClick(object sender, RoutedEventArgs e)
    {
        _videoAdjustFlyout ??= CreateVideoAdjustFlyout();
        _videoAdjustFlyout.ShowAt(MoreButton, new FlyoutShowOptions
        {
            Placement = GlobalizationHelper.MirrorWhenRightToLeft(FlyoutPlacementMode.TopEdgeAlignedRight)
        });
    }

    [DynamicWindowsRuntimeCast(typeof(Style))]
    private Flyout CreateVideoAdjustFlyout()
    {
        Slider brightnessSlider = CreateAdjustSlider(Strings.Resources.VideoBrightnessLabel, 0.5, 1.8, ViewModel.VideoBrightness, v => ViewModel.VideoBrightness = v);
        Slider contrastSlider = CreateAdjustSlider(Strings.Resources.VideoContrastLabel, 0.5, 1.8, ViewModel.VideoContrast, v => ViewModel.VideoContrast = v);
        Slider saturationSlider = CreateAdjustSlider(Strings.Resources.VideoSaturationLabel, 0.0, 2.0, ViewModel.VideoSaturation, v => ViewModel.VideoSaturation = v);
        Slider gammaSlider = CreateAdjustSlider(Strings.Resources.VideoGammaLabel, 0.5, 2.0, ViewModel.VideoGamma, v => ViewModel.VideoGamma = v);

        var resetButton = new Button
        {
            Content = Strings.Resources.ResetVideoAdjustments,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (Application.Current.Resources.TryGetValue("SubtleButtonStyle", out object subtleStyleObj) &&
            subtleStyleObj is Style subtleStyle)
        {
            resetButton.Style = subtleStyle;
        }

        resetButton.Click += (_, _) =>
        {
            ViewModel.ResetVideoAdjustmentsCommand.Execute(null);
            brightnessSlider.Value = ViewModel.VideoBrightness;
            contrastSlider.Value = ViewModel.VideoContrast;
            saturationSlider.Value = ViewModel.VideoSaturation;
            gammaSlider.Value = ViewModel.VideoGamma;
        };

        var headerGrid = new Grid { ColumnSpacing = 12 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleBlock = new TextBlock
        {
            Text = Strings.Resources.VideoAdjustmentsTitle,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        if (Application.Current.Resources.TryGetValue("BodyStrongTextBlockStyle", out object titleStyleObj) &&
            titleStyleObj is Style titleStyle)
        {
            titleBlock.Style = titleStyle;
        }

        Grid.SetColumn(titleBlock, 0);
        Grid.SetColumn(resetButton, 1);
        headerGrid.Children.Add(titleBlock);
        headerGrid.Children.Add(resetButton);

        var panel = new StackPanel { Width = 300, Spacing = 10 };
        panel.Children.Add(headerGrid);
        panel.Children.Add(brightnessSlider);
        panel.Children.Add(contrastSlider);
        panel.Children.Add(saturationSlider);
        panel.Children.Add(gammaSlider);

        return new Flyout
        {
            ShouldConstrainToRootBounds = true,
            Content = panel
        };
    }

    private static Slider CreateAdjustSlider(string label, double min, double max, double initial, Action<double> onChanged)
    {
        var slider = new Slider
        {
            Header = $"{label}: {initial:0.00}",
            Minimum = min,
            Maximum = max,
            SmallChange = 0.05,
            StepFrequency = 0.05,
            SnapsTo = SliderSnapsTo.StepValues,
            Value = initial
        };
        slider.ValueChanged += (_, args) =>
        {
            slider.Header = $"{label}: {args.NewValue:0.00}";
            onChanged(args.NewValue);
        };
        return slider;
    }

    private bool IsCastButtonEnabled(bool hasActiveItem)
    {
        if (_castFlyout?.Content is CastControl control)
        {
            return control.ViewModel.IsCasting || hasActiveItem;
        }

        return hasActiveItem;
    }

    [DynamicWindowsRuntimeCast(typeof(RadioMenuFlyoutItem))]
    private void AspectRatioTextBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        string aspectRatio = AspectRatioTextBox.Text;
        if (!aspectRatio.Contains(':')) return;
        if (AspectRatioSubMenu.Items?.FirstOrDefault(x => (string)x.Tag == aspectRatio) is RadioMenuFlyoutItem
            matchItem)
        {
            matchItem.IsChecked = true;
            matchItem.Command?.Execute(matchItem.CommandParameter);
        }
        else
        {
            CustomAspectRatioMenuItem.IsChecked = true;
            ViewModel.SetAspectRatioCommand.Execute(aspectRatio);
        }
    }

    private void PlayPauseKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ViewModel.HandlePlaybackStateToggleKey();
        args.Handled = true;
    }

    [DynamicWindowsRuntimeCast(typeof(SelectorItem))]
    private void PreviousNextKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (FocusManager.GetFocusedElement() is SelectorItem && args.KeyboardAccelerator.Key is VirtualKey.PageUp or VirtualKey.PageDown)
        {
            args.Handled = true;
            return;
        }

        ViewModel.HandleTrackNavigationKey(args.KeyboardAccelerator.Key, args.KeyboardAccelerator.Modifiers);
        args.Handled = true;
    }

    private void ToggleSubtitleKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        // Ignore subtitle toggle when the key is pressed without modifiers and subtitles cannot be uniquely selected.
        if (args.KeyboardAccelerator.Modifiers == VirtualKeyModifiers.None && !ViewModel.HasSingleSubtitleTrackCount)
            return;

        ViewModel.HandleSubtitleToggleKey(args.KeyboardAccelerator.Modifiers);
        args.Handled = true;
    }

    private Visibility GetChapterVisibility(bool isEnabled, int count)
    {
        return isEnabled && count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool IsCustomPlaybackRate(double playbackRate)
    {
        foreach (var item in PlaybackSpeedSubMenu.Items.OfType<RadioMenuFlyoutItem>())
        {
            if (item.CommandParameter is double presetRate
                && DoubleHelper.AreClose(playbackRate, presetRate))
            {
                return false;
            }
        }

        return true;
    }
}
