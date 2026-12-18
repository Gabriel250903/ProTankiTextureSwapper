using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace TextureSwapper.Core.Models
{
    public class AdminDeviceItem : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        [JsonPropertyName("hwid")]
        public string Hwid
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(ShortHwid));
                }
            }
        } = string.Empty;

        [JsonPropertyName("first_seen")]
        public string FirstSeen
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

        [JsonPropertyName("last_seen")]
        public string LastSeen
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

        [JsonPropertyName("ip")]
        public string IpAddress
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

        [JsonPropertyName("is_banned")]
        public bool IsBanned
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(StatusDisplay));
                    OnPropertyChanged(nameof(IsPermanentBan));
                    OnPropertyChanged(nameof(FormattedBanExpires));
                }
            }
        }

        [JsonPropertyName("ban_scope")]
        public string BanScope
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(BanScopeDisplay));
                }
            }
        } = string.Empty;

        [JsonPropertyName("license_key_short")]
        public string LicenseKeyShort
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

        [JsonPropertyName("is_ip_banned")]
        public bool IsIpBanned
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

        public string BanScopeDisplay =>
            BanScope switch
            {
                "license" => "License",
                "ip" => "IP",
                "device" => "Device",
                _ => string.Empty,
            };

        [JsonPropertyName("ban_reason")]
        public string BanReason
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

        [JsonPropertyName("is_temp_ban")]
        public bool IsTempBan
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(StatusDisplay));
                    OnPropertyChanged(nameof(IsPermanentBan));
                    OnPropertyChanged(nameof(FormattedBanExpires));
                }
            }
        }

        [JsonPropertyName("ban_expires_at")]
        public string BanExpiresAt
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(StatusDisplay));
                    OnPropertyChanged(nameof(FormattedBanExpires));
                }
            }
        } = string.Empty;

        [JsonPropertyName("is_trial")]
        public bool IsTrial
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(UserDisplay));
                }
            }
        }

        [JsonPropertyName("nickname")]
        public string Nickname
        {
            get
            {
                if (!string.IsNullOrEmpty(field))
                {
                    return field;
                }

                if (!string.IsNullOrEmpty(IpAddress))
                {
                    if (IpAddress.StartsWith("Trial: ", StringComparison.OrdinalIgnoreCase))
                    {
                        return IpAddress[7..].Trim();
                    }

                    if (IpAddress.StartsWith("User: ", StringComparison.OrdinalIgnoreCase))
                    {
                        return IpAddress[6..].Trim();
                    }
                }
                return string.Empty;
            }
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(UserDisplay));
                }
            }
        } = string.Empty;

        [JsonPropertyName("license_key")]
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

        [JsonPropertyName("tier")]
        public string Tier
        {
            get =>
                !string.IsNullOrEmpty(field) ? field
                : IsTrial
                || (
                    !string.IsNullOrEmpty(IpAddress)
                    && IpAddress.StartsWith("Trial:", StringComparison.OrdinalIgnoreCase)
                )
                    ? "3-Day Free Trial"
                : !string.IsNullOrEmpty(IpAddress)
                && IpAddress.StartsWith("User:", StringComparison.OrdinalIgnoreCase)
                    ? "Lifetime Supporter"
                : string.Equals(LastSeen, "Free User", StringComparison.OrdinalIgnoreCase)
                || string.Equals(IpAddress, "Free User", StringComparison.OrdinalIgnoreCase)
                    ? "Free User"
                : "Free User";
            set
            {
                if (field != value)
                {
                    field = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(UserDisplay));
                }
            }
        } = string.Empty;

        [JsonPropertyName("location")]
        public string Location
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

        [JsonIgnore]
        public string DisplayIpAddress =>
            string.IsNullOrWhiteSpace(IpAddress)
            || IpAddress.StartsWith("User:", StringComparison.OrdinalIgnoreCase)
            || IpAddress.StartsWith("Trial:", StringComparison.OrdinalIgnoreCase)
            || IpAddress.Equals("Free User", StringComparison.OrdinalIgnoreCase)
            || IpAddress.Equals("Banned Device", StringComparison.OrdinalIgnoreCase)
                ? "Unknown"
                : IpAddress;

        [JsonIgnore]
        public string DisplayLastSeen =>
            string.IsNullOrWhiteSpace(LastSeen)
            || LastSeen.Equals("Free User", StringComparison.OrdinalIgnoreCase)
            || LastSeen.Equals("Active", StringComparison.OrdinalIgnoreCase)
            || LastSeen.Equals("Banned", StringComparison.OrdinalIgnoreCase)
            || LastSeen.StartsWith("Expires:", StringComparison.OrdinalIgnoreCase)
            || LastSeen.StartsWith("Ban Exp:", StringComparison.OrdinalIgnoreCase)
                ? !string.IsNullOrWhiteSpace(FirstSeen)
                && DateTime.TryParse(
                    FirstSeen,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out DateTime fsUtc
                )
                    ? FormatTimestamp(fsUtc)
                    : "Recent"
                : DateTime.TryParse(
                    LastSeen,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out DateTime dtUtc
                )
                    ? FormatTimestamp(dtUtc)
                    : LastSeen;

        [JsonIgnore]
        public string UserDisplay
        {
            get
            {
                string nick = Nickname;
                string t = Tier;
                return !string.IsNullOrWhiteSpace(nick) ? $"{nick} • {t}" : t;
            }
        }

        private static string FormatTimestamp(DateTime utc)
        {
            TimeSpan elapsed = DateTime.UtcNow - utc;
            return elapsed.TotalMinutes < 1 ? "Just now"
                : elapsed.TotalMinutes < 60 ? $"{(int)elapsed.TotalMinutes}m ago"
                : elapsed.TotalHours < 24 ? $"{(int)elapsed.TotalHours}h ago"
                : elapsed.TotalDays < 7 ? $"{(int)elapsed.TotalDays}d ago"
                : utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        }

        [JsonIgnore]
        public string ShortHwid =>
            string.IsNullOrEmpty(Hwid) || Hwid.Length < 16 ? Hwid : $"{Hwid[..8]}...{Hwid[^8..]}";

        [JsonIgnore]
        public bool IsPermanentBan => IsBanned && !IsTempBan;

        [JsonIgnore]
        public string FormattedBanExpires
        {
            get
            {
                if (!IsTempBan || string.IsNullOrWhiteSpace(BanExpiresAt))
                {
                    return string.Empty;
                }

                if (
                    DateTime.TryParse(
                        BanExpiresAt,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                        out DateTime expUtc
                    )
                )
                {
                    DateTime localExp = expUtc.ToLocalTime();
                    TimeSpan rem = expUtc - DateTime.UtcNow;
                    string remStr =
                        rem.TotalSeconds > 0
                            ? (
                                rem.TotalDays >= 1
                                    ? $" ({(int)rem.TotalDays}d {rem.Hours}h remaining)"
                                    : $" ({(int)rem.TotalHours}h remaining)"
                            )
                            : " (Expired)";
                    return $"{localExp:yyyy-MM-dd HH:mm}{remStr}";
                }
                return BanExpiresAt;
            }
        }

        [JsonIgnore]
        public string StatusDisplay
        {
            get
            {
                if (!IsBanned)
                {
                    return "Active";
                }

                if (IsTempBan)
                {
                    if (
                        DateTime.TryParse(
                            BanExpiresAt,
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                            out DateTime expUtc
                        )
                    )
                    {
                        TimeSpan remaining = expUtc - DateTime.UtcNow;
                        return remaining.TotalSeconds <= 0 ? "Temp Ban (Expired)"
                            : remaining.TotalDays >= 1
                                ? $"Temp Ban ({(int)remaining.TotalDays}d {remaining.Hours}h left)"
                            : remaining.TotalHours >= 1
                                ? $"Temp Ban ({(int)remaining.TotalHours}h left)"
                            : $"Temp Ban ({(int)remaining.TotalMinutes}m left)";
                    }
                    return "Temp Banned";
                }
                return "Permanently Banned";
            }
        }
    }
}
