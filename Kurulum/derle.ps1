# Kurulum dosyasını üretir: Kurulum\cikti\PencereCarki-Kurulum.exe
# Gerekenler: .NET 10 SDK ve Windows ile gelen .NET Framework 4 derleyicisi.
$ErrorActionPreference = 'Stop'
$kok    = Split-Path $PSScriptRoot
$cikti  = Join-Path $PSScriptRoot 'cikti'
$paket  = Join-Path $cikti 'paket'
$zip    = Join-Path $cikti 'paket.zip'
$csc    = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (Test-Path $cikti) { Remove-Item $cikti -Recurse -Force }
New-Item -ItemType Directory $paket | Out-Null

# .NET pakete dahil edilir, kuran kişinin ayrıca bir şey indirmesi gerekmez.
dotnet publish (Join-Path $kok 'PencereCarki.csproj') -c Release -r win-x64 --self-contained true `
    -p:DebugType=none -p:SatelliteResourceLanguages=tr -o $paket
if ($LASTEXITCODE) { throw 'Uygulama derlenemedi.' }
Copy-Item (Join-Path $kok 'LICENSE') $paket

$ortak = @(
    '/nologo', '/target:winexe', '/optimize+', '/codepage:65001',
    "/win32icon:$kok\simge.ico", "/win32manifest:$PSScriptRoot\kurulum.manifest",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
    '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll'
)
$kaynak = Join-Path $PSScriptRoot 'Kurulum.cs'

& $csc @ortak "/out:$paket\Kaldir.exe" $kaynak
if ($LASTEXITCODE) { throw 'Kaldir.exe derlenemedi.' }

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($paket, $zip, 'Optimal', $false)

& $csc @ortak "/resource:$zip,paket.zip" "/resource:$kok\LICENSE,LICENSE" "/resource:$kok\simge.ico,simge.ico" `
    "/out:$cikti\PencereCarki-Kurulum.exe" $kaynak
if ($LASTEXITCODE) { throw 'Kurulum dosyası derlenemedi.' }

Get-Item "$cikti\PencereCarki-Kurulum.exe" | Select-Object Name, Length
