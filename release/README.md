# Releases

Each mod is released by itself, as a zip with an installer, for people without the source. How it works is in [AGENTS.md](../AGENTS.md).

## Make a release

1. Raise the version in the mod's `mod.psd1` and in its `.csproj` or `CMakeLists.txt` (for Cyberpunk also in `Plugin.cpp`). If the bridge changed, raise its version in
   `bridge/Directory.Build.props` too.
2. Try it, in PowerShell 7:

   ```powershell
   release\release.ps1 gta4 -Trial        # a zip in dist, of the files as they are now
   release\test-install.ps1 -Mod gta4     # tests its installer, on made-up folders
   ```

   Then extract the zip, run its `Install.cmd` and play with "Simulated treadmill" on.
3. Commit and push, and run `release\release.ps1 gta4 -Publish`. It tests and builds again, tags the commit, and makes a draft on GitHub.
4. Look at the [draft](https://github.com/thomasjbarrett82/treadmill-mods/releases), and press Publish.

It builds in `C:\treadmill-release`, a git worktree that it keeps so that the next build is faster. To remove it: `git worktree remove --force C:\treadmill-release`.

## Nexus Mods

1. Publish on GitHub first, and upload the same zip as a main file.
2. Paste the mod's `nexus.bbcode` as the description, with the editor set to BBCode.
3. Add screenshots, and the requirements that are on Nexus.
4. Turn off the button for mod managers, as they cannot install it.
5. **The Witcher 3:** do not opt in to Donation Points, because TW3SE's licence does not allow commercial use.
6. **Skyrim:** set the permissions to match the GPL: others may change and share the file.

Nexus may hold a file with programs or scripts in it until someone has looked at it.
