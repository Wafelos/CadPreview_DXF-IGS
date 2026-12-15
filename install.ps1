# Реєструє CadPreview як обробник ескізів Провідника для .dxf / .igs / .iges.
# Лише для поточного користувача (HKCU), права адміністратора не потрібні.
# Після цього Провідник показує зображення файлу на значку та в панелі перегляду (Alt+P).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dll  = Join-Path $root 'bin\CadPreview.dll'
if (-not (Test-Path -LiteralPath $dll)) { throw "Немає $dll - спершу запустіть build.ps1" }

# Файли, скопійовані з інтернету / пошти / іншого комп'ютера, Windows позначає як
# «отримані з мережі» і тоді блокує DLL та показує попередження. Знімаємо цю позначку
# з файлів самої програми.
Get-ChildItem -LiteralPath $root -Recurse -File | ForEach-Object {
    try { Unblock-File -LiteralPath $_.FullName -ErrorAction Stop } catch { }
}

$clsid = '{5D2A7B6E-3F41-4C8B-9E57-A1C0D4F2B683}'
$thumb = '{e357fccd-a995-4576-b01f-234630154e96}'
$asm   = [Reflection.AssemblyName]::GetAssemblyName($dll)
$base  = "HKCU:\Software\Classes\CLSID\$clsid"

New-Item -Path $base -Force | Out-Null
Set-ItemProperty -Path $base -Name '(default)' -Value 'CadPreview: ескізи DXF та IGES'
foreach ($k in "$base\InprocServer32", "$base\InprocServer32\$($asm.Version)") {
    New-Item -Path $k -Force | Out-Null
    Set-ItemProperty -Path $k -Name 'Class'          -Value 'CadPreview.ThumbnailProvider'
    Set-ItemProperty -Path $k -Name 'Assembly'       -Value $asm.FullName
    Set-ItemProperty -Path $k -Name 'RuntimeVersion' -Value 'v4.0.30319'
    Set-ItemProperty -Path $k -Name 'CodeBase'       -Value ('file:///' + $dll.Replace('\', '/'))
}
Set-ItemProperty -Path "$base\InprocServer32" -Name '(default)'      -Value 'mscoree.dll'
Set-ItemProperty -Path "$base\InprocServer32" -Name 'ThreadingModel' -Value 'Both'

foreach ($ext in '.dxf', '.igs', '.iges') {
    $k = "HKCU:\Software\Classes\$ext\shellex\$thumb"
    New-Item -Path $k -Force | Out-Null
    Set-ItemProperty -Path $k -Name '(default)' -Value $clsid
}

# Повідомити Провідник про зміну (не критично: якщо не вдалося, досить натиснути F5).
try {
    Add-Type -Namespace CadPreviewSetup -Name Shell -MemberDefinition '[DllImport("shell32.dll")] public static extern void SHChangeNotify(int eventId, uint flags, IntPtr a, IntPtr b);'
    [CadPreviewSetup.Shell]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
} catch { }
Write-Host 'Готово. Відкрийте папку з DXF/IGS у Провіднику та ввімкніть панель перегляду (Alt+P).'
