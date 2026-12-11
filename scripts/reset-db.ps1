# Скидає базу даних: видаляє контейнери і volume postgres, потім піднімає стек заново.
# Приклад: .\scripts\reset-db.ps1
# Тільки видалити, без запуску: .\scripts\reset-db.ps1 -NoStart
param(
    [switch]$NoStart
)

# docker пише прогрес у stderr, тому не можна ставити ErrorActionPreference = 'Stop'
$ErrorActionPreference = 'Continue'
$compose = Join-Path $PSScriptRoot '..\tm-graph-src\compose.yaml'

docker compose -f $compose down -v
if ($LASTEXITCODE -ne 0) {
    throw "docker compose down failed with exit code $LASTEXITCODE"
}

if (-not $NoStart) {
    docker compose -f $compose up -d --build
    if ($LASTEXITCODE -ne 0) {
        throw "docker compose up failed with exit code $LASTEXITCODE"
    }
    Write-Host 'Stack is up, database is empty. API: http://localhost:8080'
}
