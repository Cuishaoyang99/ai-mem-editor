# 从 imported 备份或 live Cursor 数据生成 docs/history/*.md
param(
    [string]$ProjectRoot = "",
    [string]$ImportedDir = "",
    [string]$CursorProjectId = "c-Users-Administrator-Desktop-project"
)

$ErrorActionPreference = "Stop"
if (-not $ProjectRoot) {
    $ProjectRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
}

$HistoryDir = Join-Path $ProjectRoot "docs\history"
$SessionsDir = Join-Path $HistoryDir "sessions"
New-Item -ItemType Directory -Force -Path $SessionsDir | Out-Null
Get-ChildItem $SessionsDir -Filter "*.md" -ErrorAction SilentlyContinue | Remove-Item -Force

function Resolve-TranscriptRoot {
    if ($ImportedDir -and (Test-Path (Join-Path $ImportedDir "cursor-project\agent-transcripts"))) {
        return Join-Path $ImportedDir "cursor-project\agent-transcripts"
    }
    $live = Join-Path $env:USERPROFILE ".cursor\projects\$CursorProjectId\agent-transcripts"
    if (Test-Path $live) { return $live }
    return $null
}

function Get-TextFromJsonLine {
    param([string]$Line)
    if ([string]::IsNullOrWhiteSpace($Line)) { return $null }
    try {
        $obj = $Line | ConvertFrom-Json
    } catch { return $null }
    if (-not $obj.role) { return $null }
    if ($obj.role -notin @("user", "assistant")) { return $null }
    $parts = @()
    foreach ($c in $obj.message.content) {
        if ($c.type -eq "text" -and $c.text) {
            $t = $c.text.Trim()
            if ($t -and $t -ne "[REDACTED]" -and $t -notmatch '^\[REDACTED\]$') {
                $parts += $t
            }
        }
    }
    if ($parts.Count -eq 0) { return $null }
    return ($parts -join "`n`n")
}

function Extract-UserQuery {
    param([string]$Text)
    if ($Text -match '<user_query>\s*([\s\S]*?)\s*</user_query>') {
        return $Matches[1].Trim()
    }
    return ($Text -replace '\s+', ' ').Trim()
}

function Write-Utf8File {
    param([string]$Path, [string]$Content)
    $utf8Bom = New-Object System.Text.UTF8Encoding $true
    [System.IO.File]::WriteAllText($Path, $Content, $utf8Bom)
}

function Test-ProjectSession {
    param([string]$FirstQuery, [string]$FullText)
    if ($FullText -match 'GameMemTool|GameMemEngine|GameMemHook|gme_api\.h|project[\\/][^\s\\]+[\\/]\u6570\u636E\u4FEE\u6539') {
        return $true
    }
    if ($FirstQuery -match 'Implement the following to-dos from the plan') {
        return ($FullText -match 'GameMem|GME_|GameMemTool|build\.ps1|gme_api|GameMemEngine|GameMemHook|pointer_scanner|inline_hooks|inject_manager|LuaHost|EngineGuard|AiApply|migration-backup|docs/history')
    }
    $needles = @(
        "GameMem", "GME_", "GameMemEngine", "GameMemHook", "GameMemTool",
        "PointerScan", "AobScan", "DeepSeek", "GdiTrace", "MoonSharp",
        "HookWindow", "build.ps1", "gme_api", "Detours", "PAGE_GUARD",
        "Cheat Engine", "WPF", "InlineHook", "LuaHost"
    )
    foreach ($n in $needles) {
        if ($FirstQuery -match [regex]::Escape($n)) { return $true }
    }
    if ($FirstQuery -match '\u5185\u5B58') { return $true }
    if ($FirstQuery -match '\u6570\u636E\u4FEE\u6539') { return $true }
    if ($FirstQuery -match '\u9636\u6BB5[1-6]') { return $true }
    if ($FirstQuery -match '\u786C\u4EF6\u65AD\u70B9') { return $true }
    if ($FirstQuery -match '\u6307\u9488') { return $true }
    if ($FirstQuery -match '\u8FC1\u79FB') { return $true }
    if ($FirstQuery -match 'AI\u6E38\u620F\u5185\u5B58') { return $true }
    return $false
}

function Sanitize-Md {
    param([string]$Text)
    if (-not $Text) { return "" }
    return $Text -replace '\r\n', "`n"
}

function Truncate-Lines {
    param([string]$Text, [int]$MaxLines = 200)
    $lines = ($Text -split "`n")
    if ($lines.Count -le $MaxLines) { return $Text, $false }
    $truncated = ($lines[0..($MaxLines - 1)] -join "`n")
    return $truncated, $true
}

function Build-SessionMarkdown {
    param(
        [string]$SessionId,
        [string]$SegmentLabel,
        [string]$FirstQuery,
        [string]$LastAssistant,
        [string[]]$UserTexts,
        [string[]]$AssistantTexts,
        [int]$StartIndex,
        [int]$EndIndex,
        [string]$ImportedLeaf
    )
    $body = @"
# Session $SessionId$(if ($SegmentLabel) { " — $SegmentLabel" })

## First user request

$(Sanitize-Md $FirstQuery)

## Last assistant reply (summary)

$(Sanitize-Md $LastAssistant)

## Conversation excerpt

"@
    $allParts = @()
    $maxPairs = 20
    $count = [Math]::Min($EndIndex - $StartIndex + 1, $maxPairs)
    for ($j = 0; $j -lt $count; $j++) {
        $i = $StartIndex + $j
        if ($i -ge $UserTexts.Count) { break }
        $allParts += "### User $($i + 1)`n$(Sanitize-Md (Extract-UserQuery $UserTexts[$i]))"
        if ($i -lt $AssistantTexts.Count) {
            $a = Sanitize-Md $AssistantTexts[$i]
            $trunc, $wasTrunc = Truncate-Lines -Text $a -MaxLines 35
            if ($wasTrunc) { $trunc += "`n`n...(truncated)" }
            $allParts += "### Assistant $($i + 1)`n$trunc"
        }
    }
    $body += ($allParts -join "`n`n")
    if ($ImportedLeaf) {
        $body += "`n`n---`nFull JSONL: ``migration-backup/imported/$ImportedLeaf/cursor-project/agent-transcripts/$SessionId/$SessionId.jsonl``"
    }
    $truncBody, $truncated = Truncate-Lines -Text $body -MaxLines 200
    if ($truncated) {
        $truncBody += "`n`n...(session truncated; see migration-backup/imported raw jsonl)"
    }
    return $truncBody
}

function Export-SessionSegments {
    param(
        [string]$SessionId,
        [string[]]$UserTexts,
        [string[]]$AssistantTexts,
        [string]$ImportedLeaf,
        [ref]$SessionSummaries
    )
    if ($UserTexts.Count -lt 8) { return }

    $segmentDefs = @(
        @{ Slug = "01-bootstrap"; Pattern = '\u5F00\u53D1\u89C4\u683C|\u5F00\u59CB\u5236\u4F5C|\u9636\u6BB51'; Label = 'Initial spec + Phase 1' },
        @{ Slug = "02-ce-ui"; Pattern = 'CE \u98CE\u683C|\u65B0\u626B\u63CF|\u4E0B\u4E00\u626B|\u5730\u5740\u5217\u8868'; Label = 'CE UI + scan UX' },
        @{ Slug = "03-ai"; Pattern = '\u9636\u6BB52|DeepSeek'; Label = 'Phase 2 AI' },
        @{ Slug = "04-hook"; Pattern = '\u9636\u6BB53|GDI Hook|\u6307\u9488/AOB|\u9636\u6BB54|\u9636\u6BB55'; Label = 'Phase 3-5 GDI/Hook/Pointer' },
        @{ Slug = "05-planC"; Pattern = '\u9636\u6BB56|Plan C|345\u7F3A\u53E3|MoonSharp|\u70ED\u952E'; Label = 'Phase 6 + Plan C' },
        @{ Slug = "06-migration"; Pattern = '\u8FC1\u79FB|migration|\u5907\u4EFD\u5305|\u5386\u53F2\s*MD|export-history'; Label = 'Cross-PC migration + history MD' }
    )

    $starts = @()
    for ($i = 0; $i -lt $UserTexts.Count; $i++) {
        $q = Extract-UserQuery $UserTexts[$i]
        foreach ($def in $segmentDefs) {
            if ($q -match $def.Pattern) {
                if (-not ($starts | Where-Object { $_.Slug -eq $def.Slug })) {
                    $starts += [PSCustomObject]@{ Index = $i; Slug = $def.Slug; Label = $def.Label }
                }
                break
            }
        }
    }
    if ($starts.Count -lt 2) { return }

    $starts = $starts | Sort-Object Index
    for ($s = 0; $s -lt $starts.Count; $s++) {
        $startIdx = $starts[$s].Index
        $endIdx = if ($s -lt $starts.Count - 1) { $starts[$s + 1].Index - 1 } else { $UserTexts.Count - 1 }
        $segId = "$SessionId-$($starts[$s].Slug)"
        $firstQ = Extract-UserQuery $UserTexts[$startIdx]
        $lastA = if ($endIdx -lt $AssistantTexts.Count) { $AssistantTexts[$endIdx] } elseif ($AssistantTexts.Count -gt 0) { $AssistantTexts[-1] } else { "" }
        $md = Build-SessionMarkdown -SessionId $SessionId -SegmentLabel $starts[$s].Label -FirstQuery $firstQ -LastAssistant $lastA `
            -UserTexts $UserTexts -AssistantTexts $AssistantTexts -StartIndex $startIdx -EndIndex $endIdx -ImportedLeaf $ImportedLeaf
        $outPath = Join-Path $SessionsDir "$segId.md"
        Write-Utf8File -Path $outPath -Content $md
        $title = if ($firstQ.Length -gt 55) { $firstQ.Substring(0, 52) + "..." } else { $firstQ }
        $SessionSummaries.Value += [PSCustomObject]@{
            Id = $segId
            Title = "$($starts[$s].Label): $title"
            File = "sessions/$segId.md"
            UserCount = ($endIdx - $startIdx + 1)
            AssistantCount = $AssistantTexts.Count
        }
    }
}

$transcriptRoot = Resolve-TranscriptRoot
$sessionFiles = @()
if ($transcriptRoot) {
    $sessionFiles = Get-ChildItem $transcriptRoot -Filter "*.jsonl" -Recurse |
        Where-Object { $_.FullName -notmatch '\\subagents\\' }
}

Write-Host "Transcript root: $(if ($transcriptRoot) { $transcriptRoot } else { '(none)' })"
Write-Host "Sessions found: $($sessionFiles.Count)"

$sessionSummaries = @()
foreach ($file in $sessionFiles) {
    $userTexts = @()
    $assistantTexts = @()
    foreach ($line in [System.IO.File]::ReadLines($file.FullName)) {
        $text = Get-TextFromJsonLine -Line $line
        if (-not $text) { continue }
        try {
            $role = ($line | ConvertFrom-Json).role
        } catch { continue }
        if ($role -eq "user") { $userTexts += $text }
        elseif ($role -eq "assistant") { $assistantTexts += $text }
    }
    if ($userTexts.Count -eq 0 -and $assistantTexts.Count -eq 0) { continue }

    $fullText = ($userTexts + $assistantTexts) -join "`n"
    $firstQuery = if ($userTexts.Count -gt 0) { Extract-UserQuery $userTexts[0] } else { "(no user message)" }
    if (-not (Test-ProjectSession -FirstQuery $firstQuery -FullText $fullText)) { continue }

    $id = $file.BaseName
    $title = if ($firstQuery.Length -gt 60) { $firstQuery.Substring(0, 57) + "..." } else { $firstQuery }
    $lastAssistant = if ($assistantTexts.Count -gt 0) { $assistantTexts[-1] } else { "" }
    $importedLeaf = if ($ImportedDir) { Split-Path $ImportedDir -Leaf } else { "" }

    $truncBody = Build-SessionMarkdown -SessionId $id -SegmentLabel "" -FirstQuery $firstQuery -LastAssistant $lastAssistant `
        -UserTexts $userTexts -AssistantTexts $assistantTexts -StartIndex 0 -EndIndex ($userTexts.Count - 1) -ImportedLeaf $importedLeaf
    $outPath = Join-Path $SessionsDir "$id.md"
    Write-Utf8File -Path $outPath -Content $truncBody

    $sessionSummaries += [PSCustomObject]@{
        Id = $id
        Title = $title
        File = "sessions/$id.md"
        UserCount = $userTexts.Count
        AssistantCount = $assistantTexts.Count
    }

    Export-SessionSegments -SessionId $id -UserTexts $userTexts -AssistantTexts $assistantTexts -ImportedLeaf $importedLeaf -SessionSummaries ([ref]$sessionSummaries)
}

# timeline.md from docs/plans
$plansDir = Join-Path $ProjectRoot "docs\plans"
$planFiles = @()
if (Test-Path $plansDir) {
    $planFiles = Get-ChildItem $plansDir -Filter "*.plan.md" | Sort-Object Name
}

$timelineBase = Join-Path $HistoryDir "timeline.base.md"
$timeline = if (Test-Path $timelineBase) { Get-Content $timelineBase -Raw -Encoding UTF8 } else { "# Timeline`n`n" }
$phaseMap = @{
    "阶段1" = "Phase 1: attach, scan, breakpoints, CE UI"
    "阶段2" = "Phase 2: DeepSeek AI"
    "阶段3" = "Phase 3: GDI trace, Hook DLL"
    "阶段4" = "Phase 4: pointer/AOB, profiles"
    "阶段5" = "Phase 5: Detours inline hook"
    "阶段6" = "Phase 6: hotkeys, Lua, stability"
}
foreach ($pf in $planFiles) {
    $note = ""
    foreach ($k in $phaseMap.Keys) {
        if ($pf.Name -match [regex]::Escape($k)) { $note = $phaseMap[$k]; break }
    }
    if (-not $note) {
        if ($pf.Name -match "迁移") { $note = "Migration + Git" }
        elseif ($pf.Name -match "修复|dll|卡顿") { $note = "Bugfix: hang, x64 DLL" }
        elseif ($pf.Name -match "ce|CE|界面") { $note = "CE-style UI" }
        else { $note = "see plan" }
    }
    $timeline += "`n| $($pf.BaseName) | [$($pf.Name)](../plans/$($pf.Name)) | $note |"
}
Write-Utf8File -Path (Join-Path $HistoryDir "timeline.md") -Content $timeline

# README.md — assembled from README.base.md + footer template
$baseReadme = Join-Path $HistoryDir "README.base.md"
$footerBase = Join-Path $HistoryDir "README.footer.base.md"
$readme = if (Test-Path $baseReadme) { Get-Content $baseReadme -Raw -Encoding UTF8 } else { "# Dev History`n`n" }

$sessionTable = "| Session | Summary | Detail |`n|---------|---------|--------|`n"
foreach ($s in ($sessionSummaries | Sort-Object Id)) {
    $t = $s.Title -replace '\|', '/'
    $shortId = if ($s.Id.Length -gt 12) { $s.Id.Substring(0, 12) + "..." } else { $s.Id }
    $sessionTable += "| ``$shortId`` | $t | [$($s.File)]($($s.File)) |`n"
}

$footer = if (Test-Path $footerBase) { Get-Content $footerBase -Raw -Encoding UTF8 } else { "`n## Sessions ({{SESSION_COUNT}})`n`n{{SESSION_TABLE}}`n" }
$footer = $footer.Replace("{{SESSION_COUNT}}", [string]$sessionSummaries.Count)
$footer = $footer.Replace("{{SESSION_TABLE}}", $sessionTable.TrimEnd())
$footer = $footer.Replace("{{TRANSCRIPT}}", $(if ($transcriptRoot) { $transcriptRoot } else { "none" }))
$footer = $footer.Replace("{{IMPORTED}}", $(if ($ImportedDir) { $ImportedDir } else { "live Cursor or none" }))
$footer = $footer.Replace("{{GENERATED}}", (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))
$readme += $footer
Write-Utf8File -Path (Join-Path $HistoryDir "README.md") -Content $readme

# decisions.md — base + dynamic topics
$decBase = Join-Path $HistoryDir "decisions.base.md"
$decisions = if (Test-Path $decBase) { Get-Content $decBase -Raw -Encoding UTF8 } else { "# Decisions`n`n" }
$keywords = @(
    "Delphi", "WPF", "x64", "MoonSharp", "Detours", "GME_", "Hook",
    "指针", "AOB", "DeepSeek", "热键", "Lua", "迁移", "PAGE_GUARD"
)
$foundTopics = @{}
foreach ($s in $sessionSummaries) {
    $content = Get-Content (Join-Path $HistoryDir $s.File) -Raw -ErrorAction SilentlyContinue
    if (-not $content) { continue }
    foreach ($kw in $keywords) {
        if ($content -match [regex]::Escape($kw) -or $content -match $kw) {
            if (-not $foundTopics.ContainsKey($kw)) { $foundTopics[$kw] = 0 }
            $foundTopics[$kw]++
        }
    }
}
foreach ($kw in ($foundTopics.Keys | Sort-Object)) {
    $decisions += "`n- **$kw**: $($foundTopics[$kw]) session(s)"
}
Write-Utf8File -Path (Join-Path $HistoryDir "decisions.md") -Content $decisions

$configBase = Join-Path $HistoryDir "config-snapshot.base.md"
$configSnap = if (Test-Path $configBase) { Get-Content $configBase -Raw -Encoding UTF8 } else { "# Config`n`n" }
$appDataBackup = $null
if ($ImportedDir) {
    $appDataBackup = Join-Path $ImportedDir "GameMemTool-AppData"
}
if (-not $appDataBackup -or -not (Test-Path $appDataBackup)) {
    $appDataBackup = Join-Path $env:APPDATA "GameMemTool"
}
if (Test-Path $appDataBackup) {
    Get-ChildItem $appDataBackup -File | ForEach-Object {
        $f = $_
        if ($f.Name -eq "ai_config.json") {
            $configSnap += "`n- ai_config.json: present (API key redacted, not shown)"
        } else {
            $configSnap += "`n- $($f.Name): $($f.Length) bytes"
        }
    }
} else {
    $configSnap += "`n(no AppData backup found)"
}
Write-Utf8File -Path (Join-Path $HistoryDir "config-snapshot.md") -Content $configSnap

Write-Host "Generated docs/history:" -ForegroundColor Green
Write-Host "  README.md, timeline.md, decisions.md, config-snapshot.md"
Write-Host "  sessions/: $($sessionSummaries.Count) files"
