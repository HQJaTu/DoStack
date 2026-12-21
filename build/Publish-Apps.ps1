<#
.SYNOPSIS
Publishes DoableStack.exe and ds.exe self-contained into one folder, for the MSI (Build-Msi.ps1) and the MSIX
(Build-Msix.ps1).

.DESCRIPTION
The two apps share most of their files, but not always the same version of them: ds.exe's MCP packages bring newer
System.Text.Json, System.IO.Pipelines and others than the .NET runtime DoableStack.exe is built with. Publishing both
straight into one folder lets the second publish skip a file whose copy in the folder is newer on disk, whatever its
version, and ds mcp then fails with "Could not load file or assembly 'System.Text.Json, Version=11.0.0.0'". So each
app is published into a folder of its own, and the folders are merged keeping the higher assembly version of every
shared file: the higher version satisfies both apps, because .NET loads an assembly of the requested version or higher.

.EXAMPLE
./build/Publish-Apps.ps1 -Version 1.2.3 -Output artifacts\publish
#>
[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Version,
	[Parameter(Mandatory)] [string] $Output
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$parts = Join-Path $root 'artifacts/publish-parts'

foreach( $folder in $Output, $parts )
{
	# A clean folder every time: a file left from an earlier publish would otherwise end up in the package.
	if( Test-Path -LiteralPath $folder ) { Remove-Item -LiteralPath $folder -Recurse -Force }
}

# The assembly version of a .NET assembly; $null for a native file, which then has no rival version to compare.
function Get-AssemblyVersion( [string] $path )
{
	try { [System.Reflection.AssemblyName]::GetAssemblyName( $path ).Version }
	catch [System.BadImageFormatException] { $null }
}

# DoableStack.exe first: on a tie its copy stays, so the WPF assemblies never give way to ds.exe's facades of the same name.
foreach( $project in 'DoableStack.App', 'DoableStack.Cli' )
{
	$part = Join-Path $parts $project
	dotnet publish (Join-Path $root "src/$project") --configuration Release --runtime win-x64 --self-contained `
		-p:Version=$Version -p:DebugType=none --output $part
	if( $LASTEXITCODE -ne 0 ) { throw "Publishing $project failed." }

	foreach( $file in Get-ChildItem -LiteralPath $part -Recurse -File )
	{
		$relative = [System.IO.Path]::GetRelativePath( $part, $file.FullName )
		$target = Join-Path $Output $relative
		if( Test-Path -LiteralPath $target )
		{
			$theirs = Get-AssemblyVersion $target
			$ours = Get-AssemblyVersion $file.FullName
			if( -not $theirs -or -not $ours -or $ours -le $theirs ) { continue }
			Write-Verbose "$relative`: $theirs -> $ours ($project)"
		}
		New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
		Copy-Item -LiteralPath $file.FullName -Destination $target -Force
	}
}
