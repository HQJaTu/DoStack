<#
.SYNOPSIS
Builds the DoableStack MSI: publishes DoableStack.exe and ds.exe self-contained into one folder, then packs it.

.DESCRIPTION
The same script runs locally and in the GitHub workflows (.github/workflows), so what CI builds is what you build.
The apps are self-contained (they carry the .NET runtime), because a user without admin rights cannot install the
.NET Desktop runtime. Output: artifacts\DoableStack-<version>.msi.

Windows Installer compares only the first three numbers of a version, so every package that should upgrade another
must differ there: a release is 1.2.3 (from its tag v1.2.3), a CI build 0.0.<run number>.

.EXAMPLE
./build/Build-Msi.ps1 -Version 0.0.1
#>
[CmdletBinding()]
param(
	[string] $Version = '0.0.1'
)

$ErrorActionPreference = 'Stop'

if( $Version -notmatch '^\d+\.\d+\.\d+$' )
{
	throw "The version must be MAJOR.MINOR.PATCH, without a leading v: '$Version'"
}

$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$publish = Join-Path $artifacts 'publish'

# A clean folder every time: a file left from an earlier publish would otherwise end up in the package.
if( Test-Path -LiteralPath $publish ) { Remove-Item -LiteralPath $publish -Recurse -Force }

foreach( $project in 'src/DoableStack.App', 'src/DoableStack.Cli' )
{
	dotnet publish (Join-Path $root $project) --configuration Release --runtime win-x64 --self-contained `
		-p:Version=$Version -p:DebugType=none --output $publish
	if( $LASTEXITCODE -ne 0 ) { throw "Publishing $project failed." }
}

$installer = Join-Path $root 'src/DoableStack.Installer/DoableStack.Installer.wixproj'
dotnet build $installer --configuration Release -p:Version=$Version -p:DoableStackPublishDir=$publish
if( $LASTEXITCODE -ne 0 ) { throw 'Building the MSI failed.' }

$msi = Get-ChildItem -LiteralPath (Join-Path $root 'src/DoableStack.Installer/bin') -Recurse -Filter "DoableStack-$Version.msi" |
	Sort-Object LastWriteTime -Descending | Select-Object -First 1
if( -not $msi ) { throw "The build did not produce DoableStack-$Version.msi." }

$target = Join-Path $artifacts $msi.Name
Copy-Item -LiteralPath $msi.FullName -Destination $target -Force
Write-Output $target
