# What release\install.ps1 and release\release.ps1 need to know of this mod. Keep it in step with deploy.ps1.
# Exe and Required are in the game's folder; ModFolder, Courses and Settings in Documents.
@{
    Id = 'gta4'; Name = 'GTRunIV'; File = 'GTRunIV'; Version = '1.0.0'; MenuKey = 'F9'
    Game = 'GTA IV: The Complete Edition'; Process = 'GTAIV'; Exe = 'GTAIV.exe'; SteamFolder = 'Grand Theft Auto IV\GTAIV'
    ModFolder = 'Rockstar Games\GTA IV\GTRunIV'
    Courses = 'Rockstar Games\GTA IV\GTRunIV\Courses'
    Settings = 'Rockstar Games\GTA IV\GTRunIV\GTRunIVConfig.ini'
    BuilderNeedsGame = $true; Cpp = $false
    Shared = @()
    Required = @(
        @{ File = 'ScriptHook.dll'; Name = 'ScriptHook, which comes with ScriptHookDotNet 1.7.1.8,'; Url = 'https://github.com/Tomasak/scripthookdotnet/releases' }
        @{ File = 'ScriptHookDotNet.asi'; Name = 'ScriptHookDotNet 1.7.1.8'; Url = 'https://github.com/Tomasak/scripthookdotnet/releases' }
    )
    Note = 'The game also needs an ASI loader, such as the one in FusionFix.'
}
