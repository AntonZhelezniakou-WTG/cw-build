namespace DiffBuilder.Core.Models;

public sealed record DiffBuilderOptions(
	string RepoPath,
	string? BaseBranch = null,
	bool Quiet = false,
	int Parallelism = 0,
	string? Configuration = null,
	bool SlnxDependencies = false);
