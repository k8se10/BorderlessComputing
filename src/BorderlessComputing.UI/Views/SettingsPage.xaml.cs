// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BorderlessComputing.UI.Engine;
using BorderlessComputing.UI.ViewModels;

namespace BorderlessComputing.UI.Views;

public partial class SettingsPage : UserControl
{
    public SettingsPage() => InitializeComponent();

    private SettingsViewModel? ViewModel => DataContext as SettingsViewModel;

    private void OnShortcutClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ShortcutItem item } button)
        {
            ViewModel?.StartRecording(item);
            button.Focus();
        }
    }

    private void OnShortcutLostFocus(object sender, KeyboardFocusChangedEventArgs e) => ViewModel?.StopRecording();

    private void OnShortcutKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not Button { DataContext: ShortcutItem { IsRecording: true } item })
        {
            return;
        }

        e.Handled = true;
        Key key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return; // still holding the modifiers
        }

        ModifierKeys held = Keyboard.Modifiers;
        bool win = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);
        if (held == ModifierKeys.None && !win && key == Key.Escape)
        {
            ViewModel?.StopRecording();
        }
        else if (held == ModifierKeys.None && !win && (key is Key.Back or Key.Delete))
        {
            ViewModel?.Record(item, null);
        }
        else
        {
            ViewModel?.Record(item, new KeyCombo(win, held.HasFlag(ModifierKeys.Control), held.HasFlag(ModifierKeys.Alt), held.HasFlag(ModifierKeys.Shift), KeyInterop.VirtualKeyFromKey(key)));
        }
    }
}
