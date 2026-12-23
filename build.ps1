param(
    [string]$ZeepkistDir = $env:ZEEPKIST_DIR
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

if (-not $ZeepkistDir) {
    throw "Please pass -ZeepkistDir 'C:\Path\To\Zeepkist' or set the ZEEPKIST_DIR environment variable."
}

if (-not (Test-Path (Join-Path $ZeepkistDir 'Zeepkist_Data\Managed'))) {
    throw "Could not find Zeepkist_Data\Managed under '$ZeepkistDir'."
}

dotnet build "$root\src\SplitScreen.Mod\SplitScreen.Mod.csproj" -c Release "-p:ZeepkistDir=$ZeepkistDir"
New-Item -ItemType Directory -Force -Path "$root\artifacts" | Out-Null
Copy-Item "$root\src\SplitScreen.Mod\bin\Release\net472\SplitScreenTimeAttack.dll" "$root\artifacts\" -Force
Write-Host "Built: $root\artifacts\SplitScreenTimeAttack.dll"
