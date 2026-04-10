using DiffBuilder.Core;
using DiffBuilder.Core.Models;
using Spectre.Console;

var repoPath = Directory.GetCurrentDirectory();
string? baseBranch = null;
var quiet = false;
var parallelism = 0;
string? configuration = null;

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
		case "--help" or "-h":
			PrintHelp();
			return 0;
		default:
			Console.Error.WriteLine($"Unknown argument: {args[i]}");
			PrintHelp();
			return 1;
	}
}

var options = new DiffBuilderOptions(
	repoPath,
	baseBranch,
	quiet,
	parallelism,
	configuration);

try
{
	// 1. Analyze
	var plan = await DiffBuilderOrchestrator.AnalyzeAsync(options);
	if (plan.Steps.Count == 0)
		return 0;

	// 2. Interactive selection (unless quiet)
	if (!options.Quiet)
		plan = SelectProjects(plan);

	if (plan.Steps.Count == 0)
	{
		Console.WriteLine("No projects selected.");
		return 0;
	}

	// 3. Build
	await DiffBuilderOrchestrator.BuildAsync(plan, options);
	return 0;
}
catch (Exception ex)
{
	Console.Error.WriteLine($"Error: {ex.Message}");
	return 2;
}

static BuildPlan SelectProjects(BuildPlan plan)
{
	// Build the selection tree: Module → Solution → Project
	// Each leaf is "moduleIdx:solIdx:projIdx" encoded in the display string for tracking.
	var items = new List<SelectionItem>();

	foreach (var step in plan.Steps)
	{
		var moduleItem = new SelectionItem(step.Module.Name, step, null, null);
		items.Add(moduleItem);

		if (step.Kind == BuildStepKind.QglFullBuild)
		{
			moduleItem.Children.Add(new SelectionItem(
				"[QGL full build]", step, null, null));
			continue;
		}

		// Group projects by solution
		var projectsBySolution = new Dictionary<string, List<CsProject>>(StringComparer.OrdinalIgnoreCase);
		foreach (var proj in step.Projects)
		{
			// Find which solution contains this project
			var solName = "Other";
			foreach (var sol in step.Module.Solutions)
			{
				if (sol.ProjectPaths.Any(p => p.Equals(proj.AbsolutePath, StringComparison.OrdinalIgnoreCase)))
				{
					solName = sol.RelativeToRepo;
					break;
				}
			}

			if (!projectsBySolution.TryGetValue(solName, out var list))
			{
				list = [];
				projectsBySolution[solName] = list;
			}
			list.Add(proj);
		}

		foreach (var (solName, projects) in projectsBySolution.OrderBy(kv => kv.Key))
		{
			var solItem = new SelectionItem(solName, step, null, null);
			moduleItem.Children.Add(solItem);

			foreach (var proj in projects.OrderBy(p => p.RelativeToRepo))
			{
				solItem.Children.Add(new SelectionItem(
					Path.GetFileName(proj.AbsolutePath), step, null, proj));
			}
		}
	}

	// Build Spectre.Console prompt
	var prompt = new MultiSelectionPrompt<string>()
		.Title("Select projects to build:")
		.PageSize(25)
		.InstructionsText("Space = toggle, Enter = confirm");

	var displayToProject = new Dictionary<string, (BuildStep Step, CsProject? Project)>();

	foreach (var module in items)
	{
		var moduleDisplay = module.Display;
		displayToProject[moduleDisplay] = (module.Step, null);

		if (module.Children.Count == 0)
		{
			prompt.AddChoice(moduleDisplay);
			continue;
		}

		var moduleChoice = prompt.AddChoice(moduleDisplay);

		foreach (var sol in module.Children)
		{
			var solDisplay = $"  {sol.Display}";
			displayToProject[solDisplay] = (sol.Step, null);

			if (sol.Children.Count == 0)
			{
				moduleChoice.AddChild(solDisplay);
				continue;
			}

			var solChoice = moduleChoice.AddChild(solDisplay);

			foreach (var proj in sol.Children)
			{
				var projDisplay = $"    {proj.Display}";
				displayToProject[projDisplay] = (proj.Step, proj.Project);
				solChoice.AddChild(projDisplay);
			}
		}
	}

	// All selected by default
	prompt.AddChoices([.. displayToProject.Keys]);

	var selected = AnsiConsole.Prompt(prompt);
	var selectedSet = new HashSet<string>(selected);

	// Rebuild plan with only selected items
	var newSteps = new List<BuildStep>();

	foreach (var step in plan.Steps)
	{
		var moduleDisplay = step.Module.Name;
		if (!selectedSet.Contains(moduleDisplay))
			continue;

		if (step.Kind == BuildStepKind.QglFullBuild)
		{
			newSteps.Add(step);
			continue;
		}

		var selectedProjects = step.Projects
			.Where(p =>
			{
				var projDisplay = $"    {Path.GetFileName(p.AbsolutePath)}";
				return selectedSet.Contains(projDisplay);
			})
			.ToList();

		if (selectedProjects.Count > 0)
			newSteps.Add(step with { Projects = selectedProjects });
	}

	return new BuildPlan(newSteps);
}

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
	Console.WriteLine("  -h, --help                   Show this help");
}

file sealed class SelectionItem(string display, BuildStep step, SolutionInfo? solution, CsProject? project)
{
	public string Display => display;
	public BuildStep Step => step;
	public SolutionInfo? Solution => solution;
	public CsProject? Project => project;
	public List<SelectionItem> Children { get; } = [];
}
