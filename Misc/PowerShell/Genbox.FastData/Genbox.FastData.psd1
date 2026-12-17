@{
    RootModule        = 'Genbox.FastData.psm1'
    # Builder replaces the version with the version of the packed assemblies.
    ModuleVersion     = '0.0.0'
    GUID              = 'd1a5f1e6-b2df-4e63-8a5c-4f1ec1d345a3'
    Author            = 'Ian Qvist'
    Description       = 'Data structure generator for high-performance lookups of static data'
    PowerShellVersion = '7.6'
    CompatiblePSEditions = @('Core')
    FunctionsToExport = @('Invoke-FastData')
    PrivateData = @{
        PSData = @{
            Tags = @('FastData', 'Generator', 'PSEdition_Core', 'Windows', 'Linux', 'MacOS')
            ProjectUri = 'https://github.com/Genbox/FastData'
            LicenseUri = 'https://github.com/Genbox/FastData/blob/main/LICENSE.txt'
        }
    }
}
