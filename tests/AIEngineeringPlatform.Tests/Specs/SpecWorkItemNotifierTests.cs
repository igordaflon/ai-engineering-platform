using AIEngineeringPlatform.Agents.Specs;
using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Integrations;
using AIEngineeringPlatform.Core.Specifications;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static AIEngineeringPlatform.Tests.Specifications.SpecFixtures;

namespace AIEngineeringPlatform.Tests.Specs;

public sealed class SpecWorkItemNotifierTests
{
    private readonly RecordingTracker _tracker = new();
    private readonly SpecWorkItemNotifier _notifier;

    public SpecWorkItemNotifierTests() =>
        _notifier = new SpecWorkItemNotifier(
            _tracker,
            Options.Create(new AutomationOptions { DashboardUrl = "https://squad.example.com/" }),
            Policy,
            NullLogger<SpecWorkItemNotifier>.Instance);

    [Fact]
    public async Task Questions_comment_without_moving_the_card()
    {
        var specification = NewSpec();
        specification.RecordDraft(Draft(Criticality.Low, "Qual o separador?"));

        await _notifier.NotifyAsync(specification, SpecificationStatus.Drafting);

        Assert.Empty(_tracker.Moves);
        var comment = Assert.Single(_tracker.Comments);
        Assert.Contains("1 pergunta", comment.Text, StringComparison.Ordinal);
        Assert.Equal($"https://squad.example.com/specs/{specification.Id}", comment.LinkUrl);
    }

    [Fact]
    public async Task Passing_quality_moves_the_card_to_awaiting_approval_and_lists_the_signers()
    {
        var specification = AwaitingApproval(Criticality.High);

        await _notifier.NotifyAsync(specification, SpecificationStatus.QualityReview);

        Assert.Equal(("KAN-7", "Aguardando aprovação"), Assert.Single(_tracker.Moves));
        Assert.Contains("Tech Lead, Arquitetura, Segurança", Assert.Single(_tracker.Comments).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejection_moves_the_card_back_to_specification()
    {
        var specification = AwaitingApproval();
        specification.Reject(PlatformRole.TechLead, "Falta o caso de erro.", TechLead, Policy);

        await _notifier.NotifyAsync(specification, SpecificationStatus.AwaitingApproval);

        Assert.Equal(("KAN-7", "Em especificação"), Assert.Single(_tracker.Moves));
        Assert.Contains("rejeitada", Assert.Single(_tracker.Comments).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Jira_failures_do_not_propagate()
    {
        _tracker.Fail = true;
        var specification = AwaitingApproval();

        await _notifier.NotifyAsync(specification, SpecificationStatus.QualityReview);
    }

    private sealed class RecordingTracker : IWorkItemTracker
    {
        public List<(string Key, string Status)> Moves { get; } = [];

        public List<WorkItemComment> Comments { get; } = [];

        public bool Fail { get; set; }

        public Task<string> MoveToAsync(string key, string status, string setting, CancellationToken cancellationToken)
        {
            ThrowIfFailing();
            Moves.Add((key, status));
            return Task.FromResult(status);
        }

        public Task AddCommentAsync(string key, WorkItemComment comment, CancellationToken cancellationToken)
        {
            ThrowIfFailing();
            Comments.Add(comment);
            return Task.CompletedTask;
        }

        public Task<WorkItem> GetAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<WorkItem>> SearchByStatusAsync(
            IReadOnlyCollection<string> projectKeys, string status, int maxResults, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task EnsureCanMoveToReviewAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string> MoveToReviewAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();

        private void ThrowIfFailing()
        {
            if (Fail)
            {
                throw new IntegrationException("Jira fora do ar.");
            }
        }
    }
}
