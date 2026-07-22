param(
    [Parameter(Mandatory = $true)]
    [string]$ManagedPath,
    [string]$OutputDirectory = ""
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $PSScriptRoot "..\build"
}

$requiredAssemblies = @(
    "mscorlib.dll",
    "System.dll",
    "System.Core.dll",
    "Assembly-CSharp.dll",
    "0Harmony.dll",
    "Entitas.dll",
    "UnityEngine.dll",
    "UnityEngine.CoreModule.dll",
    "UnityEngine.PhysicsModule.dll"
)

foreach ($assembly in $requiredAssemblies) {
    $path = Join-Path $ManagedPath $assembly
    if (-not (Test-Path -LiteralPath $path)) {
        throw "Required game assembly not found: $path"
    }
}

$dotnet = (Get-Command dotnet -ErrorAction Stop).Source
$sdkRoot = Join-Path (Split-Path -Parent $dotnet) "sdk"
$compiler = Get-ChildItem -LiteralPath $sdkRoot -Directory |
    Sort-Object { [version]$_.Name } -Descending |
    ForEach-Object { Join-Path $_.FullName "Roslyn\bincore\csc.dll" } |
    Where-Object { Test-Path -LiteralPath $_ } |
    Select-Object -First 1

if ([string]::IsNullOrEmpty($compiler)) {
    throw "Roslyn compiler could not be located below: $sdkRoot"
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$output = Join-Path (Resolve-Path -LiteralPath $OutputDirectory).Path "AirstrikeCaller.dll"
$references = $requiredAssemblies | ForEach-Object { Join-Path $ManagedPath $_ }
$sources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter "*.cs" -File |
    ForEach-Object { $_.FullName }

$arguments = @(
    "exec",
    $compiler,
    "/noconfig",
    "/nostdlib+",
    "/target:library",
    "/optimize+",
    "/deterministic+",
    "/langversion:7.3",
    "/warn:4",
    "/warnaserror+",
    "/out:$output"
)

foreach ($reference in $references) {
    $arguments += "/reference:$reference"
}
$arguments += $sources

& $dotnet @arguments
if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE"
}

$hash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash
Write-Output "RUNTIME_DLL=$output"
Write-Output "RUNTIME_SHA256=$hash"
Write-Output "BUILD_OK"

