using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WhereWasI.Application.Insights;
using WhereWasI.Application.Overview;
using WhereWasI.Application.Scanning;
using WhereWasI.Application.Timelines;
using WhereWasI.Cli.Output;
using WhereWasI.Domain;
using static WhereWasI.Cli.Tests.TestData;

namespace WhereWasI.Cli.Tests;

/// <summary>
/// Checks that every CLI output document is registered in <see cref="JsonOutput"/>'s source-generated metadata, and
/// that the metadata writes exactly what reflection-based serialization with the same options writes, for every
/// document type and every kind of event.
/// </summary>
public sealed class JsonOutputTests
{
    /// <summary>
    /// A scan with commits, uncommitted changes, a stash, reflog entries, a ticket, unpushed work and a repository that
    /// failed to scan, so every DTO and enum appears in the documents.
    /// </summary>
    private static readonly ScanResult Everything = Scan(
        Snapshot(
            Repo("a"),
            commits: [Commit("c1", Nine, subject: "ABC-1 Fix ünïcode <path>"), Commit("c2", Nine.AddMinutes(20), branch: "feature/abc-2")],
            entries: [new WorkingTreeEntry("src/b.cs", WorkingTreeArea.Unstaged, FileChangeKind.Modified, null, Nine.AddMinutes(30))],
            reflog: [Reflog("r1", Nine.AddMinutes(5)), Reflog("r2", Nine.AddMinutes(6), ReflogAction.CherryPick, "cherry-pick: Port fix")]) with
        {
            Stashes = [new Stash(0, "On main: WIP", Nine.AddMinutes(10), "main")],
            UnpushedCommits = [Commit("c2", Nine.AddMinutes(20), branch: "feature/abc-2")],
        },
        RepositorySnapshot.Failed(Repo("broken"), ScannedAt, "git exploded"));

    [Fact]
    public void Every_output_document_type_is_registered_for_source_generation()
    {
        var documents = typeof(JsonOutput).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(JsonOutput).Namespace && t.Name.EndsWith("Document", StringComparison.Ordinal))
            .ToList();

        Assert.True(documents.Count >= 4, "Expected the timeline, status, sessions and tickets documents.");
        Assert.All(documents, t => Assert.True(
            JsonOutput.Options.TryGetTypeInfo(t, out _),
            $"{t.Name} is missing from JsonOutput.CliJsonContext: add [JsonSerializable(typeof({t.Name}))]."));
    }

    [Fact]
    public void Timeline_document_matches_reflection_based_serialization()
    {
        var query = new TimelineQuery();
        AssertSameAsReflection(TimelineJson.Map(TimelineOf(Everything, query), Everything, query, "ABC-1", PlusOne));
    }

    [Fact]
    public void Status_document_matches_reflection_based_serialization()
    {
        AssertSameAsReflection(StatusJson.Map(RepositoryOverviewBuilder.BuildAll(Everything), Everything, PlusOne));
    }

    [Fact]
    public void Sessions_document_matches_reflection_based_serialization()
    {
        var gap = TimeSpan.FromMinutes(30);
        var days = WorkSessionEstimator.Estimate(TimelineOf(Everything), Everything.Identity, gap);
        AssertSameAsReflection(SessionsJson.Map(days, Week, Everything, gap, WorkSessionEstimator.DefaultLeadIn, "a", PlusOne));
    }

    [Fact]
    public void Tickets_document_matches_reflection_based_serialization()
    {
        var timeline = TimelineOf(Everything);
        var report = TicketGrouper.Group(timeline, Everything, TicketExtractor.Default);
        AssertSameAsReflection(TicketsJson.Map(report, timeline, Everything, onlyMine: true, pattern: null, repositoryFilter: null, PlusOne));
    }

    /// <summary>
    /// Serializes <paramref name="document"/> with <see cref="JsonOutput.Serialize"/> and with reflection using the
    /// same options, and asserts that both texts are equal.
    /// </summary>
    private static void AssertSameAsReflection<T>(T document)
    {
        var reflection = new JsonSerializerOptions(JsonOutput.Options) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

        var expected = JsonSerializer.Serialize(document, reflection.GetTypeInfo<T>());
        var actual = JsonOutput.Serialize(document);

        Assert.Equal(expected, actual);
        Assert.True(actual.Length > 200, "The document should not be trivially small.");
    }
}
