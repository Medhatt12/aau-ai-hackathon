<#
.SYNOPSIS
  ITER-00 API-level acceptance checks (US-001-AC3, US-002-AC3/AC4/AC5, CSRF F-03, login rate limit) plus
  Content-Security-Policy header checks on / and /api/v1/auth/me (SEC-REQ-22, SEC-T07-02).
.DESCRIPTION
  Runs against a running stack. Passwords are read ONLY from environment variables
  SPACEPULSE_DEMO_PASSWORD_EMMA / SPACEPULSE_DEMO_PASSWORD_FELIX and are never printed.
  Request bodies containing passwords are written to a temp file (deleted immediately) so they do not
  appear on the curl command line. Cookie jars live in $env:TEMP and are deleted at the end.
  Prints one line per check: ID, expectation, actual, PASS/FAIL. Exit code 1 if any check fails.
  Uses 2 valid logins + up to 6 wrong logins → run it at least 60 s after any other login activity
  and wait 60 s afterwards before further sign-ins (5 logins / min / IP).

  ITER-02 (SEC-REQ-10 / BT-14 / SR-RT-10, design feat-003-004 §6.1): SignalR hub /hubs/v1/room-status through nginx
  (checks prefixed "HUB"). WebSocket upgrade GET: no cookie => 401 (+ CSP on that proxied response); foreign Origin
  (with and without session) => 403; no Origin => 403; valid session + same Origin => 101 Switching Protocols
  (proves the nginx upgrade path). Also negotiate POST without cookie => 401. These REQUIRE the backend hub
  (ITER-02-T02c); against an ITER-01 backend they fail (404). Use -SkipHub to run only the ITER-00/01 checks.
#>
param(
  [string]$BaseUrl = 'http://localhost:8080',
  [int]$PollGapSeconds = 16,
  [switch]$SkipRateLimit,
  [switch]$SkipHub
)
$ErrorActionPreference = 'Stop'
$results = New-Object System.Collections.Generic.List[object]
$tmp = Join-Path $env:TEMP ("sp-qa-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $tmp | Out-Null

function Record($id, $expect, $actual, [bool]$ok) {
  $results.Add([pscustomobject]@{ Check = $id; Expected = $expect; Actual = $actual; Result = $(if ($ok) { 'PASS' } else { 'FAIL' }) })
}

function Invoke-Curl {
  param([string]$Method = 'GET', [string]$Path, [string]$Jar, [string]$BodyFile, [string]$ContentType,
        [string]$Origin = $BaseUrl, [string]$CookieHeader, [string[]]$ExtraHeaders = @(), [int]$MaxTime = 0)
  $hdr = Join-Path $tmp 'h.txt'; $out = Join-Path $tmp 'b.txt'
  Remove-Item $hdr, $out -Force -ErrorAction SilentlyContinue
  $a = @('-s', '-X', $Method, '-o', $out, '-D', $hdr, '-w', '%{http_code}')
  if ($MaxTime -gt 0) { $a += @('--max-time', "$MaxTime") }
  foreach ($h in $ExtraHeaders) { $a += @('-H', $h) }
  if ($Jar) { $a += @('-b', $Jar, '-c', $Jar) }
  if ($CookieHeader) { $a += @('-H', "Cookie: $CookieHeader") }
  if ($Origin) { $a += @('-H', "Origin: $Origin") }
  if ($ContentType) { $a += @('-H', "Content-Type: $ContentType") }
  if ($BodyFile) { $a += @('--data-binary', "@$BodyFile") }
  $code = & curl.exe @a "$BaseUrl$Path"
  [pscustomobject]@{ Status = [int]$code; Headers = (Get-Content $hdr -Raw -ErrorAction SilentlyContinue); Body = (Get-Content $out -Raw -ErrorAction SilentlyContinue) }
}

# ITER-02: raw WebSocket handshake to the SignalR hub (client uses skipNegotiation + WebSockets only).
# A successful upgrade (101) keeps the connection open, so curl is bounded by --max-time (exit 28 is expected).
$HubPath = '/hubs/v1/room-status'
$WsHeaders = @('Connection: Upgrade', 'Upgrade: websocket', 'Sec-WebSocket-Version: 13', 'Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==')
function Invoke-HubUpgrade { param([string]$Jar, [string]$Origin = $BaseUrl)
  Invoke-Curl -Path $HubPath -Jar $Jar -Origin $Origin -ExtraHeaders $WsHeaders -MaxTime 3 }

function Login($email, $password, $jar) {
  $f = Join-Path $tmp 'login.json'
  @{ email = $email; password = $password } | ConvertTo-Json -Compress | Set-Content -NoNewline -Encoding utf8NoBOM $f
  try { Invoke-Curl -Method POST -Path '/api/v1/auth/login' -Jar $jar -BodyFile $f -ContentType 'application/json' }
  finally { Remove-Item $f -Force -ErrorAction SilentlyContinue }
}

function JarCookieHeader($jar) {
  (Get-Content $jar | Where-Object { $_ -match "`t" -and $_ -notmatch '^# ' } | ForEach-Object {
    $p = ($_ -replace '^#HttpOnly_', '') -split "`t"; "$($p[5])=$($p[6])" }) -join '; '
}

# SEC-REQ-22 / SEC-T07-02: every Content-Security-Policy header must avoid 'unsafe-*'; at least one must contain
# script-src 'self' and object-src 'none'.
function RecordCsp($id, $r) {
  $csp = @([regex]::Matches([string]$r.Headers, "(?im)^content-security-policy:[ `t]*(.*?)[ `t]*`r?$") | ForEach-Object { $_.Groups[1].Value })
  $hasScript = @($csp | Where-Object { $_ -match "(^|;)\s*script-src 'self'" }).Count -gt 0
  $hasObject = @($csp | Where-Object { $_ -match "(^|;)\s*object-src 'none'" }).Count -gt 0
  $hasUnsafe = @($csp | Where-Object { $_ -match 'unsafe-' }).Count -gt 0
  Record $id "CSP: script-src 'self', object-src 'none', no unsafe-" "$($r.Status), $($csp.Count) CSP header(s), script-src 'self'=$hasScript, object-src 'none'=$hasObject, unsafe-=$hasUnsafe" ($csp.Count -ge 1 -and $hasScript -and $hasObject -and -not $hasUnsafe)
}

try {
  if (-not $env:SPACEPULSE_DEMO_PASSWORD_EMMA -or -not $env:SPACEPULSE_DEMO_PASSWORD_FELIX) { throw 'Demo password env vars not set.' }
  $emmaJar = Join-Path $tmp 'emma.jar'; $felixJar = Join-Path $tmp 'felix.jar'; $anonJar = Join-Path $tmp 'anon.jar'

  # US-002-AC3: 401 without session
  foreach ($p in '/api/v1/auth/me', '/api/v1/rooms', '/api/v1/devices') {
    $r = Invoke-Curl -Path $p -Jar $anonJar
    Record "AC3 anon GET $p" 401 $r.Status ($r.Status -eq 401)
  }

  # SEC-T07-02: CSP on the SPA and on a proxied API response (anonymous 401)
  $r = Invoke-Curl -Path '/' -Jar $anonJar
  RecordCsp 'CSP GET /' $r
  $r = Invoke-Curl -Path '/api/v1/auth/me' -Jar $anonJar
  RecordCsp 'CSP anon GET /api/v1/auth/me' $r

  # ITER-02 HUB (requires backend ITER-02-T02c): anonymous WebSocket upgrade / negotiate
  if (-not $SkipHub) {
    $r = Invoke-HubUpgrade -Jar $anonJar
    Record "HUB anon WS GET $HubPath (same Origin)" 401 $r.Status ($r.Status -eq 401)
    RecordCsp "HUB CSP anon WS GET $HubPath" $r
    $r = Invoke-HubUpgrade -Jar $anonJar -Origin 'http://evil.example'
    Record "HUB anon WS GET $HubPath foreign Origin" '403 request.origin-invalid' "$($r.Status) $([regex]::Match([string]$r.Body,'request\.[a-z-]+').Value)" ($r.Status -eq 403)
    $r = Invoke-Curl -Method POST -Path "$HubPath/negotiate?negotiateVersion=1" -Jar $anonJar
    Record "HUB anon POST $HubPath/negotiate" 401 $r.Status ($r.Status -eq 401)
  }

  # Emma
  $r = Login 'emma@spacepulse.local' $env:SPACEPULSE_DEMO_PASSWORD_EMMA $emmaJar
  Record 'Emma login' 200 $r.Status ($r.Status -eq 200)
  $setCookie = ($r.Headers -split "`r?`n" | Where-Object { $_ -match '^set-cookie:' }) -join ' | '
  Record 'Emma login Set-Cookie flags' 'HttpOnly; SameSite=Strict' (($setCookie -replace '(spacepulse)=[^;]+', '$1=<redacted>')) ($setCookie -match 'httponly' -and $setCookie -match 'samesite=strict')
  $r = Invoke-Curl -Path '/api/v1/rooms' -Jar $emmaJar
  $rooms = $r.Body | ConvertFrom-Json -DateKind String
  Record 'Emma GET /rooms' '200, 7 rooms' "$($r.Status), $(@($rooms).Count) rooms" ($r.Status -eq 200 -and @($rooms).Count -eq 7)
  $r = Invoke-Curl -Path '/api/v1/devices' -Jar $emmaJar
  Record 'AC4 Emma GET /devices' '403, no device data' "$($r.Status), body has sim-: $($r.Body -match 'sim-')" ($r.Status -eq 403 -and $r.Body -notmatch 'sim-')

  # Felix - US-001-AC3
  $r = Login 'felix@spacepulse.local' $env:SPACEPULSE_DEMO_PASSWORD_FELIX $felixJar
  Record 'Felix login' 200 $r.Status ($r.Status -eq 200)
  $snap = @()
  foreach ($i in 1, 2) {
    $r = Invoke-Curl -Path '/api/v1/devices' -Jar $felixJar
    $now = [DateTimeOffset]::UtcNow
    $devs = @($r.Body | ConvertFrom-Json -DateKind String)
    $ages = $devs | ForEach-Object { [math]::Round(($now - [DateTimeOffset]::Parse($_.lastSeenUtc)).TotalSeconds, 1) }
    $okSim = @($devs | Where-Object { $_.evidenceClass -eq 'SIMULATED' -and $_.deviceId -match '^sim-[a-z]+-01$' }).Count -eq 6
    $maxAge = ($ages | Measure-Object -Maximum).Maximum
    Record "AC3 Felix GET /devices #$i" '200, 6 SIMULATED sim-*-01, lastSeen age <= 15 s' "$($r.Status), $($devs.Count) devices, SIM ok=$okSim, max age=$maxAge s, connection=$(($devs.connection | Sort-Object -Unique) -join ',')" ($r.Status -eq 200 -and $devs.Count -eq 6 -and $okSim -and $maxAge -le 15)
    $snap += , $devs
    if ($i -eq 1) { Start-Sleep -Seconds $PollGapSeconds }
  }
  $advanced = @($snap[0] | Where-Object { $id = $_.deviceId; $b = $snap[1] | Where-Object deviceId -eq $id; [DateTimeOffset]::Parse($b.lastSeenUtc) -gt [DateTimeOffset]::Parse($_.lastSeenUtc) }).Count
  Record "AC3 lastSeenUtc advanced (gap $PollGapSeconds s)" '6/6' "$advanced/6" ($advanced -eq 6)

  # ITER-02 HUB (requires backend ITER-02-T02c): authenticated WebSocket upgrade (CSWSH, TM-07)
  if (-not $SkipHub) {
    $r = Invoke-HubUpgrade -Jar $felixJar -Origin 'http://evil.example'
    Record "HUB Felix WS GET $HubPath foreign Origin" '403 request.origin-invalid' "$($r.Status) $([regex]::Match([string]$r.Body,'request\.[a-z-]+').Value)" ($r.Status -eq 403)
    $r = Invoke-HubUpgrade -Jar $felixJar -Origin ''
    Record "HUB Felix WS GET $HubPath no Origin" 403 $r.Status ($r.Status -eq 403)
    $r = Invoke-HubUpgrade -Jar $felixJar
    Record "HUB Felix WS GET $HubPath same Origin" '101 Switching Protocols (via nginx)' $r.Status ($r.Status -eq 101)
  }

  # CSRF F-03
  $f = Join-Path $tmp 'empty.json'; Set-Content -NoNewline -Path $f -Value '{}'
  $r = Invoke-Curl -Method POST -Path '/api/v1/auth/logout' -Jar $felixJar -BodyFile $f -ContentType 'text/plain'
  Record 'F-03 POST logout text/plain' '415 request.json-required' "$($r.Status) $([regex]::Match([string]$r.Body,'request\.[a-z-]+').Value)" ($r.Status -eq 415)
  $r = Invoke-Curl -Method POST -Path '/api/v1/auth/logout' -Jar $felixJar -BodyFile $f -ContentType 'application/json' -Origin 'http://evil.example'
  Record 'F-03 POST logout foreign Origin' '403 request.origin-invalid' "$($r.Status) $([regex]::Match([string]$r.Body,'request\.[a-z-]+').Value)" ($r.Status -eq 403)
  $r = Invoke-Curl -Method POST -Path '/api/v1/auth/logout' -Jar $felixJar -BodyFile $f -ContentType 'application/json' -Origin ''
  Record 'F-03 POST logout no Origin' '403' $r.Status ($r.Status -eq 403)
  $r = Invoke-Curl -Path '/api/v1/auth/me' -Jar $felixJar
  Record 'Felix session survives rejected POSTs' 200 $r.Status ($r.Status -eq 200)
  RecordCsp 'CSP Felix GET /api/v1/auth/me' $r

  # US-002-AC5: logout, replay old cookie
  $old = JarCookieHeader $emmaJar
  $r = Invoke-Curl -Method POST -Path '/api/v1/auth/logout' -Jar $emmaJar -BodyFile $f -ContentType 'application/json'
  Record 'AC5 Emma logout' 204 $r.Status ($r.Status -eq 204)
  foreach ($p in '/api/v1/auth/me', '/api/v1/rooms') {
    $r = Invoke-Curl -Path $p -CookieHeader $old
    Record "AC5 replay old cookie GET $p" 401 $r.Status ($r.Status -eq 401)
  }
  $r = Invoke-Curl -Method POST -Path '/api/v1/auth/logout' -Jar $felixJar -BodyFile $f -ContentType 'application/json'
  Record 'Felix logout' 204 $r.Status ($r.Status -eq 204)

  # Login rate limit (5/min/IP) with a wrong password
  if (-not $SkipRateLimit) {
    $codes = @(); $retryAfter = $null
    foreach ($i in 1..6) {
      $r = Login 'emma@spacepulse.local' ($env:SPACEPULSE_DEMO_PASSWORD_EMMA + '-wrong') $anonJar
      $codes += $r.Status
      if ($r.Status -eq 429) { $retryAfter = [regex]::Match($r.Headers, '(?im)^retry-after:\s*(\d+)').Groups[1].Value; $code = [regex]::Match([string]$r.Body, 'auth\.[a-z-]+').Value }
    }
    Record 'Rate limit 6 wrong logins/min' '401… then 429 + Retry-After' "codes=$($codes -join ','); Retry-After=$retryAfter; code=$code" (($codes -contains 429) -and $retryAfter -and ($codes | Where-Object { $_ -ne 401 -and $_ -ne 429 }).Count -eq 0)
  }
}
finally {
  Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
$results | Format-Table -AutoSize | Out-String -Width 250
if ($results | Where-Object Result -eq 'FAIL') { exit 1 }
