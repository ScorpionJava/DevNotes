$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    throw '需要 Windows x64 自带的 .NET Framework C# 编译器。'
}

$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$source = Join-Path $PSScriptRoot 'src'
$common = @("$source\Database.cs", "$source\TaskStore.cs")
$flags = @('/nologo', '/optimize+', '/warnaserror+', '/platform:x64', '/codepage:65001')

& $compiler @flags /target:winexe "/out:$dist\DevNotes.exe" "/win32icon:$source\DevNotes.ico" /r:System.Drawing.dll /r:System.Windows.Forms.dll @common "$source\Desktop.cs" "$source\TaskEditor.cs" "$source\WeeklyReportsWindow.cs"
if ($LASTEXITCODE -ne 0) { throw '桌面程序编译失败。' }

& $compiler @flags /target:exe "/out:$dist\DevNotes.Cli.exe" /r:System.Web.Extensions.dll @common "$source\Recorder.cs"
if ($LASTEXITCODE -ne 0) { throw '命令行编译失败。' }
