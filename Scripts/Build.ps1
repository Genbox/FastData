param(
    [ValidateSet("Debug", "Release")]
    [string]$Config = "Debug"
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

. "$PSScriptRoot/Common.ps1"

$Root = (Resolve-Path "$PSScriptRoot/..").Path
$Solution = "$Root/FastData.slnx"

Invoke-DotNet restore $Solution --locked-mode
Invoke-DotNet build $Solution -c $Config --no-restore
# The language harnesses run their native tests in Docker as part of the solution tests.
Invoke-DotNet test --solution $Solution -c $Config --no-build