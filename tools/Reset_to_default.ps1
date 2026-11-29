$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch {}

function Say($msg) { Write-Output $msg }

$launcher = if ($LauncherDir) { $LauncherDir } else { (Get-Location).Path }

# ---------- find the game and the user folder ----------
function Read-IniValue($path, $key) {
    try {
        foreach ($line in [System.IO.File]::ReadAllLines($path)) {
            $eq = $line.IndexOf('=')
            if ($eq -le 0) { continue }
            if ($line.Substring(0, $eq).Trim() -ieq $key) {
                return $line.Substring($eq + 1).Trim().Trim('"')
            }
        }
    } catch {}
    return $null
}

function Normalize-GameRoot($p) {
    if ([string]::IsNullOrWhiteSpace($p)) { return $null }
    try { $p = [System.IO.Path]::GetFullPath($p) } catch { return $null }
    foreach ($candidate in @($p, (Split-Path $p -Parent), (Split-Path (Split-Path $p -Parent) -Parent))) {
        if ([string]::IsNullOrEmpty($candidate)) { continue }
        if ((Test-Path -LiteralPath (Join-Path $candidate 'Game\Bin\TS3W.exe')) -or
            (Test-Path -LiteralPath (Join-Path $candidate 'Game\Bin\TS3.exe'))) { return $candidate }
    }
    return $null
}

$ini = Join-Path $launcher 'TS3FixLauncher.ini'
$game = $null
$user = $null
if (Test-Path -LiteralPath $ini) {
    $game = Normalize-GameRoot (Read-IniValue $ini 'GamePath')
    $u = Read-IniValue $ini 'UserPath'
    if (-not [string]::IsNullOrWhiteSpace($u) -and (Test-Path -LiteralPath $u)) { $user = $u }
}

if (-not $game) {
    foreach ($c in @(
        'A:\SteamLibrary\steamapps\common\The Sims 3',
        'C:\Program Files (x86)\The Sims 3',
        'C:\Program Files (x86)\Electronic Arts\The Sims 3')) {
        $game = Normalize-GameRoot $c
        if ($game) { break }
    }
}
if (-not $game) {
    foreach ($r in @('HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall',
                     'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall',
                     'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall')) {
        try {
            foreach ($k in Get-ChildItem -LiteralPath $r -ErrorAction SilentlyContinue) {
                $p = (Get-ItemProperty -LiteralPath $k.PSPath -ErrorAction SilentlyContinue).InstallLocation
                if (-not $p) { continue }
                $game = Normalize-GameRoot $p
                if ($game) { break }
            }
        } catch {}
        if ($game) { break }
    }
}
if (-not $game) {
    $rel = @(
        'SteamLibrary\steamapps\common\The Sims 3',
        'Program Files (x86)\Steam\steamapps\common\The Sims 3',
        'Program Files\Steam\steamapps\common\The Sims 3',
        'Steam\steamapps\common\The Sims 3',
        'Games\The Sims 3',
        'Games\The Sims 3 The Complete Collection\The Sims 3',
        'Games\The Sims 3 The Complete Collection')
    foreach ($d in (Get-PSDrive -PSProvider FileSystem)) {
        foreach ($r in $rel) {
            $game = Normalize-GameRoot (Join-Path $d.Root $r)
            if ($game) { break }
        }
        if ($game) { break }
    }
}

if (-not $user) {
    $docs = [Environment]::GetFolderPath('MyDocuments')
    $ea = if ($docs) { Join-Path $docs 'Electronic Arts' } else { $null }
    $guess = if ($ea) { Join-Path $ea 'The Sims 3' } else { $null }
    if ($guess -and (Test-Path -LiteralPath $guess)) {
        $user = $guess
    } elseif ($ea -and (Test-Path -LiteralPath $ea)) {
        foreach ($d in (Get-ChildItem -LiteralPath $ea -Directory)) {
            if (Test-Path -LiteralPath (Join-Path $d.FullName 'Options.ini')) { $user = $d.FullName; break }
        }
    }
    if (-not $user) {
        foreach ($c in @(
            (Join-Path $env:USERPROFILE 'Documents\Electronic Arts\The Sims 3'),
            (Join-Path $env:USERPROFILE 'OneDrive\Documents\Electronic Arts\The Sims 3'),
            (Join-Path $env:USERPROFILE 'OneDrive\Документы\Electronic Arts\The Sims 3'))) {
            if (Test-Path -LiteralPath $c) { $user = $c; break }
        }
    }
}
$bin = if ($game) { Join-Path $game 'Game\Bin' } else { $null }

if (-not $bin -or -not (Test-Path -LiteralPath $bin)) {
    Say 'Не найдена папка игры — откат отменён.'
    exit 1
}
if (-not $user -or -not (Test-Path -LiteralPath $user)) {
    Say 'Не найдена папка пользователя — откат отменён.'
    exit 1
}

$running = @(Get-Process -Name 'TS3','TS3W','TS3FixLauncher' -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    Say 'Сначала закройте игру и лаунчер — откат отменён.'
    exit 2
}

# ---------- snapshot before changing anything ----------
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$snap = Join-Path $launcher ("BeforeReset_" + $stamp)
New-Item -ItemType Directory -Force -Path $snap | Out-Null

function SnapFile($path, $name) {
    try {
        if (Test-Path -LiteralPath $path) {
            Copy-Item -LiteralPath $path -Destination (Join-Path $snap $name) -Force
        }
    } catch {}
}

function WriteLinesUtf8($path, $lines) {
    [System.IO.File]::WriteAllLines($path, [string[]]$lines, (New-Object System.Text.UTF8Encoding($false)))
}

# ---------- files installed by the launcher ----------
Say '=== Удаляем установленные файлы ==='
$files = @(
    @{ P = (Join-Path $bin 'Sims3SettingsSetter.asi');                    N = 'Sims3SettingsSetter.asi' },
    @{ P = (Join-Path $bin 'wininet.dll');                                N = 'wininet.dll' },
    @{ P = (Join-Path $bin 'd3d9.dll');                                   N = 'd3d9.dll' },
    @{ P = (Join-Path $user 'Mods\TinyUIFix\tiny-ui-fix.package');         N = 'tiny-ui-fix.package' },
    @{ P = (Join-Path $user 'Mods\Packages\ld_SmoothPatch.package');       N = 'ld_SmoothPatch.package' },
    @{ P = (Join-Path $user 'S3SS\S3SS.toml');                            N = 'S3SS.toml' },
    @{ P = (Join-Path $launcher 'TinyUIFix\signature.txt');               N = 'TinyUI_signature.txt' },
    @{ P = (Join-Path $user 'TS3Fix_last_clean.txt');                     N = 'TS3Fix_last_clean.txt' },
    @{ P = (Join-Path $user 'TS3Fix_что_сделано.txt');                    N = 'TS3Fix_что_сделано.txt' }
)
foreach ($f in $files) {
    if (Test-Path -LiteralPath $f.P) {
        SnapFile $f.P $f.N
        Remove-Item -LiteralPath $f.P -Force
        Say ('  удалён: ' + $f.N)
    }
}
$tinyDir = Join-Path $user 'Mods\TinyUIFix'
if ((Test-Path -LiteralPath $tinyDir) -and @(Get-ChildItem -LiteralPath $tinyDir -Force).Count -eq 0) {
    Remove-Item -LiteralPath $tinyDir -Force
}

# Optional mods are installed from resources\NRaas; remove exactly those names.
$nraasDir = Join-Path $launcher 'resources\NRaas'
if (Test-Path -LiteralPath $nraasDir) {
    $names = @()
    foreach ($src in Get-ChildItem -LiteralPath $nraasDir -File) {
        if ($src.Extension -ieq '.package') {
            if ($names -notcontains $src.Name) { $names += $src.Name }
        } elseif ($src.Extension -ieq '.zip') {
            try {
                Add-Type -AssemblyName System.IO.Compression.FileSystem
                $zip = [System.IO.Compression.ZipFile]::OpenRead($src.FullName)
                foreach ($e in $zip.Entries) {
                    if ($e.FullName -imatch '\.package$') {
                        $n = [System.IO.Path]::GetFileName($e.FullName)
                        if ($names -notcontains $n) { $names += $n }
                    }
                }
                $zip.Dispose()
            } catch {}
        }
    }
    foreach ($n in $names) {
        $p = Join-Path $user ('Mods\Packages\' + $n)
        if (Test-Path -LiteralPath $p) {
            SnapFile $p $n
            Remove-Item -LiteralPath $p -Force
            Say ('  удалён: ' + $n + ' (из resources\NRaas)')
        }
    }
}

# ---------- Options.ini ----------
Say '=== Возвращаем настройки игры ==='
$opt = Join-Path $user 'Options.ini'
if (Test-Path -LiteralPath $opt) {
    SnapFile $opt 'Options.ini'
    $bkRoot = Join-Path $launcher 'Backups'
    $originalOptions = $null
    if (Test-Path -LiteralPath $bkRoot) {
        # The first backup holds the state before the launcher ever ran; later
        # backups already contain launcher-modified Options.ini.
        foreach ($d in (Get-ChildItem -LiteralPath $bkRoot -Directory | Sort-Object Name)) {
            $c = Join-Path $d.FullName 'Options.ini'
            if (Test-Path -LiteralPath $c) { $originalOptions = $c; break }
        }
    }
    if ($originalOptions) {
        Copy-Item -LiteralPath $originalOptions -Destination $opt -Force
        Say '  Options.ini: восстановлен из бэкапа лаунчера'
    } else {
        $def = @{
            'enabletelemetry'   = '1'
            'enableingamestore' = '1'
            'receiveconnecttns' = '1'
            'highdetaillots'    = '0'
            'enableobjecthiding'= '0'
            'simwhileminimized' = '1'
            'generalreflections'= '1'
            'fullscreen'        = '1'
        }
        # These were added by the launcher; without a backup there is no
        # reliable stock value, so let the game write its own defaults.
        $remove = @(
            'resolution', 'texturequality', 'lightingquality', 'simquality',
            'visualeffects', 'terrainquality', 'advancedrendering', 'maxactivelots'
        )
        $out = @(); $seen = @{}
        foreach ($line in [System.IO.File]::ReadAllLines($opt)) {
            $eq = $line.IndexOf('=')
            if ($eq -le 0) { $out += $line; continue }
            $key = $line.Substring(0, $eq).Trim()
            if ($remove -contains $key) { continue }
            if ($def.ContainsKey($key)) {
                $out += ($key + ' = ' + $def[$key])
                $seen[$key] = $true
            } else {
                $out += $line
            }
        }
        foreach ($k in $def.Keys) {
            if (-not $seen.ContainsKey($k)) { $out += ($k + ' = ' + $def[$k]) }
        }
        WriteLinesUtf8 $opt $out
        Say '  Options.ini: телеметрия, сеть и графика — как в игре'
    }
}

# ---------- resource.cfg ----------
$rc = Join-Path $user 'Mods\resource.cfg'
if (Test-Path -LiteralPath $rc) {
    SnapFile $rc 'resource.cfg'
    $bad = @(
        'priority 500',
        'packedfile packages/*.package',
        'packedfile packages/*/*.package',
        'priority 600',
        'packedfile tinyuifix/tiny-ui-fix.package',
        'priority 0'
    )
    $out = @()
    foreach ($line in [System.IO.File]::ReadAllLines($rc)) {
        $t = $line.Trim().ToLowerInvariant()
        if ($t -eq '') { continue }
        $skip = $false
        foreach ($b in $bad) { if ($t -eq $b) { $skip = $true; break } }
        if (-not $skip) { $out += $line }
    }
    if ($out.Count -eq 0) {
        Remove-Item -LiteralPath $rc -Force
        Say '  resource.cfg: удалён (остались только строки лаунчера)'
    } else {
        WriteLinesUtf8 $rc $out
        Say '  resource.cfg: строки лаунчера убраны'
    }
}

# ---------- GraphicsCards.sgr ----------
$sgr = Join-Path $bin 'GraphicsCards.sgr'
if (Test-Path -LiteralPath $sgr) {
    SnapFile $sgr 'GraphicsCards.sgr'
    $before = [System.IO.File]::ReadAllLines($sgr)
    $out = @()
    foreach ($line in $before) {
        if ($line -imatch '^\s*card\b' -and
            ($line -imatch 'GTX 580' -or $line -imatch 'Radeon HD 7970' -or $line -imatch 'Mobile SandyBridge GT2')) { continue }
        $out += $line
    }
    if ($out.Count -ne $before.Count) {
        WriteLinesUtf8 $sgr $out
        Say '  GraphicsCards.sgr: добавленная видеокарта убрана'
    }
}

# ---------- Large Address Aware ----------
$laaCleared = $false
Say '=== Снимаем флаг 4 ГБ ==='
foreach ($name in @('TS3.exe', 'TS3W.exe')) {
    $p = Join-Path $bin $name
    if (-not (Test-Path -LiteralPath $p)) { continue }
    SnapFile $p $name
    try {
        $b = [System.IO.File]::ReadAllBytes($p)
        $pe = [BitConverter]::ToInt32($b, 0x3C)
        $ch = $pe + 22
        $flags = [BitConverter]::ToUInt16($b, $ch)
        if (($flags -band 0x20) -ne 0) {
            $b[$ch] = [byte]($b[$ch] -band 0xDF)
            [System.IO.File]::WriteAllBytes($p, $b)
            Say ('  снят: ' + $name)
            $laaCleared = $true
        }
    } catch {
        Say ('  не удалось изменить ' + $name + ': ' + $_.Exception.Message)
    }
}

# ---------- fixed worlds, if any were ever installed ----------
$bkRoot = Join-Path $launcher 'Backups'
$fixedWorlds = @(
    @{ Path = (Join-Path $game 'GameData\Shared\NonPackaged\Worlds\Sunset Valley.world'); Backup = 'Sunset Valley.world' },
    @{ Path = (Join-Path $game 'EP10\GameData\Shared\NonPackaged\Worlds\IslaParadiso.world'); Backup = 'EP10_GameData_Shared_NonPackaged_Worlds_IslaParadiso.world' }
)
if (Test-Path -LiteralPath $bkRoot) {
    foreach ($w in $fixedWorlds) {
        $world = $w.Path
        if (-not (Test-Path -LiteralPath $world)) { continue }
        $cur = (Get-FileHash -LiteralPath $world -Algorithm SHA256).Hash
        foreach ($d in (Get-ChildItem -LiteralPath $bkRoot -Directory | Sort-Object Name -Descending)) {
            $orig = Join-Path $d.FullName $w.Backup
            if (-not (Test-Path -LiteralPath $orig)) { continue }
            if ((Get-FileHash -LiteralPath $orig -Algorithm SHA256).Hash -ne $cur) {
                SnapFile $world $w.Backup
                Copy-Item -LiteralPath $orig -Destination $world -Force
                Say ('  ' + $w.Backup + ': возвращён оригинал из бэкапа')
            }
            break
        }
    }
}

Say ''
Say 'Готово. Лаунчер откатан, игра работает без его патчей.'
Say ('Снимок того, что было до отката: ' + $snap)
Say 'Чтобы вернуть патчи — откройте TS3FixLauncher и нажмите «Играть».'
if ($laaCleared) {
    Say 'Внимание: флаг 4 ГБ снят. В очень больших мирах возможен вылет — лаунчер вернёт его.'
}

