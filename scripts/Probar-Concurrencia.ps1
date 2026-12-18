param(
    [Parameter(Mandatory)] [long]$LibroId,
    [long]$ClienteA = 1,
    [long]$ClienteB = 2,
    [string]$UrlBase = 'https://localhost:7276',
    [string]$AccessTokenPath = (Join-Path $PSScriptRoot '../tokens.txt')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $AccessTokenPath)) { throw 'Download a local administrator test token from Token lab first.' }
$token = (Get-Content -LiteralPath $AccessTokenPath -Raw).Trim()
$origin = $UrlBase.TrimEnd('/')
$clients = foreach ($customer in @($ClienteA, $ClienteB)) {
    $http = [System.Net.Http.HttpClient]::new()
    $http.DefaultRequestHeaders.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $token)
    $json = @{ clienteId = $customer; libroId = $LibroId; cantidad = 1 } | ConvertTo-Json -Compress
    @{ Http = $http; Customer = $customer; Content = [System.Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json') }
}
try {
    # Start both purchases before waiting for either result.
    $requests = foreach ($client in $clients) { $client.Http.PostAsync("$origin/api/compras", $client.Content) }
    $results = for ($i = 0; $i -lt $requests.Count; $i++) {
        $response = $requests[$i].GetAwaiter().GetResult()
        try {
            $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
            [pscustomobject]@{ Customer = $clients[$i].Customer; Book = $LibroId; Status = [int]$response.StatusCode; Order = $body.pedidoId; Code = $body.code }
        } finally { $response.Dispose() }
    }
    $results | Format-Table
    if (@($results | Where-Object Status -eq 201).Count -ne 1 -or
        @($results | Where-Object { $_.Status -eq 409 -and $_.Code -eq 'INSUFFICIENT_STOCK' }).Count -ne 1) {
        throw 'Expected one confirmed purchase and one insufficient-stock rejection. Use a fresh active book with stock 1.'
    }
    $book = (Invoke-RestMethod "$origin/api/libros/$LibroId")
    if ($book.stock -ne 0) { throw 'Expected final stock 0.' }
    'Verified: exactly one purchase committed and stock is 0.'
} finally {
    foreach ($client in $clients) { $client.Content.Dispose(); $client.Http.Dispose() }
}
