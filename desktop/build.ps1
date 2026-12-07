$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet publish .\Garanti.Admin.csproj -c Release -r win-x64 --self-contained true -o .\publish
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Write-Host "Open desktop\publish\Garanti.Admin.exe. Keep the entire publish folder together."
