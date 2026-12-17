# 編譯「睡覺模式.exe」建置腳本
$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not (Test-Path $csc)) {
    throw "找不到 csc.exe: $csc"
}

$sources = @(
    (Join-Path $scriptDir "SleepMode.cs"),
    (Join-Path $scriptDir "Localization.cs"),
    (Join-Path $scriptDir "WakeAnalyzer.cs"),
    (Join-Path $scriptDir "DashboardForms.cs")
)
$ico = Join-Path $scriptDir "SleepMode.ico"
$out = Join-Path $scriptDir "睡覺模式.exe"

& $csc /nologo /target:winexe /optimize+ /codepage:65001 /utf8output /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "/win32icon:$ico" "/out:$out" $sources
if ($LASTEXITCODE -ne 0) {
    throw "編譯失敗，結束代碼：$LASTEXITCODE"
}

Write-Output "編譯成功：$out ($((Get-Item $out).Length) bytes)"
