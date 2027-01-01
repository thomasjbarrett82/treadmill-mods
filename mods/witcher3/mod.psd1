# What release\install.ps1 and release\release.ps1 need to know of this mod. Keep it in step with deploy.ps1.
# Exe and Required are in the game's folder; ModFolder, Courses and Settings in Documents.
@{
    Id = 'witcher3'; Name = 'WitcherRun'; File = 'WitcherRun'; Version = '1.0.0'; MenuKey = 'F7'
    Game = 'The Witcher 3'; Process = 'witcher3'; Exe = 'bin\x64_dx12\witcher3.exe'; SteamFolder = 'The Witcher 3'
    ModFolder = 'WitcherRun'
    Courses = 'WitcherRun\Courses'
    Settings = 'WitcherRun\WitcherRunConfig.ini'
    BuilderNeedsGame = $true; Cpp = $true
    Shared = @()
    Required = @(
        @{ File = 'bin\x64_dx12\tw3se\tw3se.dll'; Name = 'TW3SE 1.4.5 or later'; Url = 'https://www.nexusmods.com/witcher3/mods/13837' }
        @{ File = 'bin\x64_dx12\dinput8.dll'; Name = 'TW3SE 1.4.5 or later'; Url = 'https://www.nexusmods.com/witcher3/mods/13837' }
    )
    Note = 'Start the DirectX 12 version of the game.'
}
