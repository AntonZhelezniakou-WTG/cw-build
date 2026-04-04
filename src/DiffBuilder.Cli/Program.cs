using DiffBuilder.Core;

var repoPath = Directory.GetCurrentDirectory();
string? baseBranch = null;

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
		case "--help" or "-h":
			PrintHelp();
			return 0;
		default:
			Console.Error.WriteLine($"Unknown argument: {args[i]}");
			PrintHelp();
			return 1;
	}
}

try
{
	await DiffBuilderOrchestrator.RunAsync(repoPath, baseBranch);
	return 0;
}
catch (Exception ex)
{
	Console.Error.WriteLine($"Error: {ex.Message}");
	return 2;
}

static void PrintHelp()
{
	Console.WriteLine("DiffBuilder - Build only the projects affected by current branch changes");
	Console.WriteLine();
	Console.WriteLine("Usage: diffbuilder [options]");
	Console.WriteLine();
	Console.WriteLine("Options:");
	Console.WriteLine("  -r, --repo <path>          Repository root (default: current directory)");
	Console.WriteLine("  -b, --base-branch <branch> Base branch to diff against (default: auto-detect main/master)");
	Console.WriteLine("  -h, --help                 Show this help");
}
