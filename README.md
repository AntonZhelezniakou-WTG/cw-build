# DiffBuilder

A tool that analyzes the diff between the current branch and `master`/`main`, identifies the affected C# projects and their dependencies, generates a temporary solution file containing only those projects, and runs a build against it.

## Goals

- Detect changed files between the current branch and the base branch (`main` or `master`)
- Map changed files to their containing C# projects (`.csproj`)
- Resolve transitive `<ProjectReference>` dependencies for all affected projects
- Generate a temporary `.slnx` file with the minimal set of projects required to build
- Run `dotnet build` on the generated solution and report the result
