<#
.SYNOPSIS
Builds the DoableStack MSIX for the Microsoft Store: publishes DoableStack.exe and ds.exe self-contained into a package
layout, adds the manifest and the logos, then packs it with makeappx (Windows SDK).

.DESCRIPTION
For the Store, the package is not signed: Partner Center signs what is uploaded, and it needs the identity values
Partner Center shows under Product identity. To try the package out on a computer, sign it with a test certificate
(-SigningThumbprint) and install it with Add-AppxPackage, or build only the layout folder (-LayoutOnly) and register it
with Add-AppxPackage -Register. DEVELOPMENT.md, "Developing the MSIX package", has the steps.
The default identity, DoableStackTest, is for such tests only, so a test install never collides with the Store's.

The Store wants four numbers with the last one 0, so version 1.2.3 becomes 1.2.3.0. Output:
artifacts\DoableStack-<version>.msix.

.EXAMPLE
./build/Build-Msix.ps1 -Version 0.2.0 -SigningThumbprint $cert.Thumbprint

.EXAMPLE
./build/Build-Msix.ps1 -Version 0.2.0 -IdentityName DoableStackTest3 -LayoutOnly

.EXAMPLE
./build/Build-Msix.ps1 -Version 0.2.1 -IdentityName 12345Someone.DoableStack -Publisher 'CN=...' -PublisherDisplayName 'Someone'
#>
[CmdletBinding()]
param(
	[string] $Version = '0.0.1',
	# Partner Center -> the app -> Product identity. The defaults are for test installs only.
	[string] $IdentityName = 'DoableStackTest',
	[string] $Publisher = 'CN=DoableStack',
	[string] $PublisherDisplayName = 'DoableStack',
	# A code-signing certificate in Cert:\CurrentUser\My whose subject is the Publisher, for a test install.
	[string] $SigningThumbprint,
	# Only the package layout (artifacts\msix), to register with Add-AppxPackage -Register: no Windows SDK needed.
	[switch] $LayoutOnly
)

$ErrorActionPreference = 'Stop'

if( $Version -notmatch '^\d+\.\d+\.\d+$' )
{
	throw "The version must be MAJOR.MINOR.PATCH, without a leading v: '$Version'"
}

$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$layout = Join-Path $artifacts 'msix'

# A clean folder every time: a file left from an earlier publish would otherwise end up in the package.
if( Test-Path -LiteralPath $layout ) { Remove-Item -LiteralPath $layout -Recurse -Force }

foreach( $project in 'src/DoableStack.App', 'src/DoableStack.Cli' )
{
	dotnet publish (Join-Path $root $project) --configuration Release --runtime win-x64 --self-contained `
		-p:Version=$Version -p:DebugType=none --output $layout
	if( $LASTEXITCODE -ne 0 ) { throw "Publishing $project failed." }
}

# The manifest. Values go in as XML text, so a publisher such as 'CN=A & B' cannot break it.
$escape = { param( $s ) [System.Security.SecurityElement]::Escape( $s ) }
$manifest = Get-Content -Raw -LiteralPath (Join-Path $root 'src/DoableStack.Package/AppxManifest.xml')
$manifest = $manifest.Replace( '{Version}', "$Version.0" ).
	Replace( '{IdentityName}', (& $escape $IdentityName) ).
	Replace( '{Publisher}', (& $escape $Publisher) ).
	Replace( '{PublisherDisplayName}', (& $escape $PublisherDisplayName) )
Set-Content -LiteralPath (Join-Path $layout 'AppxManifest.xml') -Value $manifest -Encoding utf8NoBOM

# The logos, until the new ones have their own Store PNGs: scaled from the 256 px image in the app icon of the logo set
# in use (Directory.Build.props), so the package always shows the same logo as the app.
$logoDir = (Select-Xml -LiteralPath (Join-Path $root 'Directory.Build.props') -XPath '//DoableStackLogoDir').Node.InnerText.
	Replace( '$(MSBuildThisFileDirectory)', "$root\" )
$ico = [System.IO.File]::ReadAllBytes( (Join-Path $logoDir 'doablestack.ico') )
$largest = $null
for( $i = 0; $i -lt [BitConverter]::ToUInt16( $ico, 4 ); $i++ )
{
	$entry = 6 + 16 * $i
	$size = if( $ico[$entry] -eq 0 ) { 256 } else { $ico[$entry] }
	if( -not $largest -or $size -gt $largest.Size )
	{
		$largest = @{ Size = $size; Length = [BitConverter]::ToInt32( $ico, $entry + 8 ); Offset = [BitConverter]::ToInt32( $ico, $entry + 12 ) }
	}
}
Add-Type -AssemblyName System.Drawing
$stream = [System.IO.MemoryStream]::new( $ico, $largest.Offset, $largest.Length )
$source = [System.Drawing.Image]::FromStream( $stream )
$assets = New-Item -ItemType Directory -Path (Join-Path $layout 'Assets')
foreach( $logo in @{ Name = 'Square150x150Logo'; Size = 150 }, @{ Name = 'Square44x44Logo'; Size = 44 }, @{ Name = 'StoreLogo'; Size = 50 } )
{
	$bitmap = [System.Drawing.Bitmap]::new( $logo.Size, $logo.Size )
	$graphics = [System.Drawing.Graphics]::FromImage( $bitmap )
	$graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
	$graphics.DrawImage( $source, 0, 0, $logo.Size, $logo.Size )
	$graphics.Dispose()
	$bitmap.Save( (Join-Path $assets "$($logo.Name).png"), [System.Drawing.Imaging.ImageFormat]::Png )
	$bitmap.Dispose()
}
$source.Dispose()

if( $LayoutOnly )
{
	Write-Output (Join-Path $layout 'AppxManifest.xml')
	return
}

# makeappx and signtool come with the Windows SDK (Visual Studio can install it; GitHub's Windows runners have it).
function Find-SdkTool( [string] $name )
{
	$tool = Get-ChildItem -Path "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\$name" -ErrorAction SilentlyContinue |
		Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
	if( -not $tool ) { throw "$name was not found: install the Windows SDK." }
	$tool.FullName
}

$target = Join-Path $artifacts "DoableStack-$Version.msix"
& (Find-SdkTool 'makeappx.exe') pack /d $layout /p $target /o /h SHA256
if( $LASTEXITCODE -ne 0 ) { throw 'Packing the MSIX failed.' }

if( $SigningThumbprint )
{
	& (Find-SdkTool 'signtool.exe') sign /fd SHA256 /sha1 $SigningThumbprint $target
	if( $LASTEXITCODE -ne 0 ) { throw 'Signing the MSIX failed.' }
}
Write-Output $target
