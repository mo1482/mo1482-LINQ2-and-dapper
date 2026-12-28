$ErrorActionPreference = 'Stop'

if (-not (Test-Path 'LmsLinq/LmsLinq.csproj')) {
    throw 'Official starter project is missing. Copy SimulationEG/codes/5- LINQ/LmsLinq into this repository first.'
}
if (-not (Test-Path 'LmsLinq/Data/LmsDb.cs')) {
    throw 'Official LmsDb/seed source is missing. Do not replace it with mock data.'
}
if (-not (Test-Path 'LmsLinq/student-updates.xlsx')) {
    Write-Warning 'LmsLinq/student-updates.xlsx is missing. LINQ/Dapper can be prepared, but B01 needs the official workbook.'
}
if (-not (Test-Path 'LmsLinq.sln')) {
    throw 'LmsLinq.sln is missing. Copy it from the official starter folder.'
}

$solutionProjects = dotnet sln LmsLinq.sln list
if ($LASTEXITCODE -ne 0) { throw 'Could not read LmsLinq.sln.' }
if ($solutionProjects -notmatch 'LmsDapper[\\/]LmsDapper.csproj') {
    dotnet sln LmsLinq.sln add LmsDapper/LmsDapper.csproj
    if ($LASTEXITCODE -ne 0) { throw 'Could not add LmsDapper to the solution.' }
}

dotnet restore LmsLinq.sln
if ($LASTEXITCODE -ne 0) { throw 'dotnet restore failed.' }
dotnet build LmsLinq.sln -c Release
if ($LASTEXITCODE -ne 0) { throw 'dotnet build failed.' }

Write-Host 'Setup/build completed. Run:' -ForegroundColor Green
Write-Host '  dotnet run --project LmsLinq -c Release'
Write-Host '  dotnet run --project LmsDapper -c Release'
