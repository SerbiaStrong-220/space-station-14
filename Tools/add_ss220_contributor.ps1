# © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

#!/usr/bin/env pwsh

param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[a-zA-Z0-9-]+$')]
    [string] $Login,

    [Parameter(Mandatory)]
    [string] $Path
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $Path -PathType Leaf))
{
    throw "The contributors list is missing."
}

$contents = [System.IO.File]::ReadAllText($Path).Trim()
$contributors = if ([string]::IsNullOrWhiteSpace($contents))
{
    @()
}
else
{
    @($contents -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

if ($contributors | Where-Object { $_ -ieq $Login })
{
    Write-Host "$Login is already a contributor."
    exit 0
}

$contributors += $Login
$contents = (($contributors | Sort-Object -Unique) -join ", ") + "`n"
[System.IO.File]::WriteAllText($Path, $contents, [System.Text.UTF8Encoding]::new($false))

Write-Host "Added $Login to the contributors list."
