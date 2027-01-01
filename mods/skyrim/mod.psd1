# What release\install.ps1 and release\release.ps1 need to know of this mod. Keep it in step with deploy.ps1.
# Exe and Required are in the game's folder; ModFolder, Courses and Settings in Documents.
@{
    Id = 'skyrim'; Name = 'SkyRun'; File = 'SkyRun'; Version = '1.0.0'; MenuKey = 'F7'
    Game = 'Skyrim Special Edition'; Process = 'SkyrimSE'; Exe = 'SkyrimSE.exe'; SteamFolder = 'Skyrim Special Edition'
    ModFolder = 'My Games\Skyrim Special Edition\SkyRun'
    Courses = 'My Games\Skyrim Special Edition\SkyRun\Courses'
    Settings = 'My Games\Skyrim Special Edition\SkyRun\SkyRunConfig.ini'
    BuilderNeedsGame = $true; Cpp = $true
    Shared = @()
    Required = @(
        @{ File = 'skse64_loader.exe'; Name = 'SKSE'; Url = 'https://skse.silverlock.org/' }
    )
    Note = 'Start the game with skse64_loader.exe.'
}
