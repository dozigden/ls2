# LS2

LS2 (Language Strings 2) is a standalone, Git-aware desktop editor for hierarchical JSON string catalogues.

The [catalogue format](docs/catalogue-format.md) describes how to organise strings, write multiline text and track wording changes.

The [editing guide](docs/editing.md) describes how LS2 handles changes made by another editor, an agent or Git while a catalogue is open.

## Try the first build

With the .NET 10 SDK installed, run these commands from the repository root.

```sh
dotnet test LS2.slnx
dotnet run --project src/LS2.Cli -- validate examples/workshop.json
dotnet run --project src/LS2.Cli -- generate examples/workshop.json --output obj/Ls.g.cs
dotnet run --project src/LS2.Desktop -- examples/workshop.json
```

Select a group to browse its descendants or search all strings by code or wording. Select a row to edit its text and description. Blue dots mark unsaved entries and their groups. **Ctrl+S** saves in place, including when editing the sample file. Use **Ctrl+Z** to undo and **Ctrl+Y** or **Ctrl+Shift+Z** to redo across entries.

LS2 keeps a separate recovery draft in the user's local application data directory under `LS2/Recovery`. Reopen the same catalogue after a crash to restore it. When another writer changes the file, LS2 incorporates independent edits and protects overlapping drafts. See the [editing guide](docs/editing.md) for details.

In a Git worktree, select **Changes only** to see new and modified wording since the last commit. Modified entries show the current and committed text side by side. An uncommitted catalogue shows every entry as new.

The CLI can also [generate C# methods during a build](docs/code-generation.md). For example, `Ls.Inventory.Received(3, "iron")` returns `You have received 3 × iron.` The wording is compiled into the application.

## Technology stack

LS2 will use C# on .NET 10 LTS. The desktop application will target Linux, Windows and macOS.

| Project | Responsibilities | Technology |
| --- | --- | --- |
| `LS2.Core` | Read, validate, edit and write catalogues, including [placeholder validation](docs/catalogue-format.md#parameters) | `System.Text.Json` and the .NET standard libraries |
| `LS2.Git` | Read the catalogue at HEAD and identify [new and changed strings](docs/editing.md#reviewing-changes-with-git) | The installed Git command-line client |
| `LS2.Desktop` | Present the catalogue tree, string list, editor and Git review tools | Avalonia 12, XAML and MVVM with `CommunityToolkit.Mvvm` |
| `LS2.Cli` | Validate a catalogue and generate a typed API during builds | .NET command-line application using `LS2.Core` |

Keep `LS2.Core` free of third-party runtime dependencies so other .NET applications can reuse it independently. The JSON catalogue must also be usable from other languages.

Git is optional. If the Git executable is unavailable or the catalogue is outside a repository, keep all ordinary editing features available and disable Git features.

## Solution layout and testing

The `LS2.slnx` solution contains the four projects under `src/` and a matching NUnit test project for each under `tests/`. Use `Avalonia.Headless.NUnit` for desktop tests that need UI controls or input. Run Git integration tests against temporary repositories and linked worktrees.

Keep sample catalogues in `examples/` and project documentation in `docs/`.

## Distribution

LS2 is a personal tool for now. Build the desktop editor and CLI into separate folders so each can be copied to a compatible machine and run independently. Copy the whole output folder, including its dependencies.

Installers, package feeds and automatic updates are out of scope for the first version. We can revisit packaging if we decide to make LS2 public.
