using DiffBuilder.Core.Models;
using GitRun;

namespace DiffBuilder.Core.Analysis;

public static class GitDiffAnalyzer
{
	public static async Task<string> DetectBaseBranchAsync(IGitRunner git, CancellationToken ct)
	{
		foreach (var candidate in (string[])["master", "main"])
		{
			try
			{
				var result = await git.ReadFirstLineAsync($"rev-parse --verify {candidate}", cancellationToken: ct);
				if (result is not null)
					return candidate;
			}
			catch (GitRunException)
			{
				// branch doesn't exist, try next
			}
		}

		throw new InvalidOperationException(
			"Could not detect base branch. Neither 'master' nor 'main' exists. Use --base-branch to specify.");
	}

	public static async Task<string> GetMergeBaseAsync(IGitRunner git, string baseBranch, CancellationToken ct)
	{
		var mergeBase = await git.ReadFirstLineAsync($"merge-base {baseBranch} HEAD", cancellationToken: ct);
		return mergeBase ?? throw new InvalidOperationException(
			$"Could not find merge-base between '{baseBranch}' and HEAD.");
	}

	public static async Task<IReadOnlyList<ChangedFile>> GetChangedFilesAsync(
		IGitRunner git,
		string mergeBase,
		CancellationToken ct)
	{
		var files = new HashSet<string>(StringComparer.Ordinal);

		// Committed + uncommitted changes compared to merge-base
		await foreach (var line in git.RunAsync($"diff --name-only {mergeBase}", ct))
		{
			if (!string.IsNullOrWhiteSpace(line))
				files.Add(line.Trim());
		}

		// Untracked new files
		await foreach (var line in git.RunAsync("ls-files --others --exclude-standard", ct))
		{
			if (!string.IsNullOrWhiteSpace(line))
				files.Add(line.Trim());
		}

		return files.Select(f => new ChangedFile(f)).ToList();
	}
}
