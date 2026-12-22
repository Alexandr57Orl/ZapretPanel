param([switch]$Fix)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $format = @('format','whitespace','--folder','.')
    if (-not $Fix) { $format += '--verify-no-changes' }
    & dotnet @format
    if ($LASTEXITCODE) { throw 'C# formatting differs. Run lint.ps1 -Fix.' }

    # Use the SDK analyzers against the same Windows Framework assemblies as build.cmd.
    $version = dotnet --version
    $sdkLine = dotnet --list-sdks | Where-Object { $_.StartsWith("$version [") } | Select-Object -First 1
    if (!$sdkLine) { throw 'Install the .NET SDK to run lint.' }
    $sdk = Join-Path ($sdkLine.Split('[')[1].TrimEnd(']')) $version
    $analyzers = Join-Path $sdk 'Sdks\Microsoft.NET.Sdk\analyzers'
    $fx = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
    $options = @('/noconfig','/nostdlib','/nologo','/warn:4','/warnaserror+','/langversion:5','/target:winexe','/platform:x64',
        "/analyzer:$analyzers\Microsoft.CodeAnalysis.NetAnalyzers.dll",
        "/analyzer:$analyzers\Microsoft.CodeAnalysis.CSharp.NetAnalyzers.dll")
    foreach ($assembly in 'mscorlib','System','System.Core','System.Xaml','System.Web.Extensions','System.IO.Compression',
             'System.Drawing','System.Windows.Forms','Microsoft.CSharp','System.Xml','System.Data',
             'WPF\PresentationFramework','WPF\PresentationCore','WPF\WindowsBase') {
        $options += "/reference:$fx\$assembly.dll"
    }
    $output = Join-Path $env:TEMP ("ZapretPanel-lint-" + [guid]::NewGuid() + '.exe')
    try {
        $main = Get-ChildItem -Filter '*.cs' | Where-Object Name -ne 'TelegramPanel.cs' | Select-Object -ExpandProperty Name
        & dotnet "$sdk\Roslyn\bincore\csc.dll" @options "/out:$output" @main
        if ($LASTEXITCODE) { throw 'Panel analysis failed.' }
        & dotnet "$sdk\Roslyn\bincore\csc.dll" @options "/out:$output" BuildInfo.cs TelegramPanel.cs
        if ($LASTEXITCODE) { throw 'Telegram analysis failed.' }
    } finally {
        if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
    }
    Write-Host 'C# formatting and Roslyn checks passed.'
} finally {
    Pop-Location
}
