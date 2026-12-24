using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Helpers.Utilities;
using TextureSwapper.ViewModels;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace TextureSwapper.Views.Windows
{
    public partial class SettingsWindow : FluentWindow, INotificationService
    {
        private readonly NotificationState _notificationState = new();

        public SettingsWindow(SettingsViewModel viewModel)
        {
            DataContext = viewModel;
            InitializeComponent();

            ApplicationThemeManager.Apply(this);

            Loaded += async (_, _) =>
            {
                await viewModel.InitializeOnLoadedAsync();
            };

            PreviewKeyDown += (_, e) => OnSettingsPreviewKeyDown(viewModel, e);

            ApplicationThemeManager.Changed += OnAppThemeChanged;
            Closed += (_, _) =>
            {
                ApplicationThemeManager.Changed -= OnAppThemeChanged;
                if (DataContext is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            };
        }

        private static void OnSettingsPreviewKeyDown(SettingsViewModel viewModel, KeyEventArgs e)
        {
            if (!viewModel.IsCapturingTabRebindKey)
            {
                return;
            }

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            e.Handled = true;

            if (key == Key.Escape)
            {
                viewModel.IsCapturingTabRebindKey = false;
                viewModel.TabRebindStatusText = string.Empty;
                return;
            }

            string? code = MapWpfKeyToDomCode(key);
            if (string.IsNullOrEmpty(code))
            {
                viewModel.IsCapturingTabRebindKey = false;
                viewModel.TabRebindStatusText = "Unsupported key. Please choose another key.";
                return;
            }

            _ = viewModel.ApplyCapturedTabRebindKey(code);
        }

        private static string? MapWpfKeyToDomCode(Key key)
        {
            if (key is >= Key.A and <= Key.Z)
            {
                return "Key" + key;
            }

            if (key is >= Key.D0 and <= Key.D9)
            {
                return "Digit" + ((int)key - (int)Key.D0);
            }

            return key is >= Key.NumPad0 and <= Key.NumPad9
                ? "Numpad" + ((int)key - (int)Key.NumPad0)
                : key is >= Key.F1 and <= Key.F12
                ? key.ToString()
                : key switch
                {
                    Key.Capital => "CapsLock",
                    Key.Oem3 => "Backquote",
                    Key.LeftShift => "ShiftLeft",
                    Key.RightShift => "ShiftRight",
                    Key.LeftCtrl => "ControlLeft",
                    Key.RightCtrl => "ControlRight",
                    Key.LeftAlt => "AltLeft",
                    Key.RightAlt => "AltRight",
                    Key.Space => "Space",
                    Key.Tab => "Tab",
                    Key.Return => "Enter",
                    Key.Escape => "Escape",
                    Key.Insert => "Insert",
                    Key.Delete => "Delete",
                    Key.Home => "Home",
                    Key.End => "End",
                    Key.PageUp => "PageUp",
                    Key.PageDown => "PageDown",
                    Key.Up => "ArrowUp",
                    Key.Down => "ArrowDown",
                    Key.Left => "ArrowLeft",
                    Key.Right => "ArrowRight",
                    Key.OemMinus => "Minus",
                    Key.OemPlus => "Equal",
                    Key.OemOpenBrackets => "BracketLeft",
                    Key.Oem6 => "BracketRight",
                    Key.Oem5 => "Backslash",
                    Key.Oem1 => "Semicolon",
                    Key.Oem7 => "Quote",
                    Key.OemComma => "Comma",
                    Key.OemPeriod => "Period",
                    Key.OemQuestion => "Slash",
                    Key.Add => "NumpadAdd",
                    Key.Subtract => "NumpadSubtract",
                    _ => null,
                };
        }

        private void OnAppThemeChanged(ApplicationTheme currentTheme, Color systemAccent)
        {
            _ = Dispatcher.InvokeAsync(
                () =>
                {
                    try
                    {
                        WindowBackdropType savedBackdrop = WindowBackdropType;
                        WindowBackdropType = WindowBackdropType.None;
                        WindowBackdropType = savedBackdrop;
                    }
                    catch (Exception ex)
                    {
                        Serilog.Log.Warning(
                            ex,
                            "Error refreshing Settings window backdrop on theme change."
                        );
                    }
                },
                DispatcherPriority.Background
            );
        }

        public Task ShowAsync(string title, string message, ControlAppearance appearance)
        {
            return NotificationHelper.ShowToastAsync(
                ToastInfoBar,
                _notificationState,
                title,
                message,
                appearance
            );
        }
    }
}
