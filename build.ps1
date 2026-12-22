param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Split-Path -Parent $compiler
if (-not $OutputDirectory) { $OutputDirectory = $projectRoot }
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$outputExe = Join-Path $OutputDirectory 'NexusPanel.exe'
$references = @('System.dll','System.Core.dll','System.Drawing.dll','System.Xml.dll','System.Windows.Forms.dll','System.Management.dll','System.Web.Extensions.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$references += @('WindowsBase.dll','PresentationCore.dll') | ForEach-Object { '/reference:' + (Join-Path $framework ('WPF\' + $_)) }
$sources = Get-ChildItem -LiteralPath (Join-Path $projectRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
$arguments = @('/nologo','/target:winexe','/platform:x64','/optimize+','/utf8output',('/out:' + $outputExe))
$iconPath = Join-Path $projectRoot 'nexus.ico'
if (-not (Test-Path -LiteralPath $iconPath)) { throw 'O ícone nexus.ico é obrigatório para compilar.' }
$arguments += ('/win32icon:' + $iconPath)
$arguments += ('/resource:' + $iconPath + ',NexusPanel.Icon')
$references += @('System.IO.Compression.dll','System.IO.Compression.FileSystem.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
& $compiler @arguments @references @sources
if ($LASTEXITCODE -ne 0) { throw 'Compilação falhou.' }
if ($OutputDirectory -ne $projectRoot) { Copy-Item -LiteralPath (Join-Path $projectRoot 'NexusPanel.exe.config') -Destination ($outputExe + '.config') -Force }
Write-Output ('Aplicativo criado: ' + $outputExe)
