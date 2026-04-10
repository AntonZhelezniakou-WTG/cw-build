namespace DiffBuilder.Core.Models;

public sealed record BuildModule(
	string Name,
	string DirectoryPath,
	string BuildXmlPath,
	IReadOnlyList<SolutionInfo> Solutions,
	IReadOnlyList<string> DeclaredSubmodules,
	IReadOnlyList<DependencyCopy> Dependencies);
