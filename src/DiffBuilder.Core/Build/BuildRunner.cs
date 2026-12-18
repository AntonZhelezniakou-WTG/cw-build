using System.Diagnostics;
using DiffBuilder.Core.Generation;
using DiffBuilder.Core.Models;
using Serilog;

namespace DiffBuilder.Core.Build;

public static class BuildRunner
{
	public static async Task<bool> ExecuteAsync(
		BuildPlan plan,
		DiffBuilderOptions options,
		CancellationToken ct)
	{
		var configuration = options.Configuration ?? "Debug";
		var parallelism = options.Parallelism > 0
			? options.Parallelism
			: Environment.ProcessorCount;

		foreach (var step in plan.Steps)
		{
			if (ct.IsCancellationRequested)
				return false;

			if (step.Kind == BuildStepKind.QglFullBuild)
			{
				Log.Information("[QGL] Module '{Module}' requires full QGL build", step.Module.Name);
				// TODO: launch QGL build
				continue;
			}

			if (step.Projects.Count == 0 && step.ReferenceProjects.Count == 0)
				continue;

			// Generate .update.slnx
			SlnxGenerator.Write(step, options.SlnxDependencies);
			Log.Debug("Generated {SlnxPath}", step.UpdateSlnxPath);

			var totalProjects = step.Projects.Count + step.ReferenceProjects.Count;
			Log.Information("Building module '{Module}' ({Changed} changed + {Referenced} referenced = {Total} projects)...",
				step.Module.Name, step.Projects.Count, step.ReferenceProjects.Count, totalProjects);

			var success = await RunDotnetBuildAsync(
				step.UpdateSlnxPath,
				configuration,
				parallelism,
				options.Quiet,
				ct);

			if (!success)
			{
				Log.Error("Build failed for module '{Module}'", step.Module.Name);
				OfferOpenSolution(step.UpdateSlnxPath, options.Quiet);
				return false;
			}

			// Post-build: copy dependency artifacts
			ExecutePostBuildCopies(step);
		}

		return true;
	}

	static async Task<bool> RunDotnetBuildAsync(
		string slnxPath,
		string configuration,
		int parallelism,
		bool quiet,
		CancellationToken ct)
	{
		var args = $"build \"{slnxPath}\" -c {configuration} -m:{parallelism}";

		var startInfo = new ProcessStartInfo
		{
			FileName = "dotnet",
			Arguments = args,
			WorkingDirectory = Path.GetDirectoryName(slnxPath)!,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};

		using var pg = new ProcessGroup.ProcessGroup();
		using var process = pg.Start(startInfo);

		var outputTask = Task.Run(async () =>
		{
			while (await process.StandardOutput.ReadLineAsync(ct) is { } line)
			{
				if (!quiet)
					Console.WriteLine(line);
			}
		}, ct);

		var errorTask = Task.Run(async () =>
		{
			while (await process.StandardError.ReadLineAsync(ct) is { } line)
			{
				Console.Error.WriteLine(line);
			}
		}, ct);

		await Task.WhenAll(outputTask, errorTask);
		await process.WaitForExitAsync(ct);

		return process.ExitCode == 0;
	}

	static void ExecutePostBuildCopies(BuildStep step)
	{
		var binDir = Path.Combine(step.Module.DirectoryPath, "Bin");
		foreach (var dep in step.Module.Dependencies)
		{
			var sourcePath = Path.Combine(binDir, dep.Source);
			if (!File.Exists(sourcePath))
				continue;

			var targetDir = dep.Target is not null
				? Path.Combine(binDir, dep.Target)
				: binDir;

			Directory.CreateDirectory(targetDir);

			var targetPath = Path.Combine(targetDir, Path.GetFileName(dep.Source));

			// Skip if source and target resolve to the same file
			if (string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase))
				continue;

			CopyWithRetry(sourcePath, targetPath);
		}
	}

	static void CopyWithRetry(string source, string target, int maxRetries = 15, int delayMs = 3000)
	{
		for (var attempt = 1; attempt <= maxRetries; attempt++)
		{
			try
			{
				File.Copy(source, target, overwrite: true);
				return;
			}
			catch (IOException) when (attempt < maxRetries)
			{
				Log.Debug("File locked, retrying ({Attempt}/{Max}): {Target}", attempt, maxRetries, target);
				Thread.Sleep(delayMs);
			}
			catch (Exception ex)
			{
				Log.Warning("Failed to copy {Source} -> {Target}: {Error}", source, target, ex.Message);
				return;
			}
		}
	}

	static void OfferOpenSolution(string slnxPath, bool quiet)
	{
		if (quiet)
			return;

		Console.WriteLine();
		Console.Write("Open .update.slnx in IDE? [Y/n] ");
		var key = Console.ReadKey(intercept: true);
		Console.WriteLine();

		if (key.Key is ConsoleKey.Y or ConsoleKey.Enter)
		{
			Process.Start(new ProcessStartInfo(slnxPath) { UseShellExecute = true });
		}
	}
}
