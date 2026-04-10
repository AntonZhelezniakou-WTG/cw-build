namespace DiffBuilder.Core.Models;

public sealed record CsProject(
	string AbsolutePath,
	string RelativeToRepo,
	IReadOnlyList<string> ProjectReferencePaths);
