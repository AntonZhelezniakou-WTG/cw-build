using DiffBuilder.Core.Analysis;
using DiffBuilder.Core.Build;
using DiffBuilder.Core.Models;
using GitRun;

namespace DiffBuilder.Core;

public static class DiffBuilderOrchestrator
{
	public static async Task<BuildPlan> AnalyzeAsync(
		DiffBuilderOptions options,
		CancellationToken ct = default)
	{
		var git = new GitRunner(new GitRunnerOptions { WorkingDirectory = options.RepoPath });

		// 1. Detect base branch
		var baseBranch = options.BaseBranch
			?? await GitDiffAnalyzer.DetectBaseBranchAsync(git, ct);

		if (!options.Quiet)
			Console.WriteLine($"Base branch: {baseBranch}");

		// 2. Get merge base
		var mergeBase = await GitDiffAnalyzer.GetMergeBaseAsync(git, baseBranch, ct);

		// 3. Get changed files
		var changedFiles = await GitDiffAnalyzer.GetChangedFilesAsync(git, mergeBase, ct);
		if (changedFiles.Count == 0)
		{
			if (!options.Quiet)
				Console.WriteLine("No changed files detected.");
			return new BuildPlan([]);
		}

		if (!options.Quiet)
			Console.WriteLine($"Changed files: {changedFiles.Count}");

		// 4. Discover modules
		var modules = ModuleDiscovery.Discover(options.RepoPath);
		if (modules.Count == 0)
		{
			if (!options.Quiet)
				Console.WriteLine("No Build.xml modules found.");
			return new BuildPlan([]);
		}

		// 5. Map changed files to projects
		var mapper = new ProjectMapper(options.RepoPath, modules);
		var mapping = mapper.Map(changedFiles);

		if (mapping.AffectedProjects.Count == 0 && mapping.QglModulePaths.Count == 0)
		{
			if (!options.Quiet)
				Console.WriteLine("No affected projects found.");
			return new BuildPlan([]);
		}

		// 6. Create build plan
		return BuildPlanCreator.Create(mapping, modules, options.RepoPath);
	}

	public static async Task RunAsync(
		DiffBuilderOptions options,
		CancellationToken ct = default)
	{
		var plan = await AnalyzeAsync(options, ct);

		if (plan.Steps.Count == 0)
			return;

		// Selection is handled by CLI layer (Spectre.Console) before calling BuildAsync

		await BuildAsync(plan, options, ct);
	}

	public static async Task BuildAsync(
		BuildPlan plan,
		DiffBuilderOptions options,
		CancellationToken ct = default)
	{
		var success = await BuildRunner.ExecuteAsync(plan, options, ct);

		if (success)
		{
			if (!options.Quiet)
			{
				Console.WriteLine();
				Console.WriteLine("Build succeeded.");
				Console.WriteLine("Press any key to exit...");
				Console.ReadKey(intercept: true);
			}
		}
	}
}
