# Прибирає реєстрацію CadPreview (повертає все як було до install.ps1).
$clsid = '{5D2A7B6E-3F41-4C8B-9E57-A1C0D4F2B683}'
$thumb = '{e357fccd-a995-4576-b01f-234630154e96}'
foreach ($ext in '.dxf', '.igs', '.iges') {
    $k = "HKCU:\Software\Classes\$ext\shellex\$thumb"
    if (Test-Path $k) {
        if ((Get-ItemProperty $k).'(default)' -eq $clsid) { Remove-Item $k -Recurse -Force -Confirm:$false }
    }
}
$base = "HKCU:\Software\Classes\CLSID\$clsid"
if (Test-Path $base) { Remove-Item $base -Recurse -Force -Confirm:$false }
try {
    Add-Type -Namespace CadPreviewSetup -Name Shell -MemberDefinition '[DllImport("shell32.dll")] public static extern void SHChangeNotify(int eventId, uint flags, IntPtr a, IntPtr b);'
    [CadPreviewSetup.Shell]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
} catch { }
Write-Host 'CadPreview вимкнено. Файл CadPreview.dll звільниться після перезапуску Провідника.'
