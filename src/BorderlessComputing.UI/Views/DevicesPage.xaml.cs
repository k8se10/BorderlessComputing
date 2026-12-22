// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using BorderlessComputing.UI.ViewModels;

namespace BorderlessComputing.UI.Views;

public partial class DevicesPage : UserControl
{
    private const string DragFormat = "BorderlessComputing.DeviceSlot";
    private Point dragStart;
    private DeviceSlot? dragSlot;

    private void OnOpenDisplaySettings(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:display") { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
    }

    public DevicesPage()
    {
        InitializeComponent();
        Loaded += (_, _) => AnimateCardsIn();
        ScreenEditor.OffsetsCommitted += offsets => (DataContext as DevicesViewModel)?.CommitScreenOffsets(offsets);
        RemoveDialog.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
            {
                SpringIn(DialogScale);
            }
        };
        AddDialog.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
            {
                SpringIn(AddScale);
                StartSearchPulse();
                CodeBox.Focus();
            }
        };
    }

    /// <summary>The dialog springs in from slightly small, with a little overshoot.</summary>
    private void SpringIn(ScaleTransform scale)
    {
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };
        var grow = new DoubleAnimation(0.88, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        Focus();
    }

    private void StartSearchPulse()
    {
        var duration = TimeSpan.FromMilliseconds(1400);
        var grow = new DoubleAnimation(1, 2.6, duration) { RepeatBehavior = RepeatBehavior.Forever };
        SearchHaloScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        SearchHaloScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        SearchHalo.BeginAnimation(OpacityProperty, new DoubleAnimation(0.6, 0, duration) { RepeatBehavior = RepeatBehavior.Forever });
    }

    private void OnEmptySlotClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DeviceSlot slot })
        {
            ViewModel?.OpenAdd(slot);
        }
    }

    private void OnAddBackdropClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel?.CloseAddCommand.CanExecute(null) == true)
        {
            ViewModel.CloseAddCommand.Execute(null);
        }
    }

    private void OnDialogBackdropClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel?.CancelRemoveCommand.CanExecute(null) == true)
        {
            ViewModel.CancelRemoveCommand.Execute(null);
        }
    }

    private DevicesViewModel? ViewModel => DataContext as DevicesViewModel;

    /// <summary>Cards rise into place one after another when the page opens.</summary>
    private void AnimateCardsIn()
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        for (int i = 0; i < Cards.Items.Count; i++)
        {
            if (Cards.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement container)
            {
                continue;
            }

            var shift = new TranslateTransform(0, 16);
            container.RenderTransform = shift;
            container.Opacity = 0;
            var delay = TimeSpan.FromMilliseconds(70 * i);
            container.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { BeginTime = delay, EasingFunction = ease });
            shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(420)) { BeginTime = delay, EasingFunction = ease });
        }
    }

    private void OnCardMouseDown(object sender, MouseButtonEventArgs e)
    {
        dragStart = e.GetPosition(this);
        dragSlot = (sender as FrameworkElement)?.DataContext as DeviceSlot;
    }

    private void OnCardMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || dragSlot == null || dragSlot.IsEmpty || sender is not FrameworkElement card)
        {
            return;
        }

        var delta = e.GetPosition(this) - dragStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var slot = dragSlot;
        dragSlot = null;
        card.Opacity = 0.5;
        try
        {
            DragDrop.DoDragDrop(card, new DataObject(DragFormat, slot.Index), DragDropEffects.Move);
        }
        finally
        {
            card.Opacity = 1;
        }
    }

    private void OnCardDragEnter(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement card && e.Data.GetDataPresent(DragFormat))
        {
            card.RenderTransform = new ScaleTransform(1.04, 1.04, card.ActualWidth / 2, card.ActualHeight / 2);
        }
    }

    private void OnCardDragLeave(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement card)
        {
            card.RenderTransform = Transform.Identity;
        }
    }

    private void OnCardDrop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement card)
        {
            return;
        }

        card.RenderTransform = Transform.Identity;
        if (e.Data.GetData(DragFormat) is int from && card.DataContext is DeviceSlot target)
        {
            ViewModel?.Move(from, target.Index);
        }
    }
}
