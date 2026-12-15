using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Commands;
using TextureSwapper.Services;
using TextureSwapper.ViewModels.Base;
using Wpf.Ui.Controls;

namespace TextureSwapper.ViewModels.Tabs
{
    public sealed class ChatTabViewModel : ViewModelBase
    {
        private readonly IChatService _chatService;
        private readonly IPremiumService _premiumService;
        private readonly INotificationService _notificationService;
        private readonly ISettingsService _settingsService;
        private readonly PackLogListener _packLogListener;
        private readonly SemaphoreSlim _connectLock = new(1, 1);

        private string _connectedNickname = string.Empty;

        private string _inputText = string.Empty;
        private int _snowflakes;
        private int _streak;
        private string _badge = string.Empty;
        private bool _isConnected;
        private string _statusText = LocalizationService.Instance.GetString(
            "Loc_Chat_StatusDisconnected"
        );
        private bool _hasPendingSkinVoucher;
        private string _selectedBadge = "None";
        private bool _isUpdatingBadge;
        private bool _isAuroraThemeEnabled = true;

        public ObservableCollection<ChatMessage> Messages { get; } = [];
        public ObservableCollection<string> UnlockedBadges { get; } = ["None"];

        public string InputText
        {
            get => _inputText;
            set => _ = SetProperty(ref _inputText, value);
        }

        public int Snowflakes
        {
            get => _snowflakes;
            private set => _ = SetProperty(ref _snowflakes, value);
        }

        public int Streak
        {
            get => _streak;
            private set => _ = SetProperty(ref _streak, value);
        }

        public string Badge
        {
            get => _badge;
            private set => _ = SetProperty(ref _badge, value);
        }

        public bool IsConnected
        {
            get => _isConnected;
            private set => _ = SetProperty(ref _isConnected, value);
        }

        public string StatusText
        {
            get => _statusText;
            private set => _ = SetProperty(ref _statusText, value);
        }

        public bool HasPendingSkinVoucher
        {
            get => _hasPendingSkinVoucher;
            private set => _ = SetProperty(ref _hasPendingSkinVoucher, value);
        }

        public string SelectedBadge
        {
            get => _selectedBadge;
            set
            {
                if (
                    SetProperty(ref _selectedBadge, value)
                    && !_isUpdatingBadge
                    && !string.IsNullOrWhiteSpace(value)
                )
                {
                    string cmd = string.Equals(value, "None", StringComparison.OrdinalIgnoreCase)
                        ? "/badge none"
                        : $"/badge {value}";
                    _ = _chatService.SendAsync(cmd);
                }
            }
        }

        public bool IsEventUnlocked => _chatService.HasAccess;

        public bool IsSpecialThemeAllowed => _chatService.IsSpecialThemeAllowed;

        public bool IsAuroraThemeEnabled
        {
            get => _isAuroraThemeEnabled;
            set
            {
                if (SetProperty(ref _isAuroraThemeEnabled, value))
                {
                    OnPropertyChanged(nameof(IsSpecialThemeActive));
                }
            }
        }

        public bool IsSpecialThemeActive => IsSpecialThemeAllowed && IsAuroraThemeEnabled;

        public ObservableCollection<string> GiftedSkinNames { get; } = [];

        public bool HasGiftedSkins => GiftedSkinNames.Count > 0;

        public event EventHandler<string>? NavigateToGiftedSkinRequested;

        public void RefreshGiftedSkins()
        {
            GiftedSkinNames.Clear();
            if (!_premiumService.IsPremiumUnlocked)
            {
                foreach (string skinId in _premiumService.UnlockedChristmasSkinIds)
                {
                    if (!string.IsNullOrWhiteSpace(skinId))
                    {
                        GiftedSkinNames.Add(skinId);
                    }
                }
            }
            OnPropertyChanged(nameof(HasGiftedSkins));
        }

        public void RefreshSpecialThemeAccess()
        {
            OnPropertyChanged(nameof(IsEventUnlocked));
            OnPropertyChanged(nameof(IsSpecialThemeAllowed));
            OnPropertyChanged(nameof(IsSpecialThemeActive));
            RefreshGiftedSkins();
        }

        public ICommand SendCommand { get; }
        public ICommand QuickCommand { get; }
        public ICommand ReconnectCommand { get; }
        public ICommand ToggleAuroraThemeCommand { get; }
        public ICommand NavigateToGiftedSkinCommand { get; }
        public ICommand DismissRouletteCommand { get; }

        public ObservableCollection<RouletteSlot> RouletteSlots { get; } = [];

        private bool _isRouletteVisible;
        public bool IsRouletteVisible
        {
            get => _isRouletteVisible;
            private set => _ = SetProperty(ref _isRouletteVisible, value);
        }

        private bool _isRouletteFinished;
        public bool IsRouletteFinished
        {
            get => _isRouletteFinished;
            private set => _ = SetProperty(ref _isRouletteFinished, value);
        }

        private string _rouletteHeaderText = "🌌 NORDKAPP GRAND RAFFLE - LIVE DRAW";
        public string RouletteHeaderText
        {
            get => _rouletteHeaderText;
            private set => _ = SetProperty(ref _rouletteHeaderText, value);
        }

        private string _rouletteTotalTicketsText = string.Empty;
        public string RouletteTotalTicketsText
        {
            get => _rouletteTotalTicketsText;
            private set => _ = SetProperty(ref _rouletteTotalTicketsText, value);
        }

        private string _rouletteWinnerBannerText = string.Empty;
        public string RouletteWinnerBannerText
        {
            get => _rouletteWinnerBannerText;
            private set => _ = SetProperty(ref _rouletteWinnerBannerText, value);
        }

        public event EventHandler<RaffleRouletteEventArgs>? RouletteAnimationRequested;

        public ChatTabViewModel(
            IChatService chatService,
            IPremiumService premiumService,
            INotificationService notificationService,
            ISettingsService settingsService,
            PackLogListener packLogListener
        )
        {
            _chatService = chatService;
            _premiumService = premiumService;
            _notificationService = notificationService;
            _settingsService = settingsService;
            _packLogListener = packLogListener;

            SendCommand = new AsyncRelayCommand(async _ => await SendCurrentMessageAsync());
            QuickCommand = new AsyncRelayCommand(async param =>
            {
                if (param is string cmd && !string.IsNullOrWhiteSpace(cmd))
                {
                    await EnsureConnectedAsync();
                    await _chatService.SendAsync(cmd);
                }
            });
            ReconnectCommand = new AsyncRelayCommand(async _ => await EnsureConnectedAsync());
            ToggleAuroraThemeCommand = new RelayCommand(_ =>
                IsAuroraThemeEnabled = !IsAuroraThemeEnabled
            );
            NavigateToGiftedSkinCommand = new RelayCommand(param =>
            {
                if (param is string skinName && !string.IsNullOrWhiteSpace(skinName))
                {
                    NavigateToGiftedSkinRequested?.Invoke(this, skinName);
                }
            });
            DismissRouletteCommand = new RelayCommand(_ =>
            {
                IsRouletteVisible = false;
                IsRouletteFinished = false;
            });

            _chatService.HistoryReceived += OnHistoryReceived;
            _chatService.MessageReceived += OnMessageReceived;
            _chatService.StatsUpdated += OnStatsUpdated;
            _chatService.UnlockedBadgesUpdated += OnUnlockedBadgesUpdated;
            _chatService.ConnectionStateChanged += OnConnectionStateChanged;
            _chatService.GrandPrizeReceived += OnGrandPrizeReceived;
            _chatService.SkinVoucherWon += OnSkinVoucherWon;
            _chatService.RaffleRouletteStarted += OnRaffleRouletteStarted;
            _packLogListener.InGameNicknameDetected += OnInGameNicknameDetected;
        }

        private string ResolveEffectiveNickname()
        {
            if (!string.IsNullOrWhiteSpace(_packLogListener.LastDetectedNickname))
            {
                return _packLogListener.LastDetectedNickname.Trim();
            }

            AppSettings settings = _settingsService.Load();
            return string.IsNullOrWhiteSpace(settings.UserNickname)
                ? Environment.UserName
                : settings.UserNickname.Trim();
        }

        private void OnInGameNicknameDetected(string detectedNickname)
        {
            if (string.IsNullOrWhiteSpace(detectedNickname))
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                await _connectLock.WaitAsync();
                try
                {
                    if (!_chatService.HasAccess || !_chatService.IsConnected)
                    {
                        return;
                    }

                    string cleanNick = detectedNickname.Trim();
                    if (cleanNick.Length > 24)
                    {
                        cleanNick = cleanNick[..24];
                    }

                    if (string.Equals(_connectedNickname, cleanNick, StringComparison.Ordinal))
                    {
                        return;
                    }

                    _ = Application.Current?.Dispatcher.InvokeAsync(() =>
                    {
                        StatusText = LocalizationService.Instance.GetString(
                            "Loc_Chat_StatusSyncingNickname",
                            cleanNick
                        );
                    });

                    await _chatService.DisconnectAsync();
                    _connectedNickname = cleanNick;
                    await _chatService.ConnectAsync(cleanNick);
                }
                catch
                {
                    // Ignore transient reconnect errors; user can still click Reconnect
                }
                finally
                {
                    _connectLock.Release();
                }
            });
        }

        public async Task EnsureConnectedAsync()
        {
            OnPropertyChanged(nameof(IsEventUnlocked));
            OnPropertyChanged(nameof(IsSpecialThemeAllowed));
            OnPropertyChanged(nameof(IsSpecialThemeActive));
            if (!_chatService.HasAccess || _chatService.IsConnected)
            {
                return;
            }

            await _connectLock.WaitAsync();
            try
            {
                if (!_chatService.HasAccess || _chatService.IsConnected)
                {
                    return;
                }

                StatusText = LocalizationService.Instance.GetString("Loc_Chat_StatusConnecting");
                string nickname = ResolveEffectiveNickname();
                _connectedNickname = nickname.Length > 24 ? nickname[..24] : nickname;
                await _chatService.ConnectAsync(nickname);
            }
            catch (Exception ex)
            {
                StatusText = LocalizationService.Instance.GetString(
                    "Loc_Chat_StatusConnectionFailed",
                    ex.Message
                );
            }
            finally
            {
                _connectLock.Release();
            }
        }

        private async Task SendCurrentMessageAsync()
        {
            string text = InputText?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            InputText = string.Empty;
            await EnsureConnectedAsync();
            await _chatService.SendAsync(text);
        }

        private void OnHistoryReceived(object? sender, IReadOnlyList<ChatMessage> history)
        {
            _ = Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                Messages.Clear();
                foreach (ChatMessage msg in history)
                {
                    Messages.Add(msg);
                }
            });
        }

        private void OnMessageReceived(object? sender, ChatMessage message)
        {
            _ = Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                Messages.Add(message);
                if (Messages.Count > 200)
                {
                    Messages.RemoveAt(0);
                }

                if (message.IsPrivateReply)
                {
                    _ = AutoRemoveEphemeralMessageAsync(message);
                }
            });
        }

        private async Task AutoRemoveEphemeralMessageAsync(ChatMessage message)
        {
            int delaySeconds = message.Text.Contains('\n') ? 18 : 10;
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
            _ = Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                _ = Messages.Remove(message);
            });
        }

        private void OnStatsUpdated(
            object? sender,
            (int Snowflakes, int Streak, string Badge) stats
        )
        {
            _ = Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                if (stats.Snowflakes >= 0)
                {
                    Snowflakes = stats.Snowflakes;
                }
                if (stats.Streak >= 0)
                {
                    Streak = stats.Streak;
                }

                Badge = stats.Badge ?? string.Empty;
                _isUpdatingBadge = true;
                try
                {
                    SelectedBadge = string.IsNullOrWhiteSpace(Badge) ? "None" : Badge;
                }
                finally
                {
                    _isUpdatingBadge = false;
                }
            });
        }

        private void OnUnlockedBadgesUpdated(object? sender, IReadOnlyList<string> badges)
        {
            _ = Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                _isUpdatingBadge = true;
                try
                {
                    string current = SelectedBadge;
                    UnlockedBadges.Clear();
                    UnlockedBadges.Add("None");
                    foreach (string b in badges)
                    {
                        if (!UnlockedBadges.Contains(b))
                        {
                            UnlockedBadges.Add(b);
                        }
                    }

                    SelectedBadge = UnlockedBadges.Contains(current) ? current : "None";
                }
                finally
                {
                    _isUpdatingBadge = false;
                }
            });
        }

        private void OnConnectionStateChanged(object? sender, bool connected)
        {
            _ = Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                IsConnected = connected;
                StatusText = connected
                    ? LocalizationService.Instance.GetString("Loc_Chat_StatusConnected")
                    : LocalizationService.Instance.GetString("Loc_Chat_StatusDisconnected");
            });
        }

        private void OnSkinVoucherWon(object? sender, EventArgs e)
        {
            _ = Application.Current?.Dispatcher.InvokeAsync(async () =>
            {
                HasPendingSkinVoucher = true;
                await _notificationService.ShowAsync(
                    LocalizationService.Instance.GetString("Loc_Chat_MythicGiftTitle"),
                    LocalizationService.Instance.GetString("Loc_Chat_MythicGiftDesc"),
                    ControlAppearance.Success
                );
            });
        }

        private void OnGrandPrizeReceived(object? sender, string lifetimeKey)
        {
            _ = Application.Current?.Dispatcher.InvokeAsync(async () =>
            {
                string nickname = ResolveEffectiveNickname();

                _ = await _premiumService.ActivatePremiumKeyAsync(lifetimeKey, nickname);
                await _notificationService.ShowAsync(
                    LocalizationService.Instance.GetString("Loc_Chat_RaffleWinnerTitle"),
                    LocalizationService.Instance.GetString(
                        "Loc_Chat_RaffleWinnerDesc",
                        lifetimeKey
                    ),
                    ControlAppearance.Success
                );
            });
        }

        private void OnRaffleRouletteStarted(object? sender, RaffleRouletteEventArgs e)
        {
            _ = Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                RouletteSlots.Clear();
                foreach (RouletteSlot slot in e.Reel)
                {
                    RouletteSlots.Add(slot);
                }

                _activeRouletteEvent = e;
                RouletteHeaderText = e.IsTestSpin
                    ? "🧪 NORDKAPP ROULETTE - TEST SPIN"
                    : "🌌 NORDKAPP GRAND RAFFLE - LIVE DRAW";
                RouletteTotalTicketsText = $"🎟️ {e.TotalTickets} Total Tickets";
                RouletteWinnerBannerText = string.Empty;
                IsRouletteFinished = false;
                IsRouletteVisible = true;
                RouletteAnimationRequested?.Invoke(this, e);
            });
        }

        private RaffleRouletteEventArgs? _activeRouletteEvent;

        public bool CompleteRouletteSpin(RaffleRouletteEventArgs e)
        {
            if (!ReferenceEquals(_activeRouletteEvent, e) || !IsRouletteVisible)
            {
                return false;
            }

            string author = string.IsNullOrWhiteSpace(e.WinnerBadge)
                ? e.WinnerNickname
                : $"[{e.WinnerBadge}] {e.WinnerNickname}";
            RouletteWinnerBannerText = e.IsTestSpin
                ? $"🧪 TEST LANDED ON: {author} ({e.WinnerTickets} 🎟️)"
                : $"🏆 LIFETIME KEY WINNER: {author} ({e.WinnerTickets} 🎟️)!";
            IsRouletteFinished = true;
            return true;
        }
    }
}
