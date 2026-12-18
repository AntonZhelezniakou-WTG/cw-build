using System.Globalization;
using DiffBuilder.Core;
using DiffBuilder.Core.Models;
using Serilog;
using Serilog.Events;
using Spectre.Console;
using Spectre.Console.Rendering;

var repoPath = Directory.GetCurrentDirectory();
string? baseBranch = null;
var quiet = false;
var parallelism = 0;
string? configuration = null;
var slnxDeps = false;

for (var i = 0; i < args.Length; i++)
{
	switch (args[i])
	{
		case "--repo" or "-r" when i + 1 < args.Length:
			repoPath = Path.GetFullPath(args[++i]);
			break;
		case "--base-branch" or "-b" when i + 1 < args.Length:
			baseBranch = args[++i];
			break;
		case "--quiet" or "-q":
			quiet = true;
			break;
		case "--parallelism" or "-p" when i + 1 < args.Length:
			if (!int.TryParse(args[++i], out parallelism) || parallelism < 0)
			{
				Console.Error.WriteLine("Invalid parallelism value.");
				return 1;
			}
			break;
		case "--configuration" or "-c" when i + 1 < args.Length:
			configuration = args[++i];
			break;
		case "--slnx-deps":
			slnxDeps = true;
			break;
		case "--help" or "-h":
			PrintHelp();
			return 0;
		default:
			Console.Error.WriteLine($"Unknown argument: {args[i]}");
			PrintHelp();
			return 1;
	}
}

var logFile = Path.Combine(repoPath, "diffbuilder.log");
try { File.Delete(logFile); } catch { /* may not exist or be locked */ }
Log.Logger = new LoggerConfiguration()
	.MinimumLevel.Debug()
	.WriteTo.Console(
		restrictedToMinimumLevel: quiet ? LogEventLevel.Warning : LogEventLevel.Information,
		outputTemplate: "{Message:lj}{NewLine}",
		formatProvider: CultureInfo.InvariantCulture)
	.WriteTo.File(logFile,
		outputTemplate: "{Timestamp:HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}",
		formatProvider: CultureInfo.InvariantCulture,
		fileSizeLimitBytes: 10 * 1024 * 1024,
		rollOnFileSizeLimit: true)
	.CreateLogger();

var options = new DiffBuilderOptions(
	repoPath,
	baseBranch,
	quiet,
	parallelism,
	configuration,
	slnxDeps);

try
{
	Log.Information("DiffBuilder started, repo: {RepoPath}", repoPath);

	// 1. Analyze
	var plan = await DiffBuilderOrchestrator.AnalyzeAsync(options);
	if (plan.Steps.Count == 0)
		return 0;

	// 2. Interactive selection (unless quiet)
	if (!options.Quiet)
		plan = SelectProjects(plan);

	if (plan.Steps.Count == 0)
	{
		Log.Information("No projects selected");
		return 0;
	}

	// 3. Confirm build
	if (!options.Quiet && !AnsiConsole.Confirm("Start build?", defaultValue: true))
		return 0;

	// 4. Build
	await DiffBuilderOrchestrator.BuildAsync(plan, options);
	return 0;
}
catch (Exception ex)
{
	Log.Fatal(ex, "DiffBuilder failed");
	return 2;
}
finally
{
	await Log.CloseAndFlushAsync();
}

static BuildPlan SelectProjects(BuildPlan plan)
{
	var prompt = new MultiSelectionPrompt<string>()
		.Title("Select projects to build:")
		.PageSize(25)
		.InstructionsText("Space = toggle, Ctrl+Enter = confirm")
		.UseConverter(Markup.Escape);

	// Maps display key → CsProject (null for group nodes)
	var displayToProject = new Dictionary<string, CsProject?>();

	foreach (var step in plan.Steps)
	{
		var moduleName = ModuleDisplayName(step);
		displayToProject[moduleName] = null;
		var moduleChoice = prompt.AddChoice(moduleName);

		// Group projects by solution
		var bySolution = new Dictionary<string, List<CsProject>>(StringComparer.OrdinalIgnoreCase);
		foreach (var proj in step.Projects)
		{
			var solName = "Other";
			foreach (var sol in step.Module.Solutions)
			{
				if (sol.ProjectPaths.Any(p => p.Equals(proj.AbsolutePath, StringComparison.OrdinalIgnoreCase)))
				{
					solName = sol.RelativeToRepo;
					break;
				}
			}
			if (!bySolution.TryGetValue(solName, out var list))
				bySolution[solName] = list = [];
			list.Add(proj);
		}

		foreach (var (solName, projects) in bySolution.OrderBy(kv => kv.Key))
		{
			var solDisplay = $"  {solName}";
			displayToProject[solDisplay] = null;
			var solChoice = moduleChoice.AddChild(solDisplay);

			foreach (var proj in projects.OrderBy(p => p.RelativeToRepo))
			{
				var projDisplay = $"    {Path.GetFileName(proj.AbsolutePath)}";
				displayToProject[projDisplay] = proj;
				solChoice.AddChild(projDisplay);
			}
		}
	}

	// All selected by default
	foreach (var key in displayToProject.Keys)
		prompt.Select(key);

	// Wrap console input: swallow plain Enter, pass Ctrl+Enter as Enter to Spectre
	var ctrlEnterConsole = new CtrlEnterConsole(AnsiConsole.Console);
	var selected = ctrlEnterConsole.Prompt(prompt);

	Log.Debug("Prompt returned {Count} items", selected.Count);
	foreach (var s in selected)
		Log.Debug("  selected: '{Item}'", s);

	// Collect selected project paths via the mapping
	var selectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
	foreach (var item in selected)
	{
		if (displayToProject.TryGetValue(item, out var proj) && proj is not null)
			selectedPaths.Add(proj.AbsolutePath);
	}

	var newSteps = new List<BuildStep>();
	foreach (var step in plan.Steps)
	{
		var filtered = step.Projects
			.Where(p => selectedPaths.Contains(p.AbsolutePath))
			.ToList();
		if (filtered.Count > 0)
			newSteps.Add(step with { Projects = filtered });
	}

	return new BuildPlan(newSteps, plan.UncoveredFiles);
}

static string ModuleDisplayName(BuildStep step) =>
	string.IsNullOrEmpty(step.Module.Name)
		? Path.GetFileName(step.Module.DirectoryPath)
		: step.Module.Name;

static void PrintHelp()
{
	Console.WriteLine("DiffBuilder - Build only the projects affected by current branch changes");
	Console.WriteLine();
	Console.WriteLine("Usage: diffbuilder [options]");
	Console.WriteLine();
	Console.WriteLine("Options:");
	Console.WriteLine("  -r, --repo <path>            Repository root (default: current directory)");
	Console.WriteLine("  -b, --base-branch <branch>   Base branch to diff against (default: auto-detect main/master)");
	Console.WriteLine("  -q, --quiet                  No interactive selection, no keypress wait");
	Console.WriteLine("  -p, --parallelism <N>        MSBuild parallelism (default: auto)");
	Console.WriteLine("  -c, --configuration <cfg>    Build configuration (default: Debug)");
	Console.WriteLine("      --slnx-deps              Add solution-order dependencies to .update.slnx");
	Console.WriteLine("  -h, --help                   Show this help");
}

/// <summary>
/// Wraps IAnsiConsole to intercept input: swallows plain Enter,
/// translates Ctrl+Enter into plain Enter for Spectre.Console prompts.
/// </summary>
file sealed class CtrlEnterConsole(IAnsiConsole inner) : IAnsiConsole
{
	public Profile Profile => inner.Profile;
	public IAnsiConsoleCursor Cursor => inner.Cursor;
	public IAnsiConsoleInput Input { get; } = new CtrlEnterInput(inner.Input);
	public IExclusivityMode ExclusivityMode => inner.ExclusivityMode;
	public RenderPipeline Pipeline => inner.Pipeline;
	public void Clear(bool home) => inner.Clear(home);
	public void Write(IRenderable renderable) => inner.Write(renderable);
}

file sealed class CtrlEnterInput(IAnsiConsoleInput inner) : IAnsiConsoleInput
{
	public bool IsKeyAvailable() => inner.IsKeyAvailable();

	public ConsoleKeyInfo? ReadKey(bool intercept)
	{
		while (true)
		{
			var key = inner.ReadKey(intercept);
			if (key is null)
				return null;
			if (key.Value.Key != ConsoleKey.Enter)
				return key;
			if (key.Value.Modifiers.HasFlag(ConsoleModifiers.Control))
				return new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false);
			// Plain Enter — swallow, keep reading
		}
	}

	public async Task<ConsoleKeyInfo?> ReadKeyAsync(bool intercept, CancellationToken cancellationToken)
	{
		while (true)
		{
			var key = await inner.ReadKeyAsync(intercept, cancellationToken);
			if (key is null)
				return null;
			if (key.Value.Key != ConsoleKey.Enter)
				return key;
			if (key.Value.Modifiers.HasFlag(ConsoleModifiers.Control))
				return new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false);
			// Plain Enter — swallow, keep reading
		}
	}
}
