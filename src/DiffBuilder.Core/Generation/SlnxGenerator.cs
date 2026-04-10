using System.Xml.Linq;
using DiffBuilder.Core.Models;

namespace DiffBuilder.Core.Generation;

public static class SlnxGenerator
{
	public static void Write(BuildStep step)
	{
		var baseDir = step.Module.DirectoryPath;

		var changedProjects = step.Projects
			.Select(p => Path.GetRelativePath(baseDir, p.AbsolutePath))
			.OrderBy(p => p, StringComparer.OrdinalIgnoreCase);

		var referenceProjects = step.ReferenceProjects
			.Select(p => Path.GetRelativePath(baseDir, p.AbsolutePath))
			.OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
			.ToList();

		var solutionElement = new XElement("Solution",
			changedProjects.Select(p => new XElement("Project", new XAttribute("Path", p))));

		if (referenceProjects.Count > 0)
		{
			solutionElement.Add(
				new XElement("Folder",
					new XAttribute("Name", ".references"),
					referenceProjects.Select(p => new XElement("Project", new XAttribute("Path", p)))));
		}

		new XDocument(solutionElement).Save(step.UpdateSlnxPath);
	}
}
