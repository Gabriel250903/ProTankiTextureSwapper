# TextureSwapper
[![.NET 10.0](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20(64--bit)-0078D6?logo=windows)](https://microsoft.com/windows)
[![Discord](https://img.shields.io/badge/Discord-Join%20Community-5865F2?logo=discord&logoColor=white)](https://discord.gg/3Bgs7Jd9xk)
[![Release](https://img.shields.io/badge/Release-v6.5-success)](https://github.com/Gabriel250903/ProTankiTextureSwapper/releases)

A client-side texture, skin, paint, and WebGL2 visual overhaul manager for the ProTanki **HTML5** client. TextureSwapper lets you swap hull skins, turret models, shot effects, animated and custom paints, supply boxes, parachutes, and map props—plus unlock real-time shaders, dynamic weather, and 3D skin animations—without touching game executables.

---

## Features

- **HTML5-Only Client Support**: Automatically detects `%APPDATA%\ProTanki` IndexedDB & cache paths with delta texture updates and safe clean backups (legacy Flash support removed).
- **ProTanki Pack v6.5 (HTML5)**: Real-time WebGL2 shaders and atmospheric effects—Bloom, Depth of Field, Color Grading, Sun Rays, Rain & Snow, wet puddle reflections, tank tracks, custom skyboxes, **Team Voice Chat** (with local AI noise suppression), **Loadout Manager**, **Battle Auto-Equip Rules**, **Favorite Paints & Search**, **Classic Supply Bar & Tank Icons**, **Performance HUD & Auto-Quality**, **Battle History** (with `AS`/`HBD` modes, Gold Box tracking, equipment swap log & reward breakdown), **Chat Translator** (improved RU/UK detection), **Profile Viewer**, **Battle List Sort & Filter**, **Battle Create Presets**, **Battle Link Copy**, **Automation**, **Hide Other Players' Skins / Shot Effects**, **Mouse Controls Without Fullscreen**, and a **Full EN / RU / UK Pack Language Switcher** (toggleable in-game via `F8`).
  - *Premium Only*: **Battle Replays** — record HTML5 battles, watch replays in-game, and export videos (`VIDEO` 1x live capture or `CONVERT` offline rendering at 30–360 FPS up to 2K/4K with game audio).
  - *Coming Soon*: **Supply Timers** and live in-game **Texture Swapper** are locked and marked *Coming Soon* in the `F8` menu while they are being finalized.
- **M0 / M1 / M2 / M3 Tier Support & Dynamic Shot Lighting (HTML5)**: Swap Legacy (all hulls & turrets) and XT skins across M0, M1, M2, and M3 tiers in the Garage, and dynamically match turret muzzle flashes and shot lighting to your custom Shot Effects.
- **3D Skin Animations & FX (HTML5)**: Bring supported models like Isida Demonic, Hammer SP/IC, Hunter Demonic, Smoky VT, and Twins TX to life with moving 3D parts, animated barrels, covers, gears, and expanded **DC FX shader controls** (Hue, Glow, Flow Speed) via the `F9` menu.
- **Hulls & Turrets**: Swap default models with Legacy (M0–M3), Prime, XT (M0–M3), XT HD, Demonic (DC, including Firebird DC Old & Firebird DC Old on XT), LC, SP, Tanki X, and free DK skins (**Hornet DK** & **Viking DK**).
- **Custom & Animated Paints + Garage Previews**: Swap custom textures onto in-game paints with updated Garage preview icons (toggleable), and enjoy smooth multi-frame animated paints including the **Noizy Paints** collection (Void Rift, Event Horizon, Liquid Chrome, Aurora Ribbon, Irbis 2.0, Emerald 2.0, Tiger 2.0, Matrix 2.0, Silk, Eclipse, and more).
- **Classic 2010 Shot Effects**: Authentic old visual presets for Railgun, Isida, Firebird, Freeze, and Twins.
- **Shot Effects & Dust Editors**: Custom colors, hues, contrast, lasers, flames, and dust particles for all turrets.
- **Props & Parachutes**: Edit map props, buildings, terrain textures, skyboxes, and supply drop parachutes.
- **Supplies & Gold Boxes**: Holiday gold boxes (2011–2023), new supply boxes, and LC flag pedestals with target selection dialogs.
- **Seasonal Experience**: Dynamic seasonal visual themes and ambient audio tailored to holidays throughout the year.
- **Safe Backups**: Automatic backups preserve your original HTML5 game files so you never lose the clean models.
- **Multi-language**: Full English, Russian, and Ukrainian translations built in.

---

## Requirements

- Windows 10 / 11 (64-bit)
- [.NET 10.0 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- Official ProTanki HTML5 Client

---

## How to Use

1. Download and run the latest `TextureSwapper_Setup.exe` from [Releases](https://github.com/Gabriel250903/ProTankiTextureSwapper/releases).
2. Open Settings to verify your auto-detected ProTanki HTML5 cache directory (or browse to it manually).
3. Equip the items you want to swap in ProTanki at least once so the game caches them.
4. **Close ProTanki completely** before swapping.
5. Open TextureSwapper, pick your skins, paints, and ProTanki Pack options, and click **Apply Selected**.
6. Launch the game and play. *(Press `F8` for the ProTanki Pack overlay or `F9` for 3D Skin Animations.)*

*To revert back to original game textures, click **Restore Originals** inside the **Backup History** tab.*

---

## Premium & Free Trial

TextureSwapper is free for everyone—including free Hull & Turret skins (plus Hornet DK & Viking DK), custom static Paint swapping, ProTanki Pack, and safe backups—with an optional **Lifetime Premium** license to unlock **Battle Replays** (recording, playback & 30–360 FPS / 4K video export), **3D Skin Animations**, the **full Animated Paints library**, exclusive high-tier skins (Tanki X, XT HD, Demonic), and advanced editors (**Shot Effects & Classic 2010 presets, Props Editor, Dust Editor, and Parachute Editor**).

- **Free Trial**: Activate a free 3-day trial directly inside **Settings** in the app with no card or commitment required.
- **Lifetime License (€10 one-time)**:
  - **[Gumroad Store](https://flytoxp.gumroad.com/l/mfdjom)**: Automated instant delivery via Card or PayPal *(includes regional VAT/taxes)*.
  - **Discord Direct**: Join the [Discord Server](https://discord.gg/3Bgs7Jd9xk) and DM **`noizy3345`** to discuss the details.

---

## Community & Support

- **Discord**: [discord.gg/3Bgs7Jd9xk](https://discord.gg/3Bgs7Jd9xk)
- **Direct Contact**: `noizy3345` on Discord

---

## Disclaimer

TextureSwapper modifies local client cache files only. All visual changes are 100% client-side and only visible on your machine. Not affiliated with ProTanki.
