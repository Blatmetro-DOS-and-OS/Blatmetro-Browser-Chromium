$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$test = Join-Path $root ('obj\ui-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -Path $test -ItemType Directory
Write-Output "Test workspace $test"
Get-ChildItem -Path "$root\*.cs","$root\*.xaml","$root\BlatmetroBrowser.csproj","$root\app.manifest" |
    Copy-Item -Destination $test
Copy-Item -LiteralPath "$root\Assets" -Destination $test -Recurse
Copy-Item -LiteralPath "$PSScriptRoot\BrowserChecks.cs" -Destination $test
# Only the isolated copy contains the test runner, mutex and synthetic profile.
foreach ($name in 'App.xaml.cs','MainWindow.xaml.cs','Program.cs') {
    $path = Join-Path $test $name
    $content = Get-Content $path -Raw -Encoding utf8
    $content = $content.Replace('Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)', 'AppContext.BaseDirectory')
    $content = $content.Replace('Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)', 'AppContext.BaseDirectory')
    $content = $content.Replace('Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)', 'AppContext.BaseDirectory')
    $content = $content.Replace('private static string GetDownloadsDirectory()', 'private static string GetDownloadsDirectory() => Path.Combine(AppContext.BaseDirectory, "Downloads"); private static string GetWindowsDownloadsDirectory()')
    $content = $content.Replace('BlatmetroBrowser.SingleInstance','BlatmetroBrowser.Smoke.SingleInstance')
    $content = $content.Replace('BlatmetroBrowser.{Process.GetCurrentProcess().SessionId}', 'BlatmetroBrowser.Smoke.{Process.GetCurrentProcess().SessionId}')
    $content = $content.Replace('window.Show();', 'window.StartChecks();')
    if ($content.Contains('SpecialFolder.ApplicationData') -or $content.Contains('SpecialFolder.LocalApplicationData')) {
        throw 'Non-isolated profile path'
    }
    Set-Content -LiteralPath $path -Value $content -Encoding utf8
}
dotnet build "$test\BlatmetroBrowser.csproj" -c Release -r win-x64 -m:1 -p:NuGetAudit=false -p:UseSharedCompilation=false -p:RunAnalyzers=false --ignore-failed-sources
if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
$out = Join-Path $test 'bin\Release\net10.0-windows\win-x64'
$profile = Join-Path $out 'Blatmetro\Browser'
$null = New-Item -ItemType Directory -Path $profile
Set-Content "$profile\settings.json" '{"SearchEngine":"Google","Theme":"Dark","OldOption":42}'
Set-Content "$profile\bookmarks.json" '[{"Title":"Example","Url":"https://example.org/"}]'
Set-Content "$profile\downloads.json" '[{"Key":"b59fabab-b522-4cb9-a4b6-e4800d38c60d","Name":"example","Status":"Отменено","Path":"example","Complete":false,"InProgress":false}]'
$process = Start-Process -FilePath "$out\BlatmetroBrowser.exe" -WorkingDirectory $out -WindowStyle Hidden -PassThru
if (!$process.WaitForExit(2700000)) { throw "Timeout in test process $($process.Id)" }
Get-Content "$out\checks.txt"
if (!(Select-String -Quiet -Path "$out\checks.txt" -Pattern '^PASS completed')) { throw 'Browser checks failed' }
if ((Get-Content "$profile\settings.json" -Raw | ConvertFrom-Json).OldOption -ne 42 -or
    (Get-Content "$profile\bookmarks.json" -Raw | ConvertFrom-Json).Title -ne 'Example' -or
    (Get-Content "$profile\downloads.json" -Raw | ConvertFrom-Json).Name -notcontains 'example') {throw 'Profile mismatch'}
Write-Output 'PASS previous settings, bookmark and download history'
