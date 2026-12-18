# SleepMode - Publish to GitHub script (ASCII-safe for Windows PowerShell 5.1)
# Usage: powershell -ExecutionPolicy Bypass -File .\publish-github.ps1
$ErrorActionPreference = "Stop"

$repoName = "SleepMode"
$commitMsg = "Initial release: SleepMode v1.6.0"

Set-Location -Path $PSScriptRoot
Write-Host "=== Publishing project: $repoName ===" -ForegroundColor Cyan
Write-Host "Working directory: $PSScriptRoot"

# 1. Locate git (check PATH and common Windows install locations)
$gitCmd = Get-Command git -ErrorAction SilentlyContinue
if (-not $gitCmd) {
    $gitCandidates = @(
        "C:\Program Files\Git\cmd\git.exe",
        "C:\Program Files (x86)\Git\cmd\git.exe",
        (Join-Path $env:LOCALAPPDATA "Programs\Git\cmd\git.exe")
    )
    foreach ($candidate in $gitCandidates) {
        if (Test-Path $candidate) {
            $env:Path = (Split-Path -Parent $candidate) + ";" + $env:Path
            $gitCmd = Get-Command git -ErrorAction SilentlyContinue
            break
        }
    }
}

if (-not $gitCmd) {
    Write-Host "`n[ERROR] Git is not installed or not in PATH." -ForegroundColor Red
    Write-Host "Install Git with this command, then close and reopen PowerShell:" -ForegroundColor Yellow
    Write-Host "  winget install --id Git.Git -e --source winget" -ForegroundColor White
    exit 1
}

# 2. Initialize Git repo on main branch
if (-not (Test-Path (Join-Path $PSScriptRoot ".git"))) {
    Write-Host "`n[1/4] Initializing Git repository (main)..." -ForegroundColor Yellow
    git init -b main
} else {
    Write-Host "`n[1/4] Existing .git folder found. Ensuring branch is main..." -ForegroundColor Yellow
    git branch -M main
}

# 3. Check Git user.name and user.email
$gitName = git config --get user.name 2>$null
$gitEmail = git config --get user.email 2>$null
if (-not $gitName) {
    $inputName = Read-Host "Enter your Git user.name (e.g. XBenQ)"
    git config user.name $inputName
}
if (-not $gitEmail) {
    $inputEmail = Read-Host "Enter your Git user.email"
    git config user.email $inputEmail
}

# 4. Stage files and show preview
Write-Host "`n[2/4] Staging files (logs/, backups/, settings.ini, and conflict copies are excluded)..." -ForegroundColor Yellow
git add .
git status --short

$confirm = Read-Host "`nProceed to commit these files? (Y/n)"
if ($confirm -match "^[Nn]$") {
    Write-Host "Cancelled." -ForegroundColor Yellow
    exit 0
}

# 5. Commit
Write-Host "`n[3/4] Creating commit..." -ForegroundColor Yellow
$hasStaged = git diff --cached --name-only
if ($hasStaged) {
    git commit -m $commitMsg
} else {
    Write-Host "No new staged changes to commit. Proceeding to push..." -ForegroundColor Gray
}

# 6. Push to GitHub
Write-Host "`n[4/4] Pushing to GitHub..." -ForegroundColor Yellow
$remotes = @(git remote)
$existingOrigin = if ($remotes -contains "origin") { git remote get-url origin } else { $null }
if ($existingOrigin) {
    Write-Host "Using existing origin: $existingOrigin" -ForegroundColor Cyan
    git push -u origin main
} else {
    $remoteUrl = Read-Host "Paste your GitHub repository HTTPS URL (e.g. XBenQ/SleepMode.git)"
    if (-not $remoteUrl) {
        Write-Host "[ERROR] No URL provided." -ForegroundColor Red
        exit 1
    }
    git remote add origin $remoteUrl
    git push -u origin main
}

if ($LASTEXITCODE -eq 0) {
    Write-Host "`nDone! Your project has been published to GitHub." -ForegroundColor Green
} else {
    Write-Host "`nPush failed. Please check the error output and GitHub sign-in prompt." -ForegroundColor Red
    exit $LASTEXITCODE
}
