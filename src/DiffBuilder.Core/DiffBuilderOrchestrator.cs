using DiffBuilder.Core.Analysis;
using DiffBuilder.Core.Build;
using DiffBuilder.Core.Models;
using GitRun;
using Serilog;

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

		Log.Information("Base branch: {BaseBranch}", baseBranch);

		// 2. Get merge base
		var mergeBase = await GitDiffAnalyzer.GetMergeBaseAsync(git, baseBranch, ct);
		Log.Debug("Merge base: {MergeBase}", mergeBase);

		// 3. Get changed files
		var changedFiles = await GitDiffAnalyzer.GetChangedFilesAsync(git, mergeBase, ct);
		if (changedFiles.Count == 0)
		{
			Log.Information("No changed files detected");
			return new BuildPlan([], []);
		}

		Log.Information("Changed files: {Count}", changedFiles.Count);
		foreach (var f in changedFiles)
			Log.Debug("  changed: {File}", f.RelativePath);

		// 4. Discover modules
		var modules = ModuleDiscovery.Discover(options.RepoPath);
		if (modules.Count == 0)
		{
			Log.Warning("No Build.xml modules found");
			return new BuildPlan([], []);
		}

		Log.Information("Modules: {Count}", modules.Count);
		foreach (var m in modules)
		{
			var name = string.IsNullOrEmpty(m.Name) ? "(root)" : m.Name;
			var projectCount = m.Solutions.Sum(s => s.ProjectPaths.Count);
			Log.Information("  {Module} — {SolutionCount} solutions, {ProjectCount} projects",
				name, m.Solutions.Count, projectCount);

			foreach (var sol in m.Solutions)
			{
				Log.Debug("    solution: {Solution} ({ProjectCount} projects)",
					sol.RelativeToRepo, sol.ProjectPaths.Count);
				foreach (var projPath in sol.ProjectPaths)
					Log.Debug("      project: {Project}", Path.GetRelativePath(options.RepoPath, projPath));
			}
		}

		// 5. Map changed files to projects
		var mapper = new ProjectMapper(options.RepoPath, modules);
		var mapping = mapper.Map(changedFiles);

		foreach (var diag in mapping.DiagnosticMessages)
			Log.Debug(diag);

		Log.Information("Affected projects: {AffectedCount}, uncovered files: {UncoveredCount}",
			mapping.AffectedProjects.Count, mapping.UncoveredFiles.Count);

		if (mapping.AffectedProjects.Count == 0)
		{
			if (mapping.UncoveredFiles.Count > 0)
				Log.Warning("All changed files are outside C# projects — nothing to build");
			else
				Log.Information("No affected projects found");
			return new BuildPlan([], mapping.UncoveredFiles);
		}

		// 6. Create build plan
		var plan = BuildPlanCreator.Create(mapping, modules, options.RepoPath);

		Log.Information("Build plan: {StepCount} steps", plan.Steps.Count);
		foreach (var step in plan.Steps)
		{
			var moduleName = string.IsNullOrEmpty(step.Module.Name) ? "(root)" : step.Module.Name;
			Log.Information("  {Module}: {Changed} changed + {Referenced} referenced",
				moduleName, step.Projects.Count, step.ReferenceProjects.Count);

			foreach (var p in step.Projects)
				Log.Debug("    changed:    {Project}", p.RelativeToRepo);
			foreach (var p in step.ReferenceProjects)
				Log.Debug("    referenced: {Project}", p.RelativeToRepo);
		}

		return plan;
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

		if (success && plan.UncoveredFiles.Count > 0)
		{
			Log.Warning("The following changed files are outside any C# project and were NOT covered by this build:");
			foreach (var file in plan.UncoveredFiles)
				Log.Warning("  {File}", file);
		}

		if (success)
			Log.Information("Build succeeded");
		else
			Log.Error("Build failed");
	}
}
