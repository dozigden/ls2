# Generating C# from an LS2 catalogue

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

## Parameters and names

The [placeholder types](catalogue-format.md#parameters) determine the C# signature. Each distinct name becomes one argument in order of first appearance. For example, `{quantity:int} × {name} ({name})` takes an `int quantity` and a `string name`. Moving placeholders can change argument order. Named arguments such as `Received(quantity: 3, name: "iron")` are useful when several parameters have the same type.

Use letters, digits and underscores for catalogue keys that will become C# names. LS2 removes underscores and capitalises each word's first letter. The result must start with a letter. Generation fails if two siblings map to the same name, such as `try_again` and `tryAgain`, or if a member has the same name as its enclosing class.

Each generated class, method and parameter name must fit within 1,023 UTF-8 bytes. LS2 checks names after conversion and reports the catalogue key if a name is too long.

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

For other build systems, run `dotnet tools/ls2/LS2.Cli.dll generate strings.json --output obj/Ls.g.cs` before compiling. C# is the default and only supported language. You can specify it explicitly with `--language csharp`. The CLI returns 0 on success, 1 for catalogue, generation or file errors, and 2 for incorrect command usage. The separate `validate` command checks the catalogue format without applying C# naming rules.
