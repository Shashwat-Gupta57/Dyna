#:package Microsoft.CodeAnalysis.CSharp@4.*
// Writes docs/CODEMAP.md: every type and member of the code with its line, so that a place can be found without searching.
// Run from the repository: dotnet run tools/CodeMap.cs
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var root = Directory.GetCurrentDirectory();
using var git = Process.Start(new ProcessStartInfo("git", "ls-files") { RedirectStandardOutput = true, WorkingDirectory = root })!;
var files = git.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(f => f.Trim())
    .Where(f => f.EndsWith(".cs") && !f.StartsWith("tools/") || f.EndsWith(".js")).Order(StringComparer.Ordinal).ToList();

var map = new StringBuilder();
map.AppendLine("# Code map");
map.AppendLine();
map.AppendLine("Every type and member, with the line it starts on and the first sentence of its summary. Made by `dotnet run tools/CodeMap.cs`; run it again after a change, and don't edit this file by hand. What each feature is and which of these it uses: [FEATURES.md](FEATURES.md).");
foreach (var group in files.GroupBy(f => f.Contains('/') ? f[..f.IndexOf('/')] : "."))
{
    map.AppendLine().AppendLine($"## {group.Key}");
    foreach (var file in group)
    {
        var text = File.ReadAllText(Path.Combine(root, file));
        map.AppendLine().AppendLine($"### {file} ({text.Count(c => c == '\n') + 1} lines)");
        if (file.EndsWith(".js")) Script(text);
        else if (file.EndsWith("Tests/Program.cs")) Tests(text);
        else foreach (var member in CSharpSyntaxTree.ParseText(text).GetCompilationUnitRoot().Members) Write(member, 0);
    }
}
File.WriteAllText(Path.Combine(root, "docs", "CODEMAP.md"), map.ToString().Replace("\r\n", "\n"));
Console.WriteLine($"docs/CODEMAP.md: {files.Count} files");

void Write(MemberDeclarationSyntax member, int depth)
{
    if (member is BaseNamespaceDeclarationSyntax space)
    {
        foreach (var inner in space.Members) Write(inner, depth);
        return;
    }
    if (member is FieldDeclarationSyntax field && !field.Modifiers.Any(SyntaxKind.ConstKeyword)) return; // only constants, which are tuned
    var name = member switch
    {
        BaseTypeDeclarationSyntax t => $"{Kind(t)} **{t.Identifier}**{(t is TypeDeclarationSyntax { TypeParameterList: { } p } ? p.ToString() : "")}",
        DelegateDeclarationSyntax d => $"delegate {d.Identifier}",
        MethodDeclarationSyntax m => $"{m.Identifier}{Parameters(m.ParameterList)}",
        ConstructorDeclarationSyntax c => $"new{Parameters(c.ParameterList)}",
        PropertyDeclarationSyntax p => p.Identifier.Text,
        IndexerDeclarationSyntax => "this[]",
        EventDeclarationSyntax e => $"event {e.Identifier}",
        EventFieldDeclarationSyntax e => $"event {string.Join(", ", e.Declaration.Variables.Select(v => v.Identifier))}",
        FieldDeclarationSyntax f => $"const {string.Join(", ", f.Declaration.Variables.Select(v => v.Identifier))}",
        OperatorDeclarationSyntax o => $"operator {o.OperatorToken}",
        _ => null,
    };
    if (name is null) return;
    int line = member.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
    var about = Summary(member);
    map.AppendLine($"{new string(' ', depth * 2)}- {line} {name}{(about.Length > 0 ? " — " + about : "")}");
    if (member is TypeDeclarationSyntax type) foreach (var inner in type.Members) Write(inner, depth + 1);
}

static string Kind(BaseTypeDeclarationSyntax type) => type switch
{
    RecordDeclarationSyntax r => r.ClassOrStructKeyword.Text is { Length: > 0 } s ? $"record {s}" : "record",
    ClassDeclarationSyntax => "class",
    StructDeclarationSyntax => "struct",
    InterfaceDeclarationSyntax => "interface",
    EnumDeclarationSyntax => "enum",
    _ => "type",
};

static string Parameters(ParameterListSyntax list) => "(" + string.Join(", ", list.Parameters.Select(p => p.Identifier.Text)) + ")";

/// <summary>The first sentence of the summary, short.</summary>
static string Summary(SyntaxNode node)
{
    var xml = node.GetLeadingTrivia().Select(t => t.GetStructure()).OfType<DocumentationCommentTriviaSyntax>().FirstOrDefault();
    var summary = xml?.Content.OfType<XmlElementSyntax>().FirstOrDefault(e => e.StartTag.Name.ToString() == "summary");
    if (summary is null) return "";
    var words = Regex.Replace(string.Concat(summary.Content.Select(c => c is XmlEmptyElementSyntax e ? e.Attributes.OfType<XmlCrefAttributeSyntax>().FirstOrDefault()?.Cref.ToString() ?? "" : c.ToString())), @"\s*///\s*|\s+", " ").Trim();
    int end = words.IndexOf(". ");
    words = end > 0 ? words[..(end + 1)] : words;
    return words.Length > 140 ? words[..137] + "…" : words;
}

// The tests are statements, each ending in a sentence that says what it checks.
void Tests(string text)
{
    var lines = text.Split('\n');
    for (int i = 0; i < lines.Length; i++)
        if (Regex.Match(lines[i], @"^Check\(.*, \$?""([^""]+)""\);") is { Success: true } m) map.AppendLine($"- {i + 1} test: {m.Groups[1].Value}");
        else if (Regex.Match(lines[i], @"^(?:sealed |static )*(?:class|record) (\w+)") is { Success: true } c) map.AppendLine($"- {i + 1} class **{c.Groups[1].Value}**");
}

void Script(string text)
{
    var lines = text.Split('\n');
    for (int i = 0; i < lines.Length; i++)
        if (Regex.Match(lines[i], @"^\s*(?:async\s+)?function\s+(\w+)\s*\(([^)]*)\)") is { Success: true } m) map.AppendLine($"- {i + 1} {m.Groups[1].Value}({m.Groups[2].Value})");
        else if (Regex.Match(lines[i], @"^\s*(?:const|let)\s+(\w+)\s*=\s*(?:async\s*)?(?:\([^)]*\)|\w+)\s*=>") is { Success: true } a) map.AppendLine($"- {i + 1} {a.Groups[1].Value} =>");
        else if (Regex.Match(lines[i], @"^\s*(\w+(?:\.\w+)+)\.addEventListener\(\s*'?(\w+)") is { Success: true } l) map.AppendLine($"- {i + 1} on {l.Groups[2].Value} of {l.Groups[1].Value}");
}
