# Builds Shoebox.exe with the C# compiler that ships inside Windows. Nothing to install.
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $wpf = "$fw\WPF"
$out = if ($Test) { "$root\build\ShoeboxTest.exe" } else { "$root\Shoebox.exe" }
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null
$refs = @('System.dll','System.Core.dll','System.Xaml.dll','System.Web.Extensions.dll','Microsoft.CSharp.dll','System.Printing.dll') | ForEach-Object { if ($_ -eq 'System.Printing.dll') { "/r:$wpf\$_" } else { "/r:$fw\$_" } }
$refs += 'PresentationCore.dll','PresentationFramework.dll','WindowsBase.dll','ReachFramework.dll','UIAutomationTypes.dll' | ForEach-Object { "/r:$wpf\$_" }
$src = Get-ChildItem "$root\src\*.cs" | ForEach-Object FullName
$opt = @('/nologo','/target:winexe','/platform:x64','/optimize+','/unsafe','/warn:3','/codepage:65001',"/out:$out","/win32icon:$root\assets\app.ico","/win32manifest:$root\assets\app.manifest","/resource:$root\assets\logo.png,logo.png")
if ($Test) { $opt += '/define:TEST'; $src += Get-ChildItem "$root\tests\*.cs" | ForEach-Object FullName }
& "$fw\csc.exe" @opt @refs @src
if ($LASTEXITCODE) { throw 'Build failed' }
"Built $out ($([math]::Round((Get-Item $out).Length/1KB)) KB)"
if (-not $Test) {
    $setup = "$root\ShoeboxSetup.exe"
    & "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$setup" "/win32icon:$root\assets\app.ico" "/win32manifest:$root\assets\app.manifest" "/resource:$out,Shoebox.exe" "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/r:$fw\System.Windows.Forms.dll" "/r:$fw\Microsoft.CSharp.dll" "$root\installer\Setup.cs"
    if ($LASTEXITCODE) { throw 'Installer build failed' }
    "Built $setup ($([math]::Round((Get-Item $setup).Length/1KB)) KB)"
}
