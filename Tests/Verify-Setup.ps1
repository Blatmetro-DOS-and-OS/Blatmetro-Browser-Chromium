param(
    [Parameter(Mandatory)][string]$PreviousPublish,
    [string]$Compiler = 'C:\Program Files\Inno Setup 7\ISCC.exe'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$test = Join-Path $root ('obj\setup-check-' + [Guid]::NewGuid().ToString('N'))
$install = Join-Path $test 'Browser'
$profile = Join-Path $test 'Profile'
$null = New-Item -ItemType Directory -Path $profile
$script = Get-Content (Join-Path $root 'BlatmetroBrowser.iss') -Raw -Encoding UTF8
# Keep the file-copy section, disable registration, shortcuts and post-install launch.
$script = $script.Substring(0, $script.IndexOf('[Registry]'))
$script = $script.Replace('Compression=lzma2/fast','Compression=none').Replace('SolidCompression=yes','SolidCompression=no')
$script = $script.Replace('OutputDir=installer-output', "OutputDir=$test")
$script = $script.Replace('SetupIconFile=Assets\', "SetupIconFile=$root\Assets\")
$script = $script.Replace('ChangesAssociations=yes', "ChangesAssociations=no`r`nUninstallable=no")
$script = $script.Replace('A7C79E71-4F53-4A92-8F1B-6C85E38D29A4', [Guid]::NewGuid().ToString())
$script = $script.Replace('{localappdata}\Programs\Blatmetro Browser', $install)
$fixture = Join-Path $test 'Check.iss'
function Install-TestVersion([string]$folder, [string]$version) {
    $path = (Resolve-Path -LiteralPath $folder).Path
    if ((Get-Item (Join-Path $path 'BlatmetroBrowser.exe')).VersionInfo.FileVersion -ne "$version.0") {
        throw "Unexpected source version at $path"
    }
    $script.Replace('publish\win-x64\', "$path\").Replace('"0.4.8"', """$version""") |
        Set-Content -Path $fixture -Encoding utf8BOM
    & $Compiler /Q $fixture
    if ($LASTEXITCODE -ne 0) { throw "ISCC exit code $LASTEXITCODE" }
    $setup = Join-Path $test "BlatmetroBrowser-Setup-$version-x64.exe"
    $result = Start-Process -FilePath $setup -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /DIR=`"$install`" /LOG=`"$test\$version.log`"" -WindowStyle Hidden -Wait -PassThru
    if ($result.ExitCode -ne 0) { throw "Setup exit code $($result.ExitCode)" }
    $exe = Get-Item -LiteralPath (Join-Path $install 'BlatmetroBrowser.exe')
    if ($exe.VersionInfo.FileVersion -ne "$version.0") { throw "Installed version mismatch" }
    foreach ($name in 'BlatmetroBrowser.dll','Assets\BlatmetroBrowser.png','Assets\Downloads.html','libcef.dll') {
        if ((Get-FileHash (Join-Path $install $name)).Hash -ne (Get-FileHash (Join-Path $path $name)).Hash) {
            throw "File mismatch $name"
        }
    }
    Write-Output "Installed and verified $version"
    Remove-Item -LiteralPath $setup
}
Install-TestVersion $PreviousPublish '0.4.7'
foreach ($name in 'settings.json','bookmarks.json','downloads.json') {
    Set-Content -LiteralPath (Join-Path $profile $name) -Value '["profile check"]'
}
$before = Get-ChildItem $profile | Get-FileHash
Install-TestVersion (Join-Path $root 'publish\win-x64') '0.4.8'
foreach ($file in $before) {
    if ((Get-FileHash -LiteralPath $file.Path).Hash -ne $file.Hash) { throw 'Profile mismatch' }
}
Write-Output "PASS upgrade $install"
