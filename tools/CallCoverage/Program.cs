using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CallCoverage;

internal static class Program
{
    private const string Separator = " : ";

    public static int Main(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("usage: CallCoverage <output file> <file with calls to leave out>");
            return 2;
        }

        HashSet<string> leftOut = File.ReadLines(args[1])
            .Where(line => line.Contains(Separator))
            .Select(line => line[..line.LastIndexOf(Separator, StringComparison.Ordinal)]).ToHashSet();
        var code = new StringBuilder(
            "#pragma warning disable\nusing System;\nusing LibrarySelfTest;\n\nnamespace LibraryCoverage;\n");
        var groups = new List<string>();
        int count = 0;
        foreach (CoveredType covered in CoveredTypes.All)
        {
            string group = "Group" + groups.Count;
            groups.Add(group);
            code.Append("\ninternal static class ").Append(group).Append("\n{\n    public static void Run()\n    {\n");
            foreach ((string name, string body) in new CallWriter(covered).Write())
            {
                if (leftOut.Contains(name))
                    continue;
                code.Append("        Results.Add(\"").Append(name).Append("\", () => { ").Append(body).Append(" });\n");
                ++count;
            }

            code.Append("    }\n}\n");
        }

        code.Append("\ninternal static class Coverage\n{\n    public static void Run()\n    {\n");
        foreach (string group in groups)
            code.Append("        ").Append(group).Append(".Run();\n");
        code.Append("    }\n}\n");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0])));
        File.WriteAllText(args[0], code.ToString());
        Console.WriteLine(count + " calls to test");
        return 0;
    }
}
