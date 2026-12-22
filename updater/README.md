# NetanyahuCraft for Windows

## Players

Extract the whole offline ZIP to its own folder and run NetanyahuCraft.exe. Keep Minecraft and Prism closed while applying files. Only use a package from a trusted source, since mods and scripts run on your PC.

* For a first install, choose **Install Prism Launcher** if necessary. This uses WinGet. If unavailable, use https://prismlauncher.org/download/windows/. Start Prism once, complete setup and Microsoft sign-in, then close it. Install the pack and reopen Prism. Select Java 17 if prompted.
* For an existing installation, check the displayed folder. Browse to the instance containing mmc-pack.json for renamed or portable instances. The updater requires Minecraft 1.20.1 and Forge 47.4.32. Use a separate instance if yours differs.
* Choose **Yes** for the local package or **No** for the latest public GitHub release. The standalone EXE goes straight to GitHub. A local package can downgrade a newer installation.
* Review unmatched mods. Select outdated versions to move aside. Leave personal mods unchecked. Unchanged files previously managed by this updater are automatically backed up and removed when retired.
* To restore a replaced file, close the game and copy it back from NetanyahuCraft-backups inside the instance. The updater replaces locally edited managed files when they differ. Saves, options.txt and other unmanaged files stay in place.

## Maintainer

Run in PowerShell from this folder on Windows with .NET Framework 4.8.

    ./Build.ps1
    ./Package.ps1 -Version v1.0.0

Use a new version each time. The default source is the local NetanyahuCraft Prism client. Override with -Instance pointing to an instance folder. The package includes enabled mods/*.jar, selected file types under kubejs and defaultconfigs, and config/almostunified. Review out/<version>/pack.json before sharing. Other configs, resource packs, shaders, disabled JARs and server files are excluded. Zip the contents of the version folder for offline distribution.

For GitHub, install GitHub CLI and authenticate with gh auth login. Add -Draft to the packaging command with a fresh version to upload the complete snapshot as a draft to alexx2k/NetanyahuCraft. The repository needs a commit. Review all assets before publishing as the latest public release. The tag must equal the manifest version. Each release uploads a full snapshot, but players download only changed files. Share the standalone EXE from the release. GitHub downloads require a published release. No automatic background updates occur.

To test with a prepared package, run from this directory.

    & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /main:Tests /r:System.Web.Extensions.dll /out:bin\Tests.exe Updater.cs Tests.cs
    ./bin/Tests.exe out/local-preview
