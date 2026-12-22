param(
    [string]$OutputPath = (Join-Path $PSScriptRoot "..\src\RouteNm.Core\Data\airports.tsv.gz"),
    [string]$SourceUrl = "https://davidmegginson.github.io/ourairports-data/airports.csv"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName Microsoft.VisualBasic
Add-Type -AssemblyName System.Net.Http

$resolvedOut = [System.IO.Path]::GetFullPath($OutputPath)
$outDir = Split-Path -Parent $resolvedOut
if (-not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

$tempCsv = Join-Path ([System.IO.Path]::GetTempPath()) ("ourairports_" + [System.Guid]::NewGuid().ToString("N") + ".csv")

try {
    Write-Host "Downloading OurAirports CSV from $SourceUrl..."
    $client = New-Object System.Net.Http.HttpClient
    $client.Timeout = [TimeSpan]::FromMinutes(2)
    try {
        $bytes = $client.GetByteArrayAsync($SourceUrl).GetAwaiter().GetResult()
        [System.IO.File]::WriteAllBytes($tempCsv, $bytes)
    }
    finally {
        $client.Dispose()
    }

    Write-Host "Parsing CSV (UTF-8) and filtering airports..."
    $typePriority = @{
        "large_airport"  = 0
        "medium_airport" = 1
        "small_airport"  = 2
        "seaplane_base"  = 3
        "heliport"       = 4
    }

    $records = New-Object System.Collections.Generic.List[object]

    $streamReader = [System.IO.StreamReader]::new($tempCsv, [System.Text.Encoding]::UTF8, $true)
    $parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($streamReader)
    $parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
    $parser.SetDelimiters(",")
    $parser.HasFieldsEnclosedInQuotes = $true
    $parser.TrimWhiteSpace = $false

    try {
        $headers = $parser.ReadFields()
        if ($null -eq $headers) {
            throw "Empty CSV file."
        }

        $idx = @{}
        for ($i = 0; $i -lt $headers.Length; $i++) {
            $idx[$headers[$i]] = $i
        }

        $requiredCols = @("ident", "type", "name", "latitude_deg", "longitude_deg", "elevation_ft", "iso_country", "municipality", "icao_code", "iata_code")
        foreach ($col in $requiredCols) {
            if (-not $idx.ContainsKey($col)) {
                throw "Missing expected column '$col' in CSV."
            }
        }

        $iIdent = $idx["ident"]
        $iType = $idx["type"]
        $iName = $idx["name"]
        $iLat = $idx["latitude_deg"]
        $iLon = $idx["longitude_deg"]
        $iElev = $idx["elevation_ft"]
        $iCountry = $idx["iso_country"]
        $iMuni = $idx["municipality"]
        $iIcao = $idx["icao_code"]
        $iIata = $idx["iata_code"]

        $inv = [System.Globalization.CultureInfo]::InvariantCulture

        function Sanitize([string]$s) {
            if ([string]::IsNullOrWhiteSpace($s)) { return "" }
            return ($s -replace "[\t\r\n]+", " ").Trim()
        }

        while (-not $parser.EndOfData) {
            $fields = $parser.ReadFields()
            if ($null -eq $fields -or $fields.Length -lt $headers.Length) { continue }

            $type = Sanitize $fields[$iType]
            if ($type -eq "closed") { continue }
            if (-not $typePriority.ContainsKey($type)) { continue }

            $icao = (Sanitize $fields[$iIcao]).ToUpperInvariant()
            $iata = (Sanitize $fields[$iIata]).ToUpperInvariant()

            if ($type -eq "heliport" -and [string]::IsNullOrEmpty($icao) -and [string]::IsNullOrEmpty($iata)) {
                continue
            }

            $ident = (Sanitize $fields[$iIdent]).ToUpperInvariant()
            $code = if (-not [string]::IsNullOrEmpty($icao)) { $icao } else { $ident }
            if ([string]::IsNullOrEmpty($code)) { continue }

            $name = Sanitize $fields[$iName]
            if ([string]::IsNullOrEmpty($name)) { continue }

            $lat = 0.0
            $lon = 0.0
            if (-not [double]::TryParse($fields[$iLat], [System.Globalization.NumberStyles]::Float, $inv, [ref]$lat)) { continue }
            if (-not [double]::TryParse($fields[$iLon], [System.Globalization.NumberStyles]::Float, $inv, [ref]$lon)) { continue }
            if ([double]::IsNaN($lat) -or [double]::IsInfinity($lat) -or $lat -lt -90.0 -or $lat -gt 90.0) { continue }
            if ([double]::IsNaN($lon) -or [double]::IsInfinity($lon) -or $lon -lt -180.0 -or $lon -gt 180.0) { continue }

            $elevStr = ""
            $elevVal = 0
            if ([int]::TryParse($fields[$iElev], [System.Globalization.NumberStyles]::Integer, $inv, [ref]$elevVal)) {
                $elevStr = $elevVal.ToString($inv)
            }

            $muni = Sanitize $fields[$iMuni]
            $country = (Sanitize $fields[$iCountry]).ToUpperInvariant()

            $records.Add([PSCustomObject]@{
                Rank = $typePriority[$type]
                Code = $code
                Line = "$code`t$icao`t$iata`t$name`t$muni`t$country`t$type`t$($lat.ToString("G10", $inv))`t$($lon.ToString("G10", $inv))`t$elevStr"
            })
        }
    }
    finally {
        $parser.Dispose()
        $streamReader.Dispose()
    }

    Write-Host "Sorting $($records.Count) airports..."
    $sorted = $records | Sort-Object Rank, Code

    Write-Host "Writing compressed TSV to $resolvedOut..."
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $fileStream = [System.IO.File]::Create($resolvedOut)
    try {
        $gzip = New-Object System.IO.Compression.GZipStream($fileStream, [System.IO.Compression.CompressionLevel]::Optimal)
        try {
            $writer = New-Object System.IO.StreamWriter($gzip, $utf8NoBom)
            try {
                $writer.NewLine = "`n"
                $writer.WriteLine("Code`tIcaoCode`tIataCode`tName`tMunicipality`tCountryCode`tType`tLatitudeDeg`tLongitudeDeg`tElevationFt")
                foreach ($rec in $sorted) {
                    $writer.WriteLine($rec.Line)
                }
            }
            finally {
                $writer.Dispose()
            }
        }
        finally {
            $gzip.Dispose()
        }
    }
    finally {
        $fileStream.Dispose()
    }

    $info = Get-Item $resolvedOut
    Write-Host "Done! Embedded dataset created: $($info.FullName) ($([Math]::Round($info.Length / 1MB, 2)) MB, $($sorted.Count) airports)"
}
finally {
    if (Test-Path $tempCsv) {
        Remove-Item $tempCsv -Force -ErrorAction SilentlyContinue
    }
}
