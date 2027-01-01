# What release\install.ps1 and release\release.ps1 need to know of this mod. Keep it in step with deploy.ps1.
# Exe and Required are in the game's folder; ModFolder, Courses and Settings in Documents.
@{
    Id = 'cyberpunk'; Name = 'CyberRun'; File = 'CyberRun'; Version = '1.0.0'; MenuKey = 'F7'
    Game = 'Cyberpunk 2077'; Process = 'Cyberpunk2077'; Exe = 'bin\x64\Cyberpunk2077.exe'; SteamFolder = 'Cyberpunk 2077'
    ModFolder = 'CyberRun'
    Courses = 'CyberRun\Courses'
    Settings = 'CyberRun\CyberRunConfig.ini'
    BuilderNeedsGame = $true; Cpp = $true
    Shared = @()
    Required = @(
        @{ File = 'red4ext\RED4ext.dll'; Name = 'RED4ext 1.32 or later'; Url = 'https://github.com/wopss/RED4ext/releases' }
        @{ File = 'bin\x64\plugins\cyber_engine_tweaks.asi'; Name = 'Cyber Engine Tweaks 1.40 or later'; Url = 'https://github.com/maximegmd/CyberEngineTweaks/releases' }
    )
    Note = 'If Cyber Engine Tweaks asks for a key for its own window, do not choose Home, End, Delete or F7.'
}
