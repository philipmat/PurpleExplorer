# Purple Explorer - cross-platform Azure Service Bus explorer (Windows, macOS, Linux)

Purple Explorer is a cross-platform desktop application built with modern .NET versions.

![Screenshot](docs/purple-explorer-v2.png)

It's a simple tool to help you:

* Connect to Azure Service Bus
* View queues, topics and subscriptions
* View active and dead-letter messages
* View message body and its details
* Send a new message
* Save messages to send them quickly
* Delete a message **^**
* Purge active or dead-letter messages
* Re-submit a message from dead-letter
* Dead-letter a message **^**

**\^ NOTE:** These marked actions require receiving all the messages up to the selected message
and this increases DeliveryCount.  
Be aware that there can be consequences for other messages in the subscription.

## How to run

This project is provided only as source code.

You need to have [.NET 10](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) or later installed.  
It might work on earlier versions, but is not guaranteed.

To build and run the project:

1. Clone the repository.
2. Navigate to the root of the repo.
3. Run `dotnet run --project PurpleExplorer/PurpleExplorer.csproj` to run the application;  
   or after building with `dotnet build`,
   run `dotnet run PurpleExplorer/bin/Debug/net10.0/PurpleExplorer.dll`.

For convenience, a `run.sh` shell script and `Run.ps1` PowerShell script are also provided.
Both accept an optional `demo` argument (e.g. `./run.sh demo`) to start in [demo mode](#demo-mode).

### Demo mode

To try the UI without a Service Bus namespace, connect with the connection string `demo`,
or start the app with `--demo` to connect to it automatically:

```
dotnet run --project PurpleExplorer/PurpleExplorer.csproj -- --demo
```

or, using the provided scripts:

```
./run.sh demo
./Run.ps1 demo
```

The `demo` connection opens an in-memory sample namespace with 5 topics, 13 subscriptions and 5 queues,
including messages, dead-letters and a few edge cases (a subscription with more messages than the fetch limit,
a topic without messages, and a `some.bad.messages` topic whose single `examples` subscription holds only malformed
JSON, XML and other unparseable bodies). Every operation works against
this in-memory data, and other connections still go to Azure as usual. With `--demo`, nothing goes to Azure:
**Connect** accepts any text as a connection string and opens another sample namespace.
Changes are discarded on exit.

## Recent Changes

This repository is a fork of the original [PurpleExplorer](https://github.com/telstrapurple/PurpleExplorer) project,
which appears to be no longer maintained. This fork attempts to continue development, albeit at a slow pace.

Since forking from the original project, the following significant updates have been made:

* Enhanced UI:
    * content type-aware formatting and syntax highlighting for messages
    * resizable panels and grids;
    * filtering for the tree view;
    * improved message details window with DLQ reason display and application properties;
    * added spinner to indicate background operations.
    * most details can be copied from windows (message body, DLQ reason, etc)
    * light/dark/system theme
    * native menubar
    * optional window per connection, titled with the namespace name (Settings → Connections)
* A lot more options for the app with sensible defaults
* Improved connection management and user experience
  * taller connection box, alerts for existing connections;
  * option to mask the connection string
  * option to automatically load if only one connection string is saved;
* Re-queues selected messages (or all if none selected)
* Can show messages headers (application properties) and add headers to new messages
* Ability to create and delete topic subscriptions
* Message export: individual and batch
* Implemented comprehensive nullability fixes and code quality improvements
* DX (editorconfig, better naming).
* Added key bindings and buttons for closing windows.
* Demo mode
* Fixed various bugs including null reference exceptions, timeout issues, and app state handling.
* Added support
  for [ASB emulator](https://learn.microsoft.com/en-us/azure/service-bus-messaging/test-locally-with-service-bus-emulator?tabs=docker-linux-container)
  with dual ports setup when `UseDevelopmentEmulator=true` flag is set.
* Upgraded to .NET 10 for better performance and latest features.
* Upgraded to latest Avalonia (v12) for improved UI framework capabilities.
* Migrated to Azure.Messaging.ServiceBus for the latest Azure SDK.
* Upgraded all dependencies to their latest versions.

For a full list of changes, see the git commit history.
