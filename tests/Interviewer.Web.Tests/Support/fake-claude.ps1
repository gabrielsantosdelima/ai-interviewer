# A stand-in for `claude` in ClaudeProcessTests: no network, no model. It records its argv and stdin under
# $env:INTERVIEWER_HOME and answers like `claude -p` does in the mode named by mode.txt there.
$ErrorActionPreference = 'Stop'
$home_ = $env:INTERVIEWER_HOME
$args | Set-Content -LiteralPath (Join-Path $home_ 'args.txt') -Encoding utf8
$modeFile = Join-Path $home_ 'mode.txt'
$mode = if (Test-Path -LiteralPath $modeFile) { (Get-Content -LiteralPath $modeFile -Raw).Trim() } else { 'stream' }

if ($mode -eq 'hang') {
  $shell = (Get-Process -Id $PID).Path
  $child = Start-Process -FilePath $shell -ArgumentList '-NoProfile', '-Command', 'Start-Sleep -Seconds 120' -PassThru
  Set-Content -LiteralPath (Join-Path $home_ 'child.txt') -Value $child.Id
  Start-Sleep -Seconds 120
  exit 0
}

if ($mode -eq 'die') {
  [Console]::Error.WriteLine('SECRET-STDERR the candidate said something private')
  exit 3
}

if ($mode -eq 'jsonerror') {
  [void][Console]::In.ReadToEnd()
  [Console]::Out.WriteLine((@{ type = 'result'; subtype = 'error_during_execution'; is_error = $true; result = 'failed' } | ConvertTo-Json -Compress))
  exit 0
}

if ($mode -eq 'json') {
  $stdin = [Console]::In.ReadToEnd()
  Set-Content -LiteralPath (Join-Path $home_ 'stdin.txt') -Value $stdin -Encoding utf8
  [Console]::Out.WriteLine((@{ type = 'result'; subtype = 'success'; is_error = $false; result = 'done' } | ConvertTo-Json -Compress))
  [Console]::Out.Flush()
  exit 0
}

# stream: one result event per stream-json user message, echoing its content.
while ($null -ne ($line = [Console]::In.ReadLine())) {
  Add-Content -LiteralPath (Join-Path $home_ 'stdin.txt') -Value $line -Encoding utf8
  $content = ($line | ConvertFrom-Json).message.content
  if ($mode -eq 'slow') { Start-Sleep -Seconds 3 }
  [Console]::Out.WriteLine((@{ type = 'system'; subtype = 'init' } | ConvertTo-Json -Compress))
  [Console]::Out.WriteLine((@{ type = 'result'; subtype = 'success'; is_error = $false; result = "echo: $content" } | ConvertTo-Json -Compress))
  [Console]::Out.Flush()
}
