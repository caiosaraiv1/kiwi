namespace Kiwi.Detection;

/// <summary>
/// Games played online or protected by a client anti-cheat, which the app measures only if the user asks.
/// Red Dead Redemption 2 is left out on purpose: story mode and Red Dead Online share RDR2.exe.
/// </summary>
internal static class OnlineGames
{
    // The value, when present, is the start of a folder name that the path must have, because the file name
    // alone is too generic.
    private static readonly Dictionary<string, string?> Executables = new(StringComparer.OrdinalIgnoreCase)
    {
        // Riot (Vanguard)
        ["VALORANT-Win64-Shipping.exe"] = null,      // VALORANT
        ["League of Legends.exe"] = null,            // League of Legends, Teamfight Tactics
        ["TFTClient-Win64-Shipping.exe"] = null,     // Teamfight Tactics
        ["TFTClient.exe"] = null,                    // Teamfight Tactics
        ["Lion-Win64-Shipping.exe"] = null,          // 2XKO
        ["LoR.exe"] = null,                          // Legends of Runeterra

        // Shooters
        ["cs2.exe"] = null,                          // Counter-Strike 2
        ["csgo.exe"] = null,                         // Counter-Strike: Global Offensive
        ["Overwatch.exe"] = null,                    // Overwatch
        ["FortniteClient-Win64-Shipping.exe"] = null, // Fortnite
        ["r5apex.exe"] = null,                       // Apex Legends
        ["r5apex_dx12.exe"] = null,                  // Apex Legends
        ["RainbowSix.exe"] = null,                   // Rainbow Six Siege
        ["RainbowSix_Vulkan.exe"] = null,            // Rainbow Six Siege
        ["RainbowSixGame.exe"] = null,               // Rainbow Six Siege
        ["TslGame.exe"] = null,                      // PUBG
        ["cod.exe"] = null,                          // Call of Duty, Warzone
        ["cod22-cod.exe"] = null,                    // Call of Duty: Modern Warfare II
        ["cod23-cod.exe"] = null,                    // Call of Duty: Modern Warfare III
        ["cod25-cod.exe"] = null,                    // Call of Duty: Black Ops 7
        ["cod26-cod.exe"] = null,                    // Call of Duty: Modern Warfare 4
        ["BlackOpsColdWar.exe"] = null,              // Call of Duty: Black Ops Cold War
        ["ModernWarfare.exe"] = null,                // Call of Duty: Modern Warfare (2019)
        ["bf1.exe"] = null,                          // Battlefield 1
        ["bfv.exe"] = null,                          // Battlefield V
        ["BF2042.exe"] = null,                       // Battlefield 2042
        ["bf6.exe"] = null,                          // Battlefield 6
        ["destiny2.exe"] = null,                     // Destiny 2
        ["Marvel-Win64-Shipping.exe"] = null,        // Marvel Rivals
        ["Discovery.exe"] = "The Finals",            // THE FINALS
        ["PioneerGame.exe"] = null,                  // ARC Raiders
        ["EscapeFromTarkov.exe"] = null,             // Escape from Tarkov
        ["EscapeFromTarkovArena.exe"] = null,        // Escape from Tarkov: Arena
        ["HuntGame.exe"] = null,                     // Hunt: Showdown
        ["thedivision.exe"] = null,                  // The Division
        ["TheDivision2.exe"] = null,                 // The Division 2
        ["HaloInfinite.exe"] = null,                 // Halo Infinite
        ["MCC-Win64-Shipping.exe"] = null,           // Halo: The Master Chief Collection
        ["PortalWars2Client-Win64-Shipping.exe"] = null, // Splitgate
        ["DeltaForceClient-Win64-Shipping.exe"] = null, // Delta Force
        ["UAGame.exe"] = "Arena Breakout",           // Arena Breakout: Infinite
        ["GZWClientSteam-Win64-Shipping.exe"] = null, // Gray Zone Warfare
        ["FragPunk.exe"] = null,                     // FragPunk
        ["Strinova.exe"] = null,                     // Strinova
        ["HighguardClient-Win64-Shipping.exe"] = null, // Highguard
        ["HLL-Win64-Shipping.exe"] = null,           // Hell Let Loose
        ["SquadGame.exe"] = null,                    // Squad
        ["InsurgencyClient-Win64-Shipping.exe"] = null, // Insurgency: Sandstorm
        ["tf_win64.exe"] = null,                     // Team Fortress 2
        ["left4dead2.exe"] = null,                   // Left 4 Dead 2
        ["CrossFire.exe"] = null,                    // CrossFire
        ["PointBlank.exe"] = null,                   // Point Blank
        ["CombatArms.exe"] = null,                   // Combat Arms
        ["Zula.exe"] = null,                         // Zula
        ["BloodStrike.exe"] = null,                  // Blood Strike
        ["Paladins.exe"] = null,                     // Paladins
        ["enlisted.exe"] = null,                     // Enlisted

        // Survival and open world
        ["GTA5.exe"] = null,                         // GTA V and GTA Online
        ["GTA5_Enhanced.exe"] = null,                // GTA V Enhanced and GTA Online
        ["RustClient.exe"] = null,                   // Rust
        ["DayZ_x64.exe"] = null,                     // DayZ
        ["ArkAscended.exe"] = null,                  // ARK: Survival Ascended
        ["ShooterGame.exe"] = "ARK",                 // ARK: Survival Evolved
        ["arma3_x64.exe"] = null,                    // Arma 3
        ["ArmaReforgerSteam.exe"] = null,            // Arma Reforger
        ["SCUM.exe"] = null,                         // SCUM
        ["TheIsleClient-Win64-Shipping.exe"] = null, // The Isle
        ["Unturned.exe"] = null,                     // Unturned
        ["SoTGame.exe"] = null,                      // Sea of Thieves
        ["StarCitizen.exe"] = null,                  // Star Citizen
        ["DungeonCrawler.exe"] = "Dark and Darker",  // Dark and Darker

        // MMO and online RPG
        ["Wow.exe"] = null,                          // World of Warcraft
        ["WowClassic.exe"] = null,                   // World of Warcraft Classic
        ["ffxiv.exe"] = null,                        // FINAL FANTASY XIV
        ["ffxiv_dx11.exe"] = null,                   // FINAL FANTASY XIV
        ["gw2-64.exe"] = null,                       // Guild Wars 2
        ["eso64.exe"] = null,                        // The Elder Scrolls Online
        ["swtor.exe"] = null,                        // Star Wars: The Old Republic
        ["LostArk.exe"] = null,                      // Lost Ark
        ["NewWorld.exe"] = null,                     // New World
        ["TL.exe"] = "Throne and Liberty",           // Throne and Liberty
        ["BlackDesert64.exe"] = null,                // Black Desert
        ["PathOfExile.exe"] = null,                  // Path of Exile, Path of Exile 2
        ["PathOfExile_x64.exe"] = null,              // Path of Exile, Path of Exile 2
        ["PathOfExileSteam.exe"] = null,             // Path of Exile, Path of Exile 2
        ["PathOfExile_x64Steam.exe"] = null,         // Path of Exile, Path of Exile 2
        ["PathOfExileEGS.exe"] = null,               // Path of Exile, Path of Exile 2
        ["Diablo IV.exe"] = null,                    // Diablo IV
        ["Diablo III64.exe"] = null,                 // Diablo III
        ["D2R.exe"] = null,                          // Diablo II: Resurrected
        ["DiabloImmortal.exe"] = null,               // Diablo Immortal
        ["client.exe"] = "Tibia",                    // Tibia
        ["ragexe.exe"] = null,                       // Ragnarok Online
        ["MapleStory.exe"] = null,                   // MapleStory
        ["lineageii.exe"] = null,                    // Lineage II
        ["CabalMain.exe"] = null,                    // Cabal Online
        ["neuz.exe"] = null,                         // Flyff
        ["GrandChase.exe"] = null,                   // Grand Chase
        ["Albion-Online.exe"] = null,                // Albion Online
        ["osclient.exe"] = null,                     // Old School RuneScape
        ["RuneScape.exe"] = null,                    // RuneScape
        ["Dofus.exe"] = null,                        // Dofus
        ["M1-Win64-Shipping.exe"] = null,            // The First Descendant
        ["Once_Human.exe"] = null,                   // Once Human
        ["wwm.exe"] = null,                          // Where Winds Meet
        ["warframe.x64.exe"] = null,                 // Warframe
        ["Warframe.exe"] = null,                     // Warframe
        ["GenshinImpact.exe"] = null,                // Genshin Impact
        ["StarRail.exe"] = null,                     // Honkai: Star Rail
        ["ZenlessZoneZero.exe"] = null,              // Zenless Zone Zero
        ["Client-Win64-Shipping.exe"] = "Wuthering Waves", // Wuthering Waves
        ["Endfield.exe"] = null,                     // Arknights: Endfield
        ["ELDENRING.exe"] = null,                    // Elden Ring (anti-cheat also offline)
        ["nightreign.exe"] = null,                   // Elden Ring Nightreign

        // Vehicles
        ["WorldOfTanks.exe"] = null,                 // World of Tanks
        ["WorldOfWarships.exe"] = null,              // World of Warships
        ["aces.exe"] = null,                         // War Thunder
        ["RocketLeague.exe"] = null,                 // Rocket League
        ["iRacingSim64DX11.exe"] = null,             // iRacing
        ["AC2-Win64-Shipping.exe"] = null,           // Assetto Corsa Competizione
        ["TheCrewMotorfest.exe"] = null,             // The Crew Motorfest
        ["F1_24.exe"] = null,                        // F1 24
        ["F1_25.exe"] = null,                        // F1 25

        // Sports
        ["FC24.exe"] = null,                         // EA Sports FC 24
        ["FC25.exe"] = null,                         // EA Sports FC 25
        ["FC26.exe"] = null,                         // EA Sports FC 26
        ["FC26_Trial.exe"] = null,                   // EA Sports FC 26
        ["FIFA22.exe"] = null,                       // FIFA 22
        ["FIFA23.exe"] = null,                       // FIFA 23
        ["eFootball.exe"] = null,                    // eFootball
        ["NBA2K25.exe"] = null,                      // NBA 2K25
        ["NBA2K26.exe"] = null,                      // NBA 2K26
        ["RuntimeClient-Win64-Shipping.exe"] = "Rematch", // REMATCH

        // MOBA, fighting, cards and party
        ["dota2.exe"] = null,                        // Dota 2
        ["Deadlock.exe"] = null,                     // Deadlock
        ["project8.exe"] = "Deadlock",               // Deadlock
        ["SMITE.exe"] = null,                        // SMITE
        ["Hemingway-Win64-Shipping.exe"] = null,     // SMITE 2
        ["HeroesOfTheStorm_x64.exe"] = null,         // Heroes of the Storm
        ["SC2_x64.exe"] = null,                      // StarCraft II
        ["Hearthstone.exe"] = null,                  // Hearthstone
        ["DeadByDaylight-Win64-Shipping.exe"] = null, // Dead by Daylight (Steam)
        ["DeadByDaylight-EGS-Shipping.exe"] = null,  // Dead by Daylight (Epic)
        ["HELLDIVERS2.exe"] = null,                  // HELLDIVERS 2
        ["ForHonor.exe"] = null,                     // For Honor
        ["StreetFighter6.exe"] = null,               // Street Fighter 6
        ["Polaris-Win64-Shipping.exe"] = null,       // TEKKEN 8
        ["MK12.exe"] = null,                         // Mortal Kombat 1
        ["Brawlhalla.exe"] = null,                   // Brawlhalla
        ["Rivals2-Win64-Shipping.exe"] = null,       // Rivals of Aether II
        ["NarakaBladepoint.exe"] = null,             // Naraka: Bladepoint
        ["Mordhau-Win64-Shipping.exe"] = null,       // Mordhau
        ["Chivalry2-Win64-Shipping.exe"] = null,     // Chivalry 2
        ["FallGuys_client_game.exe"] = null,         // Fall Guys
        ["Stumble Guys.exe"] = null,                 // Stumble Guys
        ["RobloxPlayerBeta.exe"] = null,             // Roblox
        ["VRChat.exe"] = null,                       // VRChat
        ["Among Us.exe"] = null,                     // Among Us
    };

    public static bool Contains(string executablePath)
    {
        var name = Path.GetFileName(executablePath);
        if (Executables.TryGetValue(name, out var folder))
        {
            // Stores disagree about spaces: "THE FINALS" and "TheFinals".
            return folder is null || executablePath.Replace(" ", "")
                .Contains(Path.DirectorySeparatorChar + folder.Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
        }

        // FiveM and RedM put the game build in the process name: FiveM_b3095_GTAProcess.exe.
        return (name.StartsWith("FiveM_", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("RedM_", StringComparison.OrdinalIgnoreCase))
            && name.EndsWith("GTAProcess.exe", StringComparison.OrdinalIgnoreCase);
    }
}
