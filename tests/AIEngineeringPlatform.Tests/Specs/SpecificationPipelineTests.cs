using System.Diagnostics;
using AIEngineeringPlatform.Agents;
using AIEngineeringPlatform.Agents.Specs;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.Specifications;
using AIEngineeringPlatform.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static AIEngineeringPlatform.Tests.Specifications.SpecFixtures;

namespace AIEngineeringPlatform.Tests.Specs;

/// <summary>
/// A esteira da spec de ponta a ponta, com o DemoProvider, o banco real e um repositório git local: o mesmo
/// caminho que a plataforma percorre, sem custo de modelo.
/// </summary>
public sealed class SpecificationPipelineTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "aiep-tests", Guid.NewGuid().ToString("N"));
    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        var repository = Path.Combine(_root, "repo");
        Directory.CreateDirectory(repository);
        await File.WriteAllTextAsync(Path.Combine(repository, "README.md"), "# Pedidos\n", TestContext.Current.CancellationToken);
        Git(repository, "init", "-q", "-b", "main");
        Git(repository, "add", ".");
        Git(repository, "-c", "user.name=Teste", "-c", "user.email=teste@example.com", "commit", "-q", "-m", "inicial");

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AI:DefaultProvider"] = "Demo",
            ["Persistence:DatabasePath"] = Path.Combine(_root, "platform.db"),
            ["Squad:WorkspacesPath"] = Path.Combine(_root, "workspaces"),
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        services.AddSoftwareFeatureDelivery();
        _services = services.BuildServiceProvider();
        await _services.InitializeInfrastructureAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Arquivos do git podem ficar presos por um instante no Windows; a pasta é temporária.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public async Task Card_becomes_a_spec_ready_for_signatures()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var repository = Path.Combine(_root, "repo");

        Guid id;
        await using (var scope = _services.CreateAsyncScope())
        {
            var (specification, created) = await Service(scope).CreateFromWorkItemAsync(Card(), repository, cancellationToken);
            Assert.True(created);
            id = specification.Id;

            var again = await Service(scope).CreateFromWorkItemAsync(Card(), repository, cancellationToken);
            Assert.False(again.Created);
            Assert.Equal(id, again.Specification.Id);
        }

        // Rascunho: o agente simulado sempre faz uma pergunta.
        var draft = await RunStageAsync(id, cancellationToken);
        Assert.Equal(SpecificationStatus.Drafting, draft.Before);
        Assert.Equal(SpecificationStatus.AwaitingAnswers, draft.Specification.Status);

        await using (var scope = _services.CreateAsyncScope())
        {
            var repositoryService = scope.ServiceProvider.GetRequiredService<ISpecificationRepository>();
            var specification = (await repositoryService.FindAsync(id, cancellationToken))!;
            var question = Assert.Single(specification.OpenQuestions);
            specification.AnswerQuestion(question.Id, "Só CSV com ponto e vírgula.", ProductOwner);
            specification.SubmitAnswers(ProductOwner);
            await repositoryService.SaveChangesAsync(cancellationToken);
        }

        var clarify = await RunStageAsync(id, cancellationToken);
        Assert.Equal(SpecificationStatus.QualityReview, clarify.Specification.Status);
        Assert.Contains(clarify.Specification.CurrentRevision!.Document.Assumptions, item => item.Contains("ponto e vírgula", StringComparison.Ordinal));

        var quality = await RunStageAsync(id, cancellationToken);
        Assert.Equal(SpecificationStatus.AwaitingApproval, quality.Specification.Status);
        var report = Assert.Single(quality.Specification.QualityReports);
        Assert.True(report.Passed);
        Assert.Contains(report.Findings, finding => finding.Severity == QualityFindingSeverity.Advisory);

        // Cada agente deixou uma execução, com o consumo, separada das de desenvolvimento.
        await using (var scope = _services.CreateAsyncScope())
        {
            var history = await scope.ServiceProvider.GetRequiredService<IExecutionRepository>().ListRecentAsync(10, cancellationToken);
            Assert.Equal(3, history.Count);
            Assert.All(history, execution =>
            {
                Assert.Equal(SpecificationService.WorkflowName, execution.WorkflowName);
                Assert.Equal(ExecutionStatus.Completed, execution.Status);
                Assert.Equal("KAN-7", execution.WorkItemKey);
            });
        }

        // Fora de uma etapa de agente, não há o que executar.
        await using (var scope = _services.CreateAsyncScope())
        {
            Assert.Null(await Service(scope).RunPendingStageAsync(id, cancellationToken));
        }
    }

    [Fact]
    public async Task Repository_that_does_not_exist_fails_the_stage_and_can_be_retried()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Guid id;
        await using (var scope = _services.CreateAsyncScope())
        {
            id = (await Service(scope).CreateFromWorkItemAsync(Card(), Path.Combine(_root, "nao-existe"), cancellationToken)).Specification.Id;
        }

        var outcome = await RunStageAsync(id, cancellationToken);

        Assert.Equal(SpecificationStatus.Failed, outcome.Specification.Status);
        Assert.Equal(SpecificationStatus.Drafting, outcome.Specification.FailedStatus);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Specification.FailureMessage));
    }

    private async Task<SpecStageOutcome> RunStageAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var scope = _services.CreateAsyncScope();
        return await Service(scope).RunPendingStageAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("A spec não estava numa etapa de agente.");
    }

    private static SpecificationService Service(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<SpecificationService>();

    private static void Git(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', arguments)}: {process.StandardError.ReadToEnd()}");
        }
    }
}
