# C# analyzer and formatter

Adapted from `SPO-PreAlpha_main/SPO_CS/src/Common/mCodeAnalyser.cs`. The rules and code fixes are unchanged; the project entry point, default paths, and exclusion of output directories have been adjusted. There is no dependency on the SPO repository. The build uses the Roslyn assemblies from the installed .NET 11 SDK.

`Directory.Build.targets` integrates the analyzer into all C# projects in this repository. `.editorconfig` treats SPO001–SPO009 as errors during builds and in compatible Roslyn IDEs. The code fix provider, including "Fix all", is included. Project sources use UTF-8 without a BOM or a final newline. SDK output under `obj` is marked as generated code; the analyzer excludes generated code according to its existing configuration.

| ID | Rule |
| --- | --- |
| SPO001 | Only whitespace and comments follow the opening delimiter of a multiline expression. |
| SPO002 | The closing delimiter of a multiline expression starts its line. |
| SPO003 | One tab of indentation per enclosing multiline delimiter pair. |
| SPO004 | Commas and semicolons inside multiline delimiters are followed by a line break. |
| SPO005 | Each variable and constant is declared separately. |
| SPO006 | Blank lines separate multiline statements from adjacent statements. |
| SPO007 | Blank lines separate multiline fields from adjacent members. |
| SPO008 | No final newline or blank lines at the end of a file. |
| SPO009 | UTF-8 without a byte order mark (BOM). |


```powershell
# Check all project C# sources without changing them (exit code 1 on differences).
dotnet run --project Tools/CodeAnalyser -- --check

# Check individual files or directories.
dotnet run --project Tools/CodeAnalyser -- --check VoxelEditor.Windows/src

# Apply formatting explicitly.
dotnet run --project Tools/CodeAnalyser -- VoxelEditor.Windows/src/mVoxelEditorUI.cs

# Run the 138 imported analyzer and code fix tests.
dotnet run --project Tools/CodeAnalyser.Tests
```

Without path arguments, the project root is the target. Directory scans skip `Target`, `bin`, `obj`, hidden directories, and directory links. Explicit file paths are processed directly. `--define=DEBUG,TRACE,...` replaces the preprocessor symbols for the formatter. The build analyzer uses the symbols of the respective C# project.

Integration can be disabled for an individual build with `-p:EnableVoxelCodeAnalysis=false`. The application does not need the analyzer or its Roslyn dependencies at runtime.
