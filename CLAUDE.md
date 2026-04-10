# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Build & Run

```bash
dotnet build DiffBuilder.slnx          # Build everything
dotnet run --project src/DiffBuilder.Cli/DiffBuilder.Cli.csproj -- --help   # Run CLI
```

Requires .NET 10 SDK (`global.json` pins `10.0.100` with `latestMinor` rollForward).

After cloning, initialize submodules:
```bash
git submodule update --init --recursive
```

## Project Structure

**DiffBuilder.Cli** — Console entry point. Handles argument parsing and Spectre.Console interactive UI (MultiSelectionPrompt for project selection). References Core.

**DiffBuilder.Core** — All business logic. No UI dependencies.

**GitRun / ProcessGroup** — Git submodules under `src/DiffBuilder.Core/git-run/`. GitRun wraps git process execution with `IAsyncEnumerable<string>` streaming. ProcessGroup manages child process lifetimes via Windows Job Objects / Unix process groups. These are standalone repos — do not modify their code from this repo.

## Architecture

The pipeline in `DiffBuilderOrchestrator` flows:

1. **GitDiffAnalyzer** — `git merge-base` + `git diff --name-only` + `git ls-files --others` to collect changed files
2. **ModuleDiscovery** — Finds all `Build.xml` files (WTG QGL module descriptors), sorted by depth
3. **ProjectMapper** — Maps changed files → deepest owning `.csproj` → containing solution → owning module. Files not belonging to any `.csproj` mark the module for QGL full build
4. **DependencyResolver** — BFS through `<ProjectReference>` to pull in transitive deps needed for compilation
5. **BuildPlanCreator** — Groups projects by module, orders steps submodules-first (deepest directory first)
6. **SlnxGenerator** — Writes `.update.slnx` with the minimal project set
7. **BuildRunner** — Executes `dotnet build` per module, streams output, runs post-build `<Copy>` from Build.xml

The CLI layer (`Program.cs`) calls `AnalyzeAsync` → presents Spectre.Console selection tree → calls `BuildAsync`.

## Build.xml Format

WTG's module descriptor. Namespace: `http://wisetechglobal.com/DevTools/Build.xsd`. Key elements:
- `<Solutions><Solution Filename="..."/>` — solutions to build
- `<Submodules><Submodule>name</Submodule>` — nested modules (have their own Build.xml)
- `<Dependencies><Dependency><Copy Source="..." Target="..."/>` — binary dependency copies

Submodule boundaries are strict: projects inside a submodule folder belong only to that submodule.

## Code Conventions

- C# preview language features enabled (`LangVersion preview`)
- `TreatWarningsAsErrors` + `AnalysisMode Recommended` — all warnings are errors, including CA analyzers
- Central package management (`Directory.Packages.props`) — versions go there, not in `.csproj`
- Private methods returning collections must use concrete types (`List<T>`) not interfaces (CA1859)
- `DiffBuilder.Core.csproj` excludes all `git-run/**` from compilation globs — submodule projects are referenced via `<ProjectReference>`, not compiled inline
- `.update.slnx` files are gitignored
