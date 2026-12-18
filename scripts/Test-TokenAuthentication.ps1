# Run an isolated HTTP integration check against the actual JWT middleware.
# The random fixture key and test tokens are never printed or persisted.
param([int]$Port = 5187, [string]$AssemblyPath)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$dll = if ($AssemblyPath) { (Resolve-Path -LiteralPath $AssemblyPath).Path } else { Join-Path $project 'bin/Debug/net10.0/OnlineBookstore.dll' }
if (-not (Test-Path -LiteralPath $dll)) { throw 'Build the project first.' }
$key = [Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
$issuer = 'bookstore-integration-test'
$audience = 'bookstore-integration-api'
$origin = "http://127.0.0.1:$Port"

function ConvertTo-Base64Url([byte[]]$Bytes) {
    [Convert]::ToBase64String($Bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}
function New-FixtureToken([string]$Issuer = $issuer, [string]$Audience = $audience, [switch]$Expired) {
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $issuedAt = if ($Expired) { $now - 120 } else { $now }
    $expiresAt = if ($Expired) { $now - 60 } else { $now + 120 }
    $header = @{ alg = 'HS256'; typ = 'at+jwt' } | ConvertTo-Json -Compress
    $payload = @{ sub = 'integration-reader'; iss = $Issuer; aud = $Audience; iat = $issuedAt;
        exp = $expiresAt; jti = [guid]::NewGuid().ToString(); scope = 'read:profile' } | ConvertTo-Json -Compress
    $signed = (ConvertTo-Base64Url ([Text.Encoding]::UTF8.GetBytes($header))) + '.' +
        (ConvertTo-Base64Url ([Text.Encoding]::UTF8.GetBytes($payload)))
    $hmac = [Security.Cryptography.HMACSHA256]::new($key)
    try { $signature = ConvertTo-Base64Url ($hmac.ComputeHash([Text.Encoding]::ASCII.GetBytes($signed))) }
    finally { $hmac.Dispose() }
    "$signed.$signature"
}
function Assert-Status([string]$Name, [string]$Resource, [int]$Expected, [string]$Token = '') {
    $headers = @{}
    if ($Token) { $headers.Authorization = "Bearer $Token" }
    $response = Invoke-WebRequest "$origin/api/secure/$Resource" -Headers $headers -SkipHttpErrorCheck -TimeoutSec 5
    $actual = [int]$response.StatusCode
    if ($actual -ne $Expected) { throw "$Name expected $Expected but received $actual." }
    [pscustomobject]@{ Scenario = $Name; Resource = $Resource; Expected = $Expected; Actual = $actual }
}
function Assert-ProtectedRoute([string]$Name, [string]$Method, [string]$Path, [int]$Expected, [string]$Token = '') {
    $headers = @{}
    if ($Token) { $headers.Authorization = "Bearer $Token" }
    $response = Invoke-WebRequest "$origin$Path" -Method $Method -Headers $headers -SkipHttpErrorCheck -TimeoutSec 5
    $actual = [int]$response.StatusCode
    if ($actual -ne $Expected) { throw "$Name expected $Expected but received $actual." }
    [pscustomobject]@{ Scenario = $Name; Resource = $Path; Expected = $Expected; Actual = $actual }
}
$process = Start-Process dotnet -ArgumentList @('"' + $dll + '"', '--urls', $origin) -WorkingDirectory $project -WindowStyle Hidden -PassThru -Environment @{
    ASPNETCORE_ENVIRONMENT = 'Development'; Jwt__Issuer = $issuer; Jwt__Audience = $audience;
    Jwt__SigningKey = [Convert]::ToBase64String($key); Jwt__ExpirationMinutes = '15';
    ConnectionStrings__Bookstore = 'Host=127.0.0.1;Port=1;Database=fixture;Username=fixture;Password=fixture';
    ASPNETCORE_HTTPS_PORT = ''
}
try {
    $ready = $false
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        if ($process.HasExited) { throw 'The isolated application exited before startup.' }
        try {
            $probe = Invoke-WebRequest "$origin/api/secure/profile" -SkipHttpErrorCheck -TimeoutSec 2
            if ([int]$probe.StatusCode -eq 401) { $ready = $true; break }
        } catch { Start-Sleep -Milliseconds 300 }
    }
    if (-not $ready) { throw 'Isolated application did not become ready.' }
    $valid = New-FixtureToken
    $parts = $valid.Split('.')
    $parts[2] = $(if ($parts[2][0] -eq 'A') { 'B' } else { 'A' }) + $parts[2].Substring(1)
    $tampered = $parts -join '.'
    $originalParts = $valid.Split('.')
    $modifiedPayload = @{ sub = 'modified-subject'; iss = $issuer; aud = $audience;
        iat = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds(); exp = [DateTimeOffset]::UtcNow.AddMinutes(2).ToUnixTimeSeconds();
        jti = [guid]::NewGuid().ToString(); scope = 'read:profile read:orders' } | ConvertTo-Json -Compress
    $modified = $originalParts[0] + '.' + (ConvertTo-Base64Url ([Text.Encoding]::UTF8.GetBytes($modifiedPayload))) + '.' + $originalParts[2]
    @(
        Assert-Status 'Missing access token' profile 401
        Assert-Status 'Valid signed token' profile 200 $valid
        Assert-Status 'Malformed token' profile 401 'invalid-token'
        Assert-Status 'Modified signature' profile 401 $tampered
        Assert-Status 'Modified payload with original signature' profile 401 $modified
        Assert-Status 'Expired signed token' profile 401 (New-FixtureToken -Expired)
        Assert-Status 'Wrong issuer' profile 401 (New-FixtureToken -Issuer 'other-issuer')
        Assert-Status 'Wrong audience' profile 401 (New-FixtureToken -Audience 'other-audience')
        Assert-Status 'Insufficient scope' orders 403 $valid
        Assert-Status 'Missing token for orders' orders 401
        Assert-ProtectedRoute 'Anonymous inventory write' POST '/api/libros' 401
        Assert-ProtectedRoute 'Reader inventory write' POST '/api/libros' 403 $valid
        Assert-ProtectedRoute 'Reader administrative purchase' POST '/api/compras' 403 $valid
        Assert-ProtectedRoute 'Anonymous order record' GET '/api/compras/1' 401
    ) | Format-Table -AutoSize
} finally {
    if (-not $process.HasExited) { Stop-Process -Id $process.Id }
    [Array]::Clear($key)
}
