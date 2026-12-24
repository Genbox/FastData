function Invoke-FastData {
    param (
        [Parameter(Mandatory = $true)][ValidateSet("csharp", "cpp", "rust", "python")] [string]$Command,
        [string]$OutputFile,
        [ValidateSet("char", "double", "int8", "int16", "int32", "int64", "single", "string", "uint8", "uint16", "uint32", "uint64")]
        [string]$DataType = "string",
        [ValidateSet("Auto", "Array", "BinarySearch", "Conditional", "HashTable")]
        [string]$StructureType = "Auto",
        [Parameter(Mandatory = $true)] [string]$InputFile,
        [string]$Namespace,
        [string]$ClassName = "FastData",
        [ValidateSet("Python", "Cython")]
        [string]$Variant = "Python"
    )

    $libDir = Join-Path $PSScriptRoot "lib"
    Get-ChildItem -Path $libDir -Filter "Genbox.FastData*.dll" | ForEach-Object {
        [System.Reflection.Assembly]::LoadFrom($_.FullName) | Out-Null
    }

    function Get-DataTypeInfo {
        param ([string]$Name)

        switch ($Name) {
            "string" { return [string], { param ($value) [string]$value } }
            "char" { return [char], { param ($value) if ($value.Length -ne 1) { throw "Invalid char value: '$value'" } [char]$value[0] } }
            "int8" { return [sbyte], { param ($value) [sbyte]::Parse($value, [Globalization.CultureInfo]::InvariantCulture) } }
            "uint8" { return [byte], { param ($value) [byte]::Parse($value, [Globalization.CultureInfo]::InvariantCulture) } }
            "int16" { return [short], { param ($value) [short]::Parse($value, [Globalization.CultureInfo]::InvariantCulture) } }
            "uint16" { return [ushort], { param ($value) [ushort]::Parse($value, [Globalization.CultureInfo]::InvariantCulture) } }
            "int32" { return [int], { param ($value) [int]::Parse($value, [Globalization.CultureInfo]::InvariantCulture) } }
            "uint32" { return [uint], { param ($value) [uint]::Parse($value, [Globalization.CultureInfo]::InvariantCulture) } }
            "int64" { return [long], { param ($value) [long]::Parse($value, [Globalization.CultureInfo]::InvariantCulture) } }
            "uint64" { return [ulong], { param ($value) [ulong]::Parse($value, [Globalization.CultureInfo]::InvariantCulture) } }
            "single" { return [float], { param ($value) [float]::Parse($value, [Globalization.CultureInfo]::InvariantCulture) } }
            "double" { return [double], { param ($value) [double]::Parse($value, [Globalization.CultureInfo]::InvariantCulture) } }
            default { throw "Unsupported data type: $Name" }
        }
    }

    $typeInfo = Get-DataTypeInfo $DataType
    $keyType = $typeInfo[0]
    $converter = $typeInfo[1]
    $lines = @(Get-Content -Path $InputFile)
    $data = [Array]::CreateInstance($keyType, $lines.Count)

    for ($i = 0; $i -lt $lines.Count; $i++) {
        $data.SetValue((& $converter $lines[$i]), $i)
    }

    if ($keyType -eq [string]) {
        $config = [Genbox.FastData.Config.StringDataConfig]::new()
    } else {
        $config = [Genbox.FastData.Config.NumericDataConfig]::new()
    }

    $config.StructureTypeOverride = [System.Enum]::Parse([Genbox.FastData.Enums.StructureType], $StructureType)

    if ($Command -eq "csharp") {
        $cfg = [Genbox.FastData.Generator.CSharp.CSharpCodeGeneratorConfig]::new($ClassName)
        $cfg.Namespace = $Namespace
        $generator = [Genbox.FastData.Generator.CSharp.CSharpCodeGenerator]::new($cfg)
    } elseif ($Command -eq "cpp") {
        $cfg = [Genbox.FastData.Generator.CodeGeneratorConfig]::new($ClassName, [Genbox.FastData.Enums.GeneratorEncoding]::Utf8Bytes)
        $generator = [Genbox.FastData.Generator.CPlusPlus.CPlusPlusCodeGenerator]::new($cfg)
    } elseif ($Command -eq "rust") {
        $cfg = [Genbox.FastData.Generator.CodeGeneratorConfig]::new($ClassName, [Genbox.FastData.Enums.GeneratorEncoding]::Utf8Bytes)
        $generator = [Genbox.FastData.Generator.Rust.RustCodeGenerator]::new($cfg)
    } elseif ($Command -eq "python") {
        $cfg = [Genbox.FastData.Generator.CodeGeneratorConfig]::new($ClassName, [Genbox.FastData.Enums.GeneratorEncoding]::Utf8Bytes)
        $generator = [Genbox.FastData.Generator.Python.PythonCodeGenerator]::new($cfg, [Genbox.FastData.Generator.Python.PythonVariant]$Variant)
    }

    $source = [Genbox.FastData.Frontend.FrontendGenerator]::Generate($data, $null, $config, $generator, $null)

    if ($OutputFile) {
        $source | Out-File -Encoding UTF8 -FilePath $OutputFile
    } else {
        Write-Output $source
    }
}

Export-ModuleMember -Function Invoke-FastData