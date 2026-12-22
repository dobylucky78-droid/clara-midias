# Gera uma versão ASSINADA do Clara Mídias: publica o programa, assina o .exe e a .dll, monta o instalador,
# assina o instalador e copia para a área de trabalho (com número e com o nome fixo) e a pasta da pendrive.
# Antes: abrir o SimplySign Desktop e entrar (e-mail + código do app SimplySign no celular).
# Uso:  powershell -ExecutionPolicy Bypass -File midias\instalador\gerar_versao_midias.ps1
param([switch]$SemAssinar)   # -SemAssinar: instalador de teste, sem assinatura e sem cópias
$ErrorActionPreference = 'Stop'
$pastaMidias = Split-Path $PSScriptRoot -Parent               # ...\Lumen\midias
$lumen = Split-Path $pastaMidias -Parent                      # ...\Lumen
$signtool = Join-Path $lumen 'instalador\signtool\signtool.exe'
$assinante = 'Open Source Developer Marcio Aurelio Rios Martins'
$carimbo = 'http://time.certum.pl'
$iscc = Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'

function Assinar($arquivo) {
  if ($SemAssinar) { Write-Host "(teste) sem assinar: $arquivo"; return }
  Write-Host "Assinando $arquivo"
  & $signtool sign /n $assinante /fd sha256 /tr $carimbo /td sha256 /d 'Clara Mídias' $arquivo
  if ($LASTEXITCODE) { throw "Falhou ao assinar $arquivo (o SimplySign Desktop está aberto e conectado?)" }
  & $signtool verify /pa /q $arquivo
  if ($LASTEXITCODE) { throw "Assinatura não conferiu: $arquivo" }
}

# versão: a do .iss tem de ser a mesma do .csproj
$iss = Join-Path $PSScriptRoot 'ClaraMidias.iss'
$versao = ([regex]'#define Versao "([^"]+)"').Match((Get-Content $iss -Raw -Encoding utf8)).Groups[1].Value
$csproj = Join-Path $pastaMidias 'programa\ClaraMidias.csproj'
$vproj = ([regex]'<Version>([^<]+)</Version>').Match((Get-Content $csproj -Raw -Encoding utf8)).Groups[1].Value
if ($versao -ne $vproj) { throw "Versões diferentes: instalador $versao, programa $vproj" }
$nomeInstalador = "Instalar Clara Midias $versao.exe"

# 1) publicar
$saida = Join-Path $PSScriptRoot 'saida'
if (Test-Path $saida) { Remove-Item -Recurse -Force $saida }
Push-Location (Join-Path $pastaMidias 'programa')
dotnet publish ClaraMidias.csproj -c Release -o $saida | Select-Object -Last 1
if ($LASTEXITCODE) { throw 'dotnet publish falhou' }
Pop-Location
# sobras do publish que não servem ao programa
Get-ChildItem $saida -Include '*.lib', '*.pdb', 'Microsoft.Web.WebView2.*.xml' -Recurse | Remove-Item -Force

# 2) assinar o programa
Assinar (Join-Path $saida 'ClaraMidias.exe')
Assinar (Join-Path $saida 'ClaraMidias.dll')

# 3) instalador
& $iscc /Q $iss
if ($LASTEXITCODE) { throw 'Inno Setup falhou' }
$instalador = Join-Path $PSScriptRoot $nomeInstalador
Assinar $instalador

if ($SemAssinar) { Write-Host "Instalador de TESTE (sem assinatura): $instalador"; return }
# 4) cópias (nome fixo: o link .../clara-midias/releases/latest/download/Instalar-Clara-Midias.exe baixa sempre a mais nova)
# Projeto MiguelAngelus\Clara Mídias\Instaladores (a pasta acima de Lumen)
$proj = Split-Path $lumen -Parent
$desktop = Join-Path $proj 'Clara Mídias\Instaladores'
New-Item -ItemType Directory -Force $desktop | Out-Null
Copy-Item $instalador (Join-Path $desktop $nomeInstalador) -Force
Copy-Item $instalador (Join-Path $desktop 'Instalar-Clara-Midias.exe') -Force
$pendrive = Join-Path $proj 'Pendrive MiguelAngelus'
if (Test-Path $pendrive) { Copy-Item $instalador (Join-Path $pendrive $nomeInstalador) -Force }
Write-Host ("Pronto: $nomeInstalador assinado por $assinante ({0:N0} MB)" -f ((Get-Item $instalador).Length / 1MB))
