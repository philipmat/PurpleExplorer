# Purple Explorer - cross-platform Azure Service Bus explorer (Windows, macOS, Linux)

Purple Explorer is a cross-platform desktop application built with modern .NET versions.

![Screenshot](docs/purple-explorer-v2.png)

## Features

### User interface

- **Themes** — light, dark or follow the system
- **Native menu bar**
- **Resizable layout** — resizable panels and grids, with an option for full-size scrollbars
- **Keyboard shortcuts** — key bindings and buttons for closing windows
- **Activity indicator** — a spinner shows when background operations are running
- **Settings** — many options with sensible defaults, grouped into sections
- **Demo mode** — explore the UI against an in-memory sample namespace, without Azure (see [Demo mode](#demo-mode))

### Connections

- **Azure Service Bus** and
  the [Service Bus emulator](https://learn.microsoft.com/en-us/azure/service-bus-messaging/test-locally-with-service-bus-emulator?tabs=docker-linux-container)
  with its dual-port setup when the `UseDevelopmentEmulator=true` flag is set
- **Auto-connect** — optionally connect at startup when only one connection string is saved
- **Window per connection** — optionally open each connection in its own window, titled with the namespace name
  (Settings → Connections)
- **Masked connection strings** — optionally hide connection strings on screen

### Entities

- View queues, topics and subscriptions. Indicators for queues and subs with dead-letter messages or no messages.
- **Tree filter** — filter the tree view of queues, topics and subscriptions
- **Subscription management** — create and delete topic subscriptions

### Messages

- View active and dead-letter messages
- **Message columns** — use **View → Select Columns…** or **Settings → Message Columns** to
  show, hide, and reorder columns separately for active and dead-letter messages. Drag a grid
  header to reorder it, or right-click it to sort, hide it, or restore hidden columns through
  **Select Columns…**. Layouts are saved across sessions. Sorting is temporary.
- **Message details** — body with content type-aware **formatting and syntax highlighting**,
  message properties, application properties (headers) and dead-letter reason.
  Each message opens in its own window, so several active and dead-letter messages can be open side by side.
  To use a single window instead, set **Settings → Message content → Open messages in** to **The same window**;
  a window with unsaved edits or an action in progress is kept, and the message opens in another one.
  Closing the main window also closes its message windows, after a confirmation if any has unsaved edits or an
  action in progress
- **Copy** — copy most details from windows (message body, dead-letter reason, etc.)
- **Send** — send a new message, including application properties
- **Saved messages** — save messages to send them again quickly
- **Export** — export individual messages or a batch

#### Message retrieval

In **Settings**, choose when selecting a queue or subscription should fetch messages.

| Message retrieval | Behaviour |
| --- | --- |
| Retrieve every time (default) | Fetch whenever you select the entry. |
| Retrieve once per minute | Fetch on the first visit and when you revisit after at least 60 seconds. There is no background polling. |
| Retrieve on demand | Fetch on the first visit, then reuse the saved results until you click **Refresh**. |

**Refresh** reloads the selected entry's active and dead-letter messages. **Retrieve All Messages**
applies to the current tab. If you retrieve all active messages on QueueA, visit QueueB and return,
QueueA still shows all active messages. Its dead-letter tab keeps its own fetch limit. The app
remembers these choices in memory for the connection, including across refreshes.

The status by each grid shows how many messages were loaded and when. Other clients may have
changed the queue since then. Changes made in PurpleExplorer update affected results or mark
them for retrieval on the next visit. Changing the fetch limit or order also causes limited results
to reload on the next visit. Cached message bodies are never saved to disk by this feature.

### Message operations

- **Purge** — purge active or dead-letter messages
- **Re-submit** — re-submit a message from dead-letter
- **Re-queue** — re-queue the selected messages, or all messages if none are selected
- **Delete** — delete a message **^**
- **Dead-letter** — dead-letter a message **^**

**\^ NOTE:** These marked actions require receiving all the messages up to the selected message
and this increases DeliveryCount.  
Be aware that there can be consequences for other messages in the subscription.

### Platform

- Runs on Windows, macOS and Linux
- Built on .NET 10, [Avalonia](https://avaloniaui.net/) 12 and the `Azure.Messaging.ServiceBus` SDK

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
JSON, XML and other unparseable bodies).  
Every operation works against this in-memory data, nothing goes to Azure.  
**Connect** accepts any text as a connection string and opens another sample namespace.
Changes are discarded on exit.

When started with `--demo`, the app always uses the default settings and never reads or writes the settings file,
so it shows the defaults and leaves your saved settings untouched.
Connecting with the `demo` connection string in a normal run still saves settings as usual.

### Where settings are saved

Settings, saved connection strings and saved messages are stored in `appstate.json`
(with a previous copy in `appstate.json.backup`) in a `PurpleExplorer` folder
under the user's application data folder (.NET's `Environment.SpecialFolder.ApplicationData`):

| OS      | Path                                                                                                 |
|---------|------------------------------------------------------------------------------------------------------|
| Windows | `%APPDATA%\PurpleExplorer\appstate.json` (`C:\Users\<user>\AppData\Roaming\...`)                     |
| macOS   | `~/Library/Application Support/PurpleExplorer/appstate.json`                                         |
| Linux   | `$XDG_CONFIG_HOME/PurpleExplorer/appstate.json`, by default `~/.config/PurpleExplorer/appstate.json` |

Earlier versions saved `appstate.json` in the current directory.
On startup, if such a file (or its `.backup`) exists and there is none in the folder above yet, the app offers to move
it there.
If you decline, the app starts with a new, empty settings file and leaves the old file where it is.
Closing the dialog without choosing exits the app and changes nothing, so the offer comes back on the next start.

## About this fork

This repository is a fork of the original [PurpleExplorer](https://github.com/telstrapurple/PurpleExplorer) project,
which appears to be no longer maintained. This fork attempts to continue development, albeit at a slow pace.

Since forking, most of the features above have been added or reworked. The fork also brings the migration to
`Azure.Messaging.ServiceBus`, upgrades to .NET 10, Avalonia 12 and the latest dependencies, nullability and code
quality fixes, developer experience improvements (editorconfig, better naming) and fixes for various bugs, including
null reference exceptions, timeout issues and app state handling.

For a full list of changes, see the git commit history.
