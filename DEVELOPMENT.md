# Developing DoableStack

The short version for people working on the code. The full picture is in [CLAUDE.md](CLAUDE.md) (code layout, coding rules), [spec/SPEC.md](spec/SPEC.md) (the specification and decision log) and [spec/TODO.md](spec/TODO.md) (current state).

## Build and test

You need Windows and the .NET 10 SDK. In PowerShell, from the repository root:

```powershell
dotnet test
dotnet run --project src/DoableStack.App -- --replace
```

`--replace` takes over from a running DoableStack, including an installed one. To build the MSI: `./build/Build-Msi.ps1 -Version 1.2.3`; for the Store package, see [Developing the MSIX package](#developing-the-msix-package). Package sources come from `NuGet.config` (nuget.org only).

## Developing the MSIX package

The Microsoft Store gets an MSIX package, which the Store signs. The MSI stays for downloads from GitHub. The manifest is `src/DoableStack.Package/AppxManifest.xml`, and `build/Build-Msix.ps1` builds the package. Instead of the MSI's Run entry and PATH entry, the package has a startup task and an execution alias for `ds.exe`.

There are two ways to try the package on a computer. **Register the package folder**: quick, and no Windows SDK or certificate needed. Or **install a signed .msix**: closest to the Store. Uninstall the MSI version first. Two installed copies fight over the hotkeys and over `ds`.

### 1. Turn on Developer Mode, once per computer

Either use Settings → System → For developers (Windows 10: Update & Security → For developers) → **Developer Mode** → On, or set the two registry values that switch sets. Run this in a PowerShell window started with **Run as administrator**:

```powershell
$u = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock'
$p = @{ Path = $u; PropertyType = 'DWord'; Value = 1; Force = $true }
New-ItemProperty @p -Name AllowDevelopmentWithoutDevLicense
New-ItemProperty @p -Name AllowAllTrustedApps
```

Both values are needed (tested 2026-12-21). Switching Developer Mode off in Settings sets `AllowDevelopmentWithoutDevLicense` to 0 and removes `AllowAllTrustedApps`. Without Developer Mode, registering fails with `0x80073CFF` ("you need either a Windows developer license or a sideloading-enabled system").

### 2. In every new PowerShell 7 window

The `Appx` module only loads in Windows PowerShell 5.1. In PowerShell 7 it fails with "Operation is not supported on this platform (0x80131539)". PowerShell 7 can load it through Windows PowerShell; the warning about a compatibility session is expected. The import lasts only for that window.

```powershell
Import-Module Appx -UseWindowsPowerShell
```

### 3a. Register the package folder

Build only the folder, copy it to a local disk, and register it. Windows may refuse to register a package from a network drive. The app runs from the folder you register, so leave the folder alone while the package is installed.

```powershell
./build/Build-Msix.ps1 -Version 0.2.0 -LayoutOnly
$dir = "$env:TEMP\DoableStack-msix"
Remove-Item $dir -Recurse -Force -EA SilentlyContinue
Copy-Item .\artifacts\msix $dir -Recurse
Add-AppxPackage -Register "$dir\AppxManifest.xml"
```

Registering prints nothing when it succeeds. Start DoableStack from the Start menu, and check `ds stack` and `claude mcp list`.

### 3b. Or install a signed .msix

This needs the Windows SDK, for `makeappx.exe` and `signtool.exe`: in the Visual Studio Installer, Modify → Individual components → **Windows 11 SDK**. It also needs a test certificate whose subject is the package's publisher, `CN=DoableStack`. Make the certificate once, in a normal window:

```powershell
$n = @{ Type = 'CodeSigningCert'; Subject = 'CN=DoableStack' }
$c = New-SelfSignedCertificate @n -CertStoreLocation Cert:\CurrentUser\My
Export-Certificate -Cert $c -FilePath "$env:TEMP\ds-test.cer"
```

Then trust it, in a PowerShell window started with **Run as administrator**:

```powershell
$tp = 'Cert:\LocalMachine\TrustedPeople'
Import-Certificate "$env:TEMP\ds-test.cer" -CertStoreLocation $tp
```

Build, sign and install, in a normal window:

```powershell
$c = (Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert)[0]
$v = @{ Version = '0.2.0'; SigningThumbprint = $c.Thumbprint }
$msix = ./build/Build-Msix.ps1 @v | Select-Object -Last 1
Add-AppxPackage $msix
```

### Removing a test install

The test package's identity is `DoableStackTest`, so a test install never collides with the Store's. Remove it before installing a new build:

```powershell
$pk = Get-AppxPackage DoableStackTest
Remove-AppxPackage $pk.PackageFullName
```

`Get-AppxPackage DoableStackTest | Remove-AppxPackage` does not work through the compatibility session. Pass the full name, as above.

**If nothing in the package starts**, with "The file cannot be accessed by the system" from `ds` and no tray icon from the Start menu, Windows may have kept broken state from a failed install of that identity. That happened after a registration that failed because Developer Mode was off. Build with another name, for example `-IdentityName DoableStackTest2`.

### 4. Build the .msix for the Store

The easy way is GitHub: Actions → **Store MSIX** → Run workflow, with the release tag (`v1.2.3`). It builds the package from that tag and keeps `DoableStack-1.2.3.msix` as the run's artifact (download it, unzip it, upload the `.msix`). It takes the identity from three repository variables, under Settings → Secrets and variables → Actions → **Variables**: `MSIX_IDENTITY_NAME`, `MSIX_PUBLISHER` and `MSIX_PUBLISHER_DISPLAY_NAME`. They are variables rather than secrets, because every installed package shows them.

The values come from Partner Center → DoableStack → Product identity, and the upload is refused unless they match exactly. To build the package on your own computer instead, leave out the signing and give the same values:

```powershell
$id = @{ IdentityName = '<Package/Identity/Name>'; Publisher = '<CN=...>' }
./build/Build-Msix.ps1 -Version 0.2.0 @id -PublisherDisplayName '<PublisherDisplayName>'
```

The result is `artifacts\DoableStack-0.2.0.msix`, not signed. Partner Center signs it when you upload it.

## Making a change

1. Work on a branch. `main` is protected: nobody pushes to it directly, admins included.
2. Open a pull request to `main`. CI runs the tests, builds a test MSI (`0.0.<run number>`, kept as the run's artifact) and runs a [SonarQube Cloud](https://sonarcloud.io/project/overview?id=HQJaTu_DoableStack) analysis, which comments on the pull request. Its quality gate (*SonarCloud Code Analysis*) must pass before the merge, like the other checks: no new bugs or vulnerabilities, and tests covering at least 80% of the lines you change.
3. Add labels before merging:
   - **What kind of change**, for the release notes: `enhancement`, `bug` or `documentation`.
   - **Which version**, if not the next patch: see the table below.
4. Squash-merge when the checks pass. The only merge method is squash; the branch is deleted.

## Versions and tags

Every merge to `main` gets a version tag automatically. The pull request's labels pick it:

| Label | Tag after `v0.1.4` |
|---|---|
| `major-release` | `v1.0.0` |
| `minor-release` | `v0.2.0` |
| `no-tag` | none; the change ships with the next tagged merge |
| none of these | `v0.1.5` |

Use at most one of them; a pull request with two cannot be merged. Use `no-tag` for changes not worth a version of their own, like workflow or doc changes. Versions only go up: the installer replaces only a lower version.

## Releasing

A tag is not a release. To release, on GitHub:

1. **Draft a new release** and pick a tag, usually the newest. Releasing a later tag includes every merge since the previous release.
2. Title it `DoableStack X.Y.Z`. Generate the notes, then write a short summary above them: *Highlights* (the main change for users, with any setup command), *Also in this release*, and an *Upgrading* line. [DoableStack 0.1.3](https://github.com/HQJaTu/DoableStack/releases/tag/v0.1.3) is the example.
3. Tick **Set as the latest release** and **Publish**.

A few minutes later the Release workflow has built the MSI from the tag, after running the tests, and attached `DoableStack-X.Y.Z.msi`. If that fails, fix the cause and run the *Release* workflow by hand with the tag.
