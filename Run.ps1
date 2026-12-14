param(
    [Parameter(Position = 0)]
    [string]$Mode
)

if ($Mode -eq 'demo') {
    dotnet run --project PurpleExplorer/PurpleExplorer.csproj -- --demo
    #dotnet PurpleExplorer/bin/Debug/net10.0/PurpleExplorer.dll --demo
}
else {
    dotnet run --project PurpleExplorer/PurpleExplorer.csproj
    #dotnet PurpleExplorer/bin/Debug/net10.0/PurpleExplorer.dll
}
