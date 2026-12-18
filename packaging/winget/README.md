# WinGet

clipmcp is offered in WinGet as a **portable package**: WinGet downloads the Windows ZIP of a
GitHub release, unpacks it into its package folder and puts that folder on the `PATH`.
No installer, no admin rights.

`clipmcp.exe` needs `e_sqlite3.dll` next to it. A portable package normally only gets a link to
the exe in WinGet's own `PATH` folder, where the DLL would not be found, so the manifest sets
`ArchiveBinariesDependOnPath: true`: WinGet then adds the package folder itself to the `PATH`.

## First version (by hand, once)

1. Publish a stable release (tag `vX.Y.Z` without suffix) and copy the URL of
   `clipmcp-X.Y.Z-win-x64.zip`.
2. Create the manifest with Microsoft's [wingetcreate](https://github.com/microsoft/winget-create):

   ```powershell
   winget install Microsoft.WingetCreate
   wingetcreate new https://github.com/NecktiedHummingbird/clipmcp/releases/download/vX.Y.Z/clipmcp-X.Y.Z-win-x64.zip
   ```

   Answer the questions (package id `NecktiedHummingbird.clipmcp`, publisher, name `clipmcp`,
   license `MIT`, short description). Choose **portable** as nested installer type and
   `clipmcp.exe` as nested installer file. Do not submit yet.
3. Make sure the installer manifest (`*.installer.yaml`) contains:

   ```yaml
   InstallerType: zip
   NestedInstallerType: portable
   NestedInstallerFiles:
     - RelativeFilePath: clipmcp.exe
   ArchiveBinariesDependOnPath: true
   ```

4. Check it locally (in Windows Sandbox or a VM, it changes the `PATH`):

   ```powershell
   winget validate <manifest folder>
   winget settings --enable LocalManifestFiles
   winget install --manifest <manifest folder>
   clipmcp --version
   ```

5. Submit: `wingetcreate submit --token <token> <manifest folder>`. This opens a pull request
   in [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs). Its automatic checks
   (manifest, virus scan, test install) and a moderator usually take a few days.

## Every later version (automatic)

Once the package is in winget-pkgs, configure the repository on GitHub
(Settings → Secrets and variables → Actions):

| Kind | Name | Value |
|---|---|---|
| Variable | `WINGET_PACKAGE_ID` | `NecktiedHummingbird.clipmcp` |
| Secret | `WINGET_TOKEN` | classic personal access token with scope `public_repo` |

Then the `winget` job of the release workflow runs after every stable release:
`wingetcreate update` takes the previous manifest, sets the new version, URL and hash, and opens
the pull request. Pre-releases (`vX.Y.Z-suffix`) are skipped. Without the variable the job does
not run at all.

The token belongs to the account that opens the pull requests; it only needs to fork
winget-pkgs. Renew it before it expires.
