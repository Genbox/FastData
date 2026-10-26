# Generates the large datasets in TestData. Output is deterministic: every generator uses a fixed seed.
param(
    [string]$OutputDir = "$PSScriptRoot/../TestData",
    [int]$LargeCount = 3000000
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$OutputDir = (Resolve-Path $OutputDir).Path

function New-Section([string]$Name, [System.Collections.IEnumerable]$Values) {
    return [pscustomobject]@{ Name = $Name; Values = $Values }
}

# Writes each section's values, preceded by a "#" comment header when the section has a name. A blank line follows each header
# and separates sections; the importer skips both.
function Write-Sections([string]$Name, [object[]]$Sections) {
    $path = Join-Path $OutputDir $Name
    [System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($path)) | Out-Null
    $writer = [System.IO.StreamWriter]::new($path, $false, [System.Text.UTF8Encoding]::new($false))

    try {
        $first = $true
        foreach ($section in $Sections) {
            $lines = [System.Collections.Generic.List[string]]::new()
            if ($section.Name) {
                if (-not $first) { $lines.Add('') }
                $lines.AddRange([string[]]@('#', "# $($section.Name)", '#', ''))
            }

            foreach ($value in $section.Values) {
                $lines.Add([System.Convert]::ToString($value, [System.Globalization.CultureInfo]::InvariantCulture))
            }

            foreach ($line in $lines) {
                if (-not $first) { $writer.Write("`n") }
                $writer.Write($line)
                $first = $false
            }
        }
    }
    finally {
        $writer.Dispose()
    }

    Write-Host "Wrote $Name"
}

function Write-Values([string]$Name, [System.Collections.IEnumerable]$Values) {
    Write-Sections $Name @(New-Section $null $Values)
}

# Fisher-Yates shuffle so files are not pre-sorted and preparation must sort them.
function Get-Shuffled([System.Collections.IList]$Values, [int]$Seed) {
    $random = [System.Random]::new($Seed)

    for ($i = $Values.Count - 1; $i -gt 0; $i--) {
        $j = $random.Next($i + 1)
        $swap = $Values[$i]
        $Values[$i] = $Values[$j]
        $Values[$j] = $swap
    }

    return , $Values
}

function Get-UniqueRandom([int]$Count, [long]$Min, [long]$Max, [int]$Seed) {
    $random = [System.Random]::new($Seed)
    $set = [System.Collections.Generic.HashSet[long]]::new()
    $values = [System.Collections.Generic.List[long]]::new($Count)

    while ($values.Count -lt $Count) {
        $value = $random.NextInt64($Min, $Max)
        if ($set.Add($value)) { $values.Add($value) }
    }

    return , $values
}

$ModelCount = 4096

# One file per integer model, 4,096 values each (one default segment).
$linear = [long[]]::new($ModelCount)
$piecewise = [long[]]::new($ModelCount)
$exponential = [long[]]::new($ModelCount)
$powerLaw = [long[]]::new($ModelCount)
$periodic = [long[]]::new($ModelCount)
$denseRanges = [long[]]::new($ModelCount)
$bitPattern = [long[]]::new($ModelCount)
$gapCycle = @(1, 3, 7, 2)
$pieceSteps = @(1, 5, 2, 20)
[long]$periodicValue = 0
[long]$piecewiseValue = 0

for ($i = 0; $i -lt $ModelCount; $i++) {
    $linear[$i] = 1000 + (7 * $i)
    $piecewiseValue += $pieceSteps[[int][Math]::Floor($i / 1024)]
    $piecewise[$i] = $piecewiseValue
    # Adding the index keeps values unique where the rounded curve is flat.
    $exponential[$i] = [long][Math]::Round(1000 * [Math]::Pow(1.002, $i)) + $i
    $powerLaw[$i] = [long][Math]::Floor([Math]::Pow($i, 2.5)) + $i
    $periodicValue += $gapCycle[$i % $gapCycle.Count]
    $periodic[$i] = $periodicValue
    # Runs of 32 consecutive values separated by gaps of 100.
    $denseRanges[$i] = ([Math]::Floor($i / 32) * 132) + ($i % 32)
}

# Irregularly spaced multiples of 64 with a constant high bit: aligned and fixed bits without a linear progression.
$bitRandom = Get-UniqueRandom $ModelCount 0 (1 -shl 24) 14
for ($i = 0; $i -lt $ModelCount; $i++) { $bitPattern[$i] = 0x40000000 -bor ($bitRandom[$i] -shl 6) }

# One section per slope, each shuffled on its own so the file as a whole is still unsorted.
$pieceSections = for ($piece = 0; $piece -lt $pieceSteps.Count; $piece++) {
    [long[]]$slice = $piecewise[($piece * 1024)..((($piece + 1) * 1024) - 1)]
    New-Section "Slope $($pieceSteps[$piece])" (Get-Shuffled $slice (20 + $piece))
}

Write-Values 'Integers/Models/linear.txt' (Get-Shuffled $linear 1)
Write-Sections 'Integers/Models/piecewise-linear.txt' $pieceSections
Write-Values 'Integers/Models/exponential.txt' (Get-Shuffled $exponential 3)
Write-Values 'Integers/Models/power-law.txt' (Get-Shuffled $powerLaw 4)
Write-Values 'Integers/Models/periodic-gaps.txt' (Get-Shuffled $periodic 5)
Write-Values 'Integers/Models/dense-ranges.txt' (Get-Shuffled $denseRanges 6)
Write-Values 'Integers/Models/bit-pattern.txt' (Get-Shuffled $bitPattern 7)
Write-Values 'Integers/Models/uniform-random.txt' (Get-UniqueRandom $ModelCount 0 4294967296 8)

# Consecutive regimes of one segment each, so segmentation and merging have boundaries to find.
# Each regime starts above the previous one; the last two repeat a model to give the merger an adjacent match.
$regimes = [System.Collections.Generic.List[object]]::new()
[long]$base = 0

function Add-Regime([string]$Name, [long[]]$Values) {
    # The model arrays were shuffled in place above, so sort a copy before shifting it past the previous regime.
    $sorted = [long[]]$Values.Clone()
    [Array]::Sort($sorted)
    $offset = $script:base - $sorted[0]
    $shifted = [long[]]::new($sorted.Length)
    for ($i = 0; $i -lt $sorted.Length; $i++) { $shifted[$i] = $sorted[$i] + $offset }
    $script:base = $shifted[$shifted.Length - 1] + 1000
    $script:regimes.Add((New-Section $Name (Get-Shuffled $shifted (10 + $script:regimes.Count))))
}

Add-Regime 'Linear' $linear
Add-Regime 'Exponential' $exponential
Add-Regime 'Periodic gaps' $periodic
Add-Regime 'Uniform random' ([long[]]((Get-UniqueRandom $ModelCount 0 100000000 9) | Sort-Object))
Add-Regime 'Dense ranges' $denseRanges
Add-Regime 'Power law' $powerLaw
Add-Regime 'Power law (repeated)' $powerLaw
Write-Sections 'Integers/segmented-regimes.txt' $regimes.ToArray()

# Floating-point and string sets above the preparation sorters' 2,048-value threshold and the segmentation threshold.
$floatRandom = [System.Random]::new(11)
$floats = [double[]]::new(10000)
for ($i = 0; $i -lt $floats.Length; $i++) { $floats[$i] = ($floatRandom.NextDouble() * 2.0) - 1.0 }
Write-Values 'FloatingPoint/random-10k.txt' $floats

$stringRandom = [System.Random]::new(12)
$strings = [string[]]::new(5000)
$prefixes = @('user', 'order', 'invoice', 'session')
for ($i = 0; $i -lt $strings.Length; $i++) {
    $strings[$i] = '{0}-{1:x8}' -f $prefixes[$stringRandom.Next($prefixes.Count)], $stringRandom.Next()
}
Write-Values 'Strings/ids-5k.txt' $strings

# Above the UI's 2,000,000-value sampling threshold.
$largeRandom = [System.Random]::new(13)
$large = [int[]]::new($LargeCount)
for ($i = 0; $i -lt $large.Length; $i++) { $large[$i] = $largeRandom.Next([int]::MinValue, [int]::MaxValue) }
Write-Values 'Integers/large-random.txt' $large