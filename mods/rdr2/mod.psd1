# What release\install.ps1 and release\release.ps1 need to know of this mod. Keep it in step with deploy.ps1.
# Exe and Required are in the game's folder; ModFolder, Courses and Settings in Documents.
@{
    Id = 'rdr2'; Name = 'Red Dead Run 2'; File = 'RedDeadRun2'; Version = '1.0.0'; MenuKey = 'F9'
    Game = 'Red Dead Redemption 2'; Process = 'RDR2'; Exe = 'RDR2.exe'; SteamFolder = 'Red Dead Redemption 2'
    ModFolder = 'Rockstar Games\Red Dead Redemption 2\RedDeadRun2'
    Courses = 'Rockstar Games\Red Dead Redemption 2\RedDeadRun2\Courses'
    Settings = 'Rockstar Games\Red Dead Redemption 2\RedDeadRun2\RedDeadRun2Config.ini'
    BuilderNeedsGame = $false; Cpp = $false
    Shared = @()
    Required = @(
        @{ File = 'ScriptHookRDR2.dll'; Name = 'Script Hook RDR2'; Url = 'http://www.dev-c.com/rdr2/scripthookrdr2/' }
        @{ File = 'ScriptHookRDRDotNet.asi'; Name = 'ScriptHookRDR2DotNet-V2 2.2.0'; Url = 'https://github.com/Halen84/ScriptHookRDR2DotNet-V2/releases' }
        @{ File = 'ScriptHookRDRNetAPI.dll'; Name = 'ScriptHookRDR2DotNet-V2 2.2.0'; Url = 'https://github.com/Halen84/ScriptHookRDR2DotNet-V2/releases' }
    )
    Note = 'For story mode only, not Red Dead Online.'
}
