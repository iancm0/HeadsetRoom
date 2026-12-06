# Compila o HeadsetRoom e gera DUAS saidas em dist\:
#   dist\HeadsetRoom.exe                       arquivo unico, precisa do .NET 10 Desktop Runtime instalado
#   dist\HeadsetRoom-autonomo\HeadsetRoom.exe  arquivo unico self-contained (win-x64), roda sem instalar nada
# Uso: powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
# Precisa do .NET 10 SDK (dotnet --list-sdks). Nao baixa nada alem dos pacotes de runtime do proprio SDK
# (o publish self-contained usa o runtime win-x64 que vem com o SDK/pacotes ja restaurados; se faltar, o NuGet baixa).
$ErrorActionPreference = 'Stop'
$raiz = $PSScriptRoot
$proj = Join-Path $raiz 'src\HeadsetRoom\HeadsetRoom.csproj'
$dist = Join-Path $raiz 'dist'
$tmp  = Join-Path $raiz 'obj\publish'

$sdk = & dotnet --list-sdks 2>$null | Where-Object { $_ -match '^10\.' }
if (-not $sdk) { throw 'SDK do .NET 10 nao encontrado (dotnet --list-sdks).' }

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
if (Test-Path $tmp)  { Remove-Item $tmp  -Recurse -Force }
New-Item -ItemType Directory -Force $dist | Out-Null

function Publicar([string]$destino, [string[]]$extra) {
    & dotnet publish $proj -c Release -r win-x64 -o $destino `
        -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
        -p:PublishTrimmed=false @extra
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish falhou ($LASTEXITCODE)" }
}

# 1) dependente do runtime (pequeno)
$dep = Join-Path $tmp 'dependente'
Publicar $dep @('--self-contained', 'false')
Copy-Item (Join-Path $dep 'HeadsetRoom.exe') (Join-Path $dist 'HeadsetRoom.exe')

# 2) autonomo (self-contained)
$aut = Join-Path $tmp 'autonomo'
Publicar $aut @('--self-contained', 'true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true')
New-Item -ItemType Directory -Force (Join-Path $dist 'HeadsetRoom-autonomo') | Out-Null
Copy-Item (Join-Path $aut 'HeadsetRoom.exe') (Join-Path $dist 'HeadsetRoom-autonomo\HeadsetRoom.exe')

Remove-Item $tmp -Recurse -Force
Get-ChildItem $dist -Recurse -File | ForEach-Object { '{0}  {1:N1} MB' -f $_.FullName.Substring($raiz.Length + 1), ($_.Length / 1MB) }
