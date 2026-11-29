$ErrorActionPreference = 'Stop'

$programFiles = if (${env:ProgramFiles(x86)}) { ${env:ProgramFiles(x86)} } else { $env:ProgramFiles }
$vswhere = Join-Path $programFiles 'Microsoft Visual Studio\Installer\vswhere.exe'
$visualStudio = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$visualStudio) { throw 'Visual Studio Build Tools with the Windows C++ tools is required.' }

$architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
$hostArchitecture = [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString().ToLowerInvariant()
Import-Module (Join-Path $visualStudio 'Common7\Tools\Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $visualStudio -SkipAutomaticLocation `
    -DevCmdArguments "-arch=$architecture -host_arch=$hostArchitecture" | Out-Null

$framework = if ([Environment]::Is64BitOperatingSystem) { 'Framework64' } else { 'Framework' }
$compiler = Join-Path $env:WINDIR "Microsoft.NET\$framework\v4.0.30319\csc.exe"
$temp = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())))
$payload = Join-Path $temp.FullName 'CopyPath.exe'
$shellHandler = Join-Path $temp.FullName 'CopyPathShell.dll'
$shellObject = Join-Path $temp.FullName 'CopyPathShell.obj'
$shellLib = Join-Path $temp.FullName 'CopyPathShell.lib'
$shellExports = Join-Path $temp.FullName 'CopyPathShell.def'
$output = Join-Path $PSScriptRoot 'CopyPathMenu.exe'
$manifest = Join-Path $PSScriptRoot 'CopyPathMenu.manifest'

try {
    @('EXPORTS', '    DllGetClassObject PRIVATE', '    DllCanUnloadNow PRIVATE') |
        Set-Content -LiteralPath $shellExports -Encoding ascii
    & cl.exe /nologo /utf-8 /EHsc /MT /O2 /LD "/Fo$shellObject" "/Fe$shellHandler" `
        (Join-Path $PSScriptRoot 'CopyPathShell.cpp') /link "/DEF:$shellExports" "/IMPLIB:$shellLib" `
        shell32.lib user32.lib ole32.lib uuid.lib | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build the Explorer context menu handler.' }

    & $compiler /nologo /codepage:65001 /target:winexe /optimize+ /reference:System.Windows.Forms.dll `
        "/out:$payload" (Join-Path $PSScriptRoot 'CopyPath.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build the clipboard command.' }

    & $compiler /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ /reference:System.Windows.Forms.dll `
        /reference:System.Drawing.dll /reference:Microsoft.CSharp.dll "/win32manifest:$manifest" `
        "/resource:$payload,CopyPath.exe" "/resource:$shellHandler,CopyPathShell.dll" "/out:$output" `
        (Join-Path $PSScriptRoot 'CopyPathMenu.cs') (Join-Path $PSScriptRoot 'MenuInstallation.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build the installer.' }

    Get-Item -LiteralPath $output
} finally {
    Get-ChildItem -LiteralPath $temp.FullName -File | Remove-Item
    Remove-Item -LiteralPath $temp.FullName
}
