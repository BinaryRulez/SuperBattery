<#
    Installs or updates SuperBattery for the current user (no administrator rights needed).

        irm https://raw.githubusercontent.com/BinaryRulez/SuperBattery/main/install.ps1 | iex

    Downloads SuperBattery.exe from the latest GitHub release, checks its SHA-256 (SHA256SUMS.txt) and runs it with --install.
    On a Mac, use install.sh instead (see the README).
#>
& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $repo = 'BinaryRulez/SuperBattery'
    $headers = @{ 'User-Agent' = 'SuperBattery-installer' }

    Write-Host 'SuperBattery: looking for the latest release...'
    $release = Invoke-RestMethod -UseBasicParsing -Headers $headers -Uri "https://api.github.com/repos/$repo/releases/latest"
    $exeAsset = $release.assets | Where-Object { $_.name -eq 'SuperBattery.exe' } | Select-Object -First 1
    $shaAsset = $release.assets | Where-Object { $_.name -eq 'SHA256SUMS.txt' } | Select-Object -First 1
    if (-not $exeAsset) { throw "Release $($release.tag_name) has no SuperBattery.exe." }

    $dir = Join-Path $env:TEMP 'SuperBattery-setup'
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $exe = Join-Path $dir "SuperBattery-$($release.tag_name).exe"

    Write-Host "Downloading SuperBattery $($release.tag_name)..."
    Invoke-WebRequest -UseBasicParsing -Headers $headers -Uri $exeAsset.browser_download_url -OutFile $exe

    if ($shaAsset) {
        $sums = (Invoke-WebRequest -UseBasicParsing -Headers $headers -Uri $shaAsset.browser_download_url).Content
        if ($sums -is [byte[]]) { $sums = [Text.Encoding]::UTF8.GetString($sums) }
        # One "<sha256>  <file>" line per release file (the Mac archive too): keep the exe's.
        $line = ($sums -split "`n") | Where-Object { $_ -match '\s\*?SuperBattery\.exe\s*$' } | Select-Object -First 1
        if ($line) {
            $expected = ($line.Trim() -split '\s+')[0]
            $actual = (Get-FileHash -Algorithm SHA256 $exe).Hash
            if ($expected -ne $actual) { Remove-Item $exe -Force; throw 'Checksum mismatch: the download is corrupted. Please try again.' }
        }
    }

    Write-Host 'Installing...'
    # Not "Start-Process -Wait": it would also wait for SuperBattery itself, which keeps running in the notification area.
    $p = Start-Process -FilePath $exe -ArgumentList '--install' -PassThru
    $null = $p.Handle   # keeps the handle so ExitCode is available after the process ends
    if (-not $p.WaitForExit(120000)) { throw 'The installer did not finish within 2 minutes.' }
    if ($p.ExitCode -ne 0) { throw "The installer failed (exit code $($p.ExitCode)). See $env:LOCALAPPDATA\Programs\SuperBattery\SuperBattery.log" }
    Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "SuperBattery $($release.tag_name) is installed and running: look for your battery time left near the clock." -ForegroundColor Green
}
