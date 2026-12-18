param(
    [string]$UrlBase = 'https://localhost:7276',
    [long]$ClienteA = 1,
    [long]$ClienteB = 2,
    [string]$AccessTokenPath = (Join-Path $PSScriptRoot "../tokens.txt")
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
$http = [System.Net.Http.HttpClient]::new()
$http.Timeout = [TimeSpan]::FromSeconds(25)
$base = $UrlBase.TrimEnd('/')
if (-not (Test-Path -LiteralPath $AccessTokenPath)) { throw "Download a local administrator test token from Token lab first." }
$accessToken = (Get-Content -LiteralPath $AccessTokenPath -Raw).Trim()
$http.DefaultRequestHeaders.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new("Bearer", $accessToken)

function Convertir-Respuesta($respuesta) {
    try {
        $cuerpo = $respuesta.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        [pscustomobject]@{
            Status = [int]$respuesta.StatusCode
            Json = ConvertFrom-Json -InputObject $cuerpo
        }
    } finally {
        $respuesta.Dispose()
    }
}

function Nuevo-Json($datos) {
    [System.Net.Http.StringContent]::new(
        ($datos | ConvertTo-Json -Compress), [Text.Encoding]::UTF8, 'application/json')
}

function Mostrar-Error($respuesta, [string]$codigoEsperado) {
    if ($respuesta.Status -ne 409 -or $respuesta.Json.status -ne 409 -or
        $respuesta.Json.code -ne $codigoEsperado -or !$respuesta.Json.requestId) {
        throw "Expected HTTP 409 with code $codigoEsperado."
    }

    $respuesta.Json | ConvertTo-Json -Compress
}

try {
    # Use a different ISBN-13 for every run and calculate the check digit.
    $prefijo = '978' + (Get-Random -Minimum 100000000 -Maximum 1000000000)
    $suma = 0
    for ($i = 0; $i -lt $prefijo.Length; $i++) {
        $peso = if ($i % 2 -eq 0) { 1 } else { 3 }
        $suma += [int]::Parse($prefijo[$i].ToString()) * $peso
    }
    $isbn = $prefijo + ((10 - $suma % 10) % 10)
    $libro = @{ titulo = "API test $isbn"; autor = 'Laboratory'; precio = 12.50; stock = 1; isbn = $isbn }
    $datosLibro = Nuevo-Json $libro
    try {
        $creado = Convertir-Respuesta ($http.PostAsync("$base/api/libros", $datosLibro).GetAwaiter().GetResult())
    } finally {
        $datosLibro.Dispose()
    }
    if ($creado.Status -ne 201 -or !$creado.Json.libroId) {
        throw "The test book could not be registered. HTTP $($creado.Status)"
    }
    $id = $creado.Json.libroId
    "Book $id | ISBN $isbn | Initial stock 1"

    $libro.titulo = "Duplicate attempt $isbn"
    $duplicado = Nuevo-Json $libro
    try {
        Mostrar-Error (Convertir-Respuesta ($http.PostAsync("$base/api/libros", $duplicado).GetAwaiter().GetResult())) 'PERSISTENCE_CONFLICT'
    } finally {
        $duplicado.Dispose()
    }

    $datosA = Nuevo-Json @{ clienteId = $ClienteA; libroId = $id; cantidad = 1 }
    $datosB = Nuevo-Json @{ clienteId = $ClienteB; libroId = $id; cantidad = 1 }
    try {
        # Send both requests before awaiting either response.
        $tareaA = $http.PostAsync("$base/api/compras", $datosA)
        $tareaB = $http.PostAsync("$base/api/compras", $datosB)
        $respuestas = @(
            (Convertir-Respuesta ($tareaA.GetAwaiter().GetResult()))
            (Convertir-Respuesta ($tareaB.GetAwaiter().GetResult()))
        )
    } finally {
        $datosA.Dispose()
        $datosB.Dispose()
    }

    $confirmadas = @($respuestas | Where-Object Status -eq 201)
    $rechazadas = @($respuestas | Where-Object Status -eq 409)
    if ($confirmadas.Count -ne 1 -or $rechazadas.Count -ne 1) {
        throw "Expected one 201 and one 409 purchase response. Results: $($respuestas.Status -join ', ')."
    }
    $pedidoId = $confirmadas[0].Json.pedidoId
    "HTTP 201 | Order $pedidoId"
    Mostrar-Error $rechazadas[0] 'INSUFFICIENT_STOCK'

    $estadoLibro = Convertir-Respuesta ($http.GetAsync("$base/api/libros/$id").GetAwaiter().GetResult())
    $estadoPedido = Convertir-Respuesta ($http.GetAsync("$base/api/compras/$pedidoId").GetAwaiter().GetResult())
    if ($estadoLibro.Status -ne 200 -or $estadoLibro.Json.stock -ne 0 -or
        $estadoPedido.Status -ne 200 -or $estadoPedido.Json.unidades -ne 1) {
        throw 'The confirmed order and inventory do not match the expected result.'
    }
    "Verified: book $id, stock 0; order $pedidoId, one unit."
} finally {
    $http.Dispose()
}
