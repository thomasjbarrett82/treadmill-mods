# What release\install.ps1 and release\release.ps1 need to know of this mod. Keep it in step with deploy.ps1.
# Exe and Required are in the game's folder; ModFolder, Courses and Settings in Documents.
@{
    Id = 'gta5'; Name = 'GTRunV'; File = 'GTRunV'; Version = '1.0.0'; MenuKey = 'F9'
    Game = 'GTA V Enhanced'; Process = 'GTA5_Enhanced'; Exe = 'GTA5_Enhanced.exe'; SteamFolder = 'Grand Theft Auto V Enhanced'
    ModFolder = 'Rockstar Games\GTAV Enhanced\GTRunV'
    Courses = 'Rockstar Games\GTAV Enhanced\ModSettings\GTRunV\Courses'
    Settings = 'Rockstar Games\GTAV Enhanced\ModSettings\GTRunVConfig.ini'
    BuilderNeedsGame = $false; Cpp = $false
    Shared = @('scripts\LemonUI.SHVDN3.dll') # other mods may use it too
    Required = @(
        @{ File = 'ScriptHookV.dll'; Name = 'ScriptHookV'; Url = 'https://www.dev-c.com/gtav/scripthookv/' }
        @{ File = 'ScriptHookVDotNet3.dll'; Name = 'ScriptHookVDotNet Enhanced'; Url = 'https://github.com/Chiheb-Bacha/ScriptHookVDotNetEnhanced/releases' }
    )
    Note = 'Turn BattlEye off, and never use this mod in GTA Online: it can get you banned.'
}
