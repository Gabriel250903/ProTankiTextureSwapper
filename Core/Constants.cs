namespace TextureSwapper.Core
{
    public static class Constants
    {
        public const string AppName = "ProTanki Texture Swapper";
        public const string GameProcessName = "ProTanki";
        public const string HullsSkinsJson = "skins_hulls.json";
        public const string TurretsSkinsJson = "skins_turrets.json";
        public const string EquipmentTargetsJson = "equipment_targets.json";
        public const string SuppliesSkinsJson = "skins_supplies.json";
        public const string PaintsSkinsJson = "skins_paints.json";
        public const string AnimatedPaintsSkinsJson = "skins_animated_paints.json";
        public const string InGamePaintsJson = "ingame_paints.json";
        public const string ShotEffectsJson = "shot_effects.json";
        public const string BackupsDir = "Backups";
        public const string OriginalsDir = "Originals";
        public const string LogsDir = "Logs";
        public const string Html5AppDataDir = "ProTanki";
        public const string Html5IndexedDbDir = "IndexedDB";
        public const string Html5LevelDbDir = "https_play-protanki.com_0.indexeddb.leveldb";
        public const string Html5BlobDir = "https_play-protanki.com_0.indexeddb.blob";
        public const string Html5LocalInstallSubPath = @"Programs\protanki";
        public const string GitHubRawUrl =
            "https://raw.githubusercontent.com/Gabriel250903/ProTankiTextureSwapper/main";
        public const string GitHubApiUrl =
            "https://api.github.com/repos/Gabriel250903/ProTankiTextureSwapper";
        public const string TexturesZipFileName = "textures.zip";
        public const string TexturesManifestFileName = "textures_manifest.json";
        public const string TexturesVersionFileName = ".textures_version";
        public const string RequiredTexturesPackVersion = "6.0";
        public const string TexturesWorkerDownloadUrl =
            "https://textureswapper-gatekeeper.flytoxp.workers.dev/textures.zip";
        public const string TexturesWorkerManifestUrl =
            "https://textureswapper-gatekeeper.flytoxp.workers.dev/textures_manifest.json";
        public const string TexturesWorkerBaseUrl =
            "https://textureswapper-gatekeeper.flytoxp.workers.dev/textures";
        public const string TexturesLatestDownloadUrl =
            "https://github.com/Gabriel250903/ProTankiTextureSwapper/releases/latest/download/textures.zip";

        public static readonly string[] TexturesDownloadMirrors =
        [
            TexturesWorkerDownloadUrl,
            TexturesLatestDownloadUrl,
        ];
        public const string PublisherPublicKey =
            "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEPW3oT7Mz3IlRPzkQvJCqo/6BmmnifQipLjbAf54zrg2JaaPZrOdwy8oJR9kcsCHSEELCMLzbfcBoVSGgyVFeWQ==";
        public const string SpawnersSkinsJson = "skins_spawners.json";
        public const string GatekeeperWorkerUrl =
            "https://textureswapper-gatekeeper.flytoxp.workers.dev";
        public const string GatekeeperClientAppId = "ts-gk-84823a89d9c0c6d91365df8241ce7ba8";
        public const string PayhipBuyUrl = "https://payhip.com/b/qK0Ov";
        public const string DiscordInviteUrl = "https://discord.gg/3Bgs7Jd9xk";
        public const string DiscordContactUsername = "noizy3345";

        #region Shot Effect Targets (Grouped by Turret)

        // Firebird (795, 798, 799)
        public const string FirebirdMainBallTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzM2LzMyMDIzNTEwMzYxMjUyL2ltYWdlLnRhcmE=";
        public const string FirebirdBounceBallTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzM3LzMyMDIzNTEwMzYxNDA2L2ltYWdlLnRhcmE=";
        public const string FirebirdMuzzleConeTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMzLzMyMDIzNTEwMzYxMjA1L2ltYWdlLnRhcmE=";

        // Freeze (955, 956)
        public const string FreezeMainBallTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI3My8zMjAyMzUxMDM2MTY1NS9pbWFnZS50YXJh";
        public const string FreezeBounceBallTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI3NC8zMjAyMzUxMDM2MTcxNy9pbWFnZS50YXJh";

        // Hammer (774-778, rev2: 15284-15287)
        public const string HammerShotAcrossTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzEwLzMyMDI1NDM2MjUyMjYwL2ltYWdlLnRhcmE=";
        public const string HammerShotAcrossRev2Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC83My8yNjUvMzIwMjU0MzYyNTIzMDEvaW1hZ2UudGFyYQ==";
        public const string HammerShotAlongTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzcvMzIwMjU0MzYyNzU0MTYvaW1hZ2UudGFyYQ==";
        public const string HammerShotAlongRev2Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC83My8yNjYvMC9pbWFnZS50YXJh";
        public const string HammerSmokeTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzYvMzIwMjM1MTAzNjA0NzQvaW1hZ2UudGFyYQ==";
        public const string HammerPelletTrailImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzEyLzMyMDI1NDM2MjI0NDM3L2ltYWdlLmpwZw==";
        public const string HammerPelletTrailImageRev2Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC83My8yNjQvMzIwMjU0MzYyMjQ0NjMvaW1hZ2UuanBn";
        public const string HammerSparkleTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzExLzMyMDI1NDM2MzA3MTU0L2ltYWdlLmpwZw==";
        public const string HammerSparkleRev2Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC83My8yNjcvMzIwMjU0MzYzMDcyMTMvaW1hZ2UuanBn";

        // Isida (958, 959, 961, 962, 970, 972, 975)
        public const string IsidaDamageBallTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI3Ni8zMjAyMzUxMDM2MjAxNS9pbWFnZS50YXJh";
        public const string IsidaDamageBeamImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI3Ny8zMjAyMzUxMDM2MjEwMy9pbWFnZS5qcGc=";
        public const string IsidaDamageBeamAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI3Ny8zMjAyMzUxMDM2MjEwMy9hbHBoYS5qcGc=";
        public const string IsidaHealBallTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMwMS8zMjAyMzUxMDM2MjEyNC9pbWFnZS50YXJh";
        public const string IsidaHealBeamImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMwMi8zMjAyMzUxMDM2MjIxNC9pbWFnZS5qcGc=";
        public const string IsidaHealBeamAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMwMi8zMjAyMzUxMDM2MjIxNC9hbHBoYS5qcGc=";
        public const string IsidaDamageImpactTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMxMi8zMjAyMzUxMDM2MjM3NS9pbWFnZS50YXJh";
        public const string IsidaDamageFlareTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMxNC8zMjAyMzUxMDM2MjQ0My9pbWFnZS50YXJh";
        public const string IsidaHealShaftImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMxNy8zMjAyMzUxMDM2MjUwMS9pbWFnZS5qcGc=";
        public const string IsidaHealShaftAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMxNy8zMjAyMzUxMDM2MjUwMS9hbHBoYS5qcGc=";

        // Railgun (787, 788, 789, 792, 794, 796 + legacy paths)
        public const string RailgunCharge1Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI0LzMyMDIzNTEwMzYxMDc0L2ltYWdlLmpwZw==";
        public const string RailgunCharge1AlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI0LzMyMDIzNTEwMzYxMDc0L2FscGhhLmpwZw==";
        public const string RailgunCharge2Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI1LzMyMDIzNTEwMzYxMTEwL2ltYWdlLmpwZw==";
        public const string RailgunCharge2AlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI1LzMyMDIzNTEwMzYxMTEwL2FscGhhLmpwZw==";
        public const string RailgunChargeSphereTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzIzLzMyMDIzNTEwMzYxMDYwL2ltYWdlLmpwZw==";
        public const string RailgunChargeSphereAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzIzLzMyMDIzNTEwMzYxMDYwL2FscGhhLmpwZw==";
        public const string RailgunBeamCoreTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzM0LzMyMDIzNTEwMzYxMjMwL2ltYWdlLmpwZw==";
        public const string RailgunBeamCoreAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzM0LzMyMDIzNTEwMzYxMjMwL2FscGhhLmpwZw==";
        public const string RailgunBeamSpiralTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMyLzMyMDIzNTEwMzYxMTc0L2ltYWdlLmpwZw==";
        public const string RailgunBeamSpiralAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMyLzMyMDIzNTEwMzYxMTc0L2FscGhhLmpwZw==";
        public const string RailgunPowTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMwLzAvaW1hZ2UudGFyYQ==";
        public const string RailgunLegacyCharge1Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI0LzMxNDY0MTQzMDExNzAxL2ltYWdlLmpwZw==";
        public const string RailgunLegacyCharge2Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI1LzMxNDY0MTQzMDExNzM2L2ltYWdlLmpwZw==";
        public const string RailgunLegacyChargeSphereTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzIzLzMxNDY0MTQzMDExNjQzL2ltYWdlLmpwZw==";
        public const string RailgunLegacyBeamCoreTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzM0LzMxNDY0MTQzMDEyMjQyL2ltYWdlLmpwZw==";
        public const string RailgunLegacyBeamSpiralTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzMyLzMxNDY0MTQzMDEyMTQyL2ltYWdlLmpwZw==";

        // Ricochet (675, 676, 677, 761, 762)
        public const string RicochetMainBallTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzI0NS8zMjAyMzUxMDM1Njc3Mi9pbWFnZS50YXJh";
        public const string RicochetBounceBallTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzI0NC8zMjAyMzUxMDM1NjYyNy9pbWFnZS50YXJh";
        public const string RicochetSparksTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzI0My8zMjAyMzUxMDM1NjU2NS9pbWFnZS50YXJh";
        public const string RicochetMuzzleFlashImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzM3MS8wL2ltYWdlLmpwZw==";
        public const string RicochetMuzzleFlashAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzM3MS8wL2FscGhhLmpwZw==";
        public const string RicochetTailTrailImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzM3Mi8wL2ltYWdlLmpwZw==";
        public const string RicochetTailTrailAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzM3Mi8wL2FscGhhLmpwZw==";

        // Shaft (784, 785, 786, 790, 791, 797)
        public const string ShaftBurstTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzIwLzMyMDIzNTEwMzYwNzc2L2ltYWdlLnRhcmE=";
        public const string ShaftTrailImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzIxLzMyMDIzNTEwMzYxMDM2L2ltYWdlLmpwZw==";
        public const string ShaftTrailAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzIxLzMyMDIzNTEwMzYxMDM2L2FscGhhLmpwZw==";
        public const string ShaftMuzzleSmokeImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzIyLzMyMDIzNTEwMzYxMDUxL2ltYWdlLmpwZw==";
        public const string ShaftMuzzleSmokeAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzIyLzMyMDIzNTEwMzYxMDUxL2FscGhhLmpwZw==";
        public const string ShaftLaserDotImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI2LzMyMDIzNTEwMzYxMTIzL2ltYWdlLmpwZw==";
        public const string ShaftLaserDotAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI2LzMyMDIzNTEwMzYxMTIzL2FscGhhLmpwZw==";
        public const string ShaftMuzzleFlashTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzI3LzMyMDIzNTEwMzYxMTI3L2ltYWdlLnRhcmE=";
        public const string ShaftImpactTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzM1LzMyMDIzNTEwMzYxMjM1L2ltYWdlLnRhcmE=";

        // Smoky (671, 672, 673, 674)
        public const string SmokyMuzzleFlashTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzIzNy8zMjAyMzUxMDM1NjM1Ny9pbWFnZS50YXJh";
        public const string SmokyCriticalHit1Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzI0MC8zMjAyMzUxMDM1NjQxNy9pbWFnZS50YXJh";
        public const string SmokyCriticalHit2Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzI0MS8zMjAyMzUxMDM1NjQ2MS9pbWFnZS50YXJh";
        public const string SmokyCriticalHit3Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzI0Mi8zMjAyMzUxMDM1NjUyMy9pbWFnZS50YXJh";

        // Thunder (1103, 1104, 1115-1117, 1120, 1122-1125, 1127, 1128, 1130-1133, 1135)
        public const string ThunderExplosionMainTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzEzMy8zMjAyMzUxMDM2NDAxMi9pbWFnZS50YXJh";
        public const string ThunderExplosionSmokeTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzEzNC8zMjAyMzUxMDM2NDE2MC9pbWFnZS50YXJh";
        public const string ThunderExplosionRingTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzEzNS8zMjAyMzUxMDM2NDIxNy9pbWFnZS50YXJh";
        public const string ThunderExplosionVar1Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE0Mi8zMjAyMzUxMDM2NDI3My9pbWFnZS50YXJh";
        public const string ThunderExplosionVar2Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE0My8zMjAyMzUxMDM2NDQzMC9pbWFnZS50YXJh";
        public const string ThunderExplosionVar3Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE0NC8zMjAyMzUxMDM2NDU2NS9pbWFnZS50YXJh";
        public const string ThunderExplosionVar4Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE0NS8zMjAyMzUxMDM2NDcyNy9pbWFnZS50YXJh";
        public const string ThunderExplosionVar5Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE1Mi8zMjAyMzUxMDM2NTExMC9pbWFnZS50YXJh";
        public const string ThunderExplosionVar6Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE1My8zMjAyMzUxMDM2NTI0NS9pbWFnZS50YXJh";
        public const string ThunderExplosionVar7Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE1NC8zMjAyMzUxMDM2NTQwMS9pbWFnZS50YXJh";
        public const string ThunderExplosionVar8Target =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE1NS8zMjAyMzUxMDM2NTU0NC9pbWFnZS50YXJh";
        public const string ThunderProjectileShaftImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzExNy8zMjAyMzUxMDM2MzY3NC9pbWFnZS5qcGc=";
        public const string ThunderProjectileShaftAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzExNy8zMjAyMzUxMDM2MzY3NC9hbHBoYS5qcGc=";
        public const string ThunderProjectileHeadImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzEyMC8zMjAyMzUxMDM2MzcwNC9pbWFnZS5qcGc=";
        public const string ThunderProjectileHeadAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzEyMC8zMjAyMzUxMDM2MzcwNC9hbHBoYS5qcGc=";
        public const string ThunderShockwaveImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE0MC8zMjAyMzUxMDM2NDI1NS9pbWFnZS5qcGc=";
        public const string ThunderShockwaveAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE0MC8zMjAyMzUxMDM2NDI1NS9hbHBoYS5qcGc=";
        public const string ThunderMuzzleFlashImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE0Ny8zMjAyMzUxMDM2NTA2MS9pbWFnZS5qcGc=";
        public const string ThunderMuzzleFlashAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE0Ny8zMjAyMzUxMDM2NTA2MS9hbHBoYS5qcGc=";
        public const string ThunderShockwave2ImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE1MC8zMjAyMzUxMDM2NTA3MS9pbWFnZS5qcGc=";
        public const string ThunderShockwave2AlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE1MC8zMjAyMzUxMDM2NTA3MS9hbHBoYS5qcGc=";
        public const string ThunderMuzzleFlashVarImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE1Ny8zMjAyMzUxMDM2NTcxMi9pbWFnZS5qcGc=";
        public const string ThunderMuzzleFlashVarAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC80LzE1Ny8zMjAyMzUxMDM2NTcxMi9hbHBoYS5qcGc=";

        // Twins (765, 767, 769)
        public const string TwinsMainBallTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzM3NS8zMjAyMzUxMDM2MDIyNS9pbWFnZS50YXJh";
        public const string TwinsBounceBallTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzEvMzIwMjM1MTAzNjA0MDIvaW1hZ2UudGFyYQ==";
        public const string TwinsMuzzleFlashImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzM3Ny8wL2ltYWdlLmpwZw==";
        public const string TwinsMuzzleFlashAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzM3Ny8wL2FscGhhLmpwZw==";

        // Vulcan (779-783, 801)
        public const string VulcanTracersTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzQxLzMyMDIzNTEwMzYxNTY2L2ltYWdlLnRhcmE=";
        public const string VulcanMuzzleBurstTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzE0LzMyMDIzNTEwMzYwNjI3L2ltYWdlLnRhcmE=";
        public const string VulcanMuzzleFlameTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzE1LzMyMDIzNTEwMzYwNjY3L2ltYWdlLnRhcmE=";
        public const string VulcanSmokePuffTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzE2LzMyMDIzNTEwMzYwNzI2L2ltYWdlLnRhcmE=";
        public const string VulcanSmokeCloudTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzEzLzMyMDIzNTEwMzYwNjEyL2ltYWdlLnRhcmE=";
        public const string VulcanOverheatTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8zLzE3LzMyMDI1NDM2MzA3MTU3L2ltYWdlLnRhcmE=";

        // Dust & Other Effects (661, 662, 666, 667, 669, 670)
        public const string DustMoundTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzIyNS8zMjAyMzUxMDM1NjA3MS9pbWFnZS50YXJh";
        public const string DustSmokeTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzIyNi8zMjAyMzUxMDM1NjIyMy9pbWFnZS50YXJh";
        public const string DustSmokeParticleImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzIzMi8zMjAyMzUxMDM1NjMxNS9pbWFnZS5qcGc=";
        public const string DustSmokeParticleAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzIzMi8zMjAyMzUxMDM1NjMxNS9hbHBoYS5qcGc=";
        public const string DustPuffImageTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzIzMy8zMjAyMzUxMDM1NjMyNC9pbWFnZS5qcGc=";
        public const string DustPuffAlphaTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzIzMy8zMjAyMzUxMDM1NjMyNC9hbHBoYS5qcGc=";
        public const string DustTracerTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzIzNS8zMjAyMzUxMDM1NjM0MS9pbWFnZS50YXJh";
        public const string DustTrailTarget =
            "aHR0cDovLzE0Ni41OS4xMTAuMTAzLzAvMC8yLzIzNi8zMjAyMzUxMDM1NjM1MC9pbWFnZS50YXJh";

        #endregion

        public static readonly string[] AllowedShaderHotkeys =
        [
            "F8",
            "F7",
            "F9",
            "F10",
            "Insert",
            "Home",
            "End",
        ];

        private static readonly HashSet<string> ModifierOnlyKeyCodes = new(
            StringComparer.OrdinalIgnoreCase
        )
        {
            "ControlLeft",
            "ControlRight",
            "ShiftLeft",
            "ShiftRight",
            "AltLeft",
            "AltRight",
            "MetaLeft",
            "MetaRight",
            "Escape",
        };

        public static bool IsValidShaderHotkey(string? hotkey)
        {
            if (string.IsNullOrWhiteSpace(hotkey))
            {
                return false;
            }

            string trimmed = hotkey.Trim();
            if (trimmed.Length > 32 || ModifierOnlyKeyCodes.Contains(trimmed))
            {
                return false;
            }

            foreach (char ch in trimmed)
            {
                if (!char.IsAsciiLetterOrDigit(ch))
                {
                    return false;
                }
            }

            return true;
        }

        public static string NormalizeShaderHotkey(string? hotkey)
        {
            if (!IsValidShaderHotkey(hotkey))
            {
                return "F8";
            }

            string trimmed = hotkey!.Trim();
            foreach (string allowed in AllowedShaderHotkeys)
            {
                if (string.Equals(allowed, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return allowed;
                }
            }

            return trimmed;
        }
    }
}
