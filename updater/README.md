# NetanyahuCraft for Windows

## Players

Download [NetanyahuCraft.exe](https://github.com/alexx2k/NetanyahuCraft/releases/latest/download/NetanyahuCraft.exe) once and keep it in a writable folder. The title bar should say NetanyahuCraft Updater 1.1.0 or later. Older copies cannot upgrade themselves. On launch the updater checks GitHub, verifies a newer EXE against the published SHA-256 checksum and version, replaces itself and reopens. If offline, you can still use an extracted offline ZIP. Keep Minecraft and Prism closed while applying files. Only use a package from a trusted source, since mods and scripts run on your PC.

* Updater 1.1.1 adds NetanyahuCraft (play.alexbalsillie.com) to Multiplayer on setup or the first confirmed pack check. It backs up an existing list before adding the entry. If you remove it later, it stays removed.
* For a first install, choose **Install Prism Launcher** if necessary. This uses WinGet. If unavailable, use https://prismlauncher.org/download/windows/. Start Prism once, complete setup and Microsoft sign-in, then close it. Install the pack and reopen Prism. Select Java 17 if prompted.
* For an existing installation, check the displayed folder. Browse to the instance containing mmc-pack.json for renamed or portable instances. The updater requires Minecraft 1.20.1 and Forge 47.4.32. Use a separate instance if yours differs.
* Choose **Yes** for the local package or **No** for the latest public GitHub release. The standalone EXE goes straight to GitHub. A local package can downgrade a newer installation.
* Review unmatched mods. Select outdated versions to move aside. Leave personal mods unchecked. Unchanged files previously managed by this updater are automatically backed up and removed when retired.
* To restore a replaced file, close the game and copy it back from NetanyahuCraft-backups inside the instance. The updater preserves existing client preferences for recognized client configs, Xaero and the Legends HUD. Other managed files are replaced if changed. Saves, options.txt and other unmanaged files stay in place.

## Maintainer

Run in PowerShell from this folder on Windows with .NET Framework 4.8.

    ./Build.ps1
    ./Package.ps1 -Version v1.0.0

Increase AssemblyVersion in Updater.cs for each new updater build intended for players. Build.ps1 generates bin/updater.json alongside the EXE. Publish both together on every latest release. The updater version is independent of the pack version. Use a new pack version for each pack release. The default source is the local NetanyahuCraft Prism client. Override with -Instance pointing to an instance folder. The package includes enabled mods/*.jar, shared configs (including FTB Quests), defaultconfigs, KubeJS, scripts and legends/ability-hud.json. Settings are grouped into settings.zip and checked individually when installed. JEI histories, bookmarks, hardware fingerprints, local keybinds and backup files are excluded. Review out/<version>/pack.json before sharing. Resource packs, shaders, disabled JARs and server files are excluded. Zip the contents of the version folder for offline distribution.

For GitHub, install GitHub CLI and authenticate with gh auth login. Add -Draft to the packaging command with a fresh version to upload the complete snapshot as a draft to alexx2k/NetanyahuCraft. The repository needs a commit. Review all assets before publishing as the latest public release. The tag must equal the manifest version. Each release uploads a full snapshot, but players download only changed files. Share the standalone EXE from the release. GitHub downloads require a published release. The updater checks only when opened. Players choose when to apply pack changes.

To test with a prepared package, run from this directory.

    & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /main:Tests /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /out:bin\Tests.exe Updater.cs Tests.cs
    ./bin/Tests.exe out/v1.0.1 out/v1.0.0

