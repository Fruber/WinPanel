<#
Crea il pacchetto distribuibile di WinPanel: app Windows con il firmware del pannello incluso.

  .\tools\package.ps1                      compila firmware e app, crea dist\WinPanel-<versione dell'app>.zip
  .\tools\package.ps1 -IncludeEsptool      include anche esptool.exe (scaricato dalle release di Espressif su
                                           GitHub) per la "ricarica da zero" sui PC senza ESP-IDF
  .\tools\package.ps1 -SelfContained       include il runtime .NET (pacchetto piu' grande, non richiede .NET 10)
  .\tools\package.ps1 -SkipFirmwareBuild   usa il firmware gia' compilato in firmware\build

Il pacchetto contiene WinPanel.exe, la cartella firmware (winpanel.bin, bootloader, partizioni, flash_args) e, con
-IncludeEsptool, la cartella esptool.
#>
param(
    [switch]$IncludeEsptool,
    [switch]$SelfContained,
    [switch]$SkipFirmwareBuild,
    [string]$IdfProfile = "C:\Espressif\tools\Microsoft.v6.1.PowerShell_profile.ps1"
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$fw = Join-Path $root "firmware"
$app = Join-Path $root "windows\WinPanel"

# --- firmware
if (-not $SkipFirmwareBuild) {
    Write-Host "Compilazione del firmware..." -ForegroundColor Cyan
    if (-not (Test-Path $IdfProfile)) { throw "Ambiente ESP-IDF non trovato ($IdfProfile): usa -SkipFirmwareBuild o -IdfProfile" }
    . $IdfProfile *> $null
    Push-Location $fw
    try {
        idf.py build
        if ($LASTEXITCODE -ne 0) { throw "compilazione del firmware non riuscita" }
    } finally { Pop-Location }
}
foreach ($f in "winpanel.bin", "flash_args", "ota_data_initial.bin", "bootloader\bootloader.bin", "partition_table\partition-table.bin") {
    if (-not (Test-Path (Join-Path $fw "build\$f"))) { throw "manca firmware\build\${f}: compila il firmware" }
}
$fwVersion = (Select-String -Path (Join-Path $fw "CMakeLists.txt") -Pattern 'PROJECT_VER "([^"]+)"').Matches[0].Groups[1].Value
# versione dell'app (WinPanel.csproj): puo' cambiare senza firmware nuovo, che resta alla sua versione
$version = (Select-String -Path (Join-Path $app "WinPanel.csproj") -Pattern '<Version>([^<]+)</Version>').Matches[0].Groups[1].Value
Write-Host "App $version, firmware $fwVersion" -ForegroundColor Green

# --- esptool autonomo (facoltativo)
$esptoolDir = Join-Path $app "esptool"
if ($IncludeEsptool -and -not (Test-Path (Join-Path $esptoolDir "esptool.exe"))) {
    Write-Host "Download di esptool (github.com/espressif/esptool)..." -ForegroundColor Cyan
    $rel = Invoke-RestMethod "https://api.github.com/repos/espressif/esptool/releases/latest" -Headers @{ "User-Agent" = "WinPanel-package" }
    $asset = $rel.assets | Where-Object { $_.name -match "windows-amd64\.zip$" } | Select-Object -First 1
    if (-not $asset) { throw "pacchetto Windows di esptool non trovato nella release $($rel.tag_name)" }
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ("esptool-" + [Guid]::NewGuid())
    New-Item -ItemType Directory $tmp | Out-Null
    $zip = Join-Path $tmp $asset.name
    Invoke-WebRequest $asset.browser_download_url -OutFile $zip
    Expand-Archive $zip -DestinationPath (Join-Path $tmp "x")
    $exe = Get-ChildItem (Join-Path $tmp "x") -Recurse -Filter esptool.exe | Select-Object -First 1
    if (-not $exe) { throw "esptool.exe non trovato nell'archivio" }
    New-Item -ItemType Directory -Force $esptoolDir | Out-Null
    # solo esptool.exe con licenza (GPL) e README: gli altri strumenti (espefuse, espsecure...) non servono
    foreach ($n in "esptool.exe", "LICENSE", "README.md") {
        $src = Join-Path $exe.DirectoryName $n
        if (Test-Path $src) { Copy-Item $src $esptoolDir -Force }
    }
    Remove-Item $tmp -Recurse -Force
    Write-Host "esptool $($rel.tag_name) incluso" -ForegroundColor Green
}

# --- app
$out = Join-Path $root "dist\WinPanel-$version"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
Write-Host "Pubblicazione dell'app..." -ForegroundColor Cyan
$sc = if ($SelfContained) { "true" } else { "false" }
dotnet publish (Join-Path $app "WinPanel.csproj") -c Release -r win-x64 --self-contained $sc -o $out -p:Version=$version
if ($LASTEXITCODE -ne 0) { throw "pubblicazione dell'app non riuscita" }
if (-not (Test-Path (Join-Path $out "firmware\winpanel.bin"))) { throw "il firmware non e' stato copiato nel pacchetto" }

$zipOut = Join-Path $root "dist\WinPanel-$version.zip"
if (Test-Path $zipOut) { Remove-Item $zipOut -Force }
Compress-Archive -Path (Join-Path $out "*") -DestinationPath $zipOut
$mb = [math]::Round((Get-Item $zipOut).Length / 1MB, 1)
Write-Host "Pacchetto pronto: $zipOut ($mb MB)" -ForegroundColor Green
if (-not (Test-Path (Join-Path $out "esptool\esptool.exe"))) {
    Write-Host "Nota: senza -IncludeEsptool la ricarica da zero richiede ESP-IDF o esptool.exe nel PATH sul PC di destinazione." -ForegroundColor Yellow
}
if (-not $SelfContained) {
    Write-Host "Nota: sul PC di destinazione serve il runtime .NET 10 Desktop (oppure usa -SelfContained)." -ForegroundColor Yellow
}
