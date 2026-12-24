# Builds dist\WinToTV.exe with the C# compiler that ships with Windows. Nothing to install.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
New-Item -ItemType Directory -Force dist | Out-Null
& "$net\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:dist\WinToTV.exe `
    /win32icon:assets\icon.ico /win32manifest:app\app.manifest `
    /resource:app\MainWindow.xaml,MainWindow.xaml /resource:assets\icon.ico,icon.ico `
    "/lib:$net\WPF" /r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll `
    /r:System.Xml.Linq.dll,System.Windows.Forms.dll,System.Drawing.dll src\*.cs app\*.cs
if ($LASTEXITCODE) { throw 'The build failed.' }
Get-Item dist\WinToTV.exe | Select-Object Name, Length
