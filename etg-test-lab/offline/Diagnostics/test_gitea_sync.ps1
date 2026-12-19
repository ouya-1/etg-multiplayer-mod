$ErrorActionPreference = 'Stop'
python -I -B -X utf8 (Join-Path $PSScriptRoot 'test_gitea_sync.py')
exit $LASTEXITCODE
