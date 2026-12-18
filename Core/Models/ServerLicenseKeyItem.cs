using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace TextureSwapper.Core.Models
{
    public class ServerLicenseKeyItem : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public string LicenseKey
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                }
            }
        } = string.Empty;

        public string Nickname
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CanUnbind));
                }
            }
        } = string.Empty;

        public string Hwid
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CanUnbind));
                }
            }
        } = string.Empty;

        public string Status
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CanUnbind));
                    OnPropertyChanged(nameof(IsActive));
                    OnPropertyChanged(nameof(IsInactive));
                    OnPropertyChanged(nameof(IsRevoked));
                    OnPropertyChanged(nameof(IsExpired));
                }
            }
        } = "Inactive";

        public string ExpiresAt
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FormattedExpires));
                }
            }
        } = string.Empty;

        public bool IsTrial
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsShared
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(HasSharedBadge));
                    OnPropertyChanged(nameof(SharedBadgeText));
                }
            }
        }

        public List<string> AllowedPlatforms
        {
            get;
            set
            {
                field = value ?? [];
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSharedBadge));
                OnPropertyChanged(nameof(SharedBadgeText));
            }
        } = [];

        public bool HasSharedBadge => IsShared || AllowedPlatforms.Count > 0;

        public string SharedBadgeText
        {
            get
            {
                if (!IsShared && AllowedPlatforms.Count == 0)
                {
                    return string.Empty;
                }
                string plat =
                    AllowedPlatforms.Count > 0
                        ? string.Join(", ", AllowedPlatforms)
                        : "all platforms";
                return IsShared ? $"Shared · {plat}" : plat;
            }
        }

        public bool IsActive =>
            Status.Equals("Active", StringComparison.OrdinalIgnoreCase)
            || Status.Equals("Activated", StringComparison.OrdinalIgnoreCase);

        public bool IsInactive => Status.Equals("Inactive", StringComparison.OrdinalIgnoreCase);

        public bool IsRevoked => Status.Equals("Revoked", StringComparison.OrdinalIgnoreCase);

        public bool IsExpired => Status.Equals("Expired", StringComparison.OrdinalIgnoreCase);

        public string FormattedExpires
        {
            get
            {
                if (string.IsNullOrWhiteSpace(ExpiresAt))
                {
                    return "—";
                }

                if (
                    DateTime.TryParse(
                        ExpiresAt,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                        out DateTime expUtc
                    )
                )
                {
                    TimeSpan rem = expUtc - DateTime.UtcNow;
                    string remStr =
                        rem.TotalSeconds > 0
                            ? (
                                rem.TotalDays >= 1
                                    ? $" ({(int)rem.TotalDays}d left)"
                                    : $" ({(int)rem.TotalHours}h left)"
                            )
                            : " (Expired)";
                    return $"{expUtc.ToLocalTime():yyyy-MM-dd}{remStr}";
                }
                return ExpiresAt;
            }
        }

        public bool CanUnbind =>
            !string.IsNullOrWhiteSpace(Hwid)
            && (
                Status.Equals("Activated", StringComparison.OrdinalIgnoreCase)
                || Status.Equals("Active", StringComparison.OrdinalIgnoreCase)
            );
    }

    public class ServerKeysListResponse
    {
        public bool Success { get; set; }
        public List<ServerLicenseKeyItem> Keys { get; set; } = [];
    }
}
