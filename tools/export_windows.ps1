param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]*$')]
    [string] $BuildLabel,
    [Parameter(Mandatory)]
    [ValidatePattern('^[0-9a-f]{40,64}$')]
    [string] $Commit,
    [string] $GodotExecutable = 'godot',
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '../artifacts/package')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = Split-Path $PSScriptRoot -Parent
$output = [IO.Path]::GetFullPath($OutputDirectory)
$name = "RollForHonor-$BuildLabel-windows-x64"
$export = Join-Path $output $name
$archive = Join-Path $output "$name.zip"
$logs = Join-Path $output 'logs'
$extracted = Join-Path $output 'extracted'
if ((Test-Path -LiteralPath $export) -or (Test-Path -LiteralPath $archive) -or (Test-Path -LiteralPath $extracted))
{
    throw 'Use a fresh output directory to avoid packaging stale files.'
}

New-Item -ItemType Directory -Path $export, $logs | Out-Null
$editor = (Get-Command $GodotExecutable -CommandType Application -ErrorAction Stop).Source

function Invoke-GodotProcess([string] $Executable, [string[]] $Arguments, [string] $Stage,
    [int] $TimeoutSeconds = 600, [bool] $CheckEngineErrors = $true, [string] $WorkingDirectory = $repository)
{
    $stdout = Join-Path $logs "$Stage.out.log"
    $stderr = Join-Path $logs "$Stage.err.log"
    $quoted = $Arguments | ForEach-Object { '"' + $_ + '"' }
    $process = Start-Process -FilePath $Executable -ArgumentList $quoted -PassThru -WindowStyle Hidden `
        -WorkingDirectory $WorkingDirectory -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    if (-not $process.WaitForExit($TimeoutSeconds * 1000))
    {
        $process.Kill($true)
        throw "$Stage timed out. See $logs."
    }

    $process.WaitForExit()
    $errors = Select-String -LiteralPath $stdout, $stderr -Pattern '^ERROR:|^SCRIPT ERROR:'
    if ($process.ExitCode -ne 0 -or ($CheckEngineErrors -and $errors))
    {
        Get-Content -LiteralPath $stdout, $stderr -Tail 60 | Write-Host
        throw "$Stage failed with exit code $($process.ExitCode). See $logs."
    }

    if ($errors)
    {
        Write-Warning "$Stage reported diagnostics despite a successful exit. See $stderr."
    }

    Write-Host "$Stage completed."
}

$project = Join-Path $repository 'godot'
Invoke-GodotProcess $editor @('--headless', '--editor', '--path', $project, '--quit') 'import' -CheckEngineErrors $false
Invoke-GodotProcess $editor @('--headless', '--path', $project, '--export-release', 'Windows Desktop',
    (Join-Path $export 'Roll For Honor.exe')) 'export'
if (-not (Test-Path -LiteralPath (Join-Path $export 'Roll For Honor.exe')))
{
    throw 'The Windows export did not produce the game executable.'
}

Copy-Item -LiteralPath (Join-Path $repository 'LICENSE') -Destination (Join-Path $export 'LICENSE.txt')
@{ Commit = $Commit; Label = $BuildLabel; Configuration = 'Release'; Platform = 'windows-x64' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $export 'build-info.json') -Encoding utf8NoBOM
[IO.Compression.ZipFile]::CreateFromDirectory($export, $archive)
[IO.Compression.ZipFile]::ExtractToDirectory($archive, $extracted)
$previousAppData = $env:APPDATA
$previousLocalAppData = $env:LOCALAPPDATA
try
{
    $env:APPDATA = Join-Path $output 'runtime-profile/roaming'
    $env:LOCALAPPDATA = Join-Path $output 'runtime-profile/local'
    New-Item -ItemType Directory -Path $env:APPDATA, $env:LOCALAPPDATA -Force | Out-Null
    Invoke-GodotProcess (Join-Path $extracted 'Roll For Honor.exe') @('--headless', '--quit-after', '10') `
        'startup' 60 -WorkingDirectory $extracted
    Invoke-GodotProcess (Join-Path $extracted 'Roll For Honor.exe') @('--headless', '--', '--verify-export-models') `
        'models' 60 -WorkingDirectory $extracted
    if (-not (Select-String -LiteralPath (Join-Path $logs 'models.out.log') -SimpleMatch 'Export models verified: 6 animated actors and stone golem.'))
    {
        throw 'The exported game did not confirm that its models loaded.'
    }
}
finally
{
    $env:APPDATA = $previousAppData
    $env:LOCALAPPDATA = $previousLocalAppData
}
$hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $name.zip" | Set-Content -LiteralPath "$archive.sha256" -Encoding ascii
Write-Host "Verified package: $archive"
