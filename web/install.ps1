# ==============================================================================
#  NYSHIMURA DIAG - Instalador / Launcher Rapido via PowerShell
#  Uso: irm https://nyshimura.pe.hu/get | iex
# ==============================================================================
$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

Clear-Host
Write-Host ""
Write-Host "  ============================================================" -ForegroundColor Cyan
Write-Host "    NYSHIMURA DIAG v2.3 - Suite Tecnica de Bancada Windows" -ForegroundColor White
Write-Host "    https://nyshimura.pe.hu" -ForegroundColor DarkCyan
Write-Host "  ============================================================" -ForegroundColor Cyan
Write-Host ""

# 1. Verifica privilegios de Administrador (reabre elevado se necessario)
$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator
)
if (-not $isAdmin) {
    Write-Host "  [!] Solicitando privilegios de Administrador..." -ForegroundColor Yellow
    $cmd = "irm https://nyshimura.pe.hu/get | iex"
    Start-Process powershell.exe -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -Command `"$cmd`""
    exit
}

$installDir = Join-Path $env:LOCALAPPDATA "NyshimuraDiag"
$bust       = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
$zipUrl     = "https://nyshimura.pe.hu/releases/NyshimuraDiag_Portable.zip?v=$bust"
$zipPath    = Join-Path $env:TEMP "NyshimuraDiag_Portable_$bust.zip"
$exePath    = Join-Path $installDir "NyshimuraDiag.exe"

New-Item -ItemType Directory -Force -Path $installDir | Out-Null

Write-Host "  [1/3] Baixando versao mais recente de nyshimura.pe.hu..." -ForegroundColor Cyan
try {
    if (Get-Command curl.exe -ErrorAction SilentlyContinue) {
        & curl.exe -fL -H "Cache-Control: no-cache" --progress-bar $zipUrl -o $zipPath
        if ($LASTEXITCODE -ne 0) { throw "Falha no download via curl (codigo $LASTEXITCODE)" }
    } else {
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $zipUrl -OutFile $zipPath -UseBasicParsing -Headers @{ "Cache-Control" = "no-cache" }
    }
} catch {
    Write-Host "  [X] Erro ao baixar o pacote: $_" -ForegroundColor Red
    Read-Host "  Pressione ENTER para sair"
    exit 1
}

Write-Host "  [2/3] Atualizando arquivos em $installDir ..." -ForegroundColor Cyan
try {
    Get-Process -Name "NyshimuraDiag" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 400

    # Remove arquivos antigos preservando Laudos, configuracoes da IA e ferramentas instaladas
    Get-ChildItem -Path $installDir -Force | Where-Object { $_.Name -notin @("Laudos", "ai_config.json", "ai_usage.json", "ai_prompt_history.json", "Tools") } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

    Expand-Archive -Path $zipPath -DestinationPath $installDir -Force
    Remove-Item $zipPath -Force -ErrorAction SilentlyContinue
} catch {
    Write-Host "  [X] Erro ao extrair: $_" -ForegroundColor Red
    Read-Host "  Pressione ENTER para sair"
    exit 1
}

Write-Host "  [3/3] Iniciando Nyshimura Diag..." -ForegroundColor Green
if (Test-Path $exePath) {
    Start-Process -FilePath $exePath -WorkingDirectory $installDir
    Write-Host ""
    Write-Host "  [OK] Nyshimura Diag iniciado com sucesso!" -ForegroundColor Green
    Write-Host "  Salvo em: $exePath" -ForegroundColor DarkGray
    Write-Host ""
} else {
    Write-Host "  [X] Executavel nao encontrado apos extracao." -ForegroundColor Red
    Read-Host "  Pressione ENTER para sair"
}
