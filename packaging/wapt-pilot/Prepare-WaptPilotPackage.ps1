[CmdletBinding()]
param(
    [string]$PublishDirectory = ".\artifacts\publish\desktop-win-x64",
    [string]$OutputDirectory = ".\artifacts\package-prep\wapt-pilot"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Resolve-RepositoryPath {
    param(
        [Parameter(Mandatory = $true)]
        [string]$PathValue
    )

    $candidate = $PathValue
    if (-not [System.IO.Path]::IsPathRooted($candidate)) {
        $candidate = Join-Path $PSScriptRoot "..\..\$candidate"
    }

    return [System.IO.Path]::GetFullPath($candidate)
}

function Ensure-FileExists {
    param(
        [Parameter(Mandatory = $true)]
        [string]$FilePath
    )

    if (-not (Test-Path -LiteralPath $FilePath -PathType Leaf)) {
        throw "Required file not found: $FilePath"
    }
}

function Ensure-DirectoryExists {
    param(
        [Parameter(Mandatory = $true)]
        [string]$DirectoryPath
    )

    if (-not (Test-Path -LiteralPath $DirectoryPath -PathType Container)) {
        throw "Required directory not found: $DirectoryPath"
    }
}

function Copy-DirectoryContent {
    param(
        [Parameter(Mandatory = $true)]
        [string]$SourceDirectory,
        [Parameter(Mandatory = $true)]
        [string]$DestinationDirectory
    )

    Ensure-DirectoryExists -DirectoryPath $SourceDirectory
    New-Item -ItemType Directory -Path $DestinationDirectory -Force | Out-Null

    foreach ($item in Get-ChildItem -LiteralPath $SourceDirectory -Force) {
        Copy-Item -LiteralPath $item.FullName -Destination $DestinationDirectory -Recurse -Force
    }
}

function Copy-FileInto {
    param(
        [Parameter(Mandatory = $true)]
        [string]$SourceFile,
        [Parameter(Mandatory = $true)]
        [string]$DestinationDirectory
    )

    Ensure-FileExists -FilePath $SourceFile
    New-Item -ItemType Directory -Path $DestinationDirectory -Force | Out-Null
    Copy-Item -LiteralPath $SourceFile -Destination $DestinationDirectory -Force
}

$resolvedPublishDirectory = Resolve-RepositoryPath -PathValue $PublishDirectory
$resolvedOutputDirectory = Resolve-RepositoryPath -PathValue $OutputDirectory
$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))

Ensure-DirectoryExists -DirectoryPath $resolvedPublishDirectory

$appOutputDirectory = Join-Path $resolvedOutputDirectory "app"
$docsOutputDirectory = Join-Path $resolvedOutputDirectory "docs"
$manualValidationOutputDirectory = Join-Path $resolvedOutputDirectory "optional-manual-validation"

if (Test-Path -LiteralPath $resolvedOutputDirectory) {
    Remove-Item -LiteralPath $resolvedOutputDirectory -Recurse -Force
}

New-Item -ItemType Directory -Path $resolvedOutputDirectory -Force | Out-Null

Copy-DirectoryContent -SourceDirectory $resolvedPublishDirectory -DestinationDirectory $appOutputDirectory

$bridgeScriptsOutputDirectory = Join-Path $appOutputDirectory "WaptInventory.WaptBridge\scripts"
Copy-FileInto -SourceFile (Join-Path $repositoryRoot "WaptInventory.WaptBridge\scripts\wapt_inventory_bridge.py") -DestinationDirectory $bridgeScriptsOutputDirectory

$docsSource = Join-Path $repositoryRoot "docs"
Copy-FileInto -SourceFile (Join-Path $docsSource "internal-first-use.md") -DestinationDirectory $docsOutputDirectory
Copy-FileInto -SourceFile (Join-Path $docsSource "internal-deployment-notes.md") -DestinationDirectory $docsOutputDirectory
Copy-FileInto -SourceFile (Join-Path $docsSource "pilot-validation-checklist.md") -DestinationDirectory $docsOutputDirectory
Copy-FileInto -SourceFile (Join-Path $PSScriptRoot "package-contents.md") -DestinationDirectory $docsOutputDirectory

$manualScriptsOutputDirectory = Join-Path $manualValidationOutputDirectory "WaptInventory.WaptBridge\scripts"
$manualFixturesOutputDirectory = Join-Path $manualValidationOutputDirectory "WaptInventory.WaptBridge\fixtures"
$manualDocsOutputDirectory = Join-Path $manualValidationOutputDirectory "docs"

Copy-FileInto -SourceFile (Join-Path $repositoryRoot "WaptInventory.WaptBridge\scripts\wapt_inventory_manual_bridge.py") -DestinationDirectory $manualScriptsOutputDirectory
Copy-FileInto -SourceFile (Join-Path $repositoryRoot "WaptInventory.WaptBridge\fixtures\manual-validation-snapshot.json") -DestinationDirectory $manualFixturesOutputDirectory
Copy-FileInto -SourceFile (Join-Path $docsSource "manual-validation.md") -DestinationDirectory $manualDocsOutputDirectory

$summaryLines = @(
    "WaptInventory pilot package staging generated successfully.",
    "",
    "Output: $resolvedOutputDirectory",
    "Application files: $appOutputDirectory",
    "Documentation: $docsOutputDirectory",
    "Optional manual validation: $manualValidationOutputDirectory",
    "",
    "External prerequisites to handle separately:",
    "- Microsoft Windows Desktop Runtime 8 x64",
    "- Python available on the target admin workstation"
)

$appFiles = Get-ChildItem -LiteralPath $appOutputDirectory -Recurse -File |
    Sort-Object FullName |
    ForEach-Object { $_.FullName.Substring($resolvedOutputDirectory.Length + 1) }

$appFiles | Set-Content -LiteralPath (Join-Path $resolvedOutputDirectory "APP-FILES.txt") -Encoding UTF8
$summaryLines | Set-Content -LiteralPath (Join-Path $resolvedOutputDirectory "STAGING-SUMMARY.txt") -Encoding UTF8
Write-Host "Prepared WaptInventory pilot package staging in $resolvedOutputDirectory"