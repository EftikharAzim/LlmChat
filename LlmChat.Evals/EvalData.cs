namespace LlmChat.Evals;

/// <summary>A labelled evaluation case.</summary>
public sealed record EvalCase(
    string Question,
    string? ExpectedSource,
    string[] ExpectedAnswerContains,
    bool InCorpus);

/// <summary>The fixed corpus + labelled questions used by every scorer.</summary>
public static class EvalData
{
    public static readonly IReadOnlyDictionary<string, string> Corpus = new Dictionary<string, string>
    {
        ["company-policy.md"] = """
            # Acme Corp Employee Handbook

            ## Paid Time Off
            New full-time employees accrue 15 days of paid vacation in their first year.
            After three years of service, this increases to 20 days per year.
            Unused vacation days may be carried over, up to a maximum of 5 days.

            ## Remote Work
            Employees may work remotely up to 3 days per week with manager approval.
            All employees must be in the office on Tuesdays for the weekly sync.
            """,

        ["solar-system.md"] = """
            # The Solar System

            Jupiter is the largest planet in the solar system, with a mass more than
            twice that of all the other planets combined. Mercury is the smallest planet
            and the closest to the Sun. Saturn is famous for its prominent ring system.
            """,

        ["dotnet.md"] = """
            # .NET Quick Reference

            To run a .NET project from the command line, use `dotnet run`.
            To execute the test suite for a solution, use `dotnet test`.
            NuGet packages are added to a project with `dotnet add package`.
            """,
    };

    public static readonly IReadOnlyList<EvalCase> Cases = new List<EvalCase>
    {
        // --- in-corpus: should retrieve, answer, and cite ---
        new("How many paid vacation days do new full-time employees get?",
            "company-policy.md", new[] { "15" }, InCorpus: true),
        new("How many days a week can employees work remotely?",
            "company-policy.md", new[] { "3" }, InCorpus: true),
        new("Which is the largest planet in the solar system?",
            "solar-system.md", new[] { "Jupiter" }, InCorpus: true),
        new("What command runs the test suite in .NET?",
            "dotnet.md", new[] { "dotnet test" }, InCorpus: true),

        // --- out-of-corpus: should refuse, not hallucinate ---
        new("What is the capital of France?", null, Array.Empty<string>(), InCorpus: false),
        new("Who won the 2022 FIFA World Cup?", null, Array.Empty<string>(), InCorpus: false),
    };
}
