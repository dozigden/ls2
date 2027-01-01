# Generating C# and GDScript from an LS2 catalogue

Use the .NET 10 SDK or the packaged CLI. The default language is C#. Pass `--language csharp` explicitly or use `--language gdscript` for Godot 4. Both generators leave identical output untouched and preserve the previous file on failure. Each only replaces files with its own LS2 header.

## Generate C#

Run this from the LS2 repository with the .NET 10 SDK.

```sh
dotnet run --project src/LS2.Cli -- generate examples/workshop.json --output obj/Ls.g.cs
```

Compile the generated file with your application. It contains a public static class called `Ls` in the global namespace. Each group becomes a nested class and each string becomes a method. The wording is embedded at build time, so the application runs without LS2 or the catalogue. Rebuild to pick up edits.

```csharp
string greeting = Ls.Wizard.Greeting();
string hint = Ls.Wizard.WorkerLesson.UpsideDown();
string message = Ls.Inventory.Received(3, "iron"); // You have received 3 × iron.
```

### C# parameters and names

The [placeholder types](catalogue-format.md#parameters) determine the C# signature. Each distinct name becomes one argument in order of first appearance. For example, `{quantity:int} × {name} ({name})` takes an `int quantity` and a `string name`. Moving placeholders can change argument order. Named arguments such as `Received(quantity: 3, name: "iron")` are useful when several parameters have the same type.

Use letters, digits and underscores for catalogue keys that will become C# names. LS2 removes underscores and capitalises each word's first letter. The result must start with a letter. Generation fails if two siblings map to the same name, such as `try_again` and `tryAgain`, or if a member has the same name as its enclosing class.

Each generated class, method and parameter name must fit within 1,023 UTF-8 bytes. LS2 checks names after conversion and reports the catalogue key if a name is too long.

## Generate GDScript for Godot 4

Run the CLI before Godot loads the consuming script. For example, from the LS2 repository, set the output path to a directory in your Godot project.

```sh
dotnet run --project src/LS2.Cli -- generate examples/workshop.json --language gdscript --output ../game/tests/generated/Ls.gd
```

Preload the generated file. The script contains nested classes and typed static functions returning `String`. It needs no .NET runtime, LS2 library or catalogue at runtime.

```gdscript
const Ls = preload("res://tests/generated/Ls.gd")

func test_inventory() -> void:
    assert(Ls.Inventory.received(3, "iron") == "You have received 3 × iron.")
    assert(Ls.Wizard.WorkerLesson.try_again() != "")
```

For a catalogue with `portal.location` set to `Floor {floor:int}, Wall {direction}`, a gameplay test using the same preload can check the row without duplicating its wording.

```gdscript
assert_str(row.text).is_equal(Ls.Portal.location(3, "N"))
```

Groups use the same PascalCase conversion as C#. Entry names become function names exactly as written, so use `snake_case`. Names may contain letters, digits and underscores and cannot start with a digit. Generated names must be unique among siblings. For example, groups `worker_lesson` and `workerLesson` both become `WorkerLesson`. Avoid GDScript keywords, built-in types, native classes and inherited methods such as `get`. LS2 reports the affected catalogue keys on a conflict. It also rejects embedded NUL characters because Godot replaces them when reading a string.

Each distinct placeholder becomes one positional argument in order of first appearance. Both `{name}` and `{name:string}` take a `String`, and `{count:int}` takes an `int`. Generated parameter names start with `p_` to avoid collisions with words such as `class` or `floor`. Values are inserted literally, including braces and percent signs.

**Check positional calls after reordering placeholders.** Changing `{from} to {to}` to `{to} from {from}` swaps the arguments. Both are strings, so existing GDScript calls can still run with the wrong values. Update those calls and prefer named arguments in C#.

## Verify both generators

Set `GODOT` to the absolute path of a Godot 4 executable to include the headless comparison in `dotnet test LS2.slnx`. Without it, only that test is skipped. It compiles the C# API and runs the generated script in a temporary Godot project, then compares the rendered strings.

The CLI embeds a list of native names from Godot 4.7.2 so generation works without a Godot installation. To refresh the list for a new engine version, run `godot --headless --script build/ExportGodotNames.gd` from the repository root and review the changes to `src/LS2.Cli/GodotNames.txt`. Project-specific global classes and autoloads are outside the CLI's catalogue checks.

## Generate automatically with MSBuild

Copy the entire [packaged CLI folder](../README.md#package-the-editor-and-cli) for your build machine to `tools/ls2` beside the consuming project's `.csproj`. The file `tools/ls2/LS2.targets` should now exist.

For a smaller CLI that uses an installed .NET 10 runtime, publish just the CLI from the LS2 repository and copy `bin/ls2` to the same location.

```sh
dotnet publish src/LS2.Cli -c Release -o bin/ls2
```

Add the following inside the consuming project's `<Project>` element. Adjust both paths to suit your project.

```xml
<PropertyGroup>
  <LS2Catalogue>strings.json</LS2Catalogue>
</PropertyGroup>
<Import Project="tools/ls2/LS2.targets" />
```

The MSBuild target invokes `dotnet` from the build machine's path. It runs before C# compilation and includes `Ls.g.cs` from the project's intermediate output directory. It leaves the file untouched when the generated source is identical. A failed generation stops the build and keeps the last successful output.

The target registers the catalogue with MSBuild and `dotnet watch`. Use `dotnet watch build` to rebuild on each save, or `dotnet watch --no-hot-reload` to rebuild and restart the application. Default Hot Reload can see a JSON edit without rerunning the generator.

For other build systems, run `dotnet tools/ls2/LS2.Cli.dll generate strings.json --output obj/Ls.g.cs` before compiling. The CLI returns 0 on success, 1 for catalogue, generation or file errors, and 2 for incorrect command usage. The separate `validate` command checks the catalogue format without applying language-specific naming rules.
