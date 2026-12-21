<#
.SYNOPSIS
Writes the WiX fragment that puts the published DoableStack folder (DoableStack.exe, ds.exe and the .NET runtime) into the MSI.

.DESCRIPTION
A self-contained publish is a few hundred files, so they are listed for WiX at build time from what was published,
never by hand. The fragment holds the folder tree below APPLICATIONFOLDER and one component group, with one component for
each folder that has files in it.

* Each component is keyed on a registry value under HKMU: HKCU when the package is installed for one user, HKLM when it
  is installed for everyone. The package is both (Scope="perUserOrMachine"), and Windows Installer wants a registry
  key path, not a file, for a component that may land in the user's profile.
* Each component lists its folder for removal, which Windows Installer requires of every folder it creates there.
* A component's GUID is made from the version and the folder: the same on every build of a version, different between
  versions. The package's major upgrade removes the older version before it installs the newer one, so a component
  never meets one of another version with the same files.

Adapted from the M-Files Cloud CLI installer (utilities/New-InstallerFileFragment.ps1).

.EXAMPLE
./New-InstallerFileFragment.ps1 -SourceDirectory publish -Version 1.2.3 -OutputFile obj/AppFiles.wxs -RequiredFiles DoableStack.exe,ds.exe
#>
[CmdletBinding()]
param(
	[Parameter( Mandatory )]
	[string] $SourceDirectory,

	[Parameter( Mandatory )]
	[string] $Version,

	[Parameter( Mandatory )]
	[string] $OutputFile,

	# The WiX preprocessor variable that the installer project sets to the source directory.
	[string] $SourceVariable = 'PublishDir',

	[string] $RegistryKey = 'Software\DoableStack\Components',

	[string] $DirectoryId = 'APPLICATIONFOLDER',

	[string] $ComponentGroupId = 'AppFiles',

	[string] $GuidName = 'DoableStack',

	# Files that must be in the root of the folder, so that a wrong or incomplete publish is not packaged. pwsh -File
	# passes "a,b" as one text, so an entry may hold several, separated by commas.
	[string[]] $RequiredFiles = @(),

	# Wildcard patterns of file names that are left out, such as *.pdb.
	[string[]] $Exclude = @()
)

$ErrorActionPreference = 'Stop'

if( $Version -notmatch '^\d+\.\d+\.\d+(\.\d+)?$' )
{
	throw "'$Version' is not a version for a package: give three or four numbers, such as 1.2.3."
}

if( -not (Test-Path -LiteralPath $SourceDirectory -PathType Container) )
{
	throw "The published folder was not found: $SourceDirectory. Run build/Build-Msi.ps1, which publishes it first."
}

$root = (Resolve-Path -LiteralPath $SourceDirectory).Path
$RequiredFiles = @( $RequiredFiles | ForEach-Object { $_ -split ',' } | Where-Object { $_ } )
$Exclude = @( $Exclude | ForEach-Object { $_ -split ',' } | Where-Object { $_ } )

foreach( $required in $RequiredFiles )
{
	if( -not (Test-Path -LiteralPath (Join-Path $root $required) -PathType Leaf) )
	{
		throw "The published folder has no $required, so it is not what the package needs: $SourceDirectory"
	}
}

$sha1 = [System.Security.Cryptography.SHA1]::Create()

# A stable text of a given length from a name: the same name always gives the same one.
function Get-Hash( [string] $name, [int] $length )
{
	$bytes = $sha1.ComputeHash( [Text.Encoding]::UTF8.GetBytes( $name ) )
	return ( ($bytes | ForEach-Object { $_.ToString( 'x2' ) }) -join '' ).Substring( 0, $length )
}

# A GUID made from a name, the way a name-based UUID is: the same name gives the same GUID.
function Get-NameGuid( [string] $name )
{
	$hex = Get-Hash $name 40
	$time = $hex.Substring( 12, 4 ).ToCharArray()
	$time[ 0 ] = '5'
	$sequence = [Convert]::ToString( ([Convert]::ToInt32( $hex.Substring( 16, 1 ), 16 ) -band 0x3) -bor 0x8, 16 )
	return ( '{0}-{1}-{2}-{3}{4}-{5}' -f $hex.Substring( 0, 8 ), $hex.Substring( 8, 4 ), (-join $time),
			$sequence, $hex.Substring( 17, 3 ), $hex.Substring( 20, 12 ) ).ToUpperInvariant()
}

# The folder of a relative path written with backslashes, or nothing for a path in the root.
function Get-ParentPath( [string] $path )
{
	$cut = $path.LastIndexOf( [char]92 )
	return $(if( $cut -lt 0 ) { "" } else { $path.Substring( 0, $cut ) })
}

function ConvertTo-Attribute( [string] $text )
{
	return [System.Security.SecurityElement]::Escape( $text )
}

$files = Get-ChildItem -LiteralPath $root -Recurse -File | Where-Object {
	$name = $_.Name
	-not ($Exclude | Where-Object { $name -like $_ })
} | ForEach-Object {
	$relative = [IO.Path]::GetRelativePath( $root, $_.FullName ).Replace( '/', '\' )
	if( $_.Name -match '[\[\]]' )
	{
		throw "The file name '$($_.Name)' has square brackets in it, which the installer reads as a formatted string: $relative"
	}
	[pscustomobject]@{ Relative = $relative; Directory = Get-ParentPath $relative; Name = $_.Name }
} | Sort-Object { $_.Relative } -CaseSensitive

if( -not $files )
{
	throw "The published folder has no files in it: $SourceDirectory"
}

# The folders that are needed: those with files, and every one on the way to them.
$directories = [System.Collections.Generic.SortedSet[string]]::new( [StringComparer]::Ordinal )
foreach( $file in $files )
{
	$path = $file.Directory
	while( $path )
	{
		$null = $directories.Add( $path )
		$path = Get-ParentPath $path
	}
}
$directoriesWithFiles = @( $files | ForEach-Object { $_.Directory } | Sort-Object -Unique )

function Get-DirectoryId( [string] $relative )
{
	if( -not $relative ) { return $DirectoryId }
	return 'dir_' + (Get-Hash "$ComponentGroupId|dir|$relative" 20)
}

$text = [System.Text.StringBuilder]::new()
$null = $text.AppendLine( '<?xml version="1.0" encoding="utf-8"?>' )
$null = $text.AppendLine( '<!-- Generated by src/DoableStack.Installer/New-InstallerFileFragment.ps1 from the published folder; do not edit. -->' )
$null = $text.AppendLine( '<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs">' )

$null = $text.AppendLine( "`t<Fragment>" )
$null = $text.AppendLine( "`t`t<DirectoryRef Id=`"$DirectoryId`">" )
function Write-Directories( [string] $parent, [int] $depth )
{
	foreach( $child in ($directories | Where-Object { (Get-ParentPath $_) -ceq $parent }) )
	{
		$name = $child.Split( '\' )[ -1 ]
		$indent = "`t" * (2 + $depth)
		$id = Get-DirectoryId $child
		if( $directories | Where-Object { (Get-ParentPath $_) -ceq $child } )
		{
			$null = $text.AppendLine( "$indent<Directory Id=`"$id`" Name=`"$(ConvertTo-Attribute $name)`">" )
			Write-Directories $child ($depth + 1)
			$null = $text.AppendLine( "$indent</Directory>" )
		}
		else
		{
			$null = $text.AppendLine( "$indent<Directory Id=`"$id`" Name=`"$(ConvertTo-Attribute $name)`" />" )
		}
	}
}
Write-Directories '' 1
$null = $text.AppendLine( "`t`t</DirectoryRef>" )
$null = $text.AppendLine( "`t</Fragment>" )
$null = $text.AppendLine()

$null = $text.AppendLine( "`t<Fragment>" )
$null = $text.AppendLine( "`t`t<ComponentGroup Id=`"$ComponentGroupId`">" )
foreach( $group in ($files | Group-Object Directory | Sort-Object { $_.Name } -CaseSensitive) )
{
	$directory = $group.Name
	$directoryId = Get-DirectoryId $directory
	$componentId = 'cmp_' + (Get-Hash "$ComponentGroupId|cmp|$directory" 20)
	$guid = Get-NameGuid "$GuidName|$Version|$directory"
	$key = if( $directory ) { "$RegistryKey\$directory" } else { $RegistryKey }

	$null = $text.AppendLine( "`t`t`t<Component Id=`"$componentId`" Directory=`"$directoryId`" Guid=`"{$guid}`">" )
	$null = $text.AppendLine( "`t`t`t`t<RegistryKey Root=`"HKMU`" Key=`"$(ConvertTo-Attribute $key)`">" )
	$null = $text.AppendLine( "`t`t`t`t`t<RegistryValue Name=`"Installed`" Type=`"integer`" Value=`"1`" KeyPath=`"yes`" />" )
	$null = $text.AppendLine( "`t`t`t`t</RegistryKey>" )
	$null = $text.AppendLine( "`t`t`t`t<RemoveFolder Id=`"rmf_$(Get-Hash "$ComponentGroupId|rmf|$directory" 20)`" Directory=`"$directoryId`" On=`"uninstall`" />" )
	if( -not $directory )
	{
		# A folder that holds only other folders has no component of its own but is created all the same, and must be
		# listed for removal. The root component is always there.
		foreach( $bare in ($directories | Where-Object { $_ -notin $directoriesWithFiles }) )
		{
			$null = $text.AppendLine( "`t`t`t`t<RemoveFolder Id=`"rmf_$(Get-Hash "$ComponentGroupId|rmf|$bare" 20)`" Directory=`"$(Get-DirectoryId $bare)`" On=`"uninstall`" />" )
		}
	}
	foreach( $file in ($group.Group | Sort-Object { $_.Relative } -CaseSensitive) )
	{
		$id = 'fil_' + (Get-Hash "$ComponentGroupId|fil|$($file.Relative)" 20)
		$source = "`$(var.$SourceVariable)\$($file.Relative)"
		$null = $text.AppendLine( "`t`t`t`t<File Id=`"$id`" Source=`"$(ConvertTo-Attribute $source)`" />" )
	}
	$null = $text.AppendLine( "`t`t`t</Component>" )
}
$null = $text.AppendLine( "`t`t</ComponentGroup>" )
$null = $text.AppendLine( "`t</Fragment>" )
$null = $text.AppendLine( '</Wix>' )

$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath( $OutputFile )
New-Item -ItemType Directory -Force (Split-Path -Parent $outputPath) | Out-Null
[IO.File]::WriteAllText( $outputPath, $text.ToString(), (New-Object Text.UTF8Encoding( $false )) )
