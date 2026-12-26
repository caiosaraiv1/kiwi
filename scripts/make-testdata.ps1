# Converts a LoadTest output folder into the compact RDR2 session embedded in tests/Kiwi.TestData.
# Usage: .\scripts\make-testdata.ps1 artifacts\load-RDR2-20261225-211319
param([Parameter(Mandatory)][string]$SessionDir)
$ErrorActionPreference = 'Stop'

$session = (Resolve-Path $SessionDir).Path
$data = Join-Path $PSScriptRoot '..\tests\Kiwi.TestData\Data'
$culture = [Globalization.CultureInfo]::InvariantCulture

function Write-Gzip($name, $lines) {
    $file = [IO.File]::Create((Join-Path $data $name))
    $writer = New-Object IO.StreamWriter((New-Object IO.Compression.GZipStream($file, [IO.Compression.CompressionLevel]::Optimal)))
    $writer.NewLine = "`n"
    foreach ($line in $lines) { $writer.WriteLine($line) }
    $writer.Dispose()
}

$raw = [IO.File]::ReadAllLines("$session\frames.csv")
$header = $raw[0].Split(',')
$chain = [Array]::IndexOf($header, 'SwapChainAddress')
$time = [Array]::IndexOf($header, 'TimeInMs')
$frameTime = [Array]::IndexOf($header, 'MsBetweenPresents')

# Both swap chains are kept, as one stream: the game used them one after the other.
# Rows with a frame time of 0 are not frames of their own, and they are the only ones out of time order.
$change = 0
$previousChain = $null
$frames = for ($i = 1; $i -lt $raw.Length; $i++) {
    $fields = $raw[$i].Split(',')
    if (-not $change -and $previousChain -and $fields[$chain] -ne $previousChain) { $change = $i }
    $previousChain = $fields[$chain]
    $ms = [double]::Parse($fields[$frameTime], $culture)
    if ($ms -le 0) { continue }
    [string]::Format($culture, '{0:0.####},{1:0.####}', [double]::Parse($fields[$time], $culture), $ms)
}
Write-Gzip 'rdr2-frames.csv.gz' $frames

# The first sample was taken one 2 s tick after the capture started (prototypes/LoadTest/Program.cs).
$rows = Get-Content "$session\sensors.csv" | Select-Object -Skip 1 | ForEach-Object { , $_.Split(',') }
$start = [DateTimeOffset]::Parse($rows[0][0], $culture).AddSeconds(-2)
$sensors = foreach ($row in $rows) {
    $ms = ([DateTimeOffset]::Parse($row[0], $culture) - $start).TotalMilliseconds
    (@($ms.ToString('0.####', $culture)) + $row[1..6]) -join ','
}
Write-Gzip 'rdr2-sensors.csv.gz' $sensors

# 20 untouched rows on each side of the swap chain change.
$excerpt = @($raw[0]) + $raw[($change - 20)..($change + 19)]
[IO.File]::WriteAllLines((Join-Path $data 'rdr2-swapchain-excerpt.csv'), [string[]]$excerpt)

"Start of session: $($start.ToString('O'))"
"Frames: $($frames.Count)   sensor samples: $($sensors.Count)"
Get-ChildItem $data | ForEach-Object { "$($_.Name): $($_.Length) bytes" }
