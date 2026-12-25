using Wpf.Ui.Appearance;

namespace TextureSwapper.Core.Models
{
    public class AppSettings
    {
        public string Language { get; set; } = string.Empty;
        public ApplicationTheme Theme { get; set; } = ApplicationTheme.Dark;
        public int MaxBackupRetentionDays { get; set; } = 30;
        public string LastCheckedTime { get; set; } = "Never";
        public string LastUpdateStatus { get; set; } = "Idle";
        public string? CustomHtml5CachePath { get; set; }
        public string? LastSelectedCategory { get; set; }
        public string? LastSelectedItemName { get; set; }
        public string LastSelectedGarageTier { get; set; } = "M3";
        public double UIScale { get; set; } = 1.0;
        public bool IsPremiumUnlocked { get; set; }
        public string PremiumLicenseKey { get; set; } = string.Empty;
        public string PremiumActivationSignature { get; set; } = string.Empty;
        public string UserNickname { get; set; } = string.Empty;
        public string PremiumExpiresAtUtc { get; set; } = string.Empty;
        public string LastVerifiedUtc { get; set; } = string.Empty;
        public string SavedAdminSecretEncrypted { get; set; } = string.Empty;
        public bool RememberAdminPassword { get; set; } = true;
        public bool SkipRemoteTargetSync { get; set; } = true;
        public bool IsTrialLicense { get; set; } = false;
        public bool HasClaimedTrial { get; set; } = false;
        public bool ForceSeasonalPreview { get; set; } = false;
        public bool EnableSeasonalSound { get; set; } = true;
        public bool IsSeasonalThemeSelected { get; set; } = false;
        public bool EnableSeasonalRandomAudio { get; set; } = true;
        public bool EnableSeasonalAtmosphereAnimation { get; set; } = true;
        public bool EnableSeasonalCustomFont { get; set; } = true;
        public bool EnableSeasonalAppLogo { get; set; } = true;

        public string PreferredTextureMirror { get; set; } = "Cloudflare";
        public bool EnableProTankiPack { get; set; } = false;
        public string ProTankiPackHotkey
        {
            get;
            set => field = Constants.NormalizeShaderHotkey(value);
        } = "F8";
        public bool EnableSkinAnimations { get; set; } = false;
        public string SkinAnimMenuHotkey
        {
            get;
            set => field = Constants.NormalizeShaderHotkey(value);
        } = "F9";
        public bool DisableThematicGold { get; set; } = false;
        public string SelectedMapAmbientTrackId { get; set; } = string.Empty;
        public bool EnablePackLogListener { get; set; } = false;
        public string PackIpcToken { get; set; } = string.Empty;
        public string ShotDynamicLightingMode { get; set; } = "Matched";
        public bool SwapPaintGaragePreview { get; set; } = true;
        public bool HideOtherPlayersSkinsHtml5 { get; set; } = false;
        public bool HideOtherPlayersShotEffectsHtml5 { get; set; } = false;
        public bool MouseControlsWithoutFullscreenHtml5 { get; set; } = false;
        public bool EnableTabRebindHtml5 { get; set; } = false;
        public string TabRebindKeyHtml5
        {
            get;
            set => field = Constants.NormalizeTabRebindKey(value);
        } = "CapsLock";
        public Dictionary<string, Html5TurretLightOverride> ActiveHtml5ShotLighting { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);

        public bool LastKnownBanActive { get; set; }
        public bool LastKnownBanIsTemporary { get; set; }
        public string LastKnownBanReason { get; set; } = string.Empty;
        public string LastKnownBanExpiresAtUtc { get; set; } = string.Empty;
        public string LastKnownBanScope { get; set; } = string.Empty;
    }
}
