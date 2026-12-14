#!/bin/sh
# Usage: ./run.sh [demo]
if [ "$1" = "demo" ]; then
    dotnet run --project PurpleExplorer/PurpleExplorer.csproj -- --demo
    #dotnet PurpleExplorer/bin/Debug/net10.0/PurpleExplorer.dll --demo
else
    dotnet run --project PurpleExplorer/PurpleExplorer.csproj
    #dotnet PurpleExplorer/bin/Debug/net10.0/PurpleExplorer.dll
fi
