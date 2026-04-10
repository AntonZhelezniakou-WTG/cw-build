namespace DiffBuilder.Core.Models;

public sealed record SolutionInfo(
	string AbsolutePath,
	string RelativeToRepo,
	IReadOnlyList<string> ProjectPaths);
