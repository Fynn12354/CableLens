# Creates a PRIVATE GitHub repository "CableLens", pushes this folder and attaches the exe as a release.
Set-Location $PSScriptRoot
function Check($what) { if ($LASTEXITCODE -ne 0) { Write-Host "Failed: $what" -ForegroundColor Red; Read-Host 'Enter to close'; exit 1 } }
foreach ($t in @(@('git','Git.Git'), @('gh','GitHub.cli'))) {
  if (-not (Get-Command $t[0] -ErrorAction SilentlyContinue)) {
    Write-Host "Missing $($t[0]). Install with:  winget install $($t[1])  - then run this again." -ForegroundColor Yellow; Read-Host 'Enter to close'; exit 1
  }
}
gh auth status 2>$null
if ($LASTEXITCODE -ne 0) { gh auth login --web --git-protocol https; Check 'login' }
gh auth setup-git; Check 'git setup'
if (-not (Test-Path .git)) { git init -b main; Check 'git init' }
if (-not (git config user.email)) {
  $login = gh api user -q .login; $id = gh api user -q .id; Check 'user'
  git config user.name $login; git config user.email "$id+$login@users.noreply.github.com"
}
git add -A; git commit -m "CableLens 1.1.0"; Check 'commit'
gh repo create CableLens --private --source . --remote origin --push --description "Windows 11 tool showing USB-C and USB-A port, power and device info"; Check 'create repository (does CableLens already exist?)'
$vis = gh repo view --json visibility -q .visibility
if ($vis -ne 'PRIVATE') { Write-Host "WARNING: visibility is $vis - check the repository settings!" -ForegroundColor Red }
gh repo edit --add-topic usb-c --add-topic usb --add-topic windows-11 --add-topic ucsi
gh release create v1.1.0 CableLens.exe --title "CableLens 1.1.0" --notes "First private release."; Check 'release'
Write-Host "Done. Repository is $vis." -ForegroundColor Green
gh repo view --web
Read-Host 'Enter to close'
