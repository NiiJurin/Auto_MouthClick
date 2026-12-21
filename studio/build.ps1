[CmdletBinding()]
param([switch]$Preview,[switch]$Tests)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $csc = Join-Path $net 'csc.exe'
    $out = Join-Path $PSScriptRoot 'build'
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    New-Item -ItemType Directory -Path 'dist' -Force | Out-Null
    function Invoke-MacroCompiler {
        & $csc /nologo /codepage:65001 /optimize+ /platform:x64 /nowarn:0649 @args
        if ($LASTEXITCODE -ne 0) { throw 'Could not compile Mouse Macro Studio' }
    }
    Invoke-MacroCompiler /target:exe /out:build\MakeInterop.exe tools\MakeInterop.cs
    Invoke-MacroCompiler /target:exe /out:build\Brand.exe /r:System.Drawing.dll tools\Brand.cs
    Push-Location $out
    try {
        & .\MakeInterop.exe
        if ($LASTEXITCODE) { throw 'Could not generate UIA interop' }
        & .\Brand.exe Studio.ico
        if ($LASTEXITCODE) { throw 'Could not generate icon' }
    } finally { Pop-Location }
    $core = @('/r:build\Access.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll',
              'Model.cs','Windows.cs','Binding.cs','Automation.cs','IconFinder.cs','Playback.cs','Practice.cs','SandboxDemo.cs')
    $ui = @("/lib:$net\WPF",'/r:WindowsBase.dll','/r:PresentationCore.dll','/r:PresentationFramework.dll','/r:System.Xaml.dll',
            '/win32manifest:studio.manifest','/win32icon:build\Studio.ico','/resource:build\Access.dll,Access.dll',
            '/resource:build\Studio.ico,Studio.ico','/resource:Theme.xaml,Theme.xaml','/resource:Welcome.xaml,Welcome.xaml',
            'Program.cs','Style.cs','Widgets.cs','Capture.cs','Pointer.cs','Dialogs.cs','Studio.cs','Editor.cs','Actions.cs')
    Invoke-MacroCompiler /target:winexe /out:dist\MouseMacroStudio.exe @core @ui
    if($Preview) {
        Invoke-MacroCompiler /target:exe /define:PREVIEW /out:build\Preview.exe @core @ui tests\Preview.cs
    }
    if($Tests) {
        $desktop = @("/lib:$net\WPF",'/r:WindowsBase.dll','/r:PresentationCore.dll','/r:PresentationFramework.dll','/r:System.Xaml.dll','/win32manifest:studio.manifest')
        Invoke-MacroCompiler /target:winexe /out:build\SecondApp.exe @desktop tests\SecondApp.cs
        Invoke-MacroCompiler /target:exe /out:build\Probe.exe @core @desktop Capture.cs tests\Probe.cs
        & .\build\Probe.exe --offline
        if($LASTEXITCODE){throw 'Offline tests failed'}
    }
    Get-Item -LiteralPath 'dist\MouseMacroStudio.exe' | Select-Object Name,Length,LastWriteTime
} finally { Pop-Location }
