# Збирає CadPreview.dll (розширення Провідника) та CadPreviewTest.exe (консольна перевірка).
# Потрібен лише .NET Framework 4.x, який уже є у Windows 10.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bin  = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $bin | Out-Null
$src  = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
$lib  = $src | Where-Object { $_ -notlike '*TestProgram.cs' }

& $csc /nologo /optimize+ /target:exe /platform:anycpu "/out:$bin\CadPreviewTest.exe" /codepage:65001 /r:System.Drawing.dll $src
if ($LASTEXITCODE -ne 0) { throw 'Помилка збирання CadPreviewTest.exe' }

$dll = Join-Path $bin 'CadPreview.dll'
try {
    & $csc /nologo /optimize+ /target:library /platform:anycpu "/out:$dll" /codepage:65001 /r:System.Drawing.dll $lib
    if ($LASTEXITCODE -ne 0) { throw 'csc' }
    Write-Host "Зібрано: $dll"
} catch {
    Write-Warning 'CadPreview.dll не перезаписано (ймовірно, файл зайнятий Провідником). Запустіть uninstall.ps1, потім build.ps1 та install.ps1.'
}
