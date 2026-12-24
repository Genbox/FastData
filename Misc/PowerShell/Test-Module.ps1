<#
.SYNOPSIS
Checks that the imported Genbox.FastData module loads its assemblies and generates code.

.DESCRIPTION
Builder runs this script after it imports the packed module in a new session. The module loads its assemblies on the first
call, so this calls Invoke-FastData: it generates C# from three keys with a forced structure type, which also sets the
init-only StructureTypeOverride property from PowerShell.
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$inputFile = Join-Path ([System.IO.Path]::GetTempPath()) "FastData-SmokeTest-$([guid]::NewGuid()).txt"
try {
    Set-Content -LiteralPath $inputFile -Value @('Labrador', 'German Shepherd', 'Golden Retriever')
    $source = (Invoke-FastData -Command csharp -InputFile $inputFile -ClassName 'Dogs' -StructureType HashTable) -join "`n"

    if ($source -notmatch '\bclass Dogs\b') {
        throw "Invoke-FastData produced no Dogs class. Output:`n$source"
    }

    # An omitted -Namespace reaches the generator as an empty string, which must not produce an unnamed namespace.
    if ($source -match '\bnamespace\s*;') {
        throw "Invoke-FastData produced a namespace without a name. Output:`n$source"
    }

    Write-Host 'Invoke-FastData generated the Dogs class.'
} finally {
    Remove-Item -LiteralPath $inputFile -ErrorAction SilentlyContinue
}
